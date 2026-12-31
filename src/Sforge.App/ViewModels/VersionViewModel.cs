using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

#pragma warning disable CS9113 // The stub reads no parameter yet; the implementation removes this line.
/// <summary>The version of the running app on the title bar; a click copies it.</summary>
public sealed partial class VersionViewModel(
    string version,
    IClipboardService clipboard,
    INotificationService notifications,
    Localizer localizer) : ObservableObject
{
    /// <summary>The whole version as the build wrote it, for example 0.8.0 or 0.8.0-12-g1a2b3c4.</summary>
    public string Text => throw new NotImplementedException();

    /// <summary>Names the app, so the version is not taken for the one of the sforge CLI, and says what a click does.</summary>
    public string ToolTipText => throw new NotImplementedException();

    [RelayCommand]
    private void Copy() => throw new NotImplementedException();
}
