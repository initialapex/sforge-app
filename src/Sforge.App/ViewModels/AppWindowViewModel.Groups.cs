using System.IO;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>The open repository group: opening it, switching between its repositories, and changing it (repo-switch).</summary>
public partial class AppWindowViewModel
{
    /// <summary>A check that takes longer than this shows its page; a shorter one would only flash.</summary>
    private static readonly TimeSpan QuietCheck = TimeSpan.FromMilliseconds(300);

    // The checks of this run, by repository: the one that runs or ran last.
    private readonly Dictionary<string, GroupCheck> _groupChecks = new(RepositoryPaths.Comparer);

    // Counts what the developer asked to open; only the last request may change the window when its check ends.
    private int _opening;

    // True once a repository of the open group was entered: Back and Cancel then return to it, not to the start screen.
    private bool _isInGroup;
    private bool _pagesHooked;
    private bool _detailHooked;

    /// <summary>The open repository group; null when a single repository is open.</summary>
    public RepositoryGroup? Group => groups?.Open.Current;

    /// <summary>Opens a group at <paramref name="repository"/>, else at its last one, else at the first whose folder exists.</summary>
    public async Task OpenGroupAsync(RepositoryGroup group, string? repository = null)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (groups is null)
        {
            return;
        }

        HookPages(groups.Overview, groups.Workspaces);
        IsWorkOpen &= Group?.Id == group.Id;
        _isInGroup = false;
        var folder = new[] { repository, group.Last }
            .Where(f => f is not null && group.Folders.Any(g => IsSame(g, f)))
            .Concat(group.Folders)
            .FirstOrDefault(f => groups.Overview.FolderExists(f!));
        LeaveRemovedRepository(group, folder);
        groups.Open.Open(group);
        if (folder is null)
        {
            // Every folder is gone: the editor is where they are located again.
            ShowGroupEditor(group);
            return;
        }

