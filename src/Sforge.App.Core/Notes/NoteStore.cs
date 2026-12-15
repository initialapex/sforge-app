using System.Globalization;
using System.Security.Cryptography;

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

/// <summary>
/// The notes folder on disk. Every change reads the files, changes them, and writes each changed file atomically
/// (a temporary file, then a move over the old one), all under one lock; <see cref="Changed"/> follows outside it.
/// Times are kept to the second, as the files hold them.
/// </summary>
public sealed class NoteStore(string folder, TimeProvider time) : INoteStore
{
    private readonly object _gate = new();

    public string Folder { get; } = folder;

    public event EventHandler? Changed;

    public IReadOnlyList<NoteProject> Load()
    {
        lock (_gate)
        {
            return [.. ReadAll().Select(f => f.ToProject())];
        }
    }

    public Note Add(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Note note;
        lock (_gate)
        {
            var files = ReadAll();
            var created = Now;
            note = new Note(NewId(created, files), created, text, null, NoteCategory.Unsorted, true, null);
            var unsorted = Resolve(files, NoteProject.UnsortedName);
            unsorted.Notes.Add(note);
            Save(unsorted);
        }

        OnChanged();
        return note;
    }

    public void Sort(string id, string project, NoteCategory category, string text) =>
        Change(id, note => note with
        {
            Text = string.IsNullOrWhiteSpace(text) ? null : text.Trim(),
            Category = category,
            Pending = false,
        }, project);

    public void Unpend(string id) => Change(id, note => note with { Pending = false });

    public void Move(string id, string project, NoteCategory category) => Change(id, note => note with { Category = category }, project);

    public void SetDone(string id, bool done) => Change(id, note => note with { Done = done ? Now : null });

    public NoteLocation? Delete(string id)
    {
        NoteLocation? location;
        lock (_gate)
        {
            var files = ReadAll();
            var (file, note) = Find(files, id);
            if (file is null || note is null)
            {
                return null;
            }

            file.Notes.Remove(note);
            Save(file);
            location = new NoteLocation(file.Name, note);
        }

        OnChanged();
        return location;
    }

    public void Restore(NoteLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        lock (_gate)
        {
            var files = ReadAll();
            if (Find(files, location.Note.Id).File is not null)
            {
                return;
            }

            var target = Resolve(files, location.Project);
            target.Notes.Add(location.Note);
            Save(target);
        }

        OnChanged();
    }

    // Changes one note and, when `project` is given, moves it there; a note that is gone is left alone.
    private void Change(string id, Func<Note, Note> change, string? project = null)
    {
        lock (_gate)
        {
            var files = ReadAll();
            var (source, note) = Find(files, id);
            if (source is null || note is null)
            {
                return;
            }

            var target = project is null ? source : Resolve(files, project);
            var changed = change(note);
            if (ReferenceEquals(source, target))
            {
                source.Notes[source.Notes.IndexOf(note)] = changed;
                Save(source);
            }
            else
            {
                // The new place first: a failure in between leaves the note twice rather than lost.
                target.Notes.Add(changed);
                Save(target);
                source.Notes.Remove(note);
                Save(source);
            }
        }

        OnChanged();
    }

    private List<ProjectFile> ReadAll()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        return
        [
            .. Directory.GetFiles(Folder, "*.md")
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(path => ProjectFile.Of(path, NoteMarkdown.Read(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path)))),
        ];
    }

    // The project of this name: an existing one with the same name or file name (case ignored), else a new one.
    // An empty name and "Unsorted" in any case mean the Unsorted project.
    private ProjectFile Resolve(List<ProjectFile> files, string name)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length == 0 || string.Equals(name, NoteProject.UnsortedName, StringComparison.OrdinalIgnoreCase))
        {
            name = NoteProject.UnsortedName;
        }

        var fileName = NoteMarkdown.FileNameOf(name);
        var existing = files.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? files.FirstOrDefault(f => string.Equals(Path.GetFileName(f.Path), fileName, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing;
        }

        var created = new ProjectFile(Path.Combine(Folder, fileName), name, []);
        files.Add(created);
        return created;
    }

    private static (ProjectFile? File, Note? Note) Find(List<ProjectFile> files, string id)
    {
        foreach (var file in files)
        {
            var note = file.Notes.Find(n => n.Id == id);
            if (note is not null)
            {
                return (file, note);
            }
        }

        return (null, null);
    }

    // Writes the project's file atomically, or deletes it when the project has no notes left.
    private void Save(ProjectFile file)
    {
        if (file.Notes.Count == 0)
        {
            File.Delete(file.Path);
            return;
        }

        Directory.CreateDirectory(Folder);
        var temp = file.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, NoteMarkdown.Write(file.ToProject()));
            File.Move(temp, file.Path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private static string NewId(DateTimeOffset created, List<ProjectFile> files)
    {
        var stamp = created.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        while (true)
        {
            var id = stamp + "-" + RandomNumberGenerator.GetHexString(4, lowercase: true);
            if (Find(files, id).File is null)
            {
                return id;
            }
        }
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    // Now, to the second: the files keep no fractions, so a note read back equals the one written.
    private DateTimeOffset Now
    {
        get
        {
            // ConvertTime instead of GetLocalNow: GetLocalNow takes the ticks of GetUtcNow as UTC, which is wrong when a
            // provider's UtcNow carries an offset (a fake clock set to a local time).
            var now = TimeZoneInfo.ConvertTime(time.GetUtcNow(), time.LocalTimeZone);
            return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        }
    }

    // One project file as read: where it is, the project's name, and its notes to change.
    private sealed record ProjectFile(string Path, string Name, List<Note> Notes)
    {
        public static ProjectFile Of(string path, NoteProject project) => new(path, project.Name, [.. project.Notes]);

        public NoteProject ToProject() => new(Name, [.. Notes]);
    }
}
