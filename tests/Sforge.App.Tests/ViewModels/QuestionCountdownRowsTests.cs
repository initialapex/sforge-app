using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The countdown goes on after the developer left the page; the rows of both lists show it with 復原 (undo-on-leave).</summary>
public sealed class QuestionCountdownRowsTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    // w1's agent asks one question, the developer picks b on its page and leaves for the overview.
    private async Task<string> PickAndLeave()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("w1"));
        _h.Put(B);
        _h.Put(C);
        var session = _h.Agent(A, "w1");
        _h.Hub.Apply(new MessageSent(session, "go", Now));
        _h.AskQuestion(session);
        _h.Sessions.OnAnswer = (request, answer) => _h.Hub.Apply(new PermissionResolved(request, Now) { Answer = answer });
        _h.Detail.Open("w1");
        var card = Assert.IsType<QuestionItemViewModel>(Assert.Single(_h.Detail.AgentCards));
        card.Cards[0].Options[1].IsSelected = true;
        _h.Shell.CurrentViewModel = _h.Overview;
        return card.RequestId;
    }

    private WorkRowView[] Rows() =>
    [
        Assert.Single(_h.Overview.Workspaces, r => r.Title == "Title w1"),
        Assert.Single(_h.Workspaces.Repositories.Single(r => r.Path == A).Groups.SelectMany(g => g.Rows), r => r.Id == "w1"),
    ];

    private void Pass(double seconds) => _h.Time.Advance(TimeSpan.FromSeconds(seconds));

    [Fact]
    [Trait("AC", "decision-card.countdown-leave")]
    public async Task TheRows_SayWhatWillBeSent_AndStillWait_UntilItIsSent()
    {
        await PickAndLeave();
        Pass(2);

        Assert.All(Rows(), row =>
        {
            Assert.Equal("將送出：b", row.Countdown?.Text);
            Assert.True(row.IsWaiting);
            Assert.True(row.HasActions);
        });
        Assert.Empty(_h.Sessions.Answers);

        Pass(3.1);

        Assert.Equal(new Dictionary<string, string> { ["要叫什麼？"] = "b" }, Assert.Single(_h.Sessions.Answers).Answer.Answers);
        Assert.All(Rows(), row => Assert.Equal((null, false), (row.Countdown, row.IsWaiting)));
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-leave")]
    public async Task UndoOnTheRow_SendsNothing_AndTheRowWaitsForTheAnswer()
    {
        await PickAndLeave();

        var undo = Rows()[0].Countdown;
        Assert.NotNull(undo);
        undo.UndoCommand.Execute(null);
        Pass(30);

        Assert.Empty(_h.Sessions.Answers);
        Assert.All(Rows(), row => Assert.Equal((null, true, "agent 等你回答 1 個問題：名稱"), (row.Countdown, row.IsWaiting, row.ReasonText)));
        _h.Detail.Open("w1");
        Assert.All(Assert.IsType<QuestionItemViewModel>(Assert.Single(_h.Detail.AgentCards)).Cards[0].Options, o => Assert.False(o.IsSelected));
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-ends")]
    public async Task ASendThatFailsAfterLeaving_IsOnTheRows()
    {
        await PickAndLeave();
        _h.Sessions.RefusesAnswers = true;

        Pass(5.1);

        Assert.All(Rows(), row =>
        {
            Assert.True(row.IsWaiting);
            Assert.Null(row.Countdown);
            Assert.StartsWith("回答沒送出：", row.ReasonText, StringComparison.Ordinal);
            Assert.EndsWith("你的選擇還在，開啟後可再送一次。", row.ReasonText, StringComparison.Ordinal);
        });
    }
}
