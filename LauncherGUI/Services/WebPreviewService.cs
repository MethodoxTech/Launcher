using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LauncherGUI.Services
{
    /// <summary>What a web page says about itself: its title, its description, the picture it offers for previews and its icon.</summary>
    public sealed class WebPreview
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public byte[]? Image { get; set; }
        public byte[]? Icon { get; set; }
    }

    /// <summary>
    /// Fetches a page's title, description, preview picture (og:image or twitter:image) and icon, and keeps them for a week in local application data so that opening the GUI does not fetch every site again.
    /// </summary>
    public sealed partial class WebPreviewService
    {
        #region Construction
        public WebPreviewService(string? cacheFolder = null)
        {
            _cacheFolder = cacheFolder ?? Path.Combine(GuiSettings.Folder, "WebPreviews");
            HttpClientHandler handler = new()
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true
            };
            _client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(8)
            };
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) LauncherGUI/0.3");
            _client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,image/*;q=0.8,*/*;q=0.5");
        }
        #endregion

        #region Properties
        private readonly string _cacheFolder;
        private readonly HttpClient _client;
        private readonly ConcurrentDictionary<string, Task<WebPreview?>> _requests = new();
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(7);
        private const int PageLimit = 1024 * 1024;
        private const int ImageLimit = 8 * 1024 * 1024;
        #endregion

        #region Methods
        public Task<WebPreview?> GetAsync(Uri url)
            => _requests.GetOrAdd(url.AbsoluteUri, _ => FetchOrReadCacheAsync(url));

        private async Task<WebPreview?> FetchOrReadCacheAsync(Uri url)
        {
            string cacheFile = Path.Combine(_cacheFolder, Hash(url.AbsoluteUri) + ".json");
            try
            {
                if (File.Exists(cacheFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(cacheFile) < CacheLifetime)
                {
                    WebPreview? cached = JsonSerializer.Deserialize(await File.ReadAllTextAsync(cacheFile), WebPreviewJson.Default.WebPreview);
                    if (cached != null)
                        return cached;
                }
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                // A damaged cache entry is fetched again.
            }

            WebPreview? preview = await FetchAsync(url);
            if (preview == null)
                return null;
            try
            {
                Directory.CreateDirectory(_cacheFolder);
                await File.WriteAllTextAsync(cacheFile, JsonSerializer.Serialize(preview, WebPreviewJson.Default.WebPreview));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Not keeping it only means fetching it again next time.
            }
            return preview;
        }

        private async Task<WebPreview?> FetchAsync(Uri url)
        {
            try
            {
                using HttpResponseMessage response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                if (!response.IsSuccessStatusCode)
                    return null;
                Uri pageUrl = response.RequestMessage?.RequestUri ?? url;
                string? mediaType = response.Content.Headers.ContentType?.MediaType;
                byte[] body = await ReadLimitedAsync(response.Content, PageLimit);
                WebPreview preview = new();
                if (mediaType != null && mediaType.StartsWith("image/"))
                {
                    // The address is a picture itself.
                    preview.Image = body;
                    return preview;
                }
                string html = Encoding.UTF8.GetString(body);
                ParsePage(html, pageUrl, out string? title, out string? description, out Uri? imageUrl, out Uri? iconUrl);
                preview.Title = title;
                preview.Description = description;
                if (imageUrl != null)
                    preview.Image = await TryDownloadAsync(imageUrl);
                preview.Icon = await TryDownloadAsync(iconUrl ?? new Uri(pageUrl, "/favicon.ico"));
                return preview;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException or UriFormatException or InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>Read a page's title, description, preview picture and icon from its HTML, with relative addresses made absolute against <paramref name="pageUrl"/>.</summary>
        public static void ParsePage(string html, Uri pageUrl, out string? title, out string? description, out Uri? imageUrl, out Uri? iconUrl)
        {
            Dictionary<string, string> meta = new(StringComparer.OrdinalIgnoreCase);
            foreach (Match tag in MetaTag().Matches(html))
            {
                string? key = Attribute(tag.Value, "property") ?? Attribute(tag.Value, "name");
                string? content = Attribute(tag.Value, "content");
                if (key != null && content != null)
                    meta.TryAdd(key, WebUtility.HtmlDecode(content).Trim());
            }
            Match titleMatch = TitleTag().Match(html);
            title = meta.GetValueOrDefault("og:title") ?? (titleMatch.Success ? WebUtility.HtmlDecode(titleMatch.Groups[1].Value).Trim() : null);
            description = meta.GetValueOrDefault("og:description") ?? meta.GetValueOrDefault("description") ?? meta.GetValueOrDefault("twitter:description");
            string? image = meta.GetValueOrDefault("og:image") ?? meta.GetValueOrDefault("og:image:url") ?? meta.GetValueOrDefault("twitter:image");
            imageUrl = image != null ? Fetchable(pageUrl, image) : null;

            iconUrl = null;
            int bestScore = -1;
            foreach (Match tag in LinkTag().Matches(html))
            {
                string? relation = Attribute(tag.Value, "rel")?.ToLowerInvariant();
                string? reference = Attribute(tag.Value, "href");
                if (relation == null || reference == null || !relation.Contains("icon"))
                    continue;
                // Prefer the large touch icons, which look better scaled down than a 16-pixel favicon looks scaled up.
                int score = relation.Contains("apple-touch-icon") ? 3 : relation.Contains("shortcut") ? 1 : 2;
                if (score > bestScore && Fetchable(pageUrl, WebUtility.HtmlDecode(reference)) is Uri resolvedIcon)
                {
                    iconUrl = resolvedIcon;
                    bestScore = score;
                }
            }
        }

        /// <summary>The address a page refers to, or null when it is not one that can be fetched: pages write icons into themselves as "data:" addresses, often an empty one to say they have none, and HttpClient throws on those.</summary>
        private static Uri? Fetchable(Uri pageUrl, string reference)
            => Uri.TryCreate(pageUrl, reference, out Uri? resolved) && (resolved.Scheme == Uri.UriSchemeHttp || resolved.Scheme == Uri.UriSchemeHttps) ? resolved : null;

        private async Task<byte[]?> TryDownloadAsync(Uri url)
        {
            try
            {
                using HttpResponseMessage response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                if (!response.IsSuccessStatusCode)
                    return null;
                byte[] data = await ReadLimitedAsync(response.Content, ImageLimit);
                return data.Length == 0 ? null : data;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
            {
                return null;
            }
        }

        private static async Task<byte[]> ReadLimitedAsync(HttpContent content, int limit)
        {
            await using Stream stream = await content.ReadAsStreamAsync();
            using MemoryStream buffer = new();
            byte[] chunk = new byte[81920];
            while (buffer.Length < limit)
            {
                int read = await stream.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, limit - buffer.Length)));
                if (read == 0)
                    break;
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }

        private static string? Attribute(string tag, string name)
        {
            Match match = Regex.Match(tag, name + "\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
            if (!match.Success)
                return null;
            for (int group = 1; group <= 3; group++)
            {
                if (match.Groups[group].Success)
                    return match.Groups[group].Value;
            }
            return null;
        }

        private static string Hash(string text)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];

        [GeneratedRegex("<meta\\b[^>]*>", RegexOptions.IgnoreCase)]
        private static partial Regex MetaTag();
        [GeneratedRegex("<link\\b[^>]*>", RegexOptions.IgnoreCase)]
        private static partial Regex LinkTag();
        [GeneratedRegex("<title[^>]*>([\\s\\S]*?)</title>", RegexOptions.IgnoreCase)]
        private static partial Regex TitleTag();
        #endregion
    }

    [JsonSerializable(typeof(WebPreview))]
    internal sealed partial class WebPreviewJson : JsonSerializerContext;
}
