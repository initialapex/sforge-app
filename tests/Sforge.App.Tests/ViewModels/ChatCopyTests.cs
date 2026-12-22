using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The app side of the copy buttons of the chat page, in the panel and on the 對話 page (chat-copy).</summary>
public sealed class ChatCopyTests : IDisposable
{
    private const string Text = "  第一行 git log\n\tsecond line  \n";

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public ChatCopyTests() => _theme.Start();

    public void Dispose()
    {
        _theme.Dispose();
        _h.Dispose();
    }

    // The page of the panel, or of the 對話 page, after its handshake.
    private FakeWebBridge PageOf(bool isPanel)
    {
        if (isPanel)
        {
            _h.Page.Posted.Clear();
            return _h.Page;
        }

        var chats = new ChatsViewModel(
            _h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time, _theme, _h.Links,
            new FakeWorkspaceOpener(), new FakeNavigationService(), _h.Clipboard);
        var web = new FakeWebBridge();
        Assert.IsType<ChatPageViewModel>(chats.Page).Attach(web);
        web.Receive(new ReadyMessage());
        web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        web.Posted.Clear();
        return web;
    }

    private static BridgeMessage FromPage(string id, string text) =>
        Assert.IsType<CopyMessage>(BridgeSerializer.Parse(JsonSerializer.Serialize(new { type = "copy", id, text })));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "chat-copy.write")]
    public void Copy_PutsTheExactTextOnTheClipboardOnce_AndSaysSo(bool isPanel)
    {
        var page = PageOf(isPanel);

        page.Receive(FromPage("c7", Text));

        Assert.Equal([new CopyResultMessage("c7", true)], page.Posted);
        Assert.Equal((Text, 1), (_h.Clipboard.Text, _h.Clipboard.Writes));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "chat-copy.refused")]
    public void RefusedCopy_IsReportedAsNotCopied(bool isPanel)
    {
        var page = PageOf(isPanel);
        _h.Clipboard.Refuses = true;

        page.Receive(FromPage("c8", Text));

        Assert.Equal([new CopyResultMessage("c8", false)], page.Posted);
        Assert.Null(_h.Clipboard.Text);
    }

    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private EntryView ToolEntry(string name, string input)
    {
        _h.Chat(new ToolCalled(SA, "t-" + name, name, Json(input)));
        return _h.Entries[^1];
    }

    [Fact]
    [Trait("AC", "chat-copy.tool-argument")]
    public void ToolEntry_HasItsArgumentWithoutTheName_AndSaysWhetherItIsACommand()
    {
        _h.Open(SA, A);
        _h.Panel.Show(A);

        var bash = ToolEntry("Bash", """{"command":"git log\n  --oneline"}""");
        var shell = ToolEntry("PowerShell", """{"command":"Get-Date"}""");
        var read = ToolEntry("Read", """{"file_path":"C:\\a b\\x.cs"}""");
        var other = ToolEntry("TodoWrite", """{"todos":[]}""");

        Assert.Equal(("git log\n  --oneline", true), (bash.Argument, bash.IsCommand));
        Assert.Equal(("Get-Date", true), (shell.Argument, shell.IsCommand));
        Assert.Equal((@"C:\a b\x.cs", false), (read.Argument, read.IsCommand));
        Assert.Null(other.Argument);
    }

    [Theory]
    [InlineData("Bash", """{"command":"git push"}""", true)]
    [InlineData("PowerShell", """{"command":"git push"}""", true)]
    [InlineData("Edit", """{"file_path":"a.cs"}""", false)]
    [Trait("AC", "chat-copy.tool-argument")]
    public void PermissionCard_SaysWhetherItShowsACommand(string tool, string input, bool isCommand)
    {
        _h.Open(SA, A);
        _h.Panel.Show(A);

        _h.Hub.Apply(new PermissionRequested(new PermissionAsked(SA, "p", tool, "tool-p", Json(input), PermissionRisk.Normal, [], null), Now));

        Assert.Equal(isCommand, Assert.IsType<PermissionView>(_h.Entries[^1].Permission).IsCommand);
    }

    [Theory]
    [InlineData(199, 1, false)]
    [InlineData(200, 1, false)]
    [InlineData(201, 2, true)]
    [Trait("AC", "chat-copy.output-truncated")]
    public void OutputOfMoreThan200Lines_IsMarkedAsCut(int lines, int firstShown, bool isCut)
    {
        _h.Open(SA, A);
        _h.Panel.Show(A);
        ToolEntry("Bash", """{"command":"seq"}""");

        _h.Chat(new ToolResult(SA, "t-Bash", string.Join('\n', Enumerable.Range(1, lines).Select(n => $"line {n}")), false));

        var entry = _h.Entries[^1];
        Assert.Equal(string.Join('\n', Enumerable.Range(firstShown, lines - firstShown + 1).Select(n => $"line {n}")), entry.Detail);
        Assert.Equal(isCut, entry.IsDetailCut);
    }
}
