using System.IO;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.SwitchHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The developer switches to another repository of the group (Ctrl+1 to 9) while an action still runs: the action ends
/// in the repository it was started in, and the pages of the other one do not change.
/// </summary>
public sealed class RepositorySwitchTests : IDisposable
{
    private readonly SwitchHarness _h = new();

    public void Dispose() => _h.Dispose();

    // ---------- abandon and close ----------

    private WorkspaceAbandonDialogViewModel Dialog() =>
        new(Id, _h.Hub, _h.Abandoner, _h.Sessions, _h.Navigation, _h.Notifications, _h.Localizer);

    [Fact]
    public async Task Abandon_StopsTheAgentAndRunsTheCliWhereTheDialogOpened()
    {
        _h.StopGate = new TaskCompletionSource();
        await _h.Sessions.SendAsync(A, Id, "for a");
        await _h.Sessions.SendAsync(B, Id, "for b");
        var dialog = Dialog();
        await dialog.ReadAsync();
        _h.Runner.Requests.Clear();

        var running = dialog.ConfirmCommand.ExecuteAsync(null);
        _h.Switch(B);
        _h.StopGate.SetResult();
        await running;

        Assert.Equal([(A, Exe(A), "abandon")], _h.Runner.Cli);
        Assert.Equal((1, 0), (_h.Claudes[0].Stops, _h.Claudes[1].Stops));

        // The developer is on a page of B, which stays.
        Assert.Empty(_h.Navigation.Requested);
        Assert.False(dialog.IsOpen);
        Assert.Contains("a " + Id, Assert.Single(_h.Notifications.Shown), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADialogOfTheRepositoryThatWasLeft_StillReadsAndAbandonsThere()
    {
        _h.Runner.Answer = """{"exitCode":1,"message":"busy","data":null}""";
        var dialog = Dialog();
        await dialog.ReadAsync();
        Assert.True(dialog.CanRetry);
        _h.Runner.Answer = new HeldRunner().Answer;
        _h.Runner.Requests.Clear();
        _h.Switch(B);

        await dialog.RetryCommand.ExecuteAsync(null);
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal([(A, Exe(A), "abandon"), (A, Exe(A), "abandon")], _h.Runner.Cli);
        Assert.Equal([Ws(A).Path], _h.Runner.Requests.Where(r => r.FileName == "git").Select(r => r.WorkingDirectory));
    }

    [Fact]
    public async Task AConfirmedClose_RunsInTheRepositoryOfItsPage()
    {
        using var h = new SwitchHarness("pr", asks: 0);
        var page = h.DetailPage();
        page.Open(Id);
        page.AskCloseCommand.Execute(null);
        Assert.True(page.IsConfirmingClose);
        h.Switch(B);

        await page.ConfirmCloseCommand.ExecuteAsync(null);

        Assert.Equal([(A, Exe(A), "close")], h.Runner.Cli);
    }

    [Fact]
    public void AConfirmation_IsNeverOneOfTheWorkspaceOfTheSameIdElsewhere()
    {
        using var h = new SwitchHarness("pr", asks: 0);
        var page = h.DetailPage();
        page.Open(Id);
        page.AskCloseCommand.Execute(null);

        h.Switch(B);
        page.Open(Id);

        Assert.Equal(("b " + Id, true, false), (page.Title, page.Banner!.CanClose, page.IsConfirmingClose));
    }

    // ---------- the answers of the decision cards ----------

    // The page of A with an answer picked and its send running until the gate completes; both repositories have an agent.
    private async Task<(WorkspaceDetailViewModel Page, TaskCompletionSource Gate, Task Running)> AnswerInAAsync()
    {
        await _h.Sessions.SendAsync(A, Id, "hi");
        await _h.Sessions.SendAsync(B, Id, "hi");
        var gate = new TaskCompletionSource();
        _h.Claudes[0].NextGate = gate;
        var page = _h.DetailPage();
        page.Open(Id);
        page.OpenGroup!.Cards[0].Options[0].IsSelected = true;
        return (page, gate, page.Review.ConfirmSubmitCommand.ExecuteAsync(null));
    }

    [Fact]
    public async Task AnswersSentBeforeTheSwitch_CountAsSentInTheirRepositoryOnly()
    {
        var (page, gate, running) = await AnswerInAAsync();

        _h.Switch(B);
        page.Open(Id);
        gate.SetResult();
        await running;

        Assert.NotNull(_h.DraftIn(A)?.Sent);
        Assert.Null(_h.DraftIn(B));
        Assert.All(page.OpenGroup!.Cards, c => Assert.False(c.IsSent));

        // 看對話 would look for the conversation in B.
        Assert.Empty(_h.Notifications.WithAction);
        Assert.Single(_h.Notifications.Shown);
    }

    [Fact]
    public async Task TheLinkOfASentMessage_DoesNothing_OnceTheDeveloperIsElsewhere()
    {
        var (_, gate, running) = await AnswerInAAsync();
        gate.SetResult();
        await running;
        var link = Assert.Single(_h.Notifications.WithAction);
        _h.Switch(B);

        link.Action();

        Assert.Null(_h.Panel.WorkspaceId);
    }

    [Fact]
    public async Task ASendThatFailsAfterTheSwitch_NamesTheFailureOfItsOwnAgent()
    {
        var (page, gate, running) = await AnswerInAAsync();
        _h.Switch(B);
        page.Open(Id);
        _h.Hub.Apply(new AgentSessionEnded(_h.Claudes[0].SessionId, false, 1, "boom in a", SwitchHarness.Now));
        gate.SetException(new IOException("gone"));
        await running;

        Assert.Contains("boom in a", Assert.Single(_h.Notifications.Shown), StringComparison.Ordinal);
        Assert.Null(page.Review.ErrorText);
    }

    // ---------- the review of the 規格 tab ----------

    private static void Comment(SpecReviewViewModel review, string text)
    {
        var line = review.Line("Goal");
        line.StartCommentCommand.Execute(null);
        line.NewText = text;
        line.AddCommentCommand.Execute(null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReviewSentBeforeTheSwitch_ChangesItsOwnFileOnly(bool isSent)
    {
        var store = new FakeReviewStore();
        var page = new WorkspaceDetailViewModel(
            _h.Hub, new FakeWorkspaceDetailSource(), _h.Navigation, new RecordingFolderOpener(), new FakeTerminalLauncher(), _h.Localizer, _h.Time, _h.Panel, null, _h.Sessions, _h.Notifications, null, store);
        var review = page.Review;
        _h.Switch(B);
        page.Open(Id);
        Comment(review, "note of b");
        _h.Switch(A);
        page.Open(Id);
        Assert.Equal(0, review.DraftCount);
        Comment(review, "note of a");
        await _h.Sessions.SendAsync(A, Id, "hi");
        var held = new TaskCompletionSource();
        _h.Claudes[0].NextGate = held;
        var ofB = store.Files[Ws(B).Path];

        var running = review.ConfirmSubmitCommand.ExecuteAsync(null);
        _h.Switch(B);
        page.Open(Id);
        Assert.Equal((1, false), (review.DraftCount, review.IsSending));
        if (isSent)
        {
            held.SetResult();
        }
        else
        {
            held.SetException(new IOException("gone"));
        }

        await running;

        Assert.Same(ofB, store.Files[Ws(B).Path]);
        Assert.Equal(isSent ? CommentState.Sent : CommentState.Draft, Assert.Single(store.Files[Ws(A).Path].Comments).State);
        Assert.Equal((1, null), (review.DraftCount, review.ErrorText));
        Assert.Empty(_h.Notifications.WithAction);
        Assert.Single(_h.Notifications.Shown);
    }

    [Fact]
    public async Task AMockupAcceptedBeforeTheSwitch_IsAnsweredInItsOwnWorktree()
    {
        var stops = new FakeReviewStopStore();
        stops.Write(Ws(A).Path, StopHarness.MockupStop(1, ".sforge/scratch/x-v1.html"));
        stops.Write(Ws(B).Path, StopHarness.MockupStop(1, ".sforge/scratch/x-v1.html"));
        await _h.Sessions.SendAsync(A, Id, "hi");
        await _h.Sessions.SendAsync(B, Id, "hi");
        var page = new WorkspaceDetailViewModel(
            _h.Hub, new FakeWorkspaceDetailSource(), _h.Navigation, new RecordingFolderOpener(), new FakeTerminalLauncher(), _h.Localizer, _h.Time, _h.Panel,
            null, _h.Sessions, _h.Notifications, null, null, null, null, stops: stops);
        _h.Hub.Apply(new ReviewStopsRead(Id, stops.ReadStops(Ws(A).Path), [], _h.Time.GetUtcNow()));
        page.Open(Id);
        var held = new TaskCompletionSource();
        _h.Claudes[0].NextGate = held;

        var running = Assert.IsType<MockupViewModel>(page.Sketch.SelectedMockup).AcceptCommand.ExecuteAsync(null);
        _h.Switch(B);
        held.SetResult();
        await running;

        Assert.Equal((2, 1), (_h.Claudes[0].Sent.Count, _h.Claudes[1].Sent.Count));
        Assert.Equal(ReviewStopAnswerState.Accepted, Assert.Single(stops.Written(Ws(A).Path)).State);
        Assert.Empty(stops.Written(Ws(B).Path));
        Assert.Empty(_h.Notifications.WithAction);
    }

    [Fact]
    public void ACommentBeingWritten_StaysWithItsOwnSpec()
    {
        var page = new WorkspaceDetailViewModel(
            _h.Hub, new FakeWorkspaceDetailSource(), _h.Navigation, new RecordingFolderOpener(), new FakeTerminalLauncher(), _h.Localizer, _h.Time, _h.Panel, null, _h.Sessions, _h.Notifications, null, new FakeReviewStore());
        page.Open(Id);
        page.Review.Line("Goal").StartCommentCommand.Execute(null);
        page.Review.Line("Goal").NewText = "about a";

        _h.Switch(B);
        page.Open(Id);

        Assert.Equal(string.Empty, page.Review.Line("Goal").NewText);
    }

    // ---------- the detail page ----------

    [Fact]
    public async Task AFinishedWorkshopReadBeforeTheSwitch_IsNotTheOneOfTheOtherRepository()
    {
        var archive = new HeldArchive();
        using var h = new SwitchHarness();
        var page = new WorkspaceDetailViewModel(
            h.Hub, new FakeWorkspaceDetailSource(), h.Navigation, new RecordingFolderOpener(), new FakeTerminalLauncher(), h.Localizer, h.Time, h.Panel, null, null, null, null, archive, null, null);
        var ofA = page.OpenFinishedAsync("done");
        h.Switch(B);
        archive.Repository = B;
        var ofB = page.OpenFinishedAsync("done");

        archive.Reads[1].SetResult(CliResult<ArchivedTaskDetail>.Failed("from b"));
        await ofB;
        archive.Reads[0].SetResult(CliResult<ArchivedTaskDetail>.Failed("from a"));
        await ofA;

        Assert.Contains("from b", page.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDetailPage_KeepsShowingTheWorkspaceItWasOpenedFor()
    {
        var page = new WorkspaceDetailViewModel(
            _h.Hub, new FakeWorkspaceDetailSource(), _h.Navigation, new RecordingFolderOpener(), new FakeTerminalLauncher(), _h.Localizer, _h.Time, _h.Panel);
        page.Open(Id);

        _h.Switch(B);
        Assert.Equal("a " + Id, page.Title);

        page.Open(Id, DetailTab.Spec);
        Assert.Equal("b " + Id, page.Title);
    }

    private sealed class HeldArchive : IArchiveReader
    {
        public string Repository { get; set; } = A;

        public List<TaskCompletionSource<CliResult<ArchivedTaskDetail>>> Reads { get; } = [];

        public void Use(string repository, string exePath) => Repository = repository;

        public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string taskId, CancellationToken cancellationToken = default)
        {
            Reads.Add(new TaskCompletionSource<CliResult<ArchivedTaskDetail>>());
            return Reads[^1].Task;
        }

        public string? FolderOf(string taskId) => Repository + @"\.sforge\archive\" + taskId;
    }
}
