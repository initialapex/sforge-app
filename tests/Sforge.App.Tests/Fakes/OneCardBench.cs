using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Views;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// The detail page of w1 as the developer sees it, with the real chat panel beside it over the same hub, question desk and
/// settings file. Its parts are found by AutomationId, so the tests say what shows and not how it is built.
/// </summary>
public sealed class OneCardBench : IDisposable
{
    public const string DataFolder = @"C:\data";
    public static readonly Guid S = Guid.Parse("aaaaaaaa-9999-9999-9999-999999999999");

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private ViewHost? _host;

    /// <param name="hasAgent">False for a workspace without a session of the app.</param>
    public OneCardBench(string phase = "implement", AppLocale locale = AppLocale.TraditionalChinese, ReqView? req = null, VerifyList? verify = null, bool hasAgent = true)
    {
        Localizer = new Localizer(locale);
        H.List(Ws("w1", phase), Ws("w2", phase));
        Read(req ?? Req(), verify ?? Verify());
        H.Read("w2", req ?? Req(), verify ?? Verify());
        if (hasAgent)
        {
            Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Time));
        }

        Agents = new AnsweringAgents(Hub, H.Time);
        Desk = new QuestionDesk(Hub, Agents, H.Time, run => run());
        _theme.Start();
        Panel = new ChatPanelViewModel(_theme, Localizer, Hub, Conversations, Agents, Links, H.Time, new FakeClipboard(), Desk, Right) { IsShown = true };
        Panel.Attach(Web);
        Web.Receive(new ReadyMessage());
        Web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        Page = new WorkspaceDetailViewModel(
            Hub, H.Details, H.Navigation, H.Folders, H.Terminal, Localizer, H.Time, Panel, null, Conversations, H.Notifications, H.Motion,
            Archive, new RecordingFileOpener(), Links, Reviews, Agents, Stops, desk: Desk, clipboard: Clipboard, right: Right) { IsShown = true };
    }

    public DetailHarness H { get; } = new();

    public ForgeHub Hub => H.Hub;

    public DateTimeOffset Time => H.Time.GetUtcNow();

    public Localizer Localizer { get; }

    public FakeFileSystem Files { get; } = new();

    public AnsweringAgents Agents { get; }

    public QuestionDesk Desk { get; }

    public FakeConversations Conversations { get; } = new();

    public FakeLinkOpener Links { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeReviewStore Reviews { get; } = new();

    public FakeReviewStopStore Stops { get; } = new();

    public FakeArchiveReader Archive { get; } = new();

    public FakeWebBridge Web { get; } = new();

    public ChatPanelViewModel Panel { get; }

    /// <summary>What stands beside the workspace list.</summary>
    public RightSide Right { get; } = new();

    public WorkspaceDetailViewModel Page { get; }

    /// <summary>Runs a test on the thread of the views, with the page opened after <paramref name="before"/> and drawn.</summary>
    public static void Run(Func<OneCardBench> create, Action<OneCardBench>? before, Action<OneCardBench> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = create();
        before?.Invoke(bench);
        bench.Page.Open("w1");
        bench.Draw();
        test(bench);
    });

    /// <summary>Draws the page; past the half second in which a card that has just come takes no press.</summary>
    public void Draw()
    {
        _host = new ViewHost(new WorkspaceDetailView { DataContext = Page });
        Pass(0.5);
    }

    public void Read(ReqView req, VerifyList? verify = null) => H.Read("w1", req, verify ?? Verify());

    // ---------- the agent ----------

    /// <summary>The agent works: the developer's message started a turn.</summary>
    public void Work() => Hub.Apply(new MessageSent(S, "go", Time));

    public void Chat(ChatEvent e)
    {
        Hub.Apply(new ChatEventReceived(e, Time));
        ViewHost.Drain();
    }

    public void Say(string text) => Chat(new AssistantText(S, text));

    public void EndTurn(bool interrupted = false) =>
        Chat(new TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m) { Interrupted = interrupted });

    public void UseTool(string id) => Chat(new ToolCalled(S, id, "Read", JsonSerializer.SerializeToElement(new { file_path = "a.txt" })));

    public void Ask(string requestId, params AskedQuestion[] questions)
    {
        var ask = DecisionBench.AskOf(requestId, questions);
        Ask(ask with { SessionId = S });
    }

    public void Ask(PermissionAsked ask)
    {
        Hub.Apply(new PermissionRequested(ask, Time));
        Pass(0.5);
    }

    public void AskCommand(string requestId, PermissionRisk risk = PermissionRisk.Normal) =>
        Ask(new PermissionAsked(S, requestId, "Bash", "tool-" + requestId, JsonSerializer.SerializeToElement(new { command = "dotnet build" }), risk, [], null));

    public void Withdraw(string requestId)
    {
        Hub.Apply(new PermissionResolved(requestId, Time));
        ViewHost.Drain();
    }

    /// <summary>The lead waits at these review stops from now on.</summary>
    public void StopAt(params ReviewStop[] stops)
    {
        Stops.Write(Ws("w1").Path, stops);
        Hub.Apply(new ReviewStopsRead("w1", Stops.ReadStops(Ws("w1").Path), Stops.ReadAnswers(Ws("w1").Path), Time));
        ViewHost.Drain();
    }

    public void Pass(double seconds)
    {
        H.Time.Advance(TimeSpan.FromSeconds(seconds));
        ViewHost.Drain();
    }

    // ---------- the view ----------

    private ViewHost Host => _host ?? throw new InvalidOperationException("The page is not drawn.");

    public bool Shows(string id) => Host.Shows(id);

    public FrameworkElement this[string id] => Host[id];

    /// <summary>True when the element shows inside the card.</summary>
    public bool IsInCard(string id) => Shows(id) && Shows("DetailWaitCard") && this["DetailWaitCard"].IsAncestorOf(this[id]);

    public void Select(DetailTab tab)
    {
        Page.SelectedTab = tab;
        ViewHost.Drain();
    }

    /// <summary>Clicks an enabled button, option or tab.</summary>
    public void Click(string id)
    {
        var button = Assert.IsType<ButtonBase>(this[id], exactMatch: false);
        Assert.True(button.IsEnabled, id + " is disabled.");
        typeof(ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);
        ViewHost.Drain();
    }

    public bool IsPicked(string id) => Assert.IsType<ToggleButton>(this[id], exactMatch: false).IsChecked == true;

    public double Top(string id) => this[id].TransformToAncestor(Host.View).Transform(new Point(0, 0)).Y;

    public string Text(string id) => TextOf(this[id]);

    /// <summary>Every text that shows in the page.</summary>
    public string AllText()
    {
        Host.View.UpdateLayout();
        return TextOf(Host.View);
    }

    /// <summary>The visible texts of an element, a line each.</summary>
    public static string TextOf(DependencyObject root) => string.Join('\n', Shown(root).Select(OwnText).Where(t => !string.IsNullOrEmpty(t)));

    public static IEnumerable<DependencyObject> Shown(DependencyObject root)
    {
        if (root is UIElement { Visibility: not Visibility.Visible })
        {
            yield break;
        }

        yield return root;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (var below in Shown(VisualTreeHelper.GetChild(root, i)))
            {
                yield return below;
            }
        }
    }

    private static string? OwnText(DependencyObject element) => element switch
    {
        TextBlock block => new TextRange(block.ContentStart, block.ContentEnd).Text,
        AccessText access => access.Text,
        TextBox box => box.Text,
        _ => null,
    };

    /// <summary>What the chat page shows of a prompt now.</summary>
    public EntryView ChatEntry(string requestId) => Web.Posted
        .SelectMany(m => m switch
        {
            ConversationMessage c => c.Entries,
            EntryMessage e => [e.Entry],
            _ => [],
        })
        .Last(e => e.Ask?.RequestId == requestId || e.Permission?.RequestId == requestId);

    public void Dispose()
    {
        _host?.Dispose();
        _theme.Dispose();
    }
}
