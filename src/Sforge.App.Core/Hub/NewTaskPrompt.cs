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
    public static string ComposeForIssue(int number, string title) => throw new NotImplementedException();

    /// <summary>The issue number a message <see cref="ComposeForIssue"/> made is for; null for any other message.</summary>
    public static int? IssueOf(string message) => throw new NotImplementedException();

    /// <summary>The developer's request inside a message <see cref="Compose"/> made; the text itself for any other.</summary>
    public static string RequestOf(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.StartsWith(Header, StringComparison.Ordinal) ? message[Header.Length..] : message;
    }
}
