using LauncherGUI.Services;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LauncherGUITests
{
    public sealed class WebPreviewTests
    {
        [Fact]
        public void ItReadsTheTitleDescriptionPictureAndIconOfAPage()
        {
            const string html = "<html><head><title>Fallback</title><meta property=\"og:title\" content=\"Launcher &amp; friends\"><meta name='description' content='Launch by name'><meta property=\"og:image\" content=\"/social.png\"><link rel=\"icon\" href=\"/favicon-16.png\"><link rel=\"apple-touch-icon\" href=\"https://cdn.example.com/touch.png\"></head></html>";
            WebPreviewService.ParsePage(html, new Uri("https://example.com/docs/page"), out string? title, out string? description, out Uri? image, out Uri? icon);
            Assert.Equal("Launcher & friends", title);
            Assert.Equal("Launch by name", description);
            Assert.Equal("https://example.com/social.png", image!.AbsoluteUri);
            Assert.Equal("https://cdn.example.com/touch.png", icon!.AbsoluteUri);
        }

        [Fact]
        public void AnIconOrPictureWrittenIntoThePageDoesNotStopThePreview()
        {
            // example.com's own head: an empty "data:" icon, which HttpClient refuses with an exception rather than a failed response.
            const string html = "<html><head><link rel=icon href=data:,><title>Example Domain</title><meta property='og:image' content='data:image/png;base64,AAAA'></head></html>";
            WebPreviewService.ParsePage(html, new Uri("https://example.com/"), out string? title, out _, out Uri? image, out Uri? icon);
            Assert.Equal("Example Domain", title);
            Assert.Null(image);
            Assert.Null(icon);
        }

        [Fact]
        public async Task ItFetchesAPreviewOnceAndKeepsIt()
        {
            TcpListener probe = new(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            string prefix = $"http://127.0.0.1:{port}/";
            using HttpListener listener = new();
            listener.Prefixes.Add(prefix);
            listener.Start();
            int pageRequests = 0;
            Task server = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await listener.GetContextAsync();
                    }
                    catch (Exception)
                    {
                        return;
                    }
                    byte[] body;
                    if (context.Request.Url!.AbsolutePath == "/")
                    {
                        Interlocked.Increment(ref pageRequests);
                        body = Encoding.UTF8.GetBytes("<html><head><title>Local site</title><meta property='og:image' content='/picture.bin'></head></html>");
                        context.Response.ContentType = "text/html";
                    }
                    else
                    {
                        body = [1, 2, 3, 4];
                        context.Response.ContentType = "image/png";
                    }
                    context.Response.OutputStream.Write(body);
                    context.Response.Close();
                }
            });

            string cache = Directory.CreateTempSubdirectory("launcher-web-cache").FullName;
            try
            {
                WebPreview? first = await new WebPreviewService(cache).GetAsync(new Uri(prefix));
                Assert.NotNull(first);
                Assert.Equal("Local site", first!.Title);
                Assert.Equal([1, 2, 3, 4], first.Image);
                // A second service, as after restarting the GUI, reads the cache instead of the site.
                WebPreview? second = await new WebPreviewService(cache).GetAsync(new Uri(prefix));
                Assert.Equal("Local site", second!.Title);
                Assert.Equal(1, pageRequests);
            }
            finally
            {
                listener.Stop();
                Directory.Delete(cache, true);
            }
        }
    }
}
