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
    public string Path => throw new NotImplementedException();

    /// <summary>When a session last wrote its state; null when no session has.</summary>
    public DateTimeOffset? StateUpdatedAt => throw new NotImplementedException();
}
