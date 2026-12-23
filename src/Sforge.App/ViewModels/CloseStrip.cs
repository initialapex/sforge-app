namespace Sforge.App.ViewModels;

/// <summary>What the confirmation of 收尾 knows about the files that no commit has.</summary>
public enum CloseStep
{
    Reading,
    Clean,
    Dirty,
    Unreadable,
}

/// <summary>The confirmation of 收尾 as every page draws it, between 收尾 and its answer.</summary>
public sealed record CloseStrip(CloseStep Step, string Text)
{
    /// <summary>The files that the close would delete, by their path in the worktree; empty unless <see cref="CloseStep.Dirty"/>.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>True while the close runs: the strip stays and its buttons are off.</summary>
    public bool IsClosing { get; init; }

    public bool CanAnswer => !IsClosing;

    public bool IsClean => Step == CloseStep.Clean;

    public bool IsDirty => Step == CloseStep.Dirty;

    public bool IsUnreadable => Step == CloseStep.Unreadable;

    /// <summary>確定收尾 or 仍要刪除並收尾, and 收尾中… while the close runs; empty when nothing can be confirmed.</summary>
    public string ConfirmLabel { get; init; } = string.Empty;
}
