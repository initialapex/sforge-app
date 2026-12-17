using System.IO;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Notes;
using Sforge.App.Services;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records the notes the note box submitted; throws <see cref="Error"/> instead when it is set.</summary>
public sealed class FakeNoteSubmitter : INoteSubmitter
{
    public List<string> Submitted { get; } = [];

    /// <summary>When set, a submit throws it (the write failed).</summary>
    public Exception? Error { get; set; }

    public Note Submit(string text)
    {
        if (Error is not null)
        {
            throw Error;
        }

        Submitted.Add(text);
        return new Note("n" + Submitted.Count, DateTimeOffset.UnixEpoch, text, null, NoteCategory.Unsorted, true, null);
    }
}

/// <summary>Records the Snackbar messages, with the action button text and action when there is one.</summary>
public sealed class FakeSnackbar : INotificationService
{
    public List<string> Messages { get; } = [];

    public List<(string Message, string ActionText, Action Action)> WithAction { get; } = [];

    public void Show(string message) => Messages.Add(message);

    public void Show(string message, string actionText, Action action)
    {
        Messages.Add(message);
        WithAction.Add((message, actionText, action));
    }

    /// <summary>Presses the action button of the last message shown with this text.</summary>
    public void Press(string message) => WithAction.Last(m => m.Message == message).Action();
}

/// <summary>Records the Windows notices of the tray icon.</summary>
public sealed class FakeTrayNotices : ITrayNotices
{
    public List<string> Shown { get; } = [];

    public void Show(string text) => Shown.Add(text);
}

/// <summary>
/// A fresh notes folder in the temp folder with a <see cref="NoteStore"/> on a fake clock in UTC+8; deleted on dispose.
/// </summary>
public sealed class NotesFolder : IDisposable
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    public static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+08 test", Offset, "UTC+08 test", "UTC+08 test");

    public NotesFolder(DateTimeOffset start)
    {
        Directory.CreateDirectory(Folder);
        Time = new FakeTimeProvider(start);
        Time.SetLocalTimeZone(Zone);
        Store = new NoteStore(Folder, Time);
    }

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "sforge-notes-tests", Guid.NewGuid().ToString("N"));

    public FakeTimeProvider Time { get; }

    public NoteStore Store { get; }

    /// <summary>A local time of the test's time zone.</summary>
    public static DateTimeOffset Local(int month, int day, int hour, int minute) => new(2026, month, day, hour, minute, 0, Offset);

    /// <summary>The lines of a file of the folder, without line ends.</summary>
    public string[] Lines(string fileName) =>
        File.ReadAllText(Path.Combine(Folder, fileName)).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    /// <summary>Adds a note at <paramref name="at"/> and sorts it at once, as the sorter would.</summary>
    public string Sorted(DateTimeOffset at, string original, string project, NoteCategory category, string text)
    {
        Time.SetUtcNow(at);
        var note = Store.Add(original);
        Store.Sort(note.Id, project, category, text);
        return note.Id;
    }

    /// <summary>The note with this id and its project, read from the files; null when it is gone.</summary>
    public (string Project, Note Note)? Find(string id)
    {
        foreach (var project in Store.Load())
        {
            foreach (var note in project.Notes)
            {
                if (note.Id == id)
                {
                    return (project.Name, note);
                }
            }
        }

        return null;
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
