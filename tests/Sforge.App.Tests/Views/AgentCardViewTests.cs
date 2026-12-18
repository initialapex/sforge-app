using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>
/// The agent's waiting cards as the views draw them (workshop-answer-design): the workshop's 概要 shows them with the
/// Detail AutomationIds of the mockup, and the inbox keeps its own ids for the same shared templates.
/// </summary>
public sealed class AgentCardViewTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-4444-4444-4444-444444444444");

    [Fact]
    public void The概要Cards_CarryTheDetailIds_AndThePrCardItsExtras() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var h = new DetailHarness();
        h.List(Ws("w1", "pr"));
        h.Read("w1", Req(), Verify());
        h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        h.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), Now));
        h.Hub.Apply(new PermissionRequested(InboxHub.Ask(S, "p1", "git push origin --delete feat/w1", PermissionRisk.Risky), Now));
        var page = new WorkspaceDetailViewModel(
            h.Hub, h.Details, h.Navigation, h.Folders, h.Terminal, new Localizer(AppLocale.TraditionalChinese), h.Time, null,
            null, null, h.Notifications, h.Motion, null, null, new FakeLinkOpener(), null, h.Sessions);
        page.Open("w1");

        var view = Layout(new WorkspaceDetailView { DataContext = page });

        foreach (var id in new[]
        {
            "DetailQuestion-pr1", "DetailQuestionCard-pr1-0", "DetailQuestionOption-pr1-0-0", "DetailQuestionOther-pr1-0",
            "DetailQuestionOpenPrButton-pr1", "DetailQuestionAutoNote-pr1",
            "DetailPermission-p1", "DetailPermissionCommand-p1", "DetailPermissionDeny-p1", "DetailPermissionAllow-p1",
        })
        {
            Assert.True(Shown(view, id), id + " is not shown among " + string.Join(", ", Ids(view)));
        }

        // One click sends: no 送出回答 until 其他.
        Assert.False(Shown(view, "DetailQuestionSend-pr1"));
        Assert.DoesNotContain(Ids(view), id => id.StartsWith("Inbox", StringComparison.Ordinal) && Shown(view, id));
    });

    [Fact]
    public void TheInbox_KeepsItsIds() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var hub = new InboxHub().Sections();
        hub.Hub.Apply(new PermissionRequested(Card(InboxHub.S2, "q9", "範圍", "Which scope?", "小", "大"), Now));
        var page = new InboxViewModel(
            hub.Hub, new FakeAgentSessions(), new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
            new Localizer(AppLocale.TraditionalChinese), TimeProvider.System, new FakeChatPanel());

        var view = Layout(new InboxView { DataContext = page });

        foreach (var id in new[] { "InboxQuestion-q9", "InboxQuestionOption-q9-0-0", "InboxQuestionOther-q9-0", "InboxQuestionSend-q9" })
        {
            Assert.True(Shown(view, id), id + " is not shown among " + string.Join(", ", Ids(view)));
        }

        Assert.DoesNotContain(Ids(view), id => id.StartsWith("Detail", StringComparison.Ordinal));
    });

    private static FrameworkElement Layout(FrameworkElement view)
    {
        view.Measure(new Size(900, 6000));
        view.Arrange(new Rect(0, 0, 900, 6000));
        view.UpdateLayout();
        return view;
    }

    private static bool Shown(DependencyObject root, string automationId) =>
        Descendants(root).OfType<FrameworkElement>().Any(e => AutomationProperties.GetAutomationId(e) == automationId && e.ActualHeight > 0);

    private static List<string> Ids(DependencyObject root) =>
        [.. Descendants(root).Select(AutomationProperties.GetAutomationId).Where(id => !string.IsNullOrEmpty(id))];

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
