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
    private readonly object _gate = new();

    // The last sort queued; each sort starts after the one before it ended, on the thread pool, and never faults.
    private Task _tail = Task.CompletedTask;

    public Note Submit(string text)
    {
        var note = store.Add(text);
        Queue(note.Id);
        return note;
    }

    /// <summary>Queues every pending note of the store (left by an exit or a crash); called once at start.</summary>
    public void ResumePending()
    {
        foreach (var note in store.Load().SelectMany(p => p.Notes).Where(n => n.Pending).OrderBy(n => n.Created))
        {
            Queue(note.Id);
        }
    }

    /// <summary>The project names the sorter is offered, each once, Unsorted not among them.</summary>
    public IReadOnlyList<string> Candidates()
    {
        var recent = recentFolders().Select(folder => Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        var withNotes = store.Load().Select(p => p.Name);
        return
        [
            .. recent.Concat(withNotes)
                .Where(name => !string.IsNullOrWhiteSpace(name) && !string.Equals(name, NoteProject.UnsortedName, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>Completes when no note waits or is being sorted.</summary>
    public Task WhenIdleAsync()
    {
        lock (_gate)
        {
            return _tail;
        }
    }

    private void Queue(string id)
    {
        lock (_gate)
        {
            _tail = _tail.ContinueWith(_ => SortAsync(id), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
        }
    }

    private async Task SortAsync(string id)
    {
        try
        {
            // A note deleted or already sorted meanwhile is skipped.
            var note = store.Load().SelectMany(p => p.Notes).FirstOrDefault(n => n.Id == id);
            if (note is not { Pending: true })
            {
                return;
            }

            NoteSorting? answer;
            try
            {
                answer = await sorter.SortAsync(note.Original, Candidates()).ConfigureAwait(false);
            }
            catch (Exception)
            {
                answer = null;
            }

            if (answer is null)
            {
                store.Unpend(id);
            }
            else
            {
                store.Sort(id, answer.Project, answer.Category, answer.Text);
            }
        }
        catch (Exception)
        {
            // The files could not be read or written: the note stays as it is (pending ones are sorted again at the
            // next start), and the queue goes on with the next note.
        }
    }
}
