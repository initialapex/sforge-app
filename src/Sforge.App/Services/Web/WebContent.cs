using System.IO;
using Microsoft.Web.WebView2.Core;
using Sforge.App.Core.Bridge;

namespace Sforge.App.Services.Web;

/// <summary>
/// Answers every request on the app's own origin: the files of the web folder, and below <see cref="WebPages.SentPath"/> the
/// pictures that the page's client names. WebView2's folder mapping would answer for the whole host and never ask for the
/// pictures; one origin for both keeps the page's content policy at 'self'.
/// </summary>
internal static class WebContent
{
    public static void Serve(CoreWebView2 core, IWebPageClient client)
    {
        core.AddWebResourceRequestedFilter(WebPages.Origin.AbsoluteUri + "*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, args) => args.Response = Answer(core.Environment, FileOf(args.Request.Uri, client.PictureOf));
    }

    /// <summary>The file an address of the app's origin stands for; null when there is none.</summary>
    internal static string? FileOf(string address, Func<string, string?> pictureOf)
    {
        if (!WebPages.IsAppOrigin(address))
        {
            return null;
        }

        var path = Uri.UnescapeDataString(new Uri(address).AbsolutePath);
        if (path.StartsWith(WebPages.SentPath, StringComparison.Ordinal))
        {
            return pictureOf(path[WebPages.SentPath.Length..]);
        }

        var folder = Path.GetFullPath(WebViewEnvironment.WebFolder) + Path.DirectorySeparatorChar;
        var file = Path.GetFullPath(folder + path);
        return file.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && File.Exists(file) ? file : null;
    }

    private static CoreWebView2WebResourceResponse Answer(CoreWebView2Environment environment, string? file)
    {
        if (file is not null)
        {
            try
            {
                // WebView2 reads and closes it; the agent or the developer may still use the file.
                var content = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return environment.CreateWebResourceResponse(content, 200, "OK", $"Content-Type: {TypeOf(file)}\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The page shows that a picture is gone.
            }
        }

        return environment.CreateWebResourceResponse(null, 404, "Not Found", string.Empty);
    }

    private static string TypeOf(string file) => Path.GetExtension(file).ToUpperInvariant() switch
    {
        ".HTML" => "text/html; charset=utf-8",
        ".JS" or ".MJS" => "text/javascript; charset=utf-8",
        ".CSS" => "text/css; charset=utf-8",
        ".SVG" => "image/svg+xml",
        ".PNG" => "image/png",
        ".JPG" or ".JPEG" => "image/jpeg",
        ".GIF" => "image/gif",
        ".WEBP" => "image/webp",
        ".WOFF2" => "font/woff2",
        _ => "application/octet-stream",
    };
}
