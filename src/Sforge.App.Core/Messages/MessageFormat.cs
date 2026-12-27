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
    public static string Compose(string text, IReadOnlyList<Attachment> attachments) => throw new NotImplementedException();

    /// <summary>The parts of a message <see cref="Compose"/> made; only whole lines at its end count as attachments.</summary>
    public static ParsedMessage Parse(string message) => throw new NotImplementedException();
}
