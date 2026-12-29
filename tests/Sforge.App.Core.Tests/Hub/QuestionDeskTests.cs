using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The desk sends each prompt once, whoever asks for it and on whichever thread.</summary>
public sealed class QuestionDeskTests : IDisposable
{
    private readonly ForgeHub _hub = new(null);
    private readonly FakeTimeProvider _time = new(Now);
    private readonly AnswerRecorder _sessions;
    private readonly QuestionDesk _desk;

    public QuestionDeskTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1")], Now));
        _hub.Apply(new AgentSessionOpened(S1, "w1", "w1-lead", Now));
        _sessions = new AnswerRecorder(_hub);
        _desk = new QuestionDesk(_hub, _sessions, _time);
    }

    public void Dispose() => _desk.Dispose();

    private void Ask(string requestId, params string[] questions) =>
        _hub.Apply(new PermissionRequested(Questions.Asked(S1, requestId, questions), Now));

    private QuestionDraft? Draft(string requestId) => _hub.State.QuestionDrafts.GetValueOrDefault(requestId);

    private void Pass(double seconds) => _time.Advance(TimeSpan.FromSeconds(seconds));

    [Fact]
    public void TwoPromptsOfASession_CountDownEachForItself()
    {
        Ask("q1", "One?");
        Ask("q2", "Two?");
        _desk.Pick("q1", 0, new QuestionPick([0]));
        Pass(2);
        _desk.Pick("q2", 0, new QuestionPick([1]));

        _desk.Hold("q1", "card", true);
        Pass(5.1);
        Assert.Equal(["q2"], _sessions.Answers.Select(a => a.RequestId));

        _desk.Hold("q1", "card", false);
        Pass(3.1);
        Assert.Equal(["q2", "q1"], _sessions.Answers.Select(a => a.RequestId));
    }

    [Fact]
    public void ThePickOfOneQuestion_LeavesTheOthers()
    {
        Ask("q", "One?", "Two?");

        _desk.Pick("q", 0, new QuestionPick([1]));
        _desk.Pick("q", 1, new QuestionPick([], "mine"));

        Assert.Equal(new QuestionDraft([new QuestionPick([1]), new QuestionPick([], "mine")]), Draft("q"));
    }

    [Fact]
    public void AnOptionThatDoesNotExist_IsNoPick()
    {
        Ask("q", "One?");

        _desk.Pick("q", 0, new QuestionPick([7]));
        _desk.Pick("q", 0, new QuestionPick([-1]));
        _desk.Pick("q", 3, new QuestionPick([0]));

        Assert.Null(Draft("q"));
    }

    [Fact]
    public void SeveralAnswersToOneQuestion_WaitForTheSend()
    {
        _hub.Apply(new PermissionRequested(Questions.Asked(S1, "q", multiSelect: true, "One?"), Now));

        _desk.Pick("q", 0, new QuestionPick([1, 0, 1]));
        Pass(30);
        Assert.Empty(_sessions.Answers);

        Assert.True(_desk.Send("q"));
        Assert.Equal(new Dictionary<string, string> { ["One?"] = "a, b" }, Assert.Single(_sessions.Answers).Answer.Answers);
    }

    [Fact]
    public void TheSamePickAgain_DoesNotStartTheSecondsAnew()
    {
        Ask("q", "One?");
        _desk.Pick("q", 0, new QuestionPick([0]));
        Pass(4);

        _desk.Pick("q", 0, new QuestionPick([0]));
        Pass(1.1);

        Assert.Single(_sessions.Answers);
    }

    [Fact]
    public void AnIncompleteAnswer_IsNotSent_AndCanBeCompleted()
    {
        Ask("q", "One?", "Two?");
        _desk.Pick("q", 0, new QuestionPick([0]));

        Assert.False(_desk.Send("q"));
        Assert.False(_desk.Send("unknown"));
        _desk.Pick("q", 1, new QuestionPick([1]));

        Assert.True(_desk.Send("q"));
        Assert.Single(_sessions.Answers);
    }

    [Fact]
    public void AfterTheSend_NothingChangesOrIsSentAgain_WhileThePromptIsStillThere()
    {
        _sessions.Resolves = false;
        Ask("q", "One?");
        _desk.Pick("q", 0, new QuestionPick([0]));

        Assert.True(_desk.Send("q"));
        _desk.Pick("q", 0, new QuestionPick([1]));
        _desk.Undo("q");
        Pass(30);

        Assert.False(_desk.Send("q"));
        Assert.False(_desk.Answer("q", PermissionAnswer.Deny(null)));
        Assert.Single(_sessions.Answers);
        Assert.Equal(new QuestionDraft([new QuestionPick([0])]), Draft("q"));
    }

    [Fact]
    public void EachRefusedSend_IsAChangeOfItsOwn()
    {
        _sessions.Refuses = true;
        Ask("q", "One?");
        List<string> errors = [];
        _hub.Changed += (_, e) => errors.AddRange(e.Changes.OfType<QuestionDraftChanged>().Select(c => c.After?.SendError).OfType<string>());
        _desk.Pick("q", 0, new QuestionPick([0]));

        _desk.Send("q");
        _desk.Send("q");

        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void ARefusedSend_KeepsThePick_UntilItIsPickedAnew()
    {
        _sessions.Refuses = true;
        Ask("q", "One?");
        _desk.Pick("q", 0, new QuestionPick([0]));
        Pass(5.1);
        Assert.NotNull(Draft("q")!.SendError);

        _sessions.Refuses = false;
        _desk.Pick("q", 0, new QuestionPick([1]));
        Assert.Null(Draft("q")!.SendError);
        Pass(5.1);

        Assert.Equal(new Dictionary<string, string> { ["One?"] = "b" }, Assert.Single(_sessions.Answers).Answer.Answers);
    }

    [Fact]
    public void TheSeconds_AreToldAsTheyPass()
    {
        var left = new List<double>();
        _desk.Ticked += (_, id) => left.Add(Draft(id)!.Countdown!.Remaining(_time.GetUtcNow()).TotalSeconds);
        Ask("q", "One?");
        _desk.Pick("q", 0, new QuestionPick([0]));

        for (var i = 0; i < 50; i++)
        {
            Pass(0.1);
        }

        Assert.Equal([4, 3, 2, 1], left.Select(l => Math.Round(l, 3)));
        Assert.Single(_sessions.Answers);
    }

    [Fact]
    public void ATimerThatRunsLate_DoesNotSendWhatWasTakenBack()
    {
        var late = new List<Action>();
        using var desk = new QuestionDesk(_hub, _sessions, _time, late.Add);
        Ask("q", "One?");
        desk.Pick("q", 0, new QuestionPick([0]));
        Pass(5.1);

        desk.Undo("q");
        late.ForEach(run => run());

        Assert.Empty(_sessions.Answers);
    }

    [Fact]
    public void AnotherDeskOnTheHub_DoesNotSendItToo()
    {
        using var other = new QuestionDesk(_hub, _sessions, _time);
        _sessions.Resolves = false;
        Ask("q", "One?");

        _desk.Pick("q", 0, new QuestionPick([0]));
        Pass(30);

        Assert.Single(_sessions.Answers);
    }

    [Fact]
    public async Task SendsFromManyThreads_AreOne()
    {
        for (var round = 0; round < 50; round++)
        {
            var id = "q" + round;
            Ask(id, "One?");
            _desk.Pick(id, 0, new QuestionPick([0]));
            using var start = new ManualResetEventSlim();
            var sends = Enumerable.Range(0, 8).Select(i => Task.Run(() =>
            {
                start.Wait();
                return i % 2 == 0 ? _desk.Send(id) : _desk.Answer(id, PermissionAnswer.Deny(null));
            })).ToList();
            var undo = Task.Run(() =>
            {
                start.Wait();
                _desk.Hold(id, "card", true);
                _desk.Hold(id, "card", false);
            });

            start.Set();
            var sent = await Task.WhenAll(sends);
            await undo;

            Assert.Single(_sessions.Answers, a => a.RequestId == id);
            Assert.Single(sent, s => s);
        }
    }
}
