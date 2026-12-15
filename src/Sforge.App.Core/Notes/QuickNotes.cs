namespace Sforge.App.Core.Notes;

/// <summary>Takes a note from the note box.</summary>
public interface INoteSubmitter
{
    /// <summary>
    /// Writes the note at once (pending, Unsorted) and queues it for sorting; returns before the agent answers. A failed
    /// write throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.
    /// </summary>
    Note Submit(string text);
}

/// <summary>
/// Quick notes: save first, then sort in the background, one note at a time. The sorter is offered the recent
/// repositories' folder names and the projects that have notes; its answer moves the note, a failure leaves it in Unsorted.
/// </summary>
public sealed class QuickNotes(INoteStore store, INoteSorter sorter, Func<IReadOnlyList<string>> recentFolders) : INoteSubmitter
{
    public Note Submit(string text) => throw new NotImplementedException();

    /// <summary>Queues every pending note of the store (left by an exit or a crash); called once at start.</summary>
    public void ResumePending() => throw new NotImplementedException();

    /// <summary>The project names the sorter is offered, each once, Unsorted not among them.</summary>
    public IReadOnlyList<string> Candidates() => throw new NotImplementedException();

    /// <summary>Completes when no note waits or is being sorted.</summary>
    public Task WhenIdleAsync() => throw new NotImplementedException();

    // Referenced so the analyzers accept the stub's parameters.
    private object Unused => (store, sorter, recentFolders);
}
