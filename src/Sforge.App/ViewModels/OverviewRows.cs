using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>A row of the overview's lists.</summary>
public interface IOverviewRow : IListRow
{
    IRelayCommand OpenCommand { get; }
}

/// <summary>A repository's label above the lists. <see cref="Key"/> is its name, unique in the group, for the AutomationIds.</summary>
public sealed record OverviewRepository(
    string Key, string Path, bool IsCurrent, bool IsUnreadable, bool IsMissing, int WaitingCount, string StateText, string DetailText, IRelayCommand OpenCommand) : IOverviewRow
{
    public string AutomationId => "OverviewRepo-" + Key;

    public bool IsReading { get; init; }

    /// <summary>True when something waits: the state shows in the attention color.</summary>
    public bool IsWaiting { get; init; }

    /// <summary>"到檢查頁 ›" or "編輯專案組 ›" of one that cannot be read: where a click goes; null otherwise.</summary>
    public string? GoToText { get; init; }

    /// <summary>What the label says beside the name: <see cref="StateText"/>, short for one that cannot be read.</summary>
    public string LabelText { get; init; } = StateText;

    /// <summary>Which repository cannot be read, why, and its folder (OverviewRepoError-…); null for the others.</summary>
    public string? ErrorText { get; init; }

    public string ToolTipText { get; init; } = string.Empty;

    /// <summary>What a screen reader says of the label.</summary>
    public string AccessibleName => DetailText.Length > 0 ? $"{Key}, {StateText}, {DetailText}" : $"{Key}, {StateText}";
}

/// <summary>
/// A row of the work list: a workspace, a new task or a chat that waits (<see cref="Kind"/>). <see cref="Phase"/> is
/// "verify · 4/6", empty without a workspace.
/// </summary>
public sealed record OverviewWorkspace(
    string Repository, string Id, string AutomationId, string Title, string Phase, SessionActivity Activity, string Ago, IRelayCommand OpenCommand) : WorkRowView, IOverviewRow
{
    public IReadOnlyList<PhaseSegment> Segments { get; init; } = [];

    public WorkRowKind Kind { get; init; }

    /// <summary>The session of a chat or a new task; null for a workspace.</summary>
    public Guid? SessionId { get; init; }

    /// <summary>The repository's folder, which every action of the row passes on.</summary>
    public string RepositoryPath { get; init; } = string.Empty;

    /// <summary>對話 · 沒有工作區 or 新工作; null for a workspace.</summary>
    public string? KindText { get; init; }

    /// <summary>正在建立工作區… of a new task at work; null otherwise.</summary>
    public string? StatusText { get; init; }

    /// <summary>開啟工作區 or 開啟對話, on a page whose rows expand; null otherwise.</summary>
    public string? OpenText { get; init; }

    public string OpenAutomationId => $"{PartPrefix}Open-{Suffix}";

    /// <summary>A press on the row: it expands where what waits can be handled here, else the page opens (which-rows).</summary>
    public IRelayCommand PressCommand => InPlace?.ToggleCommand ?? OpenCommand;

    /// <summary>What the hub holds of the row.</summary>
    internal (WorkRow Row, HubState State) Origin { get; init; }

    public override bool HasActions => OpenText is not null || base.HasActions;

    public override string ReasonAutomationId => $"Overview{NameOf(Kind)}Reason-{Suffix}";

    public override string OtherAutomationId => $"Overview{NameOf(Kind)}Other-{Suffix}";

    protected override string Page => "Overview";

    protected override string PartPrefix => Kind == WorkRowKind.Workspace ? Page : Page + NameOf(Kind);

    internal override void PressOpens() => OpenCommand.Execute(null);

    // "<repo>-<id>", also with the "-2" of a row that is listed twice.
    protected override string Suffix => AutomationId[$"Overview{NameOf(Kind)}-".Length..];

    public string AccessibleName =>
        string.Join(", ", new[] { Title, Repository, KindText, Phase, StatusText, StateText, ReasonText, LastText, OtherText }.Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>What the AutomationIds of the row and its parts name the kind.</summary>
    internal static string NameOf(WorkRowKind kind) => kind switch
    {
        WorkRowKind.Chat => "Chat",
        WorkRowKind.NewTask => "Pending",
        _ => "Workspace",
    };
}

/// <summary>A row of Issues.</summary>
public sealed record OverviewIssue(
    string Repository, int Number, string AutomationId, string Title, string Ago, IRelayCommand OpenCommand) : IOverviewRow
{
    public string NumberText => "#" + Number;

    public string AccessibleName => $"{NumberText} {Title}, {Repository}";
}
