namespace Sforge.App.Core.Messages;

/// <summary>
/// The files of pasted pictures (screenshot-files): under <c>&lt;data-dir&gt;\attachments</c> until they are sent, then in the
/// folder of the session, which goes with the conversation. Files the developer copied stay where they are.
/// </summary>
public sealed class AttachmentStore
{
    private const string FolderName = "attachments";

    private readonly string _drafts;

    public AttachmentStore(string dataRoot)
    {
        DataRoot = dataRoot;
        _drafts = Path.GetFullPath(Path.Combine(dataRoot, FolderName));
    }

    public string DataRoot { get; }

    /// <summary>Writes a pasted picture as a draft and returns its path; throws <see cref="IOException"/> when it cannot.</summary>
    public string SaveDraft(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        var path = Path.Combine(_drafts, Guid.NewGuid().ToString("N") + ".png");
        try
        {
            Directory.CreateDirectory(_drafts);
            File.WriteAllBytes(path, png);
            return path;
        }
        catch (UnauthorizedAccessException e)
        {
            throw new IOException(e.Message, e);
        }
    }

    /// <summary>Deletes the draft at the path; any other file stays.</summary>
    public void Discard(string path)
    {
        if (!IsDraft(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Another program holds it; the next start of the app clears it.
        }
    }

    /// <summary>
    /// Copies the drafts that <paramref name="message"/> names into the session's folder and returns the message with the new
    /// paths. The drafts stay, so a message that was not sent can be sent again.
    /// </summary>
    public string Keep(Guid sessionId, string message)
    {
        var (text, attachments) = MessageFormat.Parse(message);
        if (!attachments.Any(a => IsDraft(a.Path)))
        {
            return message;
        }

        var folder = Path.Combine(DataRoot, "sessions", sessionId.ToString(), FolderName);
        Directory.CreateDirectory(folder);
        return MessageFormat.Compose(text, [.. attachments.Select(a => IsDraft(a.Path) ? a with { Path = Copy(a.Path) } : a)]);

        string Copy(string draft)
        {
            var kept = Path.Combine(folder, Path.GetFileName(draft));
            File.Copy(draft, kept, overwrite: true);
            return kept;
        }
    }

    /// <summary>Deletes the drafts that an earlier run left; for the start of the app.</summary>
    public void ClearDrafts()
    {
        if (!Directory.Exists(_drafts))
        {
            return;
        }

        foreach (var draft in Directory.GetFiles(_drafts))
        {
            Discard(draft);
        }
    }

    private bool IsDraft(string path) =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), _drafts, StringComparison.OrdinalIgnoreCase);
}
