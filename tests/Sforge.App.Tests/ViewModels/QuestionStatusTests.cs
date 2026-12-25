using System.IO;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// One voice says what happened to an answer, whichever screens show the question and wherever it was answered: it follows
/// the hub, and no page and not the chat page has a voice of its own.
/// </summary>
public sealed class QuestionStatusTests : IDisposable
{
    private const string Start = "將送出：只更新一列 · 5 秒後送出";
    private const string StartOther = "將送出：更新整份清單 · 5 秒後送出";
    private const string Undone = "已復原，沒有送出。";
    private const string Sent = "已送出";

    private readonly DecisionBench _b = new();
    private readonly List<string> _said = [];

    public QuestionStatusTests()
    {
        var status = new QuestionStatusViewModel(_b.Hub, _b.Localizer);
        status.PropertyChanged += (_, _) =>
        {
            if (status.Text is { } text)
            {
                _said.Add(text);
            }
        };
    }

    public void Dispose() => _b.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PickedOnTheCard_IsSaidOnceEach_WithAndWithoutTheChatPanel(bool hasPanel)
    {
        if (!hasPanel)
        {
            _b.Panel.IsExpanded = false;
        }

        _b.Page.IsShown = true;
        _b.Ask("q", Scope);

        _b.Card.Cards[0].Options[0].IsSelected = true;
        _b.Pass(2);
        _b.Countdown.Hold(true);
        _b.Countdown.Hold(false);
        _b.Countdown.UndoCommand.Execute(null);
        _b.Card.Cards[0].Options[1].IsSelected = true;
        _b.Pass(6);

        Assert.Equal([Start, Undone, StartOther, Sent], _said);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PickedInTheChatPanel_IsSaidOnceEach_WithAndWithoutTheDetail(bool hasDetail)
    {
        _b.Page.IsShown = hasDetail;
        _b.Ask("q", Scope);

        _b.Web.Receive(new AskPickMessage("q", 0, [0]));
        _b.Web.Receive(new AskHoldMessage("q", true));
        _b.Web.Receive(new AskHoldMessage("q", false));
        _b.Web.Receive(new AskUndoMessage("q"));
        _b.Web.Receive(new AskPickMessage("q", 0, [1]));
        _b.Web.Receive(new AskSendNowMessage("q"));

        Assert.Equal([Start, Undone, StartOther, Sent], _said);
    }

    [Fact]
    public void AQuestionOfAChatWithoutAWorkspace_IsSaid()
    {
        var chat = Guid.NewGuid();
        _b.Hub.Apply(new AgentSessionOpened(chat, null, "chat", _b.H.Time.GetUtcNow()) { IsChat = true });
        _b.Hub.Apply(new PermissionRequested(AskOf("q", Scope) with { SessionId = chat }, _b.H.Time.GetUtcNow()));

        _b.Desk.Pick("q", 0, new QuestionPick([0]));
        _b.Desk.Undo("q");
        _b.Desk.Pick("q", 0, new QuestionPick([0]));
        _b.Pass(6);

        Assert.Equal([Start, Undone, Start, Sent], _said);
    }

    [Fact]
    public void TheUndoOfARow_IsSaid_WithNoDetailShown()
    {
        var list = new WorkspacesViewModel(
            _b.Hub, new FakeWorkspaceSource(), _b.Localizer, _b.H.Time, null, null, null, null, null, _b.Agents, null, desk: _b.Desk);
        _b.Page.IsShown = false;
        _b.Ask("q", Scope);
        _b.Desk.Pick("q", 0, new QuestionPick([0]));

        list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "w1").Countdown!.UndoCommand.Execute(null);

        Assert.Equal([Start, Undone], _said);
    }

    [Fact]
    public void EachRefusedSend_IsSaid()
    {
        _b.Agents.Refuses = true;
        _b.Ask("q", Scope);
        _b.Desk.Pick("q", 0, new QuestionPick([0]));
        _b.Pass(6);
        _b.Desk.Send("q");

        Assert.Equal([Start, "無法送出：agent 沒有收到", "無法送出：agent 沒有收到"], _said);
    }

    [Fact]
    public void AWithdrawnQuestion_IsSaidOnlyWhenAnAnswerWasBegun()
    {
        _b.Ask("q", Scope, Limit);
        _b.Withdraw("q");
        Assert.Empty(_said);

        _b.Ask("r", Scope, Limit);
        _b.Desk.Pick("r", 1, new QuestionPick([0]));
        _b.Withdraw("r");
        Assert.Equal(["這些問題已取消，你的回答沒有送出。"], _said);
    }

    [Fact]
    public void AnAnswerOfTheApp_IsSaidOnlyWhenTheDeveloperHadPicked()
    {
        PermissionAnswer Found() => PermissionAnswer.Answered(new Dictionary<string, string> { [Scope.Question] = "只更新一列" }) with { ByApp = true };
        _b.Ask("q", Scope);
        _b.Desk.Answer("q", Found());
        Assert.Empty(_said);

        _b.Ask("r", Scope);
        _b.Desk.Pick("r", 0, new QuestionPick([0]));
        _b.Desk.Answer("r", Found());
        Assert.Equal([Start, Sent], _said);
    }

    [Fact]
    public void OnlyTheWindow_HasTheVoice()
    {
        var src = Path.Combine(XamlThemeRules.FindSolutionFolder(AppContext.BaseDirectory), "src");
        var views = Directory.GetFiles(Path.Combine(src, "Sforge.App", "Views"), "*.xaml", SearchOption.AllDirectories);
        Assert.Equal("MainWindow.xaml", Path.GetFileName(Assert.Single(views, v => File.ReadAllText(v).Contains("QuestionStatus", StringComparison.Ordinal))));

        // The card in the chat page is silent once it stands there; the copy buttons keep their own status.
        var chat = Path.Combine(src, "Sforge.App.Web", "chat");
        Assert.DoesNotContain("ask-status", File.ReadAllText(Path.Combine(chat, "index.html")), StringComparison.Ordinal);
        Assert.Contains("id=\"copy-status\"", File.ReadAllText(Path.Combine(chat, "index.html")), StringComparison.Ordinal);
        Assert.Contains("element.ariaLive = 'off'", File.ReadAllText(Path.Combine(chat, "ask.js")), StringComparison.Ordinal);
    }
}
