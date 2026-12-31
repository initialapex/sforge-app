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

    // Older versions could start a task from an issue of the tracker, and the stored chats still hold that first message:
    // Header, IssueLine, then "#<number> <title>". Nothing writes it any more; without reading it, such a chat would show
    // the instruction to the agent as its title.
    private const string IssueLineStart = "This request is issue #";

    /// <summary>The message that starts a new task for <paramref name="request"/>.</summary>
    public static string Compose(string request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Header + request;
    }

    /// <summary>
    /// The developer's request inside a message <see cref="Compose"/> made, "#&lt;number&gt; &lt;title&gt;" inside one that
    /// an older version made for an issue; the text itself for any other.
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

    // The issue number of a message that an older version made for an issue; null for any other message.
    private static int? IssueOf(string message)
    {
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

        // The whole line must be the one those versions wrote, so a request that quotes it is not an issue task.
        return int.TryParse(message.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && message.AsSpan(Header.Length).StartsWith(IssueLine(number), StringComparison.Ordinal)
                ? number
                : null;
    }

    // The instruction between the header and the request of an issue task.
    private static string IssueLine(int number)
    {
        var n = number.ToString(CultureInfo.InvariantCulture);
        return IssueLineStart + n + " of the tracker: read it with `sforge issue show " + n
            + "` and start the task with `sforge start --issue " + n + "` so the task links to it.\n\n";
    }
}
