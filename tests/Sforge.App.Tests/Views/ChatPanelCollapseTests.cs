using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The chat panel starts collapsed, and only its own button changes what is remembered (chat-collapsed-default, chat-remember).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ChatPanelCollapseTests : IDisposable
{
    private const string File = @"C:\data\settings.json";

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeFileSystem _files = new();
    private readonly DetailHarness _h = new();

    public ChatPanelCollapseTests()
    {
        _theme.Start();
        _h.List(Ws("w1"), Ws("w2"));
        _h.Hub.Apply(new AgentSessionOpened(OneCardBench.S, "w1", "w1-lead", Now));
        _h.Hub.Apply(new MessageSent(OneCardBench.S, "go", Now));
    }

    public void Dispose() => _theme.Dispose();

    // The panel of one run of the app, over the settings file that the runs share.
    private ChatPanelViewModel Start()
    {
        var panel = new ChatPanelViewModel(
            _theme, new Localizer(AppLocale.TraditionalChinese), _h.Hub, new FakeConversations(), _h.Sessions, new FakeLinkOpener(), _h.Time,
            settings: new AppSettings(@"C:\data", _files));
        var page = new FakeWebBridge();
        panel.Attach(page);
        page.Receive(new ReadyMessage());
        page.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        return panel;
    }

    [Fact]
    [Trait("AC", "chat-panel.collapsed-default")]
    public void WithoutASetting_ThePanelIsCollapsed_AndShowsTheAgentsState()
    {
        var panel = Start();
        panel.Follow("w1");

        Assert.False(panel.IsExpanded);
        Assert.Equal(("working", "執行中"), (panel.StateKey, panel.StateText));
    }

    [Fact]
    [Trait("AC", "chat-panel.collapsed-default")]
    public void ExpandedWithItsButton_ItIsExpandedInTheNextRun()
    {
        var panel = Start();
        Assert.False(panel.IsExpanded);

        panel.ToggleCommand.Execute(null);

        Assert.True(panel.IsExpanded);
        Assert.Contains("chatPanel", _files.Files[File], StringComparison.Ordinal);
        Assert.True(Start().IsExpanded);
    }

    [Theory]
    [Trait("AC", "chat-panel.collapsed-default")]
    [InlineData("{ not json", LocaleChoice.System)]
    [InlineData("""{"locale":"en","chatPanel":7}""", LocaleChoice.English)]
    public void ABrokenSetting_IsCollapsed_AndTheOthersStay(string content, LocaleChoice locale)
    {
        _files.Files[File] = content;

        Assert.False(Start().IsExpanded);
        Assert.Equal(locale, new AppSettings(@"C:\data", _files).LoadLocale());
    }

    [Theory]
    [Trait("AC", "chat-panel.temporary-expand")]
    [InlineData("show")]
    [InlineData("start")]
    [InlineData("new task")]
    public void AnExpandByAnotherButton_HoldsForThisWorkspaceOnly(string by)
    {
        var chat = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(chat, null, "chat", Now) { IsChat = true, IsNewTask = true });
        var panel = Start();
        panel.Follow("w1");
        Assert.False(panel.IsExpanded);

        switch (by)
        {
            case "show":
                panel.Show("w1", ChatFocus.End);
                break;
            case "start":
                panel.ShowToStart("w1");
                break;
            default:
                panel.ShowSession(chat);
                break;
        }

        Assert.True(panel.IsExpanded);
        Assert.False(_files.Files.ContainsKey(File));
        panel.Follow("w2");
        Assert.False(panel.IsExpanded);
    }

    [Theory]
    [Trait("AC", "chat-panel.temporary-expand")]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLargeSketch_GivesThePanelBackAsItWas(bool isExpanded) => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        Assert.False(b.Panel.IsExpanded);
        if (isExpanded)
        {
            b.Panel.Show("w1");
        }

        b.Page.Sketch.ToggleFocusCommand.Execute(null);
        Assert.False(b.Panel.IsExpanded);
        b.Page.Sketch.ToggleFocusCommand.Execute(null);

        Assert.Equal(isExpanded, b.Panel.IsExpanded);
        Assert.False(b.Files.Files.ContainsKey(File));
    });
}
