using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;

namespace Sforge.App.ViewModels;

/// <summary>What a click on the overview opens, after the app switched to <see cref="Repository"/>.</summary>
public abstract record OverviewTarget(string Repository);

/// <summary>The repository only; the page stays.</summary>
public sealed record RepositoryTarget(string Repository) : OverviewTarget(Repository);

/// <summary>The item in the repository's inbox; <see cref="SessionId"/> names it when it has no workspace.</summary>
public sealed record InboxTarget(string Repository, InboxSectionKey Section, string? WorkspaceId, Guid? SessionId) : OverviewTarget(Repository);

/// <summary>The workspace's detail page.</summary>
public sealed record WorkspaceTarget(string Repository, string WorkspaceId) : OverviewTarget(Repository);

/// <summary>The issue on the Issues page, selected.</summary>
public sealed record IssueTarget(string Repository, int Number) : OverviewTarget(Repository);

/// <summary>Shows a target on the page that handles it; the window calls it once the target's repository is the current one.</summary>
public interface IOverviewTargets
{
    void Show(OverviewTarget target);
}

/// <summary>
/// 總覽: what waits, the workspaces and the issues of every repository of the open group (overview-page decision). It
/// handles nothing itself: a click raises <see cref="OpenRequested"/>.
/// </summary>
public sealed partial class OverviewViewModel(
    ForgeHub hub,
    IOpenGroup groups,
    IGroupIssues issues,
    IFileSystem files,
    Localizer localizer,
    TimeProvider time) : ObservableObject
{
    /// <summary>How many workspaces show before "show more".</summary>
    public const int WorkspacesShown = 8;

    /// <summary>How many issues show before "show more".</summary>
    public const int IssuesShown = 6;

    /// <summary>The developer chose something to open.</summary>
    public event EventHandler<OverviewTarget>? OpenRequested;

    /// <summary>The group's settings were asked for (the link, or the card of a folder that is gone).</summary>
    public event EventHandler? EditRequested;

    [ObservableProperty]
    private IReadOnlyList<OverviewRepository> _repositories = [];

    [ObservableProperty]
    private IReadOnlyList<OverviewWaiting> _waiting = [];

    /// <summary>The sum of the inbox counts.</summary>
    [ObservableProperty]
    private int _waitingCount;

    /// <summary>"不含讀不到的 X" or "還在讀 X…"; null when every repository was read.</summary>
    [ObservableProperty]
    private string? _note;

    /// <summary>The first <see cref="WorkspacesShown"/>, or all after <see cref="ShowAllWorkspacesCommand"/>.</summary>
    [ObservableProperty]
    private IReadOnlyList<OverviewWorkspace> _workspaces = [];

    [ObservableProperty]
    private int _workspaceCount;

    [ObservableProperty]
    private IReadOnlyList<OverviewIssue> _issues = [];

    [ObservableProperty]
    private int _issueCount;

    /// <summary>Which repository's issues could not be read, and why; null when all were.</summary>
    [ObservableProperty]
    private string? _issuesError;

    /// <summary>Which repositories an agent started now can read.</summary>
    [ObservableProperty]
    private string _agentsReadText = string.Empty;

    /// <summary>Called when the page shows: reads the issues of every repository.</summary>
    public Task ShowAsync() =>
        throw new NotImplementedException($"{hub} {groups} {issues} {files} {localizer} {time} {OpenRequested} {EditRequested}");

    /// <summary>Reads every repository and its issues again.</summary>
    [RelayCommand]
    private Task RefreshAsync() => throw new NotImplementedException();

    [RelayCommand]
    private void ShowAllWorkspaces() => throw new NotImplementedException();

    [RelayCommand]
    private void ShowAllIssues() => throw new NotImplementedException();

    [RelayCommand]
    private void Edit() => throw new NotImplementedException();
}

/// <summary>A repository's card. <see cref="Key"/> is its name, unique in the group, for the AutomationIds.</summary>
public sealed record OverviewRepository(
    string Key, string Path, bool IsCurrent, bool IsUnreadable, bool IsMissing, int WaitingCount, string StateText, string DetailText, IRelayCommand OpenCommand);

/// <summary>A row of 等你處理.</summary>
public sealed record OverviewWaiting(
    string Repository, InboxSectionKey Section, string AutomationId, string Title, string KindText, string Detail, bool IsError, string Ago, IRelayCommand OpenCommand);

/// <summary>A row of 工作區.</summary>
public sealed record OverviewWorkspace(
    string Repository, string Id, string AutomationId, string Title, string Phase, SessionActivity Activity, string StateText, string Ago, IRelayCommand OpenCommand);

/// <summary>A row of Issues.</summary>
public sealed record OverviewIssue(
    string Repository, int Number, string AutomationId, string Title, string Ago, IRelayCommand OpenCommand);
