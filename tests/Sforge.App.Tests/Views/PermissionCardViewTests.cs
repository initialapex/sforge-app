using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.PermissionCardHarness;

namespace Sforge.App.Tests.Views;

/// <summary>A window far off the screen that shows the detail page, so focus, key and mouse events run as in the app.</summary>
internal sealed class ShownPage : IDisposable
{
    private readonly Window _window;

    public ShownPage(WorkspaceDetailViewModel page)
    {
        ViewLoadTests.EnsureAppResources();
        View = new WorkspaceDetailView { DataContext = page };
        _window = new Window
        {
            Content = View, Width = 900, Height = 900, Left = -20000, Top = -20000,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false,
        };
        _window.Show();
        Settle();
    }

    public WorkspaceDetailView View { get; }

    public static void Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ContextIdle, () => { });
        }
    }

    public FrameworkElement Find(string id) => DetailLayout.Element(View, id);

    /// <summary>True when the press was stopped before the element got it.</summary>
    public bool IsStopped(FrameworkElement element, Key? key)
    {
        RoutedEventArgs press = key is { } pressed
            ? new KeyEventArgs(Keyboard.PrimaryDevice, HwndSource.FromVisual(_window)!, 0, pressed) { RoutedEvent = Keyboard.PreviewKeyDownEvent }
            : new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent };
        element.RaiseEvent(press);
        Settle();
        return press.Handled;
    }

    public void Dispose() => _window.Close();
}

/// <summary>Half a second in which a card that came or moved by itself takes no press (arrival-guard, guard-press-hint).</summary>
public sealed class ArrivalGuardTests
{
    private static PermissionAsked Command(string id) => Request(id, "Bash", new { command = "git status " + id }, PermissionRisk.Normal);

    private static PermissionItemViewModel Card(WorkspaceDetailViewModel page, string id) =>
        page.AgentCards.OfType<PermissionItemViewModel>().Single(c => c.RequestId == id);

    [Fact]
    [Trait("AC", "arrival-guard.timing")]
    public void TheClock_HoldsForHalfASecond_AfterEachArrival()
    {
        var time = new FakeTimeProvider(DetailHarness.Now);
        var clock = new ArrivalClock(time);
        Assert.False(clock.IsHolding);

        clock.Arrive();
        time.Advance(TimeSpan.FromMilliseconds(400));
        Assert.True(clock.IsHolding);
        time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.False(clock.IsHolding);

        clock.Arrive();
        Assert.True(clock.IsHolding);
    }

    [Fact]
    [Trait("AC", "arrival-guard.timing")]
    public void ACardThatCameByItself_StopsEveryPress_ThenTakesOne() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        var page = h.Page();
        using var shown = new ShownPage(page);

        h.Ask(Command("p"));
        ShownPage.Settle();
        h.H.Time.Advance(TimeSpan.FromMilliseconds(400));
        var allow = shown.Find("DetailPermissionAllow-p");

        Assert.All(new Key?[] { null, Key.Enter, Key.Space }, key => Assert.True(shown.IsStopped(allow, key), $"{key} was not stopped"));
        Assert.Empty(h.H.Sessions.Answers);
        Assert.Equal("這張卡剛出現，剛才那一下沒有算。請再按一次。", Card(page, "p").HintText);
        Assert.Equal(Card(page, "p").HintText, Assert.IsType<TextBlock>(shown.Find("DetailPermissionHint-p")).Text);

        h.H.Time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.False(shown.IsStopped(allow, null));
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(allow).GetPattern(PatternInterface.Invoke)).Invoke();
        ShownPage.Settle();
        Assert.Equal([("p", PermissionAnswer.AllowOnce)], h.H.Sessions.Answers);
    });

    [Fact]
    [Trait("AC", "arrival-guard.timing")]
    public void ACardThatMovesUp_IsHeldAgain() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(Command("p"));
        h.Ask(Command("q"));
        var page = h.Page();
        using var shown = new ShownPage(page);
        Assert.False(Card(page, "q").Arrival.IsHolding);

        h.H.Hub.Apply(new PermissionResolved("p", DetailHarness.Now) { Answer = PermissionAnswer.AllowOnce });
        ShownPage.Settle();

        Assert.True(shown.IsStopped(shown.Find("DetailPermissionAllow-q"), null));
        h.H.Time.Advance(ArrivalClock.HoldTime);
        Assert.False(shown.IsStopped(shown.Find("DetailPermissionAllow-q"), null));
    });

    [Fact]
    [Trait("AC", "arrival-guard.timing")]
    public void ACardThatWasThereWhenThePageOpened_TakesAPressAtOnce() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(Command("p"));
        var page = h.Page();
        using var shown = new ShownPage(page);

        Assert.False(Card(page, "p").Arrival.IsHolding);
        Assert.False(shown.IsStopped(shown.Find("DetailPermissionAllow-p"), Key.Enter));
    });
}

/// <summary>A long command or change folds, and nothing of it is lost (content-layout).</summary>
public sealed class PermissionLongContentTests
{
    [Fact]
    [Trait("AC", "permission-card.long-content")]
    public void ALongCommand_ShowsItsStart_AndUnfolds() => AppResources.Run(() =>
    {
        var command = string.Join(' ', Enumerable.Range(0, 1000).Select(i => i.ToString("0000", System.Globalization.CultureInfo.InvariantCulture)))[..4962];
        CheckFolds(Request("p", "Bash", new { command }, PermissionRisk.Normal), "顯示全部（4,962 字）", command);
    });

