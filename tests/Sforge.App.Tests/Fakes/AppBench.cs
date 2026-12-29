using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Issues;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Review;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Views;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Web;

namespace Sforge.App.Tests.Fakes;

/// <summary>One workspace as a repository of the bench holds it.</summary>
public sealed record BenchWork(string Id, string Phase = "implement")
{
    public bool IsMerged { get; init; }

    public DateTimeOffset? At { get; init; }

    /// <summary>The sessions that sforge list names; null for a CLI that names none.</summary>
    public IReadOnlyList<ListedSession>? Sessions { get; init; }

    /// <summary>The acceptance cases of its spec, as (id, level).</summary>
    public IReadOnlyList<(string Id, string Level)> Cases { get; init; } = [];

    /// <summary>What sforge verify list says about them; null before anything was verified.</summary>
    public VerifyList? Verify { get; init; }

    /// <summary>The run command of the project; null for none.</summary>
    public string? RunCommand { get; init; }
}

/// <summary>
/// The real main window over everything the app is made of; only what is outside the app is a fake: sforge, claude, git, the
/// tracker, the browser and Windows. The tests find what shows by its AutomationId and use it as the developer does, so they
/// do not know how the screens are built. The group is <see cref="A"/> (current at first), <see cref="B"/> and <see cref="C"/>.
/// </summary>
public sealed class AppBench : IDisposable
{
    public const string A = @"C:\work\app";
    public const string B = @"C:\work\tools";
    public const string C = @"C:\work\docs";
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-bench-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<BridgedWebView, FakeWebBridge> _pages = [];
    private readonly Dictionary<string, BenchWork[]> _works = new(StringComparer.OrdinalIgnoreCase);
    private readonly Checks _checks = new();
    private readonly IHost _host;
    private readonly MainWindow _window;
    private readonly AppWindowViewModel _app;

    private AppBench(string? broken, string? settings = null)
    {
        if (settings is not null)
        {
            Directory.CreateDirectory(_data);
            File.WriteAllText(SettingsPath, settings);
        }

        _checks.Broken = broken;
        foreach (var folder in (string[])[A, B, C])
        {
            Files.Directories.Add(folder);
            Files.Directories.Add(folder + @"\.git");
            Files.Files[folder + @"\.sforge.json"] = "{}";
        }

        Closer.OnClosed = (repository, id) =>
        {
            var folder = repository ?? Hub.State.RepositoryPath!;
            Put(folder, [.. _works[folder].Where(w => w.Id != id)]);
        };
        BridgedWebView.PageForTests = PageOf;
        _host = App.BuildHost(new AppOptions(_data, AppLocale.TraditionalChinese), Dispatcher.CurrentDispatcher, Replace);
        var services = _host.Services;
        services.GetRequiredService<QuestionDesk>();
        services.GetRequiredService<ThemeService>().Start();
        services.GetRequiredService<IGroupStore>().Save(Group);
        _window = services.GetRequiredService<MainWindow>();
        _app = services.GetRequiredService<AppWindowViewModel>();
        _window.DataContext = _app;
        services.GetRequiredService<WaitingNotices>().Start();

        // Outside every screen, and it leaves the developer's own window active.
        _window.WindowStartupLocation = WindowStartupLocation.Manual;
        (_window.Left, _window.Top) = (-20000, -20000);
        (_window.ShowActivated, _window.ShowInTaskbar) = (false, false);
        _window.Show();
        ViewHost.Drain();
    }

    public static RepositoryGroup Group { get; } = new("g1", "sforge", [A, B, C]);

    public ForgeHub Hub { get; } = new(null);

    public FakeTimeProvider Time { get; } = new(Now);

    public FakeFileSystem Files { get; } = new();

    public FakeGroupIssues Issues { get; } = new();

    public RepositoryArchives Archives { get; } = new();

    public RecordingCloser Closer { get; } = new();

    public FakeLinkOpener Links { get; } = new();

    public FakeWindowsNotices Windows { get; } = new();

