using Sforge.App.Core.Bridge;
using Sforge.App.Core.Theming;

namespace Sforge.App.Core.Tests.Bridge;

public class BridgeSerializerTests
{
    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void Parse_Ready()
    {
        Assert.Equal(new ReadyMessage(), BridgeSerializer.Parse("""{ "type": "ready" }"""));
    }

    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void Serialize_Init_IsTheEnvelopeThePageReads()
    {
        var json = BridgeSerializer.Serialize(new InitMessage(AppTheme.Dark, "zh-TW", new Dictionary<string, string> { ["nav.inbox"] = "收件匣" }));

        Assert.Equal("""{"type":"init","theme":"dark","locale":"zh-TW","strings":{"nav.inbox":"收件匣"}}""", Unescape(json));
    }

    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void Init_RoundTrips()
    {
        var sent = new InitMessage(AppTheme.Light, "en", new Dictionary<string, string> { ["a"] = "A", ["b"] = "{0} b|{0} bs" });

        var received = Assert.IsType<InitMessage>(BridgeSerializer.Parse(BridgeSerializer.Serialize(sent)));

        Assert.Equal(sent.Theme, received.Theme);
        Assert.Equal(sent.Locale, received.Locale);
        Assert.Equal(sent.Strings, received.Strings);
    }

    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void Parse_InitAck_FromThePage()
    {
        var message = BridgeSerializer.Parse("""{ "type": "init-ack", "theme": "light", "locale": "zh-TW", "stringCount": 12 }""");

        Assert.Equal(new InitAckMessage(AppTheme.Light, "zh-TW", 12), message);
    }

    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void Parse_AcceptsTypeAfterTheFields()
    {
        var message = BridgeSerializer.Parse("""{ "theme": "dark", "type": "theme" }""");

        Assert.Equal(new ThemeMessage(AppTheme.Dark), message);
    }

    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void Theme_RoundTrips()
    {
        var json = BridgeSerializer.Serialize(new ThemeMessage(AppTheme.Dark));

        Assert.Equal("""{"type":"theme","theme":"dark"}""", json);
        Assert.Equal(new ThemeMessage(AppTheme.Dark), BridgeSerializer.Parse(json));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "theme": "dark" }""")]
    [InlineData("""{ "type": "unknown" }""")]
    [InlineData("""{ "type": "theme" }""")]
    [InlineData("""{ "type": "theme", "theme": "purple" }""")]
    [InlineData("""{ "type": "init-ack", "theme": "light", "locale": null, "stringCount": 1 }""")]
    [InlineData("""[ "ready" ]""")]
    public void Parse_BadMessage_ReturnsNull(string json)
    {
        Assert.Null(BridgeSerializer.Parse(json));
    }

    [Theory]
    [InlineData("https://sforge-ui.invalid/chat/index.html", true)]
    [InlineData("https://SFORGE-UI.invalid/", true)]
    [InlineData("http://sforge-ui.invalid/chat/index.html", false)]
    [InlineData("https://sforge-ui.invalid:8443/", false)]
    [InlineData("https://example.com/", false)]
    [InlineData("https://sforge-ui.invalid.example.com/", false)]
    [InlineData("about:blank", false)]
    public void IsAppOrigin_OnlyTheAppHost(string address, bool expected)
    {
        Assert.Equal(expected, WebPages.IsAppOrigin(address));
    }

    // The serializer escapes non-ASCII text; the page reads both forms the same way.
    private static string Unescape(string json) => System.Text.RegularExpressions.Regex.Unescape(json);
}
