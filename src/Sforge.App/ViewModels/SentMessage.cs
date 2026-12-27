using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Messages;

namespace Sforge.App.ViewModels;

/// <summary>A marked file inside the shown text, and the path it stands for.</summary>
internal sealed record SentMention(int Start, int Length, string Path);

/// <summary>
/// A message of the developer as the conversation shows it: the text without the lines of the attachments, with the short
/// form of each marked file (mention-format, image-message). <see cref="Whole"/> is the text that a copy gives.
/// </summary>
internal sealed partial record SentMessage(string Text, IReadOnlyList<SentMention> Mentions, IReadOnlyList<Attachment> Attachments, string Whole)
{
    /// <param name="message">As it was sent; the forge command ahead of a new task's request is left out (first-message-request-only).</param>
    /// <param name="repositories">The agent's own first.</param>
    public static SentMessage Of(string message, IReadOnlyList<MentionRepository> repositories)
    {
        var whole = NewTaskPrompt.RequestOf(message);
        var (text, attachments) = MessageFormat.Parse(whole);
        var shown = new StringBuilder();
        var mentions = new List<SentMention>();
        var at = 0;
        foreach (Match match in Mention().Matches(text))
        {
            shown.Append(text, at, match.Index - at);
            var written = MentionText.ToShown(match.Value, repositories);
            mentions.Add(new SentMention(shown.Length, written.Length, match.Groups[1].Value));
            shown.Append(written);
            at = match.Index + match.Length;
        }

        return new SentMessage(shown.Append(text, at, text.Length - at).ToString(), mentions, attachments, whole);
    }

    /// <summary>The first line of a conversation's first message, else the name of its first attachment; null without a message.</summary>
    public static string? TitleOf(HubState state, AgentSessionInfo session, Localizer localizer)
    {
        if (state.Transcripts.GetValueOrDefault(session.SessionId)?.Entries.OfType<DeveloperMessage>().FirstOrDefault() is not { } first)
        {
            return null;
        }

        var sent = Of(first.Text, MentionRepositories.Of(state, session.Repository, session.WorkingDirectory));
        var line = sent.Text.Split('\n', 2)[0].Trim();
        return line.Length > 0 ? line : sent.Attachments.Count > 0 ? NameOf(sent.Attachments, 0, localizer) : null;
    }

    /// <summary>The name of an attachment as its card had it: 貼上的圖片 1 for a picture that the app keeps, else the file's.</summary>
    public static string NameOf(IReadOnlyList<Attachment> attachments, int index, Localizer localizer)
    {
        var path = attachments[index].Path;
        return !IsPasted(attachments[index]) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path
            : localizer.Format("box.picture", attachments.Take(index + 1).Count(IsPasted));
    }

    /// <summary>True for what claude and the page can show as a picture; anything else is only shown in its folder.</summary>
    public static bool IsPicture(string path) =>
        Path.GetExtension(path).ToUpperInvariant() is ".PNG" or ".JPG" or ".JPEG" or ".GIF" or ".WEBP";

    // AttachmentStore names a pasted picture by a Guid.
    private static bool IsPasted(Attachment attachment) =>
        attachment.Kind == AttachmentKind.Image && Guid.TryParseExact(Path.GetFileNameWithoutExtension(attachment.Path), "N", out _);

    // As MentionText writes it in a message; not the end of an e-mail address.
    [GeneratedRegex("(?<![A-Za-z0-9._%+-])@\"([^\"\r\n]+)\"")]
    private static partial Regex Mention();
}
