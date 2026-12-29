using System.IO;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>When a Windows notice shows, what it says, and when it goes.</summary>
public sealed class WaitingNoticesTests : IDisposable
{
    private readonly NoticeHarness _h = new();
    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _h.Dispose();
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    // ---- waiting-notice.new-wait ----

    [Fact]
    [Trait("AC", "waiting-notice.new-wait")]
    public async Task AQuestion_ShowsTheWorkspaceAndTheQuestion()
    {
        await _h.StartSingleAsync(new Shop("a"));

        _h.App.AskQuestion(_h.App.Agent(A, "a"));
        _h.Settle();

        var notice = Assert.Single(_h.Windows.Popped);
        Assert.Equal("Title a", notice.Title);
        Assert.Contains("要叫什麼？", notice.Text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "waiting-notice.new-wait")]
    public async Task APermission_ShowsTheTool_NeverTheCommand()
    {
        await _h.StartSingleAsync(new Shop("a"));

        _h.App.AskPermission(_h.App.Agent(A, "a"), "curl --token s3cret");
        _h.Settle();

        var notice = Assert.Single(_h.Windows.Popped);
        Assert.Equal("Title a", notice.Title);
        Assert.Contains("Bash", notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("curl", notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", notice.Text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "waiting-notice.new-wait")]
    public async Task AFailedAgent_IsToldAsAFailure()
    {
        await _h.StartSingleAsync(new Shop("a"));

        _h.App.Fail(_h.App.Agent(A, "a"));
        _h.Settle();

        var notice = Assert.Single(_h.Windows.Popped);
        Assert.Equal("Title a", notice.Title);
        Assert.Contains("失敗", notice.Text, StringComparison.Ordinal);
    }

    // ---- waiting-notice.new-matter ----

    [Fact]
    [Trait("AC", "waiting-notice.new-matter")]
    public async Task TheSameWait_ReadAgain_IsNotToldAgain()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.App.Put(A, new Shop("a") { Questions = 1 });
        _h.Settle();

        _h.App.Put(A, new Shop("a") { Questions = 1 });
        _h.App.Time.Advance(TimeSpan.FromHours(1));

        Assert.Single(_h.Windows.Popped);
    }

    [Fact]
    [Trait("AC", "waiting-notice.new-matter")]
    public async Task ANewQuestion_WhileTheWorkspaceWaits_ReplacesItsNotice()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.App.Put(A, new Shop("a") { Stop = ReviewStopKind.SpecFinal });
        _h.Settle();

        _h.App.AskQuestion(_h.App.Agent(A, "a"));
        _h.Settle();

        Assert.Equal(2, _h.Windows.Popped.Count);
        Assert.Contains("要叫什麼？", Assert.Single(_h.Windows.Current).Text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "waiting-notice.new-matter")]
    public async Task WhatWaitedBehindAnAnsweredQuestion_IsNotTold()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.App.Put(A, new Shop("a") { Stop = ReviewStopKind.SpecFinal });
        var session = _h.App.Agent(A, "a");
        _h.App.AskQuestion(session);
        _h.Settle();
        var told = _h.Windows.Popped.Count;
        Assert.Equal(1, told);

        _h.Answer("q", session);
        _h.Settle();

        Assert.Equal(told, _h.Windows.Popped.Count);
    }

    // ---- waiting-notice.visible ----

