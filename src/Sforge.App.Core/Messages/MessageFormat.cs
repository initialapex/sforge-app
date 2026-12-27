namespace Sforge.App.Core.Messages;

public enum AttachmentKind
{
    /// <summary>A PNG, JPEG, GIF or WebP file: the agent gets its content in the message.</summary>
    Image,
    File,
    Folder,
}

/// <summary>Something pasted into the message box, by its full path.</summary>
public sealed record Attachment(string Path, AttachmentKind Kind);

/// <summary>What the developer wrote, and what was attached to it.</summary>
public sealed record ParsedMessage(string Text, IReadOnlyList<Attachment> Attachments);

/// <summary>
/// A message with attachments as the one text that is sent, stored and sent again (image-message, files-as-at-path):
/// what the developer wrote, then one line per attachment. <see cref="Chat.ClaudeSession"/> adds the content of the
/// images when it writes the message to claude.
/// </summary>
public static class MessageFormat
{
    // Without an @: claude would read the picture a second time.
    private const string ImageStart = "[image: ";
    private const string ImageEnd = "]";
    private const string FileStart = "@\"";
    private const string FileEnd = "\"";

    public static string Compose(string text, IReadOnlyList<Attachment> attachments)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(attachments);
        var lines = attachments.Select(LineOf);
        return string.Join('\n', text.Length == 0 ? lines : lines.Prepend(text));
    }

    /// <summary>The parts of a message <see cref="Compose"/> made; only whole lines at its end count as attachments.</summary>
    public static ParsedMessage Parse(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var attachments = new List<Attachment>();
        var text = message;
        while (text.Length > 0)
        {
            var lineBreak = text.LastIndexOf('\n');
            if (AttachmentOf(text[(lineBreak + 1)..]) is not { } attachment)
            {
                break;
            }

            attachments.Insert(0, attachment);
            text = lineBreak < 0 ? string.Empty : text[..lineBreak];
        }

        return new ParsedMessage(text, attachments);
    }

    private static string LineOf(Attachment attachment) => attachment.Kind == AttachmentKind.Image
        ? ImageStart + attachment.Path + ImageEnd
        : FileStart + attachment.Path + FileEnd;

    private static Attachment? AttachmentOf(string line)
    {
        if (PathIn(line, ImageStart, ImageEnd) is { } image)
        {
            return new Attachment(image, AttachmentKind.Image);
        }

        // The line of a folder looks like the one of a file, so the disk tells which it is.
        return PathIn(line, FileStart, FileEnd) is { } path
            ? new Attachment(path, Directory.Exists(path) ? AttachmentKind.Folder : AttachmentKind.File)
            : null;
    }

    // A full path only: @"src/a.cs" on a line of its own is a mention in the developer's text. No path holds a quotation mark.
    private static string? PathIn(string line, string start, string end)
    {
        if (line.Length <= start.Length + end.Length
            || !line.StartsWith(start, StringComparison.Ordinal)
            || !line.EndsWith(end, StringComparison.Ordinal))
        {
            return null;
        }

        var path = line[start.Length..^end.Length];
        return Path.IsPathFullyQualified(path) && !path.Contains('"') ? path : null;
    }
}
