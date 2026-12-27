using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Views;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// The pages of the window over a <see cref="OneListHarness"/>, drawn as the shell shows them: 工作區 stays and is only hidden,
/// any other page gets a new view each time it is navigated to. The group is app (current), tools and docs.
/// </summary>
public sealed class PagesBench : IDisposable
{
    private readonly ViewHost _host;

    private PagesBench(int height)
    {
        // As the window does, the root takes the focus of an element that goes.
        var page = new ContentControl { IsTabStop = false };
        page.SetBinding(ContentControl.ContentProperty, new Binding(nameof(MainViewModel.OtherPage)) { Source = H.Shell });
        var workspaces = new WorkspacesView();
        workspaces.SetBinding(FrameworkElement.DataContextProperty, new Binding(nameof(MainViewModel.WorkspacesPage)) { Source = H.Shell });
        workspaces.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(MainViewModel.IsWorkspacesPageShown)) { Source = H.Shell, Converter = new BooleanToVisibilityConverter() });
        _host = new ViewHost(new Grid { Children = { page, workspaces } }, height: height);
    }

    public OneListHarness H { get; } = new(hasPages: true);

    public ForgeHub Hub => H.Hub;

    /// <summary>Runs a test on the thread of the views, with the workspaces of the group shown after <paramref name="before"/>.</summary>
    public static void Run(Action<PagesBench> before, Action<PagesBench> test, int height = 900) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new PagesBench(height);
        b.Wait(b.H.OpenGroupAsync());
        b.H.Shell.Show("NavWorkspaces");
        foreach (var repository in (string[])[A, B, C])
        {
            b.H.Put(repository);
        }

        before(b);
        ViewHost.Drain();
        test(b);
    });

    /// <summary>Lets the window work until <paramref name="isDone"/>; the test fails when it never is.</summary>
    public static void Until(Func<bool> isDone, string what)
    {
        var limit = Environment.TickCount64 + 5000;
        while (!isDone())
        {
            Assert.True(Environment.TickCount64 < limit, what + " did not happen.");
            ViewHost.Drain();
        }

        ViewHost.Drain();
    }

    public void Wait(Task task)
    {
        Until(() => task.IsCompleted, "The task's end");
        task.GetAwaiter().GetResult();
    }

    /// <summary>Shows the workspace list.</summary>
    public void ShowList()
    {
        H.Shell.Show("NavWorkspaces");
        ViewHost.Drain();
    }

    /// <summary>Clicks 開啟 of a row, and waits until its content shows beside the list.</summary>
    public void Open(string button)
    {
        Click(button);
        WaitForContent();
    }

    /// <summary>Waits until the content of a workspace shows beside the list.</summary>
    public void WaitForContent() => Until(() => H.Shell.IsWorkspacesPageShown && H.Workspaces.ShowsContent, "The content beside the list");

    /// <summary>The row of a workspace, such as "tools-b1".</summary>
    public WorkspaceRowViewModel Row(string key) => H.Workspaces.Rows().Single(r => r.Key == key);

    /// <summary>The app's agent of a workspace asks these questions, a second after the one before.</summary>
    public Guid Ask(string repository, string workspace, string requestId, params AskedQuestion[] questions)
    {
        var session = SessionOf(repository, workspace);
        Prompt(DecisionBench.AskOf(requestId, questions) with { SessionId = session });
        return session;
    }

    public Guid AskCommand(string repository, string workspace, string requestId, PermissionRisk risk = PermissionRisk.Normal, string command = "dotnet test", params GuardFinding[] findings)
    {
        var session = SessionOf(repository, workspace);
        Prompt(InboxHub.Ask(session, requestId, command, risk, findings));
        return session;
    }

    public void Prompt(PermissionAsked ask)
    {
        // What waits longer stands above, so the order of the calls is that of the rows.
        H.Time.Advance(TimeSpan.FromSeconds(1));
        Hub.Apply(new PermissionRequested(ask, H.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>The agent took its prompt back.</summary>
    public void Withdraw(string requestId)
    {
        Hub.Apply(new PermissionResolved(requestId, H.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    /// <summary>The page's own scroll viewer.</summary>
    public ScrollViewer Scroller => OneCardBench.Shown(_host.View).OfType<ScrollViewer>().First();

    public double Top(string id) => this[id].TransformToAncestor(_host.View).Transform(new Point(0, 0)).Y;

    /// <summary>The app's session of the workspace; it starts when there is none.</summary>
    public Guid SessionOf(string repository, string workspace) =>
        Hub.State.In(repository) is { } state && WorkspaceSessions.Find(state, workspace) is { } session ? session.SessionId : H.Agent(repository, workspace);

    /// <summary>The agent of the workspace says <paramref name="text"/> and stops.</summary>
    public Guid Stop(string repository, string workspace, string text = "Which one do you want?")
    {
        var session = SessionOf(repository, workspace);
        StopSession(session, text);
        return session;
    }

    public void StopSession(Guid session, string text = "Which one do you want?")
    {
        Hub.Apply(new MessageSent(session, "go", H.Time.GetUtcNow()));
        Hub.Apply(new ChatEventReceived(new Sforge.App.Core.Chat.AssistantText(session, text), H.Time.GetUtcNow()));
        Hub.Apply(new ChatEventReceived(new Sforge.App.Core.Chat.TurnCompleted(session, "success", false, text, 0.1m, 0.1m), H.Time.GetUtcNow()));
        ViewHost.Drain();
    }

    public void Pass(double seconds)
    {
        H.Time.Advance(TimeSpan.FromSeconds(seconds));
        ViewHost.Drain();
    }

    public bool Shows(string id) => _host.Shows(id);

    public FrameworkElement this[string id] => _host[id];

    public string Text(string id) => OneCardBench.TextOf(this[id]);

    public void Type(string id, string text)
    {
        Assert.IsType<TextBox>(this[id]).Text = text;
        ViewHost.Drain();
    }

    public string Typed(string id) => Assert.IsType<TextBox>(this[id]).Text;

    public bool IsPicked(string id) => Assert.IsType<ToggleButton>(this[id], exactMatch: false).IsChecked == true;

    /// <summary>Clicks an enabled button, option or row, as the mouse does after the press was let through; the focus goes there.</summary>
    public void Click(string id)
    {
        if (this[id] is WorkListItem row)
        {
            foreach (var route in (RoutedEvent[])[Mouse.MouseDownEvent, Mouse.MouseUpEvent])
            {
                row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = route });
            }

            ViewHost.Drain();
            return;
        }

        var button = Assert.IsType<ButtonBase>(this[id], exactMatch: false);
        Assert.True(button.IsEnabled, id + " is disabled.");
        button.Focus();
        typeof(ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);
        ViewHost.Drain();
    }

    /// <summary>Focuses the element and presses Enter on it.</summary>
    public void Enter(string id)
    {
        Focus(id);
        ViewHost.Press(Key.Enter);
    }

    public void Focus(string id)
    {
        Assert.True(this[id].Focus(), id + " takes no focus.");
        ViewHost.Drain();
    }

    /// <summary>F8 of the window.</summary>
    public void Next()
    {
        H.Window.NextWaitingCommand.Execute(null);
        ViewHost.Drain();
    }

    public void Dispose()
    {
        _host.Dispose();
        H.Dispose();
    }
}
