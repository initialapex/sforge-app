using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The 對話 page (chat-page decision): the app's sessions of the opened repository, the ones that wait first, then the
/// latest activity. A singleton that subscribes to the hub once.
/// </summary>
public sealed partial class ChatViewModel : ObservableObject
{
    public ChatViewModel(ForgeHub hub, IChatPanel chat, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        Title = localizer.Get("nav.chat");
    }

    public string Title { get; }

    /// <summary>app 還沒有啟動過 agent。從工作區列的「對話」啟動。</summary>
    public string EmptyText { get; } = string.Empty;

    public ObservableCollection<SessionRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    private bool _isEmpty;

    [RelayCommand]
    private void Open(SessionRowViewModel row) => throw new NotImplementedException();
}

/// <summary>One session of the 對話 page; <see cref="StateKey"/> is working, waiting, idle, or failed.</summary>
public sealed record SessionRowViewModel(string WorkspaceId, string Title, string Role, string StateKey, string StateText, string TimeText)
{
    // UI Automation names the list item after it.
    public override string ToString() => Title;
}
