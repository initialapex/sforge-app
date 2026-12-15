using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Notes;

/// <summary>The agent's answer for one note: its project (empty when unsure), category, and tidied sentence.</summary>
public sealed record NoteSorting(string Project, NoteCategory Category, string Text);

/// <summary>Sorts one note; null when it could not (claude missing, failed, too slow, or an answer of the wrong shape).</summary>
public interface INoteSorter
{
    Task<NoteSorting?> SortAsync(string note, IReadOnlyList<string> projects, CancellationToken cancellationToken = default);
}

/// <summary>
/// Sorts a note with one short headless claude session of the app (<see cref="ClaudeSessionLauncher"/>), in the notes
/// folder, with no tools and a JSON schema for the answer; the session is stopped after its first turn.
/// </summary>
public sealed class ClaudeNoteSorter(
    Func<ClaudeSessionSpec, IClaudeSession> createSession,
    string workingFolder,
    TimeProvider time,
    IReadOnlyList<string>? extraArguments = null) : INoteSorter
{
    /// <summary>The longest a sort may take; then it counts as failed and the session is stopped.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    /// <summary>The claude arguments every sort adds (model, no tools, no saved session, no developer settings, the schema).</summary>
    public static IReadOnlyList<string> SorterArguments => throw new NotImplementedException();

    public Task<NoteSorting?> SortAsync(string note, IReadOnlyList<string> projects, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    // Referenced so the analyzers accept the stub's parameters.
    private object Unused => (createSession, workingFolder, time, extraArguments ?? []);
}
