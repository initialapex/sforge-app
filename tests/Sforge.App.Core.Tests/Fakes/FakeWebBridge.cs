using Sforge.App.Core.Bridge;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>Records what the app posts to the page and lets a test send page messages.</summary>
public sealed class FakeWebBridge : IWebBridge
{
    public event EventHandler<BridgeMessage>? MessageReceived;

    public List<BridgeMessage> Posted { get; } = [];

    public void Post(BridgeMessage message) => Posted.Add(message);

    public void Receive(BridgeMessage message) => MessageReceived?.Invoke(this, message);
}