    [Fact]
    [Trait("AC", "permission-card.long-content")]
    public void ALongChange_ShowsItsStart_AndUnfolds() => AppResources.Run(() =>
    {
        string Lines(string word) => string.Join('\n', Enumerable.Range(1, 100).Select(i => $"{word} {i}"));
        CheckFolds(Request("p", "Edit", new { file_path = "a.txt", old_string = Lines("old"), new_string = Lines("new") }, PermissionRisk.Unchecked), "顯示全部（", "new 100");
    });

    [Fact]
    [Trait("AC", "permission-card.long-content")]
    public void AShortCommand_HasNothingToUnfold() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(Request("p", "Bash", new { command = "git status" }, PermissionRisk.Normal));
        using var shown = new ShownPage(h.Page());

        Assert.NotNull(DetailLayout.Find(shown.View, "DetailPermissionCommand-p"));
        Assert.Null(DetailLayout.Find(shown.View, "DetailPermissionShowAll-p"));
    });

    // The content is at most twelve lines high until 顯示全部; its text is whole either way.
    private static void CheckFolds(PermissionAsked asked, string label, string whole)
    {
        var h = new PermissionCardHarness();
        h.Ask(asked);
        var page = h.Page();
        using var shown = new ShownPage(page);
        var card = Assert.IsType<PermissionItemViewModel>(Assert.Single(page.AgentCards));
        var box = shown.Find("DetailPermissionCommand-p");
        var toggle = Assert.IsAssignableFrom<Button>(shown.Find("DetailPermissionShowAll-p"));
        var folded = box.ActualHeight;

        Assert.InRange(folded, 1, 12 * 24);
        Assert.StartsWith(label, AutomationProperties.GetName(toggle), StringComparison.Ordinal);
        Assert.Contains(whole, TextOf(box), StringComparison.Ordinal);

        toggle.Command.Execute(toggle.CommandParameter);
        ShownPage.Settle();
        Assert.True(card.IsContentExpanded);
        Assert.True(box.ActualHeight > folded * 2, $"{box.ActualHeight} is not much more than {folded}");

        toggle.Command.Execute(toggle.CommandParameter);
        ShownPage.Settle();
        Assert.Equal(folded, box.ActualHeight, 1);
    }

    // What a screen reader reads, and what select all and copy take.
    private static string TextOf(FrameworkElement box) =>
        Assert.IsAssignableFrom<ITextProvider>(UIElementAutomationPeer.CreatePeerForElement(box).GetPattern(PatternInterface.Text)).DocumentRange.GetText(-1);
}

/// <summary>What a screen reader reads of a permission card (shared-rules).</summary>
public sealed class PermissionAccessibilityTests
{
    private static readonly PermissionAsked Risky = Request("p", "Bash", new { command = "git push -f", description = "Update the branch" }, PermissionRisk.Risky,
        new GuardFinding("git-push-force", "Force push rewrites history on the remote."));

    [Fact]
    [Trait("AC", "permission-card.accessible")]
    public void TheCard_IsNamedByItsKindAndTool_AndDescribedByTheReasonThenTheDescription() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(Risky);
        using var shown = new ShownPage(h.Page());
        var card = shown.Find("DetailPermission-p");

        Assert.Equal("有風險的指令，等你允許：Bash", AutomationProperties.GetName(card));
        var help = AutomationProperties.GetHelpText(card);
        var at = new[] { "強制推送會改寫遠端的歷史。", "Force push rewrites history on the remote.", "agent 的說明：Update the branch" }
            .Select(t => help.IndexOf(t, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, at);
        Assert.Equal(at.Order(), at);
    });

    [Fact]
    [Trait("AC", "permission-card.accessible")]
    public void TheButtons_CarryTheReason_OrTheReminder() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(Risky);
        h.Ask(Request("e", "Edit", new { file_path = "a.txt", old_string = "a", new_string = "b" }, PermissionRisk.Unchecked));
        using var shown = new ShownPage(h.Page());

        foreach (var button in new[] { "Allow", "Deny" })
        {
            Assert.Contains("強制推送會改寫遠端的歷史。", AutomationProperties.GetHelpText(shown.Find($"DetailPermission{button}-p")), StringComparison.Ordinal);
        }

        // One card at a time: the second comes when the first is answered.
        h.H.Hub.Apply(new PermissionResolved("p", DetailHarness.Now) { Answer = PermissionAnswer.AllowOnce });
        ShownPage.Settle();

        Assert.Equal("等你允許：編輯檔案 a.txt", AutomationProperties.GetName(shown.Find("DetailPermission-e")));
        foreach (var button in new[] { "Allow", "Deny" })
        {
            Assert.Contains("sforge guard 沒有檢查這個工具。", AutomationProperties.GetHelpText(shown.Find($"DetailPermission{button}-e")), StringComparison.Ordinal);
        }
    });

    [Fact]
    [Trait("AC", "permission-card.accessible")]
    public void ARefusedAnswer_IsReadAtOnce() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.Ask(Risky);
        using var shown = new ShownPage(h.Page());

        h.H.Hub.Apply(new PermissionResolved("p", DetailHarness.Now) { Refused = true });
        ShownPage.Settle();

        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(shown.Find("DetailPermissionSendError-p")));
    });
}

/// <summary>The output strip of the failure banner is not part of the banner's click (failure-output.banner).</summary>
public sealed class FailureOutputViewTests
{
    [Fact]
    [Trait("AC", "failure-output.banner")]
    public void AClickOnTheOutput_DoesNotOpenTheConversation() => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        h.H.Hub.Apply(new AgentSessionEnded(S, false, 1, "boom", DetailHarness.Now));
        using var shown = new ShownPage(h.Page());

        Click(shown.Find("DetailFailureLastLine"));
        Assert.Empty(h.Chat.Shown);

        // The banner's own text does open it, so the click above was a real one.
        Click(shown.Find("NowText"));
        Assert.Single(h.Chat.Shown);
    });

    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
}
