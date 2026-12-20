using Sforge.App.Core.Cli;

namespace Sforge.App.Services;

/// <summary>
/// Whether the environment check of the entered repository found Claude Code: its <c>claude</c> item is ok. False until
/// a repository is entered.
/// </summary>
public sealed class ClaudeAvailability : IClaudeAvailability
{
    public bool IsAvailable { get; private set; }

    public event EventHandler? Changed;

    /// <summary>Takes the result of a check; a report without one (the CLI failed) finds no Claude Code.</summary>
    public void Set(DoctorReport? report)
    {
        var available = report?.Items.Any(i => i.Id == "claude" && i.Status == DoctorStatus.Ok) == true;
        if (available != IsAvailable)
        {
            IsAvailable = available;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
