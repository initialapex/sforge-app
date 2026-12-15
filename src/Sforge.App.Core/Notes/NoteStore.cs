namespace Sforge.App.Core.Notes;

/// <summary>
/// The notes folder: one Markdown file per project (<see cref="NoteMarkdown"/>). Every change writes the files at once;
/// a file left without notes is deleted. Safe to call from any thread; <see cref="Changed"/> is raised on the thread
/// that made the change. A failed write throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.
/// </summary>
public interface INoteStore
{
    /// <summary>The folder the files are in.</summary>
    string Folder { get; }

    /// <summary>Any note was added, moved, changed, or deleted.</summary>
    event EventHandler? Changed;

    /// <summary>Every project with its notes, read from the files.</summary>
    IReadOnlyList<NoteProject> Load();

    /// <summary>Writes a new pending note with <paramref name="text"/> as its original to the Unsorted project.</summary>
    Note Add(string text);

    /// <summary>
    /// The sorter's answer for a pending note: it moves to <paramref name="project"/> (Unsorted when empty) and
    /// <paramref name="category"/> with the tidied <paramref name="text"/>, no longer pending. A note that is gone is left alone.
    /// </summary>
    void Sort(string id, string project, NoteCategory category, string text);

    /// <summary>The sorter failed: the note stays where it is, no longer pending.</summary>
    void Unpend(string id);

    /// <summary>The developer moved a note to another project (a new name creates its file) or category.</summary>
    void Move(string id, string project, NoteCategory category);

    /// <summary>Checks the note done (now) or open again.</summary>
    void SetDone(string id, bool done);

    /// <summary>Deletes a note; returns where it was, for an undo, or null when it was not found.</summary>
    NoteLocation? Delete(string id);

    /// <summary>Puts a deleted note back (undo).</summary>
    void Restore(NoteLocation location);
}

/// <summary>The notes folder on disk.</summary>
public sealed class NoteStore(string folder, TimeProvider time) : INoteStore
{
    public string Folder { get; } = folder;

    public event EventHandler? Changed;

    public IReadOnlyList<NoteProject> Load() => throw new NotImplementedException();

    public Note Add(string text) => throw new NotImplementedException();

    public void Sort(string id, string project, NoteCategory category, string text) => throw new NotImplementedException();

    public void Unpend(string id) => throw new NotImplementedException();

    public void Move(string id, string project, NoteCategory category) => throw new NotImplementedException();

    public void SetDone(string id, bool done) => throw new NotImplementedException();

    public NoteLocation? Delete(string id) => throw new NotImplementedException();

    public void Restore(NoteLocation location) => throw new NotImplementedException();

    // Keeps the compiler quiet until the store is written.
    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private DateTimeOffset Now => time.GetLocalNow();
}
