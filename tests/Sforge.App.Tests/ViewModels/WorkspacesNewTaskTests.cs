using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The new-task box of the start page (start-landing, force-task, after-start), and the workspaces page without one.</summary>
public sealed class WorkspacesNewTaskTests
{
    private const string Request = "把 README 的標題改成中文";

    private static readonly Guid P1 = Guid.Parse("a1000000-0000-0000-0000-000000000001");

    private readonly NewTaskHarness _h = new();

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public void AnEmptyBox_DisablesStart()
    {
        _h.List(NewTaskHarness.Ws("20261218-w1"));
        var page = _h.CreateHome();

        Assert.Equal(string.Empty, page.NewTaskText);
        Assert.False(page.StartNewTaskCommand.CanExecute(null));

        page.NewTaskText = "  \n ";

        Assert.False(page.StartNewTaskCommand.CanExecute(null));
        Assert.Empty(_h.Conversations.StartedTasks);
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public async Task SendingARequest_StartsANewTask_ClearsTheBox_AndShowsTheChatInThePanel()
    {
        _h.List(NewTaskHarness.Ws("20261218-w1"));
        var page = _h.CreateHome();
        _h.Conversations.NextIds.Enqueue(P1);
        page.OpenRequested += (_, target) => new OpenTargets(_h.Opener, _h.Panel).Show(target);

        page.NewTaskText = Request;
        Assert.True(page.StartNewTaskCommand.CanExecute(null));
        await page.StartNewTaskCommand.ExecuteAsync(null);

        Assert.Equal([Request], _h.Conversations.StartedTasks);
        Assert.Empty(_h.Conversations.StartedChats);
        Assert.Equal(string.Empty, page.NewTaskText);
        Assert.Equal([P1], _h.Panel.ShownSessions);
        Assert.Empty(_h.Panel.Shown);
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public void TheFirstMessage_IsForge_ThenTheNewTaskInstruction_ThenTheRequest()
    {
        var message = NewTaskPrompt.Compose(Request);

        Assert.StartsWith("/sforge:forge", message, StringComparison.Ordinal);
        Assert.EndsWith(Request, message, StringComparison.Ordinal);
        var instruction = message["/sforge:forge".Length..^Request.Length];
        Assert.False(string.IsNullOrWhiteSpace(instruction));
        Assert.Contains("study", instruction, StringComparison.Ordinal);
        Assert.Equal(Request, NewTaskPrompt.RequestOf(message));
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public void TheBoxTexts_InChineseAndEnglish()
    {
        var zh = _h.CreateHome();
        var en = _h.CreateHome(AppLocale.English);

        Assert.Equal(
            ("用一句話說要做什麼，類型和名稱由 agent 判斷", "Ctrl+Enter 開始 · 會開一個新的工作區", "開始"),
            (zh.NewTaskPlaceholder, zh.NewTaskHint, zh.NewTaskStartLabel));
        Assert.Equal(
            ("Say what to do in one sentence; the agent picks the type and name", "Ctrl+Enter starts · opens a new workspace", "Start"),
            (en.NewTaskPlaceholder, en.NewTaskHint, en.NewTaskStartLabel));
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-unavailable")]
    public void WithoutClaudeCode_TheBoxAndStartAreDisabled_AndTheReasonShows()
    {
        var claude = new FakeClaudeAvailability(isAvailable: false);
        _h.List(NewTaskHarness.Ws("20261218-w1"));
        var page = new HomeViewModel(_h.Hub, new Localizer(AppLocale.TraditionalChinese), _h.Conversations, claude);

        page.NewTaskText = Request;

        Assert.False(page.IsNewTaskAvailable);
        Assert.False(page.StartNewTaskCommand.CanExecute(null));
        Assert.Equal("找不到 Claude Code，不能從這裡開新工作。到「檢查」頁看原因。", page.NewTaskUnavailableText);
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-unavailable")]
    public void WithoutClaudeCode_TheReasonInEnglish()
    {
        var claude = new FakeClaudeAvailability(isAvailable: false);
        var page = new HomeViewModel(_h.Hub, new Localizer(AppLocale.English), _h.Conversations, claude);

        Assert.Equal("Claude Code was not found, so no task can be started here. See the Check page for the reason.", page.NewTaskUnavailableText);
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-unavailable")]
    public void ALaterCheckThatFindsClaudeCode_EnablesTheBox()
    {
        var claude = new FakeClaudeAvailability(isAvailable: false);
        var page = new HomeViewModel(_h.Hub, new Localizer(AppLocale.TraditionalChinese), _h.Conversations, claude);
        page.NewTaskText = Request;

        claude.Set(true);

        Assert.True(page.IsNewTaskAvailable);
        Assert.Null(page.NewTaskUnavailableText);
        Assert.True(page.StartNewTaskCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "workspaces.empty-text")]
    public void NoWorkspace_PointsAtTheNewTaskButton()
    {
        var page = _h.Create();

        _h.List();

        Assert.True(page.IsEmpty);
        Assert.Equal("這個 repo 沒有還沒結束的工作區。", page.EmptyText);
        Assert.Equal("按左邊的「新工作」，用一句話說要做什麼。（Ctrl+0）", page.NoneText);
    }

    [Fact]
    [Trait("AC", "workspaces.empty-text")]
    public void NoWorkspace_TheEnglishText()
    {
        var page = new WorkspacesViewModel(_h.Hub, _h.Source, new Localizer(AppLocale.English), _h.Time);

        _h.List();

        Assert.True(page.IsEmpty);
        Assert.Equal("This repository has no unfinished workspace.", page.EmptyText);
        Assert.Equal("Press New task on the left and say what to do in one sentence. (Ctrl+0)", page.NoneText);
    }
}
