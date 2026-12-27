namespace Sforge.App.Core.Cli;

/// <summary>The status words of <c>sforge doctor</c>.</summary>
public static class DoctorStatus
{
    public const string Ok = "ok";
    public const string Need = "need";
    public const string Block = "block";
    public const string Wait = "wait";
}

/// <summary>The groups of <c>sforge doctor</c>.</summary>
public static class DoctorGroup
{
    public const string Machine = "machine";
    public const string Repo = "repo";
}

/// <summary>The fix kinds of <c>sforge doctor</c>: the app runs it, or the developer does in a terminal.</summary>
public static class DoctorFixKind
{
    public const string App = "app";
    public const string Terminal = "terminal";
}

/// <summary>How to fix an item, as <c>sforge doctor --json</c> gives it.</summary>
public sealed record DoctorFix(string Kind, string? Action, string Label, IReadOnlyList<string> Commands, string? Cwd, string? Confirm);

/// <summary>One check of <c>sforge doctor --json</c>; <see cref="Facts"/> carry the values the app builds its own text from.</summary>
public sealed record DoctorItem(
    string Id,
    string Group,
    string Status,
    string Title,
    string Detail,
    string Why,
    IReadOnlyList<string> WaitsFor,
    IReadOnlyDictionary<string, string> Facts,
    DoctorFix? Fix);

public sealed record DoctorSummary(int Ok, int Need, int Block, int Wait);

/// <summary>The data of <c>sforge doctor --json</c>.</summary>
public sealed record DoctorReport(IReadOnlyDictionary<string, string> Minimums, IReadOnlyList<DoctorItem> Items, DoctorSummary Summary);

/// <summary>One unfinished workshop as <c>sforge list --json</c> gives it.</summary>
public sealed record WorkshopSummary(string Id, string Title, string Type, string Phase, string Branch, string State)
{
    /// <summary>The workshop's worktree folder.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>When a session last wrote its state; null when no session has.</summary>
    public DateTimeOffset? StateUpdatedAt { get; init; }

    /// <summary>Each session of the workshop, newest first; null from a CLI that does not name them.</summary>
    public IReadOnlyList<WorkshopSession>? Sessions { get; init; }
}

/// <summary>One session of a workshop: the id claude gave it, and the state it really has.</summary>
public sealed record WorkshopSession(string? Id, string? State, DateTimeOffset? UpdatedAt)
{
    /// <summary>lead, or the role of the meeting room, such as ui-ux.</summary>
    public string? Role { get; init; }
}
