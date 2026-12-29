using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Theming;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Fakes;

/// <summary>Takes the answers as the real sessions do: an answered prompt leaves the hub. With <see cref="Refuses"/> none arrives.</summary>
public sealed class AnsweringAgents(ForgeHub hub, TimeProvider time) : IAgentSessions
{
    public List<(string RequestId, PermissionAnswer Answer)> Answers { get; } = [];

    public bool Refuses { get; set; }

    public bool AnswerPermission(string requestId, PermissionAnswer answer)
    {
        if (Refuses)
        {
            return false;
        }

        Answers.Add((requestId, answer));
        hub.Apply(new PermissionResolved(requestId, time.GetUtcNow()) { Answer = answer });
        return true;
    }

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>One question as claude sends it.</summary>
public sealed record AskedQuestion(string Header, string Question, params AskedOption[] Options)
{
    public bool MultiSelect { get; init; }
}

public sealed record AskedOption(string Label, string? Description = null, string? Preview = null);

/// <summary>
/// The workspace w1 with the app's session <see cref="S"/> at work, its 概要, and the chat panel over the same hub and desk.
/// </summary>
public sealed class DecisionBench : IDisposable
{
    public static readonly Guid S = Guid.Parse("aaaaaaaa-7777-7777-7777-777777777777");

    public static readonly AskedQuestion Limit = new("逾時", "等多久算逾時？", new("10 秒"), new("30 秒"));
    public static readonly AskedQuestion Notice = new("通知方式", "怎麼通知？", new("訊息列"), new("對話框"));
    public static readonly AskedQuestion Scope = new("更新方式", "要更新哪些列？", new("只更新一列"), new("更新整份清單"));

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public DecisionBench(string phase = "implement")
    {
        H.List(Ws("w1", phase), Ws("w2"));
        H.Read("w1", Req() with { Frontmatter = new Dictionary<string, string> { ["base"] = "develop" } }, Verify());
        H.Read("w2", Req(), Verify());
        Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        Say("go");
        Agents = new AnsweringAgents(Hub, H.Time);
        Desk = new QuestionDesk(Hub, Agents, H.Time, run => run());
        Page = NewPage();
        Page.Open("w1");
        _theme.Start();
        Panel = new ChatPanelViewModel(_theme, Localizer, Hub, new FakeConversations(), Agents, new FakeLinkOpener(), H.Time, Clipboard, Desk);
        Panel.Attach(Web);
        Web.Receive(new ReadyMessage());
        Web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        Panel.Show("w1");
    }

    public DetailHarness H { get; } = new();

    public ForgeHub Hub => H.Hub;

    public Localizer Localizer { get; } = new(AppLocale.TraditionalChinese);

    public AnsweringAgents Agents { get; }

    public QuestionDesk Desk { get; }

    public FakeClipboard Clipboard { get; } = new();

    public FakeLinkOpener Links { get; } = new();

    public WorkspaceDetailViewModel Page { get; }

    public ChatPanelViewModel Panel { get; }

    public FakeWebBridge Web { get; } = new();

    /// <summary>The one question card of the 概要.</summary>
    public QuestionItemViewModel Card => Assert.IsType<QuestionItemViewModel>(Assert.Single(Page.AgentCards));

    /// <summary>The countdown that the card shows; the test fails when it shows none.</summary>
    public CountdownViewModel Countdown => Card.Countdown ?? throw new Xunit.Sdk.XunitException("The card shows no countdown.");

    /// <summary>What the panel shows of the prompt now.</summary>
    public EntryView PanelEntry(string requestId) => Web.Posted
        .SelectMany(m => m switch
        {
            ConversationMessage c => c.Entries,
            EntryMessage e => [e.Entry],
            _ => [],
        })
        .Last(e => e.Ask?.RequestId == requestId);

    public WorkspaceDetailViewModel NewPage() => new(
        Hub, H.Details, H.Navigation, H.Folders, H.Terminal, Localizer, H.Time, null, null, null, H.Notifications, H.Motion, null, null, Links, null,
        Agents, desk: Desk, clipboard: Clipboard);

    public void Say(string text) => Hub.Apply(new MessageSent(S, text, Now));

    public void Chat(ChatEvent e) => Hub.Apply(new ChatEventReceived(e, Now));

    public void Ask(string requestId, params AskedQuestion[] questions) => Hub.Apply(new PermissionRequested(AskOf(requestId, questions), H.Time.GetUtcNow()));

    public void Withdraw(string requestId) => Hub.Apply(new PermissionResolved(requestId, H.Time.GetUtcNow()));

    public static PermissionAsked AskOf(string requestId, params AskedQuestion[] questions)
    {
        var input = JsonSerializer.SerializeToElement(new
        {
            questions = questions.Select(q => new
            {
                header = q.Header,
                question = q.Question,
                multiSelect = q.MultiSelect,
                options = q.Options.Select(o => new { label = o.Label, description = o.Description, preview = o.Preview }),
            }),
        });
        return new PermissionAsked(S, requestId, "AskUserQuestion", "tool-" + requestId, input, PermissionRisk.Normal, [], null);
    }

    public void Pass(double seconds) => H.Time.Advance(TimeSpan.FromSeconds(seconds));

    public void Dispose() => _theme.Dispose();
}
