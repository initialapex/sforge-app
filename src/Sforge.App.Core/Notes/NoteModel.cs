namespace Sforge.App.Core.Notes;

/// <summary>
/// The category of a quick note. The Markdown files name them in fixed English (<see cref="NoteCategories.Heading"/>);
/// the UI shows the localized names (<c>notes.category.*</c>).
/// </summary>
public enum NoteCategory
{
    /// <summary>待確認: waiting for someone else's answer.</summary>
    ToConfirm,

    /// <summary>待辦: waiting for the developer to do it.</summary>
    ToDo,

    /// <summary>新想法.</summary>
    Idea,

    Bug,

    Feature,

    /// <summary>其他.</summary>
    Other,

    /// <summary>未分類: the agent could not tell, or has not sorted it yet.</summary>
    Unsorted,
}

/// <summary>
/// One quick note. <see cref="Original"/> is what the developer typed; <see cref="Text"/> is the agent's tidied sentence,
/// null until the note was sorted. <see cref="Pending"/> is true from Enter until the sorter answered or failed;
/// <see cref="Done"/> is when the note was checked done, null while it is open.
/// </summary>
public sealed record Note(
    string Id,
    DateTimeOffset Created,
    string Original,
    string? Text,
    NoteCategory Category,
    bool Pending,
    DateTimeOffset? Done)
{
    public bool IsDone => Done is not null;

    /// <summary>The text to show: the tidied sentence, or the original before sorting.</summary>
    public string Shown => Text ?? Original;
}

/// <summary>One project: one Markdown file of the notes folder. <see cref="UnsortedName"/> holds the notes of no project.</summary>
public sealed record NoteProject(string Name, IReadOnlyList<Note> Notes)
{
    /// <summary>The project of notes the agent could not place, and of every note before it is sorted.</summary>
    public const string UnsortedName = "Unsorted";

    public bool IsUnsorted => string.Equals(Name, UnsortedName, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Where a note is: its project and the note itself (what an undo of a delete puts back).</summary>
public sealed record NoteLocation(string Project, Note Note);

/// <summary>The fixed order and the Markdown headings of the categories.</summary>
public static class NoteCategories
{
    /// <summary>Every category in the fixed order of the files and the UI.</summary>
    public static IReadOnlyList<NoteCategory> All { get; } =
    [
        NoteCategory.ToConfirm, NoteCategory.ToDo, NoteCategory.Idea, NoteCategory.Bug,
        NoteCategory.Feature, NoteCategory.Other, NoteCategory.Unsorted,
    ];

    /// <summary>The Markdown heading text: To confirm, To do, Idea, Bug, Feature, Other, Unsorted.</summary>
    public static string Heading(NoteCategory category) => category switch
    {
        NoteCategory.ToConfirm => "To confirm",
        NoteCategory.ToDo => "To do",
        NoteCategory.Idea => "Idea",
        NoteCategory.Bug => "Bug",
        NoteCategory.Feature => "Feature",
        NoteCategory.Other => "Other",
        NoteCategory.Unsorted => "Unsorted",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    /// <summary>The category of a heading text, case ignored; null for any other text.</summary>
    public static NoteCategory? FromHeading(string heading)
    {
        foreach (var category in All)
        {
            if (string.Equals(Heading(category), heading?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return category;
            }
        }

        return null;
    }

    /// <summary>The short key of the UI (strings <c>notes.category.&lt;key&gt;</c>, AutomationIds): confirm, todo, idea, bug, feature, other, unsorted.</summary>
    public static string Key(NoteCategory category) => category switch
    {
        NoteCategory.ToConfirm => "confirm",
        NoteCategory.ToDo => "todo",
        NoteCategory.Idea => "idea",
        NoteCategory.Bug => "bug",
        NoteCategory.Feature => "feature",
        NoteCategory.Other => "other",
        NoteCategory.Unsorted => "unsorted",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };
}