    /// <summary>What Ctrl+V finds.</summary>
    public FakeClipboardReader Pasting { get; } = new();

    /// <summary>The files that @ finds.</summary>
    public FakeMentionFiles Mentions { get; } = new();

    public List<HeldClaude> Claudes { get; } = [];

    /// <summary>When set, a claude that starts from now on fails with it.</summary>
    public Exception? StartError { get; set; }

    /// <summary>What Claude Code's files hold of the sessions that the app did not start.</summary>
    public FakeTranscriptReader Transcripts { get; } = new();

    /// <summary>The output files of background commands.</summary>
    public FakeCommandOutput Outputs { get; } = new();

    /// <summary>What <c>claude stop</c> does.</summary>
    public FakeRoleStopper Roles { get; } = new();

    /// <summary>What was started with a run command.</summary>
    public FakeProgramLauncher Programs { get; } = new();

    /// <summary>Windows' animation effects.</summary>
    public FakeMotionPreference Motion { get; } = new() { AnimationsEnabled = SystemParameters.ClientAreaAnimation };

    /// <summary>What the figures of the stage show.</summary>
    public IReadOnlyList<StageFigureViewModel> Figures => _host.Services.GetRequiredService<StageViewModel>().Figures;

    /// <summary>How often the figures were drawn.</summary>
    public int Frames => _host.Services.GetRequiredService<StageClock>().Frames;

