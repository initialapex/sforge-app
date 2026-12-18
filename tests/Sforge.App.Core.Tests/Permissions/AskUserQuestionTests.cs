using System.Text.Json;
using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>
/// AskUserQuestion through the permission tool (ask-no-permission, ask-data-flow, ask-answer-wire): the broker hands the
/// parsed questions to the screens instead of a permission prompt, and the answer reaches claude as an allow whose
/// updatedInput carries the answers. Over the real MCP protocol and a real named pipe, as PermissionTests.
/// </summary>
public sealed class AskUserQuestionTests : IAsyncDisposable
{
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261217-demo";
    private const string Sforge = @"C:\tools\sforge.exe";

    private const string GuardAllow =
        """{"exitCode":0,"message":"allow: the command may run without asking.","data":{"decision":"allow","findings":[]}}""";

    // The input claude 2.1.348 sent the permission tool for AskUserQuestion (probe in the req's ask-answer-wire),
    // with a second, multiSelect question.
    private const string TwoQuestions = """
        {"questions":[
          {"question":"你最喜歡哪個顏色？","header":"顏色","options":[{"label":"紅色","description":"熱情"},{"label":"藍色","description":"冷靜"}],"multiSelect":false},
          {"question":"你喜歡哪些水果？","header":"水果","options":[{"label":"蘋果","description":""},{"label":"香蕉"},{"label":"芒果","description":"夏天"}],"multiSelect":true}
        ]}
        """;

    private static readonly Guid U = Guid.Parse("6b7f1e7c-1d7e-4f55-9a37-2d2c8f0c6a11");

    private readonly string _pipe = $"sforge-app-test-{Guid.NewGuid():N}";
    private readonly FakeProcessRunner _runner = new();
    private readonly EventLog<ChatEvent> _log = new();
    private readonly PermissionBroker _broker;
    private McpHarness? _harness;

    public AskUserQuestionTests()
    {
        _broker = new PermissionBroker(_pipe, _runner, TimeSpan.FromSeconds(15));
        _broker.PermissionAsked += (_, e) => _log.Add(e);
        _runner.On(r => r.FileName == Sforge && r.Arguments.FirstOrDefault() == "guard", FakeProcessRunner.Exited(0, GuardAllow));
    }

    public async ValueTask DisposeAsync()
    {
        if (_harness is not null)
        {
            await _harness.DisposeAsync();
        }

        await _broker.DisposeAsync();
    }

    private async Task<McpHarness> StartAsync()
    {
        _broker.Start();
        _broker.Register(U, Worktree, Sforge);
        _harness = await McpHarness.StartAsync(new PermissionTool(_pipe, U, TimeProvider.System));
        return _harness;
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static void AssertJson(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), actual);

    [Fact]
    [Trait("AC", "ask.parse")]
    public void Read_GivesEveryQuestionWithItsOptions()
    {
        var questions = AskUserQuestion.Read("AskUserQuestion", Json(TwoQuestions));

        Assert.NotNull(questions);
        Assert.Equal(2, questions.Count);
        var color = questions[0];
        Assert.Equal(("顏色", "你最喜歡哪個顏色？", false), (color.Header, color.Question, color.MultiSelect));
        Assert.Equal([new AskOption("紅色", "熱情"), new AskOption("藍色", "冷靜")], color.Options);
        var fruit = questions[1];
        Assert.Equal(("水果", "你喜歡哪些水果？", true), (fruit.Header, fruit.Question, fruit.MultiSelect));

        // An empty or missing description is no description.
        Assert.Equal([new AskOption("蘋果", null), new AskOption("香蕉", null), new AskOption("芒果", "夏天")], fruit.Options);
    }

    [Theory]
    [Trait("AC", "ask.parse")]
    [InlineData("""{}""")]
    [InlineData("""{"questions":"which?"}""")]
    [InlineData("""{"questions":[]}""")]
    [InlineData("""{"questions":[{"header":"x","options":[{"label":"a"},{"label":"b"}]}]}""")]
    [InlineData("""{"questions":[{"question":"which?","header":"x","options":[]}]}""")]
    [InlineData("""{"questions":[{"question":"which?","header":"x","options":[{"description":"no label"}]}]}""")]
    public void Read_WithoutReadableQuestions_IsNull(string input) =>
        Assert.Null(AskUserQuestion.Read("AskUserQuestion", Json(input)));

    [Fact]
    [Trait("AC", "ask.parse")]
    public void Read_OfAnotherTool_IsNull() =>
        Assert.Null(AskUserQuestion.Read("Bash", Json(TwoQuestions)));

    [Fact]
    [Trait("AC", "ask.parse")]
    public async Task TheBroker_HandsOverTheQuestions_WithoutGuardOrSessionRule()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("AskUserQuestion", TwoQuestions, "q1");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.Deny(null));
        await call.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["顏色", "水果"], asked.Questions!.Select(q => q.Header));
        Assert.Equal((PermissionRisk.Normal, null as SessionRule), (asked.Risk, asked.SessionRule));
        Assert.Empty(_runner.Requests);
    }

    // other-cards-unchanged: a Bash request has no questions and keeps its rule.
    [Fact]
    [Trait("AC", "ask.parse")]
    public async Task ABashRequest_HasNoQuestions()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("Bash", """{"command":"git commit -m x"}""", "b1");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        _broker.Answer(asked.RequestId, PermissionAnswer.AllowOnce);
        await call.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Null(asked.Questions);
        Assert.Equal(new SessionRule("Bash", "git commit *"), asked.SessionRule);
    }

    [Fact]
    [Trait("AC", "ask.answer-wire")]
    public async Task Answered_GivesClaudeTheInputWithTheAnswers()
    {
        var mcp = await StartAsync();

        var call = mcp.ApproveAsync("AskUserQuestion", TwoQuestions, "q2");
        var asked = await _log.WaitForAsync<PermissionAsked>();
        var answers = new Dictionary<string, string> { ["你最喜歡哪個顏色？"] = "藍色", ["你喜歡哪些水果？"] = "蘋果, 芒果, 榴槤" };
        Assert.True(_broker.Answer(asked.RequestId, PermissionAnswer.Answered(answers)));

        var input = JsonNode.Parse(TwoQuestions)!.AsObject();
        input["answers"] = new JsonObject { ["你最喜歡哪個顏色？"] = "藍色", ["你喜歡哪些水果？"] = "蘋果, 芒果, 榴槤" };
        AssertJson(
            new JsonObject { ["behavior"] = "allow", ["updatedInput"] = input }.ToJsonString(),
            await call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    [Trait("AC", "ask.answer-wire")]
    public void Answered_IsAnAllowWithTheAnswers()
    {
        var answers = new Dictionary<string, string> { ["q"] = "a" };

        var answer = PermissionAnswer.Answered(answers);

        Assert.Equal((true, null as SessionRule), (answer.Allow, answer.Rule));
        Assert.Equal(answers, answer.Answers);
    }

    [Theory]
    [Trait("AC", "ask.answer-wire")]
    [InlineData(new[] { "藍色" }, null, "藍色")]
    [InlineData(new[] { "紅色", "綠色" }, null, "紅色, 綠色")]
    [InlineData(new[] { "紅色", "綠色" }, "紫色", "紅色, 綠色, 紫色")]
    [InlineData(new string[0], "  紫色，我自己填的 ", "紫色，我自己填的")]
    [InlineData(new string[0], "   ", null)]
    [InlineData(new string[0], null, null)]
    public void AnswerText_JoinsThePicksThenOther(string[] picked, string? other, string? expected) =>
        Assert.Equal(expected, AskUserQuestion.AnswerText(picked, other));
}
