using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Sforge.App.Core.Bridge;

namespace Sforge.App.Services.Web;

/// <summary>The message channel of one WebView2: JSON envelopes through PostWebMessageAsJson and WebMessageReceived.</summary>
public sealed class WebBridge : IWebBridge
{
    private readonly CoreWebView2 _core;

    public WebBridge(CoreWebView2 core)
    {
        _core = core;
        _core.WebMessageReceived += OnWebMessageReceived;
    }

    public event EventHandler<BridgeMessage>? MessageReceived;

    public void Post(BridgeMessage message)
    {
        try
        {
            _core.PostWebMessageAsJson(BridgeSerializer.Serialize(message));
        }
        catch (InvalidOperationException)
        {
            // The web view is disposed: its page left the window (another page of the rail); nobody listens any more.
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Only the app's own pages may talk to the app; a malformed message is dropped.
        if (!WebPages.IsAppOrigin(e.Source))
        {
            return;
        }

        var message = BridgeSerializer.Parse(e.WebMessageAsJson);
        if (message is null)
        {
            Trace.TraceWarning($"A message of the web page was dropped: {e.WebMessageAsJson}");
            return;
        }

        MessageReceived?.Invoke(this, message);
    }
}
