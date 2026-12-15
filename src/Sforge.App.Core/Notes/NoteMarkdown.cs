namespace Sforge.App.Core.Notes;

/// <summary>
/// The Markdown file of one project: <c># &lt;project&gt;</c>, then the non-empty categories in the fixed order as
/// <c>## &lt;heading&gt;</c>, each note one task item (<c>- [ ]</c>, <c>- [x]</c> when done) with its id, times and pending
/// mark in a hidden comment, and the original text as an indented quote when the agent tidied it.
/// </summary>
public static class NoteMarkdown
{
    /// <summary>The file's text for <paramref name="project"/>.</summary>
    public static string Write(NoteProject project) => throw new NotImplementedException();

    /// <summary>
    /// Reads a file written by <see cref="Write"/>; lines it does not know are skipped. The project's name is the
    /// <c>#</c> heading, or <paramref name="fallbackName"/> (the file name) without one.
    /// </summary>
    public static NoteProject Read(string markdown, string fallbackName) => throw new NotImplementedException();

    /// <summary>The file name of a project (<c>&lt;name&gt;.md</c>), with the characters Windows forbids replaced.</summary>
    public static string FileNameOf(string projectName) => throw new NotImplementedException();

    /// <summary>
    /// The characters of <paramref name="projectName"/> that a project name cannot hold (those Windows forbids in a file
    /// name), joined by spaces; null when the name is fine.
    /// </summary>
    public static string? InvalidCharactersIn(string projectName) => throw new NotImplementedException();
}
