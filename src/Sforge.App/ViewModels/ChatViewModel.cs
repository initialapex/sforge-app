using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Chat;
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
    private readonly IChatPanel _chat;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    public ChatViewModel(ForgeHub hub, IChatPanel chat, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _chat = chat;
        _localizer = localizer;
        _time = time;
        Title = localizer.Get("nav.chat");
        EmptyText = localizer.Get("sessions.empty");
        hub.Changed += (_, e) =>
        {
            // A piece of text changes no row but its time, which the next event brings.
            if (e.Input is not ChatEventReceived { Event: TextDelta })
            {
                Build(e.State);
            }
        };
        Build(hub.State);
    }

    public string Title { get; }

    /// <summary>app 還沒有啟動過 agent。從工作區列的「對話」啟動。</summary>
    public string EmptyText { get; }

    public ObservableCollection<SessionRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    private bool _isEmpty;

    [RelayCommand]
    private void Open(SessionRowViewModel row) => _chat.Show(row.WorkspaceId);

    private void Build(HubState state)
    {
        var rows = state.Workspaces
            .Select(w => (Workspace: w, Session: WorkspaceSessions.Find(state, w.Id), Activity: WorkspaceSessions.ActivityOf(state, w.Id)))
            .Where(r => r.Session is not null)
            .Select(r => (r.Workspace, r.Activity, At: state.Transcripts.GetValueOrDefault(r.Session!.SessionId)?.LastActivityAt ?? r.Session.At))
            .OrderByDescending(r => r.Activity == SessionActivity.Waiting)
            .ThenByDescending(r => r.At)
            .Select(r => Row(r.Workspace, r.Activity, r.At))
            .ToList();

        // A row that says the same stays, with its focus.
        Collections.Sync(Rows, [.. rows.Select(r => Rows.FirstOrDefault(r.Equals) ?? r)]);
        IsEmpty = state.Loaded && Rows.Count == 0;
    }

    private SessionRowViewModel Row(WorkspaceInfo workspace, SessionActivity activity, DateTimeOffset at)
    {
        var (key, text) = ChatPanelViewModel.StateOf(activity, _localizer);
        return new(workspace.Id, workspace.Title, _localizer.Get("chat.role.lead"), key, text, WorkspacesViewModel.Ago(_localizer, _time, at));
    }
}

/// <summary>One session of the 對話 page; <see cref="StateKey"/> is working, waiting, idle, or failed.</summary>
public sealed record SessionRowViewModel(string WorkspaceId, string Title, string Role, string StateKey, string StateText, string TimeText)
{
    // UI Automation names the list item after it.
    public override string ToString() => Title;
}
