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
}

/// <summary>Where the app's web pages are served from.</summary>
public static class WebPages
{
    /// <summary>The virtual host mapped to the app's <c>web</c> folder. <c>.invalid</c> never resolves on a network.</summary>
    public const string Host = "sforge-ui.invalid";

    public static readonly Uri Origin = new("https://" + Host + "/");

    public static readonly Uri Chat = new(Origin, "chat/index.html");

    /// <summary>True only for an address on the app's own origin; everything else is blocked.</summary>
    public static bool IsAppOrigin(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase)
        && uri.IsDefaultPort;
}
