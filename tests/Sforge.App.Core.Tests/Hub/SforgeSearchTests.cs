using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What happens while a start still looks for sforge.exe, and the resend after a chat's claude died (guard-find-or-refuse, chat-retry-resends).</summary>
public sealed class SforgeSearchTests
{
    private const string Found = @"C:\p\sforge\0.6.0\tools\sforge.exe";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly PendingFinder _finder = new();

    [Fact]
    [Trait("AC", "guard.find-again")]
    public async Task ASecondMessageDuringTheSearch_WaitsForTheSameClaude()
    {
        var f = new ConversationFixture(sforge: _finder);
        var first = f.Conversations.SendAsync(f.W.Id, "one");
        var second = f.Conversations.SendAsync(f.W.Id, "two");

        Assert.Empty(f.Hub.State.Sessions);
        _finder.Search.SetResult(Found);

        Assert.True(await first.WaitAsync(Limit));
        Assert.True(await second.WaitAsync(Limit));
        Assert.Equal(["one", "two"], Assert.Single(f.Launcher.Created).Sent);
    }

    [Fact]
    [Trait("AC", "guard.find-again")]
    public async Task TheFoundExeIsRemembered_ButNeverReplacesOneThatCameDuringTheSearch()
    {
        const string newer = @"C:\newer\sforge.exe";
        var f = new ConversationFixture(sforge: _finder);
        var first = f.Conversations.StartChatAsync("one");
        _finder.Search.SetResult(Found);
        await first.WaitAsync(Limit);

        _finder.Search = new TaskCompletionSource<string>();
        var second = f.Conversations.StartChatAsync("two");
        f.Conversations.Use(newer);
        _finder.Search.SetResult(@"C:\older\sforge.exe");
        await second.WaitAsync(Limit);
        await f.Conversations.StartChatAsync("three").WaitAsync(Limit);

        Assert.Equal([ConversationFixture.SforgeExe, Found, newer], _finder.Known);
    }

    [Fact]
    [Trait("AC", "guard.refuse-without")]
    public async Task RetryOfAChatWhoseClaudeEndedBeforeItAnswered_SendsTheFirstMessageAgain()
    {
        var f = new ConversationFixture();
        var id = (await f.Conversations.StartChatAsync("look at X")).GetValueOrDefault();
        f.Claude.Raise(new SessionEnded(id, false, 1, "not logged in"));
        await f.Claude.Completion.WaitAsync(Limit);

        await f.Sessions.RestartAsync(id).WaitAsync(Limit);

        Assert.Equal(2, f.Launcher.Created.Count);
        Assert.Equal(["look at X"], f.Claude.Sent);
        Assert.Single(f.Hub.State.Transcripts[id].Entries.OfType<DeveloperMessage>());
    }

    /// <summary>A search that ends when the test says so.</summary>
    private sealed class PendingFinder : ISforgeFinder
    {
        public TaskCompletionSource<string> Search { get; set; } = new();

        public List<string> Known { get; } = [];

        public Task<string> FindAsync(string known, string folder, CancellationToken cancellationToken = default)
        {
            Known.Add(known);
            return Search.Task;
        }
    }
}