    [Fact]
    [Trait("AC", "waiting-notice.visible")]
    public async Task WhatTheForegroundWindowShows_IsNotTold()
    {
        await _h.StartSingleAsync(new Shop("a"), new Shop("b"));
        _h.Foreground.IsForeground = true;
        _h.App.Shell.Show("NavWorkspaces");
        Assert.Same(_h.App.Workspaces, _h.App.Shell.CurrentViewModel);

        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b"));
        _h.Settle();
        _h.App.Detail.Open("b");
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Questions = 1 });
        _h.Settle();

        Assert.Empty(_h.Windows.Popped);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "waiting-notice.visible")]
    public async Task WhatIsOnAnotherPage_OrInAWindowBehind_IsTold(bool foreground)
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.Foreground.IsForeground = foreground;
        if (foreground)
        {
            _h.App.Shell.Show("NavNotes");
        }

        _h.App.Put(A, new Shop("a") { Questions = 1 });
        _h.Settle();

        Assert.Equal("Title a", Assert.Single(_h.Windows.Popped).Title);
    }

    // ---- waiting-notice.no-backfill ----

    [Fact]
    [Trait("AC", "waiting-notice.no-backfill")]
    public async Task WhatTheFirstReadFinds_IsNotTold_WhatBeginsLaterIs()
    {
        _h.Notices.Start();
        await _h.App.OpenSingleAsync();
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b"));
        _h.Settle();

        Assert.Empty(_h.Windows.Popped);
        Assert.Equal(1, _h.Count.Count);

        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Questions = 1 });
        _h.Settle();

        Assert.Equal("Title b", Assert.Single(_h.Windows.Popped).Title);
    }

    [Fact]
    [Trait("AC", "waiting-notice.no-backfill")]
    public async Task TheConversationsOfTheLastRun_AreNotTold()
    {
        using (var last = new OneListHarness())
        {
            using var writing = new SessionHistory(last.Hub, _data, last.Time);
            await last.OpenSingleAsync();
            last.Put(A, new Shop("a"));
            last.Fail(last.Agent(A, "a"));
            await writing.FlushAsync();
        }

        using var history = new SessionHistory(_h.App.Hub, _data, _h.App.Time);
        _h.Notices.Start();
        await _h.App.OpenSingleAsync();
        _h.App.Put(A, new Shop("a"));
        await history.FlushAsync();
        _h.Settle();

        Assert.Equal(1, _h.Count.Count);
        Assert.Empty(_h.Windows.Popped);
    }

    [Fact]
    [Trait("AC", "waiting-notice.no-backfill")]
    public async Task AnotherGroup_TakesTheNoticesAway_AndIsNotToldFromTheStart()
    {
        await _h.StartGroupAsync([new Shop("a")], [new Shop("b")]);
        _h.App.Put(B, new Shop("b") { Questions = 1 });
        _h.Settle();
        Assert.Single(_h.Windows.Current);

        await _h.App.Window.OpenGroupAsync(new RepositoryGroup("g2", "docs", [C]));
        _h.App.Put(C, new Shop("c") { Questions = 1 }, new Shop("d"));
        _h.Settle();

        Assert.Empty(_h.Windows.Current);
        Assert.Single(_h.Windows.Popped);

        _h.App.Put(C, new Shop("c") { Questions = 1 }, new Shop("d") { Questions = 1 });
        _h.Settle();

        Assert.Equal("Title d", Assert.Single(_h.Windows.Current).Title);
    }

    // ---- waiting-notice.withdraw ----

    [Fact]
    [Trait("AC", "waiting-notice.withdraw")]
    public async Task AnAnswerAnywhere_TakesTheNoticeAway()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = _h.App.Agent(A, "a");
        _h.App.AskPermission(session);
        _h.Settle();
        Assert.Single(_h.Windows.Current);

        _h.Answer("p", session);
        _h.Settle();

        Assert.Empty(_h.Windows.Current);
    }

    [Fact]
    [Trait("AC", "waiting-notice.withdraw")]
    public async Task AnEndedWorkspace_TakesItsNoticeWithIt()
    {
        await _h.StartSingleAsync(new Shop("a"), new Shop("b"));
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b"));
        _h.Settle();
        Assert.Single(_h.Windows.Current);

        _h.App.Hub.Apply(new WorkspaceEnded(A, "a", Now));
        _h.App.Put(A, new Shop("b"));
        _h.Settle();

        Assert.Empty(_h.Windows.Current);
    }

    // ---- waiting-notice.merged ----

    [Fact]
    [Trait("AC", "waiting-notice.merged")]
    public async Task SeveralWithinTwoSeconds_AreOneNotice_ThatFollowsQuietly()
    {
        await _h.StartSingleAsync(new Shop("a"), new Shop("b"), new Shop("c"));
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b"), new Shop("c"));
        _h.App.Time.Advance(TimeSpan.FromSeconds(1));
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Questions = 1 }, new Shop("c") { Questions = 1 });
        _h.Settle();

        var notice = Assert.Single(_h.Windows.Popped);
        Assert.Contains("3 個工作區", notice.Title, StringComparison.Ordinal);
        Assert.All(["Title a", "Title b", "Title c"], name => Assert.Contains(name, notice.Text, StringComparison.Ordinal));

        _h.App.Put(A, new Shop("a"), new Shop("b") { Questions = 1 }, new Shop("c") { Questions = 1 });
        _h.Settle();

        Assert.Single(_h.Windows.Popped);
        var left = Assert.Single(_h.Windows.Current);
        Assert.Contains("2 個工作區", left.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("Title a", left.Text, StringComparison.Ordinal);

        _h.App.Put(A, new Shop("a"), new Shop("b"), new Shop("c"));
        _h.Settle();

        Assert.Empty(_h.Windows.Current);
        Assert.Single(_h.Windows.Popped);
    }

    // ---- waiting-notice.quiet-stop ----

    [Fact]
    [Trait("AC", "waiting-notice.quiet-stop")]
    public async Task AnAgentThatGoesOnWithinAMinute_IsNotTold()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = Working("a");

        _h.App.EndTurn(session);
        _h.App.Time.Advance(TimeSpan.FromSeconds(59));
        _h.App.Hub.Apply(new MessageSent(session, "go on", Now));
        _h.App.Time.Advance(TimeSpan.FromMinutes(10));

        Assert.Empty(_h.Windows.Popped);
    }

    [Fact]
    [Trait("AC", "waiting-notice.quiet-stop")]
    public async Task AnAgentThatStaysStoppedForAMinute_IsToldOnce()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = Working("a");

        _h.App.EndTurn(session);
        _h.App.Time.Advance(TimeSpan.FromSeconds(59));
        Assert.Empty(_h.Windows.Popped);
        _h.App.Time.Advance(TimeSpan.FromSeconds(4));

        Assert.Equal("Title a", Assert.Single(_h.Windows.Popped).Title);
        _h.App.Time.Advance(TimeSpan.FromHours(1));
        Assert.Single(_h.Windows.Popped);
    }

    [Fact]
    [Trait("AC", "waiting-notice.quiet-stop")]
    public async Task AnAgentThatStopped_IsNotTold_WhileTheWindowIsInTheForeground()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.App.Shell.Show("NavNotes");
        _h.Foreground.IsForeground = true;

        _h.App.EndTurn(Working("a"));
        _h.App.Time.Advance(TimeSpan.FromMinutes(2));

        Assert.Empty(_h.Windows.Popped);
    }

    // ---- waiting-notice.close-ready ----

    [Fact]
    [Trait("AC", "waiting-notice.close-ready")]
    public async Task AMergedBranch_Counts_ButIsNotTold()
    {
        await _h.StartSingleAsync(new Shop("a", "pr"));
        Assert.Equal(0, _h.Count.Count);

        _h.App.Put(A, new Shop("a", "pr") { Merged = true });
        _h.Settle();

        Assert.Equal(1, _h.Count.Count);
        Assert.Empty(_h.Windows.Popped);
    }

    // ---- waiting-notice.exit ----

    [Fact]
    [Trait("AC", "waiting-notice.exit")]
    public async Task TheExitOfTheTray_TakesEveryNoticeAway()
    {
        await TwoNoticesAsync();

        _h.App.Window.ExitCommand.Execute(null);

        Assert.Null(_h.App.Window.CloseQuestion);
        Assert.Empty(_h.Windows.Current);
    }

    [Fact]
    [Trait("AC", "waiting-notice.exit")]
    public async Task ACanceledExit_KeepsTheNotices()
    {
        await TwoNoticesAsync();
        Working("c");

        _h.App.Window.ExitCommand.Execute(null);
        Assert.NotNull(_h.App.Window.CloseQuestion);
        _h.App.Window.CancelCloseCommand.Execute(null);

        Assert.Equal(2, _h.Windows.Current.Count);
    }

    private async Task TwoNoticesAsync()
    {
        await _h.StartSingleAsync(new Shop("a"), new Shop("b"), new Shop("c"));
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b"), new Shop("c"));
        _h.Settle();
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Questions = 1 }, new Shop("c"));
        _h.Settle();
        Assert.Equal(2, _h.Windows.Current.Count);
    }

    private Guid Working(string workspace)
    {
        var session = _h.App.Agent(A, workspace);
        _h.App.Hub.Apply(new MessageSent(session, "go", Now));
        return session;
    }
}
