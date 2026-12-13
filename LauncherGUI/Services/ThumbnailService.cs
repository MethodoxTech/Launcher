using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace LauncherGUI.Services
{
    /// <summary>
    /// Pictures for targets, made once and kept: the shell's thumbnails and icons on Windows, decoded pictures for image files everywhere, and a website's preview picture or icon.
    /// </summary>
    public sealed class ThumbnailService
    {
        public ThumbnailService(WebPreviewService web)
        {
            Web = web;
        }

        #region Properties
        public WebPreviewService Web { get; }
        /// <summary>Whether websites are asked for their pictures.</summary>
        public bool WebPreviews { get; set; } = true;
        private readonly ConcurrentDictionary<string, Task<Bitmap?>> _cache = new();
        public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico" };
        #endregion

        #region Methods
        /// <summary>A picture for <paramref name="info"/> about <paramref name="size"/> pixels across; null when there is none to show and a glyph should stand in.</summary>
        public Task<Bitmap?> GetAsync(TargetInfo info, int size)
        {
            if (info.Kind == TargetKind.Website)
            {
                if (!WebPreviews || info.Url == null)
                    return Task.FromResult<Bitmap?>(null);
                // A small slot shows the site's icon, which stays legible; a large one its preview picture.
                bool preferImage = size >= 96;
                return _cache.GetOrAdd($"web|{preferImage}|{info.Url.AbsoluteUri}", _ => WebPictureAsync(info.Url, preferImage, size));
            }
            string? path = info.PicturePath;
            if (path == null)
                return Task.FromResult<Bitmap?>(null);
            return _cache.GetOrAdd($"file|{size}|{path}", _ => FilePictureAsync(path, size));
        }
        /// <summary>A picture of the file at <paramref name="path"/>, such as one chosen to stand for a shortcut.</summary>
        public Task<Bitmap?> GetFileAsync(string path, int size)
            => _cache.GetOrAdd($"file|{size}|{path}", _ => FilePictureAsync(path, size));
        /// <summary>Forget the pictures made of one file, which may have changed since.</summary>
        public void Forget(string path)
        {
            foreach (string key in _cache.Keys)
            {
                if (key.StartsWith("file|") && key.EndsWith("|" + path))
                    _cache.TryRemove(key, out _);
            }
        }
        /// <summary>Forget everything made so far, after the files may have changed.</summary>
        public void Clear()
            => _cache.Clear();

        public static Task<Bitmap?> FilePictureAsync(string path, int size)
            => Task.Run(async () =>
            {
                if (OperatingSystem.IsWindows())
                {
                    try
                    {
                        PixelImage? image = await WindowsShellThumbnails.GetAsync(path, size);
                        if (image != null)
                            return ToBitmap(image);
                    }
                    catch (Exception exception) when (exception is COMException or InvalidCastException or IOException or ArgumentException)
                    {
                        // Fall through to decoding the file ourselves.
                    }
                }
                if (ImageExtensions.Contains(Path.GetExtension(path)) && File.Exists(path))
                    return DecodeFile(path, size);
                return null;
            });

        public static Bitmap? DecodeFile(string path, int width)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                return Bitmap.DecodeToWidth(stream, width, BitmapInterpolationMode.MediumQuality);
            }
            catch (Exception)
            {
                // A file that is not the picture its extension promises gets a glyph.
                return null;
            }
        }

        public static Bitmap? DecodeBytes(byte[]? data, int width)
        {
            if (data == null || data.Length == 0)
                return null;
            try
            {
                using MemoryStream stream = new(data);
                Bitmap bitmap = new(stream);
                if (bitmap.PixelSize.Width <= width)
                    return bitmap;
                Bitmap scaled = bitmap.CreateScaledBitmap(new PixelSize(width, Math.Max(1, (int)Math.Round(bitmap.PixelSize.Height * (double)width / bitmap.PixelSize.Width))), BitmapInterpolationMode.MediumQuality);
                bitmap.Dispose();
                return scaled;
            }
            catch (Exception)
            {
                // Icons in formats Skia cannot read (some .ico variants, SVG) get the globe instead.
                return null;
            }
        }

        public static Bitmap ToBitmap(PixelImage image)
        {
            WriteableBitmap bitmap = new(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (ILockedFramebuffer buffer = bitmap.Lock())
            {
                int rowBytes = image.Width * 4;
                for (int row = 0; row < image.Height; row++)
                    Marshal.Copy(image.Pixels, row * rowBytes, buffer.Address + row * buffer.RowBytes, rowBytes);
            }
            return bitmap;
        }

        private async Task<Bitmap?> WebPictureAsync(Uri url, bool preferImage, int size)
        {
            WebPreview? preview = await Web.GetAsync(url);
            if (preview == null)
                return null;
            byte[]? first = preferImage ? preview.Image : preview.Icon;
            byte[]? second = preferImage ? preview.Icon : preview.Image;
            return await Task.Run(() => DecodeBytes(first, size * 2) ?? DecodeBytes(second, size * 2));
        }
        #endregion
    }
}