        await GoToAsync(folder, null).ConfigureAwait(true);
    }

    // The open group lost its current repository. It stays open at one that stays, so that the hub keeps what the
    // developer picked in those and has not sent; only a group with nothing in common opens anew.
    private void LeaveRemovedRepository(RepositoryGroup saved, string? next)
    {
        if (Group is not { } open || open.Id != saved.Id)
        {
            return;
        }

        var staying = saved.Folders.Where(f => open.Folders.Any(o => IsSame(o, f))).ToList();
        if ((staying.Find(f => IsSame(f, next)) ?? staying.FirstOrDefault()) is { } at)
        {
            groups!.Open.Enter(at);
        }
        else
        {
            groups!.Open.Close();
        }
    }

    /// <summary>
    /// Makes another repository of the open group the current one (repo-switch): the page stays, and a repository whose
    /// check was all ok needs no new check.
    /// </summary>
    public Task SwitchRepositoryAsync(string repository) => SwitchAsync(repository, null);

    /// <summary>Ctrl+1 to 9: the repository at that place of the group (1-based); nothing when there is none.</summary>
    [RelayCommand(CanExecute = nameof(CanSwitchToPlace), AllowConcurrentExecutions = true)]
    private Task SwitchToPlaceAsync(int place) => CanSwitchToPlace(place) ? SwitchRepositoryAsync(Group!.Folders[place - 1]) : Task.CompletedTask;

    private bool CanSwitchToPlace(int place) => IsShellVisible && Group is { } group && place >= 1 && place <= group.Folders.Count;

    /// <summary>Ctrl+0: 總覽.</summary>
    [RelayCommand(CanExecute = nameof(CanShowOverview))]
    private void ShowOverview() => Shell.ShowOverview();

    private bool CanShowOverview() => IsShellVisible && Group is not null;

    /// <summary>F5 on 總覽.</summary>
    [RelayCommand(CanExecute = nameof(CanRefreshOverview))]
    private void RefreshOverview() => groups!.Overview.RefreshCommand.Execute(null);

    /// <summary>
    /// F8, 下一件等你: on the detail page the next matter opens, in its repository; on 總覽 and the workspace list the focus goes
    /// to the next row that waits, which stays collapsed (next-key, f8-on-lists decisions).
    /// </summary>
    [RelayCommand]
    private void NextWaiting()
    {
        switch (Shell.CurrentViewModel)
        {
            case OverviewViewModel overview:
                overview.InPlace?.RequestNext();
                break;
            case WorkspacesViewModel workspaces:
                workspaces.InPlace?.RequestNext();
                break;
            case WorkspaceDetailViewModel detail when IsShellVisible:
                detail.OpenNextCommand.Execute(null);
                break;
        }
    }

    private bool CanRefreshOverview() => IsShellVisible && Shell.CurrentViewModel is OverviewViewModel { RefreshCommand.IsRunning: false };

    private async Task SwitchAsync(string repository, OverviewTarget? target)
    {
        if (Group is not { } group || group.Folders.FirstOrDefault(f => IsSame(f, repository)) is not { } folder)
        {
            return;
        }

        if (!groups!.Overview.FolderExists(folder))
        {
            ShowGroupEditor(group);
            return;
        }

        if (IsSame(folder, RepositoryPath) && !IsUnreadable(folder))
        {
            // It is the current one already; a switch to another one that still waits for its check is off.
            _opening++;
            ShowTarget(target);
            return;
        }

        await GoToAsync(folder, target).ConfigureAwait(true);
    }

    // Enters the repository, at once when its check is known to be fine, otherwise after a check.
    private async Task GoToAsync(string folder, OverviewTarget? target)
    {
        var opening = ++_opening;
        var known = _groupChecks.GetValueOrDefault(folder);
        if (known is not { IsAccepted: true } || IsUnreadable(folder))
        {
            known = known is { Run.IsCompleted: false } ? known : StartCheck(folder);
            known.Target = target;
            var check = known.Check;

            // The first repository has no page to stay on while its check runs.
            if (_isInGroup)
            {
                await Task.WhenAny(known.Run, Task.Delay(QuietCheck)).ConfigureAwait(true);
            }

            if (opening == _opening && !known.Run.IsCompleted)
            {
                Page = check;
            }

            await known.Run.ConfigureAwait(true);
            if (opening != _opening)
            {
                return;
            }

            if (!check.AllOk)
            {
                Page = check;
                return;
            }
        }

        await EnterGroupAsync(known, target).ConfigureAwait(true);
    }

    // Back from a repository that is not ready: the one before is still the current one.
    private Task LeaveCheckAsync()
    {
        if (!_isInGroup)
        {
            return ShowStartAsync();
        }

        _opening++;
        ShowShell();
        Shell.ShowOverview();
        return Task.CompletedTask;
    }

    private async Task EnterGroupAsync(GroupCheck known, OverviewTarget? target)
    {
        var opening = ++_opening;
        var isOpening = !_isInGroup;
        _isInGroup = true;

        // A repository the developer entered although something is left to fix is not asked about again in this run. Its
        // page stays behind the environment button, from where Back no longer leaves the group.
        known.IsAccepted = true;
        known.Target = null;
        known.Check.BackText = localizer.Get("check.backToOverview");
        var folder = known.Check.Folder;

        // A group lands on 總覽, not where the shell starts for a single repository.
        _shellStarted = true;
        Enter(known.Check);
        StoreLast(folder);
        await HubAtAsync(folder).ConfigureAwait(true);
        if (opening != _opening)
        {
            return;
        }

        if (isOpening)
        {
            Shell.ShowOverview();
            _ = CheckOthersAsync();
            return;
        }

        if (target is null or RepositoryTarget)
        {
            Shell.ShowSelectedAgain();
        }
        else
        {
            ShowTarget(target);
        }
    }

    private void ShowTarget(OverviewTarget? target)
    {
        if (target is not null and not RepositoryTarget)
        {
            groups!.Targets.Show(target);
        }
    }

    // The hub applies the switch and the opening of the group a moment later; the pages must not be asked before. At the
    // repository where the app is already, only the opening is still to come.
    private Task HubAtAsync(string repository)
    {
        if (hub is null || HasArrived(hub.State))
        {
            return Task.CompletedTask;
        }

        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.Changed += OnChanged;
        return arrived.Task;

        void OnChanged(object? sender, HubChangedEventArgs e)
        {
            if (HasArrived(e.State) || !IsSame(RepositoryPath, repository))
            {
                hub.Changed -= OnChanged;
                arrived.TrySetResult();
            }
        }

        bool HasArrived(HubState state) =>
            IsSame(state.RepositoryPath, repository) && (Group is not { } group || group.Folders.All(f => state.In(f) is not null));
    }

    // After the group opened: the other repositories are checked one after another, so that a switch need not wait.
    private async Task CheckOthersAsync()
    {
        var id = Group?.Id;
        foreach (var folder in Group?.Folders ?? [])
        {
            if (_groupChecks.ContainsKey(folder) || !groups!.Overview.FolderExists(folder))
            {
                continue;
            }

            await StartCheck(folder).Run.ConfigureAwait(true);
            if (Group?.Id != id)
            {
                return;
            }
        }
    }

    private GroupCheck StartCheck(string folder)
    {
        var check = createCheck(folder);
        if (_isInGroup)
        {
            check.BackText = localizer.Get("check.backToOverview");
        }

        var known = new GroupCheck(check);
        check.BackRequested += (_, _) => _ = LeaveCheckAsync();
        check.EnterRequested += (_, _) =>
        {
            if (Group is null)
            {
                // The group was deleted while its repository stayed open on its own.
                Enter(check);
                return;
            }

            _ = EnterGroupAsync(known, known.Target);
        };
        return _groupChecks[folder] = known;
    }

    private bool IsUnreadable(string folder) => groups!.Overview.Repositories.Any(r => r.IsUnreadable && IsSame(r.Path, folder));

    private void StoreLast(string folder)
    {
        try
        {
            if (groups!.Store.Load().FirstOrDefault(g => g.Id == Group?.Id) is { } stored && !IsSame(stored.Last, folder))
            {
                groups.Store.Save(stored with { Last = folder });
            }
        }
        catch (IOException)
        {
            // Where the group opens next time is a convenience, like the recent list.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }
    }

    private void CloseGroup()
    {
        _opening++;
        _isInGroup = false;
        if (Group is not null)
        {
            groups!.Open.Close();

            // The check behind the environment button was the group's; there is no 總覽 to go back to any more.
            if (_check is not null)
            {
                _check.BackText = localizer.Get("check.back");
            }
        }
    }

    // The pages live as long as the app, so they are subscribed once.
    private void HookPages(OverviewViewModel overview, WorkspacesViewModel? list)
    {
        if (_pagesHooked)
        {
            return;
        }

        _pagesHooked = true;
        overview.OpenRequested += (_, target) => _ = SwitchAsync(target.Repository, target);
        if (list is not null)
        {
            list.OpenRequested += (_, target) => _ = SwitchAsync(target.Repository, target);
        }

        overview.EditRequested += (_, _) => ShowGroupEditor(Group);
        overview.RefreshRequested += (_, _) => _ = workspaces.RefreshAsync();
        overview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OverviewViewModel.Repositories) or nameof(OverviewViewModel.AgentsReadText) && RepoMenu is { } menu)
            {
                FillGroupMenu(menu);
            }
        };
    }

    // 下一件等你 of the detail page may be in another repository, and a page opened from no list goes by the workspaces.
    private void HookDetail()
    {
        if (_detailHooked || groups?.Detail is not { } detail)
        {
            return;
        }

        _detailHooked = true;
        detail.List = groups.Workspaces?.InPlace;
        detail.OpenRequested += (_, target) => _ = OpenNextAsync(detail, target);
    }

    // The page before had the focus: it goes to the title of what waits here, where Enter presses nothing. A failed agent, or
    // checks without an agent, have no card: the status banner says what waits.
    private async Task OpenNextAsync(WorkspaceDetailViewModel detail, OverviewTarget target)
    {
        await OpenAsync(target).ConfigureAwait(true);
        RequestTitleFocus(target, detail.WaitCard.Item?.Matter ?? "banner");
    }

    // Opens the target as a click on its row does.
    private Task OpenAsync(OverviewTarget target)
    {
        if (Group is not null)
        {
            return SwitchAsync(target.Repository, target);
        }

        ShowTarget(target);
        return Task.CompletedTask;
    }

    private void ShowGroupEditor(RepositoryGroup? group)
    {
        if (groups is null)
        {
            return;
        }

        _opening++;
        var isOpen = group is not null && Group?.Id == group.Id;
        var editor = groups.CreateEditor(isOpen && _isInGroup ? group! with { Last = RepositoryPath } : group);
        editor.Saved += (_, saved) => _ = OnGroupSavedAsync(saved, editor.IsNew, isOpen);
        editor.Closed += (_, _) =>
        {
            if (editor.IsDeleted)
            {
                notifications?.Show(localizer.Format("group.deleted", editor.OriginalName ?? string.Empty));
            }

            if (!_isInGroup)
            {
                _ = ShowStartAsync();
                return;
            }

            // Without its group the repository stays open on its own.
            if (editor.IsDeleted)
            {
                CloseGroup();
            }

            ShowShell();
        };
        Page = editor;
    }

    private Task OnGroupSavedAsync(RepositoryGroup saved, bool isNew, bool isOpen)
    {
        if (!isNew && !isOpen)
        {
            return ShowStartAsync();
        }

        if (isNew || !_isInGroup || !saved.Folders.Any(f => IsSame(f, RepositoryPath)))
        {
            return OpenGroupAsync(saved);
        }

        groups!.Open.Open(saved);
        ShowShell();
        return CheckOthersAsync();
    }

    // Back to the repository that stayed the current one behind a full-window page.
    private void ShowShell()
    {
        RepositoryName = KeyInGroup(RepositoryPath!) ?? RepositoryNames.Of(RepositoryPath!);
        Page = null;
        RepoMenu = CreateRepoMenu(RepositoryPath!);
    }

    private string? KeyInGroup(string folder) => Group is { } group
        ? group.Folders.Zip(RepositoryNames.Keys(group.Folders)).FirstOrDefault(x => IsSame(x.First, folder)).Second
        : null;

    private void FillGroupMenu(RepoMenuViewModel menu)
    {
        if (Group is not { } group)
        {
            (menu.GroupText, menu.AgentsReadText, menu.Repositories) = (null, null, []);
            return;
        }

        var keys = RepositoryNames.Keys(group.Folders);
        if (!menu.Repositories.Select(r => (r.Key, r.Path)).SequenceEqual(keys.Zip(group.Folders)))
        {
            menu.Repositories = [.. group.Folders.Select((folder, i) => new RepoMenuRepository(
                keys[i],
                folder,
                IsSame(folder, menu.Path),
                i < 9 ? "Ctrl+" + (i + 1) : string.Empty,
                new RelayCommand(() => _ = SwitchRepositoryAsync(folder))))];
        }

        foreach (var item in menu.Repositories)
        {
            var card = groups!.Overview.Repositories.FirstOrDefault(r => IsSame(r.Path, item.Path));
            item.WaitingCount = card is { IsUnreadable: false } ? card.WaitingCount : 0;
            item.IsUnreadable = card?.IsUnreadable == true;
            item.AccessibleName = card is { IsWaiting: true } or { IsUnreadable: true } ? item.Key + ", " + card.StateText : item.Key;
        }

        menu.GroupText = localizer.Format("repoMenu.group", group.Name);
        menu.AgentsReadText = groups!.Overview.AgentsReadText;
    }

    private static bool IsSame(string? a, string? b) => RepositoryPaths.Same(a, b);

    // A check with its run. A switch needs no new check once it was all ok, or once the developer entered anyway.
    private sealed class GroupCheck(EnvironmentCheckViewModel check)
    {
        private bool _isEntered;

        public EnvironmentCheckViewModel Check { get; } = check;

        public Task Run { get; } = check.CheckAsync();

        /// <summary>What the developer wanted to open there; shown once the repository is entered from the check page.</summary>
        public OverviewTarget? Target { get; set; }

        public bool IsAccepted
        {
            get => Run.IsCompleted && (_isEntered || Check.AllOk);
            set => _isEntered = value;
        }
    }
}
