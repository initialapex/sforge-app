namespace Sforge.App.Core.Hub;

/// <summary>
/// The first message of a chat started from the workspaces page (force-task): <c>/sforge:forge</c>, an instruction to
/// open a new task, then the developer's request.
/// </summary>
public static class NewTaskPrompt
{
    /// <summary>The message that starts a new task for <paramref name="request"/>.</summary>
    public static string Compose(string request) => throw new NotImplementedException();

    /// <summary>The developer's request inside a message <see cref="Compose"/> made; the text itself for any other.</summary>
    public static string RequestOf(string message) => throw new NotImplementedException();
}
