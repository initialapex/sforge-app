namespace Sforge.App.Core.Bridge;

/// <summary>The message channel to one web page (one per WebView2).</summary>
public interface IWebBridge
{
    /// <summary>Raised on the UI thread for every valid message the page sends.</summary>
    event EventHandler<BridgeMessage>? MessageReceived;

    void Post(BridgeMessage message);
}

/// <summary>The side that talks to a web page once the page's channel exists.</summary>
public interface IWebPageClient
{
    /// <summary>The page started loading; its messages arrive through <paramref name="bridge"/>.</summary>
    void Attach(IWebBridge bridge);

    /// <summary>The web view could not be created or the page could not be loaded.</summary>
    void OnLoadFailed(string reason);

    /// <summary>The file of a picture that the page shows from <see cref="WebPages.SentPath"/>; null when there is none by that name.</summary>
    string? PictureOf(string part) => null;
}

/// <summary>Where the app's web pages are served from.</summary>
public static class WebPages
{
    /// <summary>The host of the app's own pages, answered from the <c>web</c> folder. <c>.invalid</c> never resolves on a network.</summary>
    public const string Host = "sforge-ui.invalid";

    public static readonly Uri Origin = new("https://" + Host + "/");

    public static readonly Uri Chat = new(Origin, "chat/index.html");

    /// <summary>The same chat page in the middle of the 對話 page; the query tells the two apart for UI tools.</summary>
    public static readonly Uri ChatPage = new(Origin, "chat/index.html?in=page");

    /// <summary>The path of the pictures of sent messages: no files of the web folder, the page's client names each file.</summary>
    public const string SentPath = "/sent/";

    /// <summary>True only for an address on the app's own origin; everything else is blocked.</summary>
    public static bool IsAppOrigin(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase)
        && uri.IsDefaultPort;
}
