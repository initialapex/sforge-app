using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;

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

/// <summary>What the overview's lists show; <see cref="AutomationId"/> tells a row apart across updates.</summary>
public interface IOverviewRow
{
    string AutomationId { get; }

    /// <summary>What a screen reader says of the row.</summary>
    string AccessibleName { get; }

    IRelayCommand OpenCommand { get; }
}

/// <summary>A repository's card. <see cref="Key"/> is its name, unique in the group, for the AutomationIds.</summary>
public sealed record OverviewRepository(
    string Key, string Path, bool IsCurrent, bool IsUnreadable, bool IsMissing, int WaitingCount, string StateText, string DetailText, IRelayCommand OpenCommand) : IOverviewRow
{
    public string AutomationId => "OverviewRepo-" + Key;

    public bool IsReading { get; init; }

    /// <summary>True when something waits: the state shows in the attention color.</summary>
    public bool IsWaiting { get; init; }

    /// <summary>"到檢查頁 ›" or "編輯專案組 ›" on a card that cannot be read: where a click goes; null otherwise.</summary>
    public string? GoToText { get; init; }

    public string ToolTipText { get; init; } = string.Empty;

    /// <summary>What a screen reader says of the card.</summary>
    public string AccessibleName => DetailText.Length > 0 ? $"{Key}, {StateText}, {DetailText}" : $"{Key}, {StateText}";
}

/// <summary>A row of 等你處理.</summary>
public sealed record OverviewWaiting(
    string Repository, InboxSectionKey Section, string AutomationId, string Title, string KindText, string Detail, bool IsError, string Ago, IRelayCommand OpenCommand) : IOverviewRow
{
    /// <summary>True for 可以收尾, whose mark is green.</summary>
    public bool IsClose => Section == InboxSectionKey.Close;

    /// <summary>"開啟 PR #n ↗" or "開啟 MR !n ↗" on the row of a waiting PR / MR card; null otherwise.</summary>
    public string? OpenPrText { get; init; }

    /// <summary>Opens the PR / MR page; answers nothing and stays on the overview. Null without <see cref="OpenPrText"/>.</summary>
    public IRelayCommand? OpenPrCommand { get; init; }

    /// <summary>OverviewWaitingOpenPr-…, with the ending of the row's own id.</summary>
    public string OpenPrAutomationId => "OverviewWaitingOpenPr-" + AutomationId["OverviewWaiting-".Length..];

    /// <summary>What a screen reader says of the button: also whose PR / MR it opens.</summary>
    public string OpenPrAccessibleName => $"{OpenPrText}, {Title}";

    public string AccessibleName => $"{Title}, {Repository}, {KindText}, {Detail}";
}

/// <summary>A row of 工作區; <see cref="Phase"/> is "verify · 4/6", <see cref="StateText"/> "等你 · 審查規格" when it can say what waits.</summary>
public sealed record OverviewWorkspace(
    string Repository, string Id, string AutomationId, string Title, string Phase, SessionActivity Activity, string StateText, string Ago, IRelayCommand OpenCommand) : IOverviewRow
{
    /// <summary>running, waiting, failed, or idle: the color of the dot.</summary>
    public string StateKey { get; init; } = "idle";

    public IReadOnlyList<PhaseSegment> Segments { get; init; } = [];

    public string AccessibleName => $"{Title}, {Repository}, {Phase}, {StateText}";
}

/// <summary>A row of Issues.</summary>
public sealed record OverviewIssue(
    string Repository, int Number, string AutomationId, string Title, string Ago, IRelayCommand OpenCommand) : IOverviewRow
{
    public string NumberText => "#" + Number;

    public string AccessibleName => $"{NumberText} {Title}, {Repository}";
}
