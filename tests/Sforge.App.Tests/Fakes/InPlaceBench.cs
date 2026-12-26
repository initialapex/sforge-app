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
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// The pages of the window over a <see cref="OneListHarness"/>, drawn as the shell shows them: a page gets a new view each
/// time it is navigated to. The group is app (current), tools and docs.
/// </summary>
public sealed class InPlaceBench : IDisposable
{
    private readonly ViewHost _host;

    private InPlaceBench(int height)
    {
        // As the window does, the root takes the focus of an element that goes.
        var page = new ContentControl { IsTabStop = false };
        page.SetBinding(ContentControl.ContentProperty, new Binding(nameof(MainViewModel.OtherPage)) { Source = H.Shell });
        _host = new ViewHost(page, height: height);
    }

    public OneListHarness H { get; } = new(isInPlace: true);

    public ForgeHub Hub => H.Hub;

    /// <summary>The ids of the rows of 總覽 from top to bottom.</summary>
    public string[] Rows => [.. H.Overview.Workspaces.Select(r => r.AutomationId)];

    /// <summary>The same, only of those that wait.</summary>
    public string[] Waiting => [.. H.Overview.Workspaces.Where(r => r.IsWaiting).Select(r => r.AutomationId)];

    /// <summary>Runs a test on the thread of the views, with 總覽 of the group shown after <paramref name="before"/>.</summary>
    public static void Run(Action<InPlaceBench> before, Action<InPlaceBench> test, int height = 900) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new InPlaceBench(height);
        b.Wait(b.H.OpenGroupAsync());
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

    public void ShowOverview()
    {
        H.Shell.ShowOverview();
        ViewHost.Drain();
    }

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

    /// <summary>"OverviewWorkspace-x" with another part of the row for "Workspace", such as Card.</summary>
    public static string Part(string row, string part) => row.Replace("OverviewWorkspace-", $"Overview{part}-", StringComparison.Ordinal);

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

    /// <summary>The element of this id inside another one; the test fails when either does not show.</summary>
    public FrameworkElement In(string container, string id)
    {
        var (outer, inner) = (this[container], this[id]);
        Assert.True(outer.IsAncestorOf(inner), $"{id} is not in {container}.");
        return inner;
    }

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

    /// <summary>The pointer and the focus leave the lists.</summary>
    public void LeaveList()
    {
        Keyboard.ClearFocus();
        ViewHost.Drain();
    }

    public void Dispose()
    {
        _host.Dispose();
        H.Dispose();
    }
}
