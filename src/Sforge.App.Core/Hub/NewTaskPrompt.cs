using System.Globalization;

namespace Sforge.App.Core.Hub;

/// <summary>
/// The first message of a chat started from the workspaces page (force-task): <c>/sforge:forge</c>, an instruction to
/// open a new task, then the developer's request.
/// </summary>
public static class NewTaskPrompt
{
    // Everything before the request; RequestOf finds the request behind it.
    private const string Header =
        "/sforge:forge\n"
        + "Start this request as a new task in its own workspace; pick its type and name from what it asks. "
        + "An analysis, review, or investigation is a study, not a question to just answer.\n\n";

    private const string IssueLineStart = "This request is issue #";

    /// <summary>The message that starts a new task for <paramref name="request"/>.</summary>
    public static string Compose(string request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Header + request;
    }

    /// <summary>
    /// The message that starts a new task for issue <paramref name="number"/> of the tracker (start-from-issue): the
    /// same start as <see cref="Compose"/>, an instruction to read the issue with <c>sforge issue show</c> and to start
    /// the task with <c>sforge start --issue</c>, then the request "#&lt;number&gt; &lt;title&gt;".
    /// </summary>
    public static string ComposeForIssue(int number, string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return Header + IssueLine(number) + "#" + number.ToString(CultureInfo.InvariantCulture) + " " + title;
    }

    /// <summary>The issue number a message <see cref="ComposeForIssue"/> made is for; null for any other message.</summary>
    public static int? IssueOf(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!message.StartsWith(Header + IssueLineStart, StringComparison.Ordinal))
        {
            return null;
        }

        var start = Header.Length + IssueLineStart.Length;
        var end = start;
        while (end < message.Length && char.IsAsciiDigit(message[end]))
        {
            end++;
        }

        // The whole line must be the one ComposeForIssue writes, so a request that quotes it is not an issue task.
        return int.TryParse(message.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && message.AsSpan(Header.Length).StartsWith(IssueLine(number), StringComparison.Ordinal)
                ? number
                : null;
    }

    /// <summary>
    /// The developer's request inside a message <see cref="Compose"/> made, "#&lt;number&gt; &lt;title&gt;" inside one
    /// <see cref="ComposeForIssue"/> made; the text itself for any other.
    /// </summary>
    public static string RequestOf(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (IssueOf(message) is { } number)
        {
            return message[(Header.Length + IssueLine(number).Length)..];
        }

        return message.StartsWith(Header, StringComparison.Ordinal) ? message[Header.Length..] : message;
    }

    // The instruction between the header and the request of an issue task; IssueOf reads the number back from it.
    private static string IssueLine(int number)
    {
        var n = number.ToString(CultureInfo.InvariantCulture);
        return IssueLineStart + n + " of the tracker: read it with `sforge issue show " + n
            + "` and start the task with `sforge start --issue " + n + "` so the task links to it.\n\n";
    }
}
