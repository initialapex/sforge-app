using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;

namespace Sforge.App.ViewModels;

/// <summary>
/// The collapsible chat panel on the right. It hosts the chat web page and runs the start of the bridge
/// protocol: the page sends <c>ready</c>, this answers <c>init</c>, the page answers <c>init-ack</c>.
/// </summary>
public partial class ChatPanelViewModel : ObservableObject, IWebPageClient
{
    private readonly ThemeService _theme;
    private readonly Localizer _localizer;
    private IWebBridge? _page;

    public ChatPanelViewModel(ThemeService theme, Localizer localizer)
    {
        _theme = theme;
        _localizer = localizer;
        ToggleText = localizer.Get("chatPanel.toggle");
        _status = localizer.Get("chatPanel.connecting");
    }

    public Uri Source => WebPages.Chat;

    public string ToggleText { get; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private string _status;

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    public void Attach(IWebBridge bridge)
    {
        if (_page is not null)
        {
            _page.MessageReceived -= OnPageMessage;
        }

        _page = bridge;
        _page.MessageReceived += OnPageMessage;
    }

    public void OnLoadFailed(string reason) => Status = _localizer.Format("chatPanel.failed", reason);

    private void OnPageMessage(object? sender, BridgeMessage message)
    {
        switch (message)
        {
            case ReadyMessage when _page is not null:
                _page.Post(new InitMessage(_theme.Current, _localizer.Locale.ToTag(), _localizer.Table()));
                _theme.Attach(_page);
                break;
            case InitAckMessage ack:
                Status = _localizer.Format("chatPanel.connected", ack.StringCount, ack.Locale, ack.Theme.ToWire());
                break;
        }
    }
}
