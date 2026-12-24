using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Rows that keep their places while a list is in use: what they do at its edges (hold-details).</summary>
public sealed class ListHoldTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    private Guid Ask(string repository, string workspace)
    {
        var session = _h.Agent(repository, workspace);
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(session, "p-" + workspace, "dotnet test", PermissionRisk.Normal), Now.AddMinutes(-1)));
        return session;
    }

    private Guid Stop(string repository, string workspace)
    {
        var session = _h.Agent(repository, workspace);
        _h.Hub.Apply(new MessageSent(session, "go", Now));
        _h.EndTurn(session);
        return session;
    }

    private static Shop[] Idle(int count) => [.. Enumerable.Range(1, count).Select(i => new Shop("w" + i))];

    private string[] Overview => [.. _h.Overview.Workspaces.Select(r => r.Id)];

    private string[] Listed => [.. _h.Workspaces.Repositories[0].Groups.SelectMany(g => g.Rows).Select(r => r.Id)];

    [Fact]
    [Trait("AC", "waiting-truth.text-question")]
    public async Task ShowMore_NeverHidesAStoppedAgent()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, Idle(12));
        _h.Put(B);
        _h.Put(C);
        Stop(A, "w11");
        Stop(A, "w12");

        Assert.Equal((10, "再顯示 2 個"), (Overview.Length, _h.Overview.MoreWorkspacesText));
        Assert.Equal(["停下來了", "停下來了", "閒置"], _h.Overview.Workspaces.Take(3).Select(r => r.StateText));
    }

    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public async Task InUse_ARowBehindShowMoreThatWaits_ComesLast_AndNoRowGoesBehindIt()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, [new Shop("ask") { Questions = 1 }, .. Idle(10)]);
        _h.Put(B);
        _h.Put(C);
        Assert.Equal(9, Overview.Length);
        var before = Overview;
        _h.Overview.IsListInUse = true;

        Ask(A, "w10");
        Assert.Equal([.. before, "w10"], Overview);

        // The question is answered: its row is one of those that "show more" counts now, and stays.
        _h.Put(A, [new Shop("ask"), .. Idle(10)]);
        Assert.Equal([.. before, "w10"], Overview);

        _h.Overview.IsListInUse = false;
        Assert.Equal("w10", Overview[0]);
        Assert.Equal((9, false), (Overview.Length, _h.Overview.HasNewOrder));
    }

    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public async Task InUse_TheRowsOfASectionStay_AndItsHeaderSaysWhatIsTrue()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("run") { Activity = AgentActivity.Running, At = Now }, new Shop("w1"), new Shop("w2"));
        _h.Put(B);
        _h.Put(C);
        Assert.Equal(["run", "w1", "w2"], Listed);
        _h.Workspaces.IsListInUse = true;

        Ask(A, "w2");
        _h.Put(A, new Shop("run") { Activity = AgentActivity.Running, At = Now }, new Shop("w1"), new Shop("w2"), new Shop("new") { Questions = 1 });

        Assert.Equal(["run", "w1", "w2", "new"], Listed);
        Assert.Equal("2 等你 · 1 執行中 · 1 閒置", _h.Workspaces.Repositories[0].StateText);
        Assert.True(_h.Workspaces.HasNewOrder);

        await _h.Workspaces.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["w2", "new", "run", "w1"], Listed);
        Assert.False(_h.Workspaces.HasNewOrder);
    }

    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public async Task InUse_AHiddenIdleRowThatWaits_Shows_AndTheOthersStayHidden()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, Idle(5));
        _h.Put(B);
        _h.Put(C);
        Assert.Equal((2, "再顯示 3 個閒置"), (Listed.Length, _h.Workspaces.Repositories[0].MoreText));
        var before = Listed;
        _h.Workspaces.IsListInUse = true;

        Ask(A, "w5");

        Assert.Equal([.. before, "w5"], Listed);
        Assert.Equal("再顯示 2 個閒置", _h.Workspaces.Repositories[0].MoreText);
    }

    [Fact]
    [Trait("AC", "waiting-truth.new-task")]
    public async Task ADismissedNewTask_OnlySaysThatItHasNoWorkspace()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        var chat = _h.Chat(A, "Add an option", newTask: true);
        _h.EndTurn(chat);
        PendingRowViewModel Pending() => Assert.Single(_h.Workspaces.Repositories[0].Groups.SelectMany(g => g.PendingRows));
        Assert.Equal(("paused", "agent 停下來了，還沒有建立工作區", "ok"), (Pending().StateKey, Pending().StatusText, Pending().LastText));

        _h.Overview.DismissCommand.Execute(Assert.Single(_h.Overview.Workspaces));

        Assert.Equal(("idle", "還沒有建立工作區。看對話了解原因。", null), (Pending().StateKey, Pending().StatusText, Pending().LastText));
    }

    [Theory]
    [InlineData("Done.\n\n```\ncode\n```", "code")]
    [InlineData("1. **Keep** the `List<int>`?", "Keep the List<int>?")]
    [InlineData("a\r\n\r\n", "a")]
    [InlineData("---", null)]
    [Trait("AC", "waiting-truth.text-question")]
    public async Task TheLastLine_IsPlainText(string text, string? last)
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("one"));
        var session = _h.Agent(A, "one");
        _h.Hub.Apply(new MessageSent(session, "go", Now));
        _h.Hub.Apply(new ChatEventReceived(new AssistantText(session, text), Now));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(session, "success", false, text, 0.1m, 0.1m), Now));

        Assert.Equal(("paused", last), (Assert.Single(_h.Overview.Workspaces).StateKey, _h.Overview.Workspaces[0].LastText));
    }

    // By position only (paused-no-guess): a place that may be no end of a sentence keeps the whole line.
    [Theory]
    [InlineData("I read the code. Both pass. Which one do you want?", "… Which one do you want?")]
    [InlineData("兩種都通過現有的測試。第一種多約 80 行。你要哪一種？", "… 你要哪一種？")]
    [InlineData("要繼續嗎？我先停在這裡。", "… 我先停在這裡。")]
    [InlineData("測試通過。 Which one?", "… Which one?")]
    [InlineData("Really?! Then stop", "… Then stop")]
    [InlineData("I released v1.2.0. Is that right?", "… Is that right?")]
    [InlineData("I changed `a.cs`. 要送出嗎？", "… 要送出嗎？")]
    [InlineData("Which one? 1. Keep it 2. Drop it", "… 1. Keep it 2. Drop it")]
    [InlineData("Only one question here?", "Only one question here?")]
    [InlineData("Use v1.2.0 or 3.5 in a.cs?", "Use v1.2.0 or 3.5 in a.cs?")]
    [InlineData("See https://example.com/a.b?x=1!y for more", "See https://example.com/a.b?x=1!y for more")]
    [InlineData("Another name, e.g. x, or i.e. Y?", "Another name, e.g. x, or i.e. Y?")]
    [InlineData("Ask Dr. Smith or J. Doe, etc. Then?", "Ask Dr. Smith or J. Doe, etc. Then?")]
    [InlineData("It failed. a.cs is missing", "It failed. a.cs is missing")]
    [InlineData("你說「好。就這樣？」對嗎", "你說「好。就這樣？」對嗎")]
    [InlineData("He said \"Stop. Now.\" to me", "He said \"Stop. Now.\" to me")]
    [InlineData("Done (see a.cs. And b.cs)", "Done (see a.cs. And b.cs)")]
    [InlineData("Done。👍", "Done。👍")]
    public async Task ALastLineOfSeveralSentences_ShowsItsLast(string text, string last)
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("one"));
        var session = _h.Agent(A, "one");
        _h.Hub.Apply(new MessageSent(session, "go", Now));
        _h.Hub.Apply(new ChatEventReceived(new AssistantText(session, text), Now));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(session, "success", false, text, 0.1m, 0.1m), Now));

        Assert.Equal(last, Assert.Single(_h.Overview.Workspaces).LastText);
    }
}
