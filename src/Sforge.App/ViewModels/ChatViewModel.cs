using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>The chat page (empty in the skeleton).</summary>
public sealed class ChatViewModel(Localizer localizer) : ObservableObject
{
    public string Title { get; } = localizer.Get("nav.chat");
}
