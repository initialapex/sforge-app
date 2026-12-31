using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A chat that an older version started from an issue still shows its request, not the instruction to the agent.</summary>
public sealed class OldIssueChatTests
{
    // As the older versions wrote it; the stored chats hold it.
    private const string FirstMessage =
        "/sforge:forge\n"
        + "Start this request as a new task in its own workspace; pick its type and name from what it asks. "
        + "An analysis, review, or investigation is a study, not a question to just answer.\n\n"
        + "This request is issue #58 of the tracker: read it with `sforge issue show 58"
        + "` and start the task with `sforge start --issue 58` so the task links to it.\n\n"
        + "#58 Crash on reconnect";

    [Fact]
    public void TheRequest_IsNumberAndTitle() => Assert.Equal("#58 Crash on reconnect", NewTaskPrompt.RequestOf(FirstMessage));
}
