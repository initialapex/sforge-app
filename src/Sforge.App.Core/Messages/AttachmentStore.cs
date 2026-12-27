namespace Sforge.App.Core.Messages;

/// <summary>
/// The files of pasted pictures (screenshot-files): under <c>&lt;data-dir&gt;\attachments</c> until they are sent, then in the
/// folder of the session, which goes with the conversation. Files the developer copied stay where they are.
/// </summary>
public sealed class AttachmentStore
{
    public AttachmentStore(string dataRoot) => DataRoot = dataRoot;

    public string DataRoot { get; }

    /// <summary>Writes a pasted picture as a draft and returns its path; throws <see cref="IOException"/> when it cannot.</summary>
    public string SaveDraft(byte[] png) => throw new NotImplementedException();

    /// <summary>Deletes the draft at the path; any other file stays.</summary>
    public void Discard(string path) => throw new NotImplementedException();

    /// <summary>
    /// Copies the drafts that <paramref name="message"/> names into the session's folder and returns the message with the new
    /// paths. The drafts stay, so a message that was not sent can be sent again.
    /// </summary>
    public string Keep(Guid sessionId, string message) => throw new NotImplementedException();

    /// <summary>Deletes the drafts that an earlier run left; for the start of the app.</summary>
    public void ClearDrafts() => throw new NotImplementedException();
}
