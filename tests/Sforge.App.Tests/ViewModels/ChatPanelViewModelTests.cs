using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public sealed class ChatPanelViewModelTests : IDisposable
{
    private readonly FakeWindowsThemeSource _windows = new(appsUseLightTheme: true);
    private readonly ThemeService _theme;
    private readonly FakeWebBridge _page = new();
    private readonly ChatPanelViewModel _viewModel;

    public ChatPanelViewModelTests()
    {
        _theme = new ThemeService(_windows, new NullThemeApplier());
        _theme.Start();
        _viewModel = new ChatPanelViewModel(_theme, new Localizer(AppLocale.English));
        _viewModel.Attach(_page);
    }

    public void Dispose() => _theme.Dispose();

    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void Ready_AnswersInitWithThemeLocaleAndStrings()
    {
        _page.Receive(new ReadyMessage());

        var init = Assert.IsType<InitMessage>(Assert.Single(_page.Posted));
        Assert.Equal(AppTheme.Light, init.Theme);
        Assert.Equal("en", init.Locale);
        Assert.Equal(Strings.Keys.Count, init.Strings.Count);
        Assert.Equal("Workspaces", init.Strings["nav.workspaces"]);
    }

    [Fact]
    [Trait("AC", "bridge.roundtrip")]
    public void InitAck_ShowsConnectedStatus()
    {
        _page.Receive(new ReadyMessage());

        _page.Receive(new InitAckMessage(AppTheme.Light, "en", 12));

        Assert.Equal("Web page connected · en · light · 12 strings", _viewModel.Status);
    }

    [Fact]
    public void BeforeTheAck_StatusSaysConnecting()
    {
        Assert.Equal("Connecting to the web page…", _viewModel.Status);
    }

    [Fact]
    [Trait("AC", "theme.follow-windows")]
    public void AfterReady_WindowsThemeChangeReachesThePage()
    {
        _page.Receive(new ReadyMessage());

        _windows.Switch(appsUseLightTheme: false);

        Assert.Equal(new ThemeMessage(AppTheme.Dark), _page.Posted[^1]);
    }

    [Fact]
    public void LoadFailed_ShowsTheReason()
    {
        _viewModel.OnLoadFailed("no runtime");

        Assert.Equal("The web page did not load: no runtime", _viewModel.Status);
    }

    [Fact]
    [Trait("AC", "shell.chat-panel")]
    public void Toggle_CollapsesAndExpands()
    {
        Assert.False(_viewModel.IsExpanded);

        _viewModel.ToggleCommand.Execute(null);
        Assert.True(_viewModel.IsExpanded);

        _viewModel.ToggleCommand.Execute(null);
        Assert.False(_viewModel.IsExpanded);
    }
}
