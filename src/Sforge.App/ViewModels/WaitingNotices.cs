using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// Tells the developer in Windows when something begins to wait (notice-rules decision): when a notice shows, what it
/// says, when it goes, and what its click opens.
/// </summary>
public sealed partial class WaitingNotices(
    ForgeHub hub,
    AppWindowViewModel window,
    IWindowsNotices notices,
    IWindowForeground foreground,
    INotificationService messages,
    AppSettings settings,
    Localizer localizer,
    TimeProvider time) : ObservableObject
{
    /// <summary>暫停通知, until it is unchecked or the app starts again (pause-length decision).</summary>
    [ObservableProperty]
    private bool _isPaused;

    /// <summary>通知只顯示工作區名稱; kept in the settings.</summary>
    [ObservableProperty]
    private bool _namesOnly;

    /// <summary>Follows the hub from now on; what waits already gets no notice.</summary>
    public void Start()
    {
        _ = (hub, window, notices, foreground, messages, settings, localizer, time);
        throw new NotImplementedException();
    }

    /// <summary>Opens what a clicked notice is about, as its row of 總覽 does, or says that it is handled already.</summary>
    public Task OpenAsync(string argument) => throw new NotImplementedException();
}