    /// <summary>What the app keeps in its settings.json; null while there is none.</summary>
    public string? Settings => File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath) : null;

    private string SettingsPath => Path.Combine(_data, "settings.json");

    /// <summary>The answers that reached an agent.</summary>
    public List<string> Answered { get; } = [];

    /// <summary>The repository of the title bar.</summary>
    public string Repository => TextOf(this["TopBarRepoName"]);

    /// <summary>Runs a test in the group, where it opens, once <paramref name="before"/> has said what the repositories hold.</summary>
    /// <param name="broken">The repository whose environment check finds something to fix.</param>
    public static void InGroup(Action<AppBench> before, Action<AppBench> test, string? broken = null) => Run(before, b => b._app.OpenGroupAsync(Group), test, broken);

    /// <summary>The same with <see cref="A"/> open on its own.</summary>
    /// <param name="settings">The settings.json that an earlier run of the app left.</param>
    public static void Alone(Action<AppBench> before, Action<AppBench> test, string? settings = null) => Run(before, b => b._app.OpenFolderAsync(A), test, null, settings);

    private static void Run(Action<AppBench> before, Func<AppBench, Task> open, Action<AppBench> test, string? broken = null, string? settings = null) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new AppBench(broken, settings);
        var opened = open(b);
        Until(() => opened.IsCompleted, "The opening");
        opened.GetAwaiter().GetResult();
        foreach (var repository in Group.Folders.Where(f => b.Hub.State.In(f) is not null))
        {
            b.Put(repository);
        }

        before(b);
        ViewHost.Drain();
        test(b);
    });

    // ---------- what the repositories hold ----------

    /// <summary>The environment check finds no Claude Code any more.</summary>
    public void LoseClaude()
    {
        _host.Services.GetRequiredService<ClaudeAvailability>().Set(null);
        ViewHost.Drain();
    }

    /// <summary>The repository was read: it holds these workspaces.</summary>
    public void Put(string repository, params BenchWork[] works)
    {
        _works[repository] = works;
        WorkspaceInfo[] list = [.. works.Select(w => new WorkspaceInfo(
            w.Id, TitleOf(repository, w.Id), "feat", w.Phase, "feat/" + w.Id, repository + @"\.claude\worktrees\" + w.Id, AgentActivity.Idle, w.At)
        {
            Sessions = w.Sessions is { } sessions ? new ListedSessions(sessions) : null,
        })];
        var details = works.Select(w => new WorkspaceDetail(
            w.Id,
            new ReqView("req.md", new Dictionary<string, string> { ["base"] = "develop" }, GoalOf(repository, w.Id), [], [.. w.Cases.Select(c => new CaseView(c.Id, c.Level, null, null, [], null, new Dictionary<string, string>()))], [], new ProgressView([], null, 0, 0)),
            w.Verify,
            Now,
            null) { RunCommand = w.RunCommand }).ToList();
        string[] merged = [.. works.Where(w => w.IsMerged).Select(w => w.Id)];
        if (RepositoryPaths.Same(repository, Hub.State.RepositoryPath))
        {
            Hub.Apply(new WorkspacesListed(list, Time.GetUtcNow()));
            foreach (var detail in details)
            {
                Hub.Apply(new DetailsRead(detail.WorkspaceId, detail.Req, detail.Verify, Now) { RunCommand = detail.RunCommand });
            }

            Hub.Apply(new MergesChecked(merged, Now));
        }
        else
        {
            Hub.Apply(new RepositoryRead(repository, list, true, Now, null, details.ToDictionary(d => d.WorkspaceId), merged, Now));
        }

        ViewHost.Drain();
    }

    public static string TitleOf(string repository, string id) => $"Title of {Path.GetFileName(repository)} {id}";

    /// <summary>The goal that the content of the workspace shows.</summary>
    public static string GoalOf(string repository, string id) => $"Goal of {Path.GetFileName(repository)} {id}";

    /// <summary>The first message in the conversation of the workspace.</summary>
    public static string TalkOf(string repository, string id) => $"Talk of {Path.GetFileName(repository)} {id}";

    /// <summary>The app's agent of the workspace works, with a conversation that names it.</summary>
    public Guid Agent(string repository, string id)
    {
        var session = Guid.NewGuid();
        Hub.Apply(new AgentSessionOpened(session, id, id + "-lead", Time.GetUtcNow()) { Repository = repository });
        Hub.Apply(new MessageSent(session, TalkOf(repository, id), Time.GetUtcNow()));
        ViewHost.Drain();
        return session;
    }

    /// <summary>A chat without a workspace works.</summary>
    public Guid Chat(string repository, string text)
    {
        var session = Guid.NewGuid();
        Hub.Apply(new AgentSessionOpened(session, null, "chat", Time.GetUtcNow()) { Repository = repository, IsChat = true, WorkingDirectory = repository });
        Hub.Apply(new MessageSent(session, text, Time.GetUtcNow()));
        ViewHost.Drain();
        return session;
    }

    /// <summary>The agent asks a question; every question begins a minute after the one before.</summary>
    public void Ask(Guid session, string requestId, string question = "Which name?")
    {
        Time.Advance(TimeSpan.FromMinutes(1));
        var ask = DecisionBench.AskOf(requestId, new AskedQuestion("Name", question, new("first"), new("second"))) with { SessionId = session };
        Hub.Apply(new PermissionRequested(ask, Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>The workspace's agent works and asks a question.</summary>
    public Guid AskIn(string repository, string id, string requestId, string question = "Which name?")
    {
        var session = Agent(repository, id);
        Ask(session, requestId, question);
        return session;
    }

    /// <summary>The agent says something and its turn ends without a question.</summary>
    public void EndTurn(Guid session, string text = "ok")
    {
        Hub.Apply(new ChatEventReceived(new AssistantText(session, text), Time.GetUtcNow()));
        Hub.Apply(new ChatEventReceived(new TurnCompleted(session, "success", false, text, 0.1m, 0.1m), Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>The new task's agent entered the worktree of a workspace that the list has since then.</summary>
    public void Link(string repository, Guid session, string id)
    {
        Put(repository, [.. _works[repository], new BenchWork(id)]);
        Hub.Apply(new ChatEventReceived(new WorktreeEntered(session, repository + @"\.claude\worktrees\" + id), Time.GetUtcNow()));
        ViewHost.Drain();
    }

    public void Pass(TimeSpan time)
    {
        Time.Advance(time);
        ViewHost.Drain();
    }

    // ---------- what shows ----------

    public FrameworkElement this[string id] => Find(id) ?? throw new Xunit.Sdk.XunitException(id + " is not shown.");

    public bool Shows(string id) => Find(id) is not null;

    /// <summary>Waits until the element shows; the test fails with its id when it never does.</summary>
    public FrameworkElement WaitFor(string id)
    {
        var limit = Environment.TickCount64 + 3000;
        while (Find(id) is null && Environment.TickCount64 < limit)
        {
            ViewHost.Drain();
        }

        ViewHost.Drain();
        return this[id];
    }

    /// <summary>The ids that show and begin with <paramref name="prefix"/>, from top to bottom.</summary>
    public string[] Ids(string prefix)
    {
        _window.UpdateLayout();
        return [.. Shown(_window).OfType<FrameworkElement>()
            .Where(e => AutomationProperties.GetAutomationId(e).StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(Top)
            .Select(AutomationProperties.GetAutomationId)
            .Distinct()];
    }

    public string Text(string id) => TextOf(this[id]);

    /// <summary>What a screen reader calls the element.</summary>
    public string NameOf(string id) => AutomationProperties.GetName(this[id]);

    /// <summary>What the text box holds.</summary>
    public string Typed(string id) => Assert.IsType<TextBox>(this[id]).Text;

    /// <summary>The rows of the workspace list from top to bottom: workspaces, new tasks, and chats without a workspace.</summary>
    public string[] Rows => [.. Ids(string.Empty).Where(id => id.StartsWith("WorkspaceRow-", StringComparison.Ordinal)
        || id.StartsWith("PendingRow-", StringComparison.Ordinal) || id.StartsWith("WorkspaceChatRow-", StringComparison.Ordinal))];

    /// <summary>The ids of what shows inside the element, without its own.</summary>
    public string[] IdsIn(string container)
    {
        var outer = this[container];
        return [.. Shown(outer).Where(e => e != outer).Select(AutomationProperties.GetAutomationId).Where(id => id.Length > 0)];
    }

    /// <summary>The tooltips of the element, of what is in it, and of the list item around it.</summary>
    public string ToolTips(string id) => string.Join('\n', Shown(ItemOf(this[id]) ?? this[id]).OfType<FrameworkElement>()
        .Select(e => (e.ToolTip as ToolTip)?.Content ?? e.ToolTip).OfType<string>());

    /// <summary>Where the element stands in the window.</summary>
    public Rect Place(string id) => this[id].TransformToAncestor(_window).TransformBounds(new Rect(this[id].RenderSize));

    public double WindowWidth => ((FrameworkElement)_window.Content).ActualWidth;

    /// <summary>True when something in the window scrolls sideways.</summary>
    public bool ScrollsSideways => Shown(_window).OfType<ScrollViewer>().Any(s => s.ComputedHorizontalScrollBarVisibility == Visibility.Visible);

    /// <summary>Everything that shows in the window, a line each.</summary>
    public string AllText => TextOf(_window);

    public static string TextOf(DependencyObject root) => string.Join('\n', Shown(root).Select(e => e switch
    {
        TextBlock block => new TextRange(block.ContentStart, block.ContentEnd).Text,
        TextBox box => box.Text,
        _ => string.Empty,
    }).Where(t => t.Length > 0));

    public double Top(FrameworkElement element) => element.TransformToAncestor(_window).Transform(default).Y;

    /// <summary>True for the selected item of a list or of the rail; the element is the item, or stands in it.</summary>
    public bool IsSelected(string id)
    {
        for (DependencyObject? e = this[id]; e is not null; e = VisualTreeHelper.GetParent(e))
        {
            switch (e)
            {
                case ListBoxItem or TabItem:
                    return Selector.GetIsSelected(e);
                case ToggleButton toggle:
                    return toggle.IsChecked == true;
            }
        }

        throw new Xunit.Sdk.XunitException(id + " is no item that can be selected.");
    }

    /// <summary>The element of this id inside another one.</summary>
    public FrameworkElement In(string container, string id)
    {
        var (outer, inner) = (this[container], this[id]);
        Assert.True(outer.IsAncestorOf(inner), $"{id} is not in {container}.");
        return inner;
    }

    /// <summary>The first scroll viewer of the element.</summary>
    public ScrollViewer ScrollerOf(string id) => Shown(this[id]).OfType<ScrollViewer>().First();

    /// <summary>The menu of the repository button, open; its items are found in it by their ids.</summary>
    public string RepoMenu
    {
        get
        {
            Click("TopBarRepoButton");
            var menu = Assert.IsType<Button>(this["TopBarRepoButton"], exactMatch: false).ContextMenu;
            menu.UpdateLayout();
            ViewHost.Drain();
            var text = string.Join('\n', Shown(menu).OfType<FrameworkElement>()
                .Where(e => AutomationProperties.GetAutomationId(e).Length > 0)
                .Select(e => $"{AutomationProperties.GetAutomationId(e)}: {AutomationProperties.GetName(e)}"));
            menu.IsOpen = false;
            ViewHost.Drain();
            return text;
        }
    }

    public void Resize(double width, double height = 800)
    {
        _window.MinHeight = Math.Min(_window.MinHeight, height);
        (_window.Width, _window.Height) = (width, height);
        ViewHost.Drain();
    }

    /// <summary>The height of the window that the right side has, from its header down.</summary>
    public double RightHeight => ((FrameworkElement)_window.Content).ActualHeight - Place("DetailHeader").Top;

    /// <summary>Makes the window so high that the right side has this height.</summary>
    public void ResizeRight(double height, double width = 1280)
    {
        Resize(width);
        Resize(width, 800 + height - RightHeight);
        Assert.Equal(height, RightHeight, 1.0);
    }

    public void Minimize(bool isMinimized)
    {
        _window.WindowState = isMinimized ? WindowState.Minimized : WindowState.Normal;
        ViewHost.Drain();
    }

    // ---------- the conversation ----------

    /// <summary>What the chat on the right of the workspaces page shows; the test fails when no chat is there.</summary>
    public ShownChat RightChat => ChatIn("ChatWebView");

    /// <summary>Everything that the page on the right was sent, in order.</summary>
    public IReadOnlyList<BridgeMessage> RightPosted => _pages[Assert.IsType<BridgedWebView>(this["ChatWebView"])].Posted;

    /// <summary>What the 對話 page shows.</summary>
    public ShownChat ChatsPage => ChatIn("ChatPageWebView");

    /// <summary>How many web pages were loaded in this run.</summary>
    public int PagesLoaded { get; private set; }

    /// <summary>The page on the right sends the app a message.</summary>
    public void FromRightChat(BridgeMessage message)
    {
        _pages[Assert.IsType<BridgedWebView>(this["ChatWebView"])].Receive(message);
        ViewHost.Drain();
    }

    /// <summary>Waits until the chat on the right shows the text.</summary>
    public void WaitForRightChat(string text)
    {
        WaitFor("ChatWebView");
        Until(() => RightChat.Text.Contains(text, StringComparison.Ordinal), $"The chat with '{text}' on the right");
    }

    // ---------- the developer ----------

    /// <summary>
    /// Clicks the middle of the element. What lies there takes the click, so an element that is covered by another, or cut
    /// off, is not pressed.
    /// </summary>
    public void Click(string id)
    {
        var element = this[id];
        element.BringIntoView();
        ViewHost.Drain();
        var root = RootOf(element);
        var point = element.TransformToAncestor(root).Transform(new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        var hit = root.InputHitTest(point) as DependencyObject;
        Assert.True(hit is not null, id + " cannot be clicked: nothing takes a click there.");
        for (var e = hit; e is not null and not Window; e = ParentOf(e))
        {
            if (e is not ButtonBase button)
            {
                continue;
            }

            Assert.True(button.IsEnabled, id + " is disabled.");
            if (button.Focusable)
            {
                button.Focus();
            }

            typeof(ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);
            ViewHost.Drain();
            return;
        }

        foreach (var route in (RoutedEvent[])[Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent, Mouse.PreviewMouseUpEvent, Mouse.MouseUpEvent])
        {
            ((IInputElement)hit).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = route });
        }

        Mouse.Capture(null);
        ViewHost.Drain();
    }

    public bool IsEnabled(string id) => this[id].IsEnabled;

    public void Type(string id, string text)
    {
        Assert.IsType<TextBox>(this[id]).Text = text;
        ViewHost.Drain();
    }

    /// <summary>Picks the entry of a combo box that shows this text.</summary>
    public void Pick(string id, string text)
    {
        var box = Assert.IsType<ComboBox>(this[id], exactMatch: false);
        for (var i = 0; i < box.Items.Count; i++)
        {
            box.SelectedIndex = i;
            ViewHost.Drain();
            if (TextOf(box).Contains(text, StringComparison.Ordinal))
            {
                return;
            }
        }

        throw new Xunit.Sdk.XunitException($"{id} has no '{text}'.");
    }

    public void Focus(string id)
    {
        Assert.True(this[id].Focus(), id + " takes no focus.");
        ViewHost.Drain();
    }

    /// <summary>Puts the focus on the row in the list, as the arrows do.</summary>
    public void FocusRow(string id)
    {
        var item = ItemOf(this[id]) ?? throw new Xunit.Sdk.XunitException(id + " is in no list.");
        Assert.True(item.Focus(), id + " takes no focus.");
        ViewHost.Drain();
    }

    /// <summary>The row that has the focus, itself or something in it; null when none has.</summary>
    public string? FocusedRow => Rows.FirstOrDefault(id => ItemOf(this[id]) is { IsKeyboardFocusWithin: true });

    /// <summary>Scrolls the list until the element shows in it.</summary>
    public void Reveal(string list, string id)
    {
        var scroller = ScrollerOf(list);
        for (var at = 0.0; !Shows(id) && at <= scroller.ScrollableHeight; at += scroller.ViewportHeight / 2)
        {
            scroller.ScrollToVerticalOffset(at);
            ViewHost.Drain();
        }

        this[id].BringIntoView();
        ViewHost.Drain();
    }

    /// <summary>The id of what has the keyboard focus, or of the nearest element around it that has one.</summary>
    public static string? Focused
    {
        get
        {
            FocusKeeper.GiveBack();
            for (var e = Keyboard.FocusedElement as DependencyObject; e is not null; e = ParentOf(e))
            {
                if (AutomationProperties.GetAutomationId(e) is { Length: > 0 } id)
                {
                    return id;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Presses a shortcut: the first key binding from the focused element up to the window takes it, as in WPF. The gestures
    /// themselves ask the real keyboard for Ctrl and Alt, so a test cannot send those keys.
    /// </summary>
    public void Shortcut(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        FocusKeeper.GiveBack();
        var focused = Keyboard.FocusedElement as DependencyObject;
        for (var e = focused is not null && Window.GetWindow(focused) == _window ? focused : _window; e is not null; e = ParentOf(e))
        {
            if (e is UIElement element
                && element.InputBindings.OfType<KeyBinding>().FirstOrDefault(k => k.Key == key && k.Modifiers == modifiers) is { Command: { } command } binding)
            {
                if (command.CanExecute(binding.CommandParameter))
                {
                    command.Execute(binding.CommandParameter);
                }

                ViewHost.Drain();
                return;
            }
        }

        if (focused is not null)
        {
            ViewHost.Press(key, modifiers);
        }
    }

    /// <summary>Lets the window work until <paramref name="isDone"/>; the test fails when it never is.</summary>
    public static void Until(Func<bool> isDone, string what)
    {
        var limit = Environment.TickCount64 + 3000;
        while (!isDone())
        {
            Assert.True(Environment.TickCount64 < limit, what + " did not happen.");
            ViewHost.Drain();
        }

        ViewHost.Drain();
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A folder that stays in the temp folder fails no test.")]
    public void Dispose()
    {
        BridgedWebView.PageForTests = null;

        // With its DataContext the window hides to the tray instead of closing.
        _window.DataContext = null;
        _window.Close();
        _host.Dispose();
        ViewHost.Drain();
        try
        {
            Directory.Delete(_data, recursive: true);
        }
        catch (Exception)
        {
        }
    }

    // ---------- inside ----------

    private FrameworkElement? Find(string id)
    {
        _window.UpdateLayout();
        return Shown(_window).OfType<FrameworkElement>().FirstOrDefault(e => AutomationProperties.GetAutomationId(e) == id);
    }

    // The window, or the popup that the element stands in.
    private UIElement RootOf(DependencyObject element)
    {
        var root = element;
        while (VisualTreeHelper.GetParent(root) is { } parent)
        {
            root = parent;
        }

        return root as UIElement ?? _window;
    }

    private static IEnumerable<DependencyObject> Shown(DependencyObject root)
    {
        if (root is UIElement { IsVisible: false })
        {
            yield break;
        }

        yield return root;
        if (root is Popup { IsOpen: true, Child: { } child })
        {
            foreach (var below in Shown(child))
            {
                yield return below;
            }
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (var below in Shown(VisualTreeHelper.GetChild(root, i)))
            {
                yield return below;
            }
        }
    }

    private static DependencyObject? ParentOf(DependencyObject element) =>
        element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

    private static ListBoxItem? ItemOf(DependencyObject? element)
    {
        while (element is not null and not ListBoxItem)
        {
            element = ParentOf(element);
        }

        return element as ListBoxItem;
    }

    private ShownChat ChatIn(string id)
    {
        var posted = _pages[Assert.IsType<BridgedWebView>(this[id])].Posted;
        var at = posted.FindLastIndex(m => m is ConversationMessage);
        var entries = new Dictionary<int, EntryView>();
        if (at >= 0)
        {
            foreach (var entry in ((ConversationMessage)posted[at]).Entries.Concat(posted.Skip(at).OfType<EntryMessage>().Select(m => m.Entry)))
            {
                entries[entry.Id] = entry;
            }
        }

        var header = posted.Select(m => m switch
        {
            ConversationMessage c => c.Header,
            HeaderMessage h => h.Header,
            _ => null,
        }).LastOrDefault(h => h is not null);
        return new ShownChat(header, [.. entries.OrderBy(e => e.Key).Select(e => e.Value)]);
    }

    // The page answers the bridge a moment after it was attached, as a browser does.
    private FakeWebBridge PageOf(BridgedWebView view)
    {
        var page = new FakeWebBridge();
        _pages[view] = page;
        PagesLoaded++;
        view.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            page.Receive(new ReadyMessage());
            page.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        });
        return page;
    }

    private void Replace(IServiceCollection services)
    {
        Put<TimeProvider>(Time);
        Put(Hub);
        Put<IFileSystem>(Files);
        Put<IProcessRunner>(new HeldRunner());
        Put<ITranscriptReader>(Transcripts);
        Put<ICommandOutputReader>(Outputs);
        Put<IRoleStopper>(Roles);
        Put<IMotionPreference>(Motion);
        Put<ISforgeService>(_checks);
        Put<IWorkspaceSource>(new OpeningSource(Hub));
        Put<IWorkspaceDetailSource>(new FakeWorkspaceDetailSource());
        Put<IMergeSource>(new FakeMergeSource());
        Put<IReferenceCopies>(new NoReferenceCopies());
        Put<Func<string, IRepositoryFeed>>(_ => new SilentFeed());
        Put<IGroupIssues>(Issues);
        Put<IIssueSource>(new CurrentIssues(Issues));
        Put<IArchiveReader>(Archives);
        Put<IWorkspaceCloser>(Closer);
        Put<IWorkspaceAbandoner>(new FakeWorkspaceAbandoner());
        Put<ICheckRecorder>(new FakeCheckRecorder());
        Put<ICheckHandoffStore>(new FakeCheckHandoffStore());
        Put<ICheckEvidence>(new FakeCheckEvidence());
        Put<IReviewStore>(new FakeReviewStore());
        Put<IReviewStopStore>(new FakeReviewStopStore());
        Put<IClaudeTranscripts>(new FakeClaudeTranscripts());
        Put<IWindowsThemeSource>(new FakeWindowsThemeSource(appsUseLightTheme: true));
        Put<IThemeApplier>(new NullThemeApplier());
        Put<ILinkOpener>(Links);
        Put<IFileOpener>(new RecordingFileOpener());
        Put<IFolderOpener>(new RecordingFolderOpener());
        Put<IFolderPicker>(new FakeFolderPicker());
        Put<ITerminalLauncher>(new FakeTerminalLauncher());
        Put<IClipboardService>(new FakeClipboard());
        Put<IClipboardReader>(Pasting);
        Put<IMentionFiles>(Mentions);
        Put<ITrayNotices>(new FakeTrayNotices());
        Put<IWindowsNotices>(Windows);
        Put<IWindowForeground>(new FakeForeground());
        Put<IProgramLauncher>(Programs);
        services.Replace(ServiceDescriptor.Singleton(_ => new AgentSessions(
            Hub,
            spec =>
            {
                var claude = new HeldClaude(spec) { StartError = StartError };
                Claudes.Add(claude);
                return claude;
            },
            new Permissions(Answered),
            Time)));

        void Put<T>(T instance)
            where T : class => services.Replace(ServiceDescriptor.Singleton(instance));
    }

    // Finds everything in order, except in the repository a test names.
    private sealed class Checks : ISforgeService
    {
        public string? Broken { get; set; }

        public Task<CheckOutcome> CheckAsync(string folder, CancellationToken cancellationToken = default) =>
            Task.FromResult(Doctor.Outcome(RepositoryPaths.Same(folder, Broken) ? Doctor.Fresh(folder, "sforge setup") : Doctor.AllOk(folder)));

        public Task<FolderBadge> DescribeAsync(string folder, CancellationToken cancellationToken = default) => Task.FromResult(new FolderBadge(false, null));
    }

    // The real source says which repository is open; the test says what it holds.
    private sealed class OpeningSource(ForgeHub hub) : IWorkspaceSource
    {
        public Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default)
        {
            hub.Apply(new RepositoryOpened(repository, Now));
            return Task.CompletedTask;
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    // The current repository's issues are those that the group has of it, whichever way the page reads them.
    private sealed class CurrentIssues(FakeGroupIssues issues) : IIssueSource
    {
        private string _repository = string.Empty;

        public void Use(string repository, string exePath) => _repository = repository;

        public Task<CliResult<IssueList>> ListAsync(bool assignedToMe, CancellationToken cancellationToken = default) =>
            issues.ListAsync(_repository, assignedToMe, cancellationToken);

        public Task<CliResult<IssueDetail>> ShowAsync(int number, CancellationToken cancellationToken = default) =>
            issues.ShowAsync(_repository, number, cancellationToken);

        public Task<CliResult<CreatedIssue>> CreateAsync(string title, string? body, CancellationToken cancellationToken = default) =>
            issues.CreateAsync(_repository, title, body, cancellationToken);
    }

    private sealed class Permissions(List<string> answered) : IPermissionEvents
    {
        public event EventHandler<PermissionAsked>? PermissionAsked
        {
            add { }
            remove { }
        }

        public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn
        {
            add { }
            remove { }
        }

        public bool Answer(string requestId, PermissionAnswer answer)
        {
            answered.Add(requestId);
            return true;
        }
    }
}

/// <summary>The conversation that a web page shows.</summary>
public sealed record ShownChat(HeaderView? Header, IReadOnlyList<EntryView> Entries)
{
    public string Text => string.Join('\n', Entries.Select(e => e.Text));

    /// <summary>The question card of a prompt; null when the conversation has none.</summary>
    public AskView? Ask(string requestId) => Entries.Select(e => e.Ask).LastOrDefault(a => a?.RequestId == requestId);
}
