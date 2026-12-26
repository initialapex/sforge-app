using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Instance;

namespace Sforge.App.ViewModels;

/// <summary>What reaches the window from outside it: a second start of the app, a newer version, and the click on a Windows notice.</summary>
public partial class AppWindowViewModel
{
    /// <summary>
    /// True while a repository or a group is open, also behind a full-window page such as the environment check; false on the
    /// start screen and until the first repository was entered.
    /// </summary>
    [ObservableProperty]
    private bool _isWorkOpen;

    /// <summary>
    /// The page was opened from outside: the focus belongs on the title of the card or chat with this key, or of the
    /// status banner ("banner"), or on the page's title when none shows it.
    /// </summary>
    public event EventHandler<string?>? TitleFocusRequested;

    /// <summary>How many agents work or wait in this app; may be read on any thread.</summary>
    public int AgentsWorking => AgentsAtWork();

    /// <summary>True while the page holds changes that are not saved: nothing from outside may take it away.</summary>
    public bool HasUnsavedChanges => Page is GroupEditorViewModel { HasChanges: true };

    /// <summary>Asks the View to bring the window to the front.</summary>
    public void Show() => ShowRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Opens what a second start asked for; the same repository or group again only shows the window.</summary>
    public async Task OpenRequestAsync(LaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Show();
        if (HasUnsavedChanges)
        {
            if (request is not { Repo: null, Group: null })
            {
                notifications?.Show(localizer.Get("notice.unsaved"));
            }

            return;
        }

        if (request.Group is { } id && Group?.Id != id && groups?.Store.Load().FirstOrDefault(g => g.Id == id) is { } group)
        {
            await OpenGroupAsync(group, request.Repo).ConfigureAwait(true);
        }
        else if (request.Repo is { } repository && !(IsWorkOpen && IsSame(RepositoryPath, repository)))
        {
            await (IsOpen(repository) ? SwitchRepositoryAsync(repository) : OpenFolderAsync(repository)).ConfigureAwait(true);
        }
    }

    /// <summary>Ends the app as 結束 does once it is confirmed: a newer version has asked the developer already.</summary>
    public async Task EndAsync()
    {
        _exiting = true;
        if (conversations is not null)
        {
            await conversations.StopAllTurnsAsync().ConfigureAwait(true);
        }

        CloseQuestion = null;
        _closeConfirmed = true;
        CloseConfirmed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Makes sure that the repository is open, in its group when that still exists. When its environment check has something
    /// left to fix, this waits for the developer to enter anyway; false when they go back instead.
    /// </summary>
    public async Task<bool> EnsureOpenAsync(string? groupId, string repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (IsOpen(repository))
        {
            await HubAtAsync(RepositoryPath!).ConfigureAwait(true);
            return true;
        }

        var group = groupId is null ? null : groups?.Store.Load().FirstOrDefault(g => g.Id == groupId);
        await (group is null ? OpenFolderAsync(repository) : OpenGroupAsync(group, repository)).ConfigureAwait(true);
        if (Page is not EnvironmentCheckViewModel check || !IsSame(check.Folder, repository))
        {
            return IsOpen(repository);
        }

        await LeftAsync(check).ConfigureAwait(true);
        if (!IsOpen(repository))
        {
            return false;
        }

        if (Group is not null)
        {
            // The group shows 總覽 once the hub has it; what comes next must not be before that.
            await HubAtAsync(repository).ConfigureAwait(true);
        }

        return true;
    }

    // Completes when another page, or the app, takes the place of the check.
    private async Task LeftAsync(EnvironmentCheckViewModel check)
    {
        var left = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!ReferenceEquals(Page, check))
            {
                left.TrySetResult();
            }
        }

        PropertyChanged += OnChanged;
        await left.Task.ConfigureAwait(true);
        PropertyChanged -= OnChanged;
    }

    /// <summary>Opens the target as a click on its row of 總覽 does, and puts the focus on the title.</summary>
    /// <param name="matter">The key of what waits there (<see cref="Core.Hub.WaitingMatter"/>).</param>
    public async Task OpenTargetAsync(OverviewTarget target, string matter)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (IsSame(target.Repository, RepositoryPath))
        {
            LeaveFullPage();
        }

        await OpenAsync(target).ConfigureAwait(true);
        RequestTitleFocus(target, matter);
    }

    private void RequestTitleFocus(OverviewTarget target, string? matter) =>
        TitleFocusRequested?.Invoke(this, target is ChatTarget chat ? "chat:" + chat.SessionId.ToString("D") : matter);

    /// <summary>Shows the list of all work: 總覽 of a group, the workspaces of a single repository.</summary>
    public void ShowWork()
    {
        LeaveFullPage();
        if (Group is null)
        {
            Shell.Show("NavWorkspaces");
        }
        else
        {
            Shell.ShowOverview();
        }

        TitleFocusRequested?.Invoke(this, null);
    }

    private bool IsOpen(string repository) =>
        IsWorkOpen && (Group is { } group ? group.Folders.Any(f => IsSame(f, repository)) : IsSame(RepositoryPath, repository));

    // The environment check or the group editor in front of the app.
    private void LeaveFullPage()
    {
        if (Page is not null)
        {
            ShowShell();
        }
    }
}
