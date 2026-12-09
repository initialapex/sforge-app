using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>The workspaces page (empty in the skeleton).</summary>
public sealed class WorkspacesViewModel(Localizer localizer) : ObservableObject
{
    public string Title { get; } = localizer.Get("nav.workspaces");
}
