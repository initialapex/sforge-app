using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>The inbox page (empty in the skeleton).</summary>
public sealed class InboxViewModel(Localizer localizer) : ObservableObject
{
    public string Title { get; } = localizer.Get("nav.inbox");
}
