using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>How many rows wait for the developer, for the tray and the taskbar: the number of 總覽 (count-always-shown decision).</summary>
public sealed class WaitingCount(ForgeHub hub, AppWindowViewModel window, WaitingNotices notices, Localizer localizer) : ObservableObject
{
    public int Count => throw new NotImplementedException();

    /// <summary>What the icons show: 1 to 9, "9+", or null when nothing waits.</summary>
    public string? Badge => throw new NotImplementedException();

    /// <summary>The tray icon's tooltip.</summary>
    public string ToolTipText
    {
        get
        {
            _ = (hub, window, notices, localizer);
            throw new NotImplementedException();
        }
    }
}
