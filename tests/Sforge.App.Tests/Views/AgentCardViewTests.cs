using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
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
    public void TheMergeConfirm_ShowsTheCommandInTheMonoFont_AndTheEscHint() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var (page, _, _) = Workshop(Card(S, "m1", "Merge", "Merge it now?", "合併", "先不要"));
        var card = Assert.IsType<QuestionItemViewModel>(Assert.Single(page.AgentCards));
        card.Cards[0].Options[0].IsSelected = true;

        var view = Layout(new WorkspaceDetailView { DataContext = page });

        Assert.True(Shown(view, "DetailQuestionConfirmPanel-m1"));
        Assert.Equal("Esc 返回", Assert.IsType<TextBlock>(Element(view, "DetailQuestionConfirmEsc-m1")).Text);
        var note = Assert.IsType<TextBlock>(Element(view, "DetailQuestionConfirmNote-m1"));
        var command = Assert.Single(note.Inlines.OfType<Run>(), r => r.Text.StartsWith("git merge", StringComparison.Ordinal));
        Assert.Equal("git merge --no-ff feat/w1", command.Text);
        Assert.Equal(note.TryFindResource("App.Font.Mono"), command.FontFamily);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOptionItems_AreNamedByTheirLabels_NotTheViewModelsType(bool multiSelect) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var ask = Card(S, "q1", "範圍", "Which scope?", "小", "大");
        if (multiSelect)
        {
            ask = ask with { Input = System.Text.Json.JsonDocument.Parse(ask.Input.GetRawText().Replace("\"multiSelect\":false", "\"multiSelect\":true", StringComparison.Ordinal)).RootElement.Clone() };
        }

        var (page, _, _) = Workshop(ask);
        var workshop = Layout(new WorkspaceDetailView { DataContext = page });
        var hub = new InboxHub().Sections();
        hub.Hub.Apply(new PermissionRequested(ask with { SessionId = InboxHub.S2 }, Now));
        var inbox = Layout(new InboxView
        {
            DataContext = new InboxViewModel(
                hub.Hub, new FakeAgentSessions(), new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
                new Localizer(AppLocale.TraditionalChinese), TimeProvider.System, new FakeChatPanel()),
        });

        foreach (var view in new[] { workshop, inbox })
        {
            var options = Descendants(view).OfType<ItemsControl>().Single(i => i.ItemsSource is IReadOnlyList<QuestionOptionViewModel>);
            var peer = UIElementAutomationPeer.CreatePeerForElement(options);
            Assert.Equal(["小", "大"], peer.GetChildren().Select(c => c.GetName()));
        }
    });

    [Fact]
    [Trait("AC", "answer.pr-extra")]
    public void ThePrCardsUrl_IsALinkThatOpensIt_AndSendsNothing() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var (page, links, sessions) = Workshop(PrCardAsk(S, "pr1"));
        var view = Layout(new WorkspaceDetailView { DataContext = page });

        var text = Descendants(view).OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == "DetailQuestionText-pr1-0" && t.ActualHeight > 0);
        var link = Assert.Single(text.Inlines.OfType<Hyperlink>());
        Assert.Equal("DetailQuestionLink-pr1", AutomationProperties.GetAutomationId(link));
        Assert.Equal(PrQuestion, new TextRange(text.ContentStart, text.ContentEnd).Text);
        Assert.Equal("https://github.com/o/r/pull/41", new TextRange(link.ContentStart, link.ContentEnd).Text);

        var invoke = (IInvokeProvider)ContentElementAutomationPeer.CreatePeerForElement(link).GetPattern(PatternInterface.Invoke);
        invoke.Invoke();

        Assert.Equal(["https://github.com/o/r/pull/41"], links.Opened);
        Assert.Empty(sessions.Answers);
    });

    [Fact]
    [Trait("AC", "answer.pr-extra")]
    public void APlainQuestion_HasNoLink_OnTheWorkshopAndInTheInbox() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var (page, _, _) = Workshop(Card(S, "q1", "範圍", "See https://github.com/o/r/pull/41 first?", "小", "大"));
        var hub = new InboxHub().Sections();
        hub.Hub.Apply(new PermissionRequested(Card(InboxHub.S2, "q9", "範圍", "See https://github.com/o/r/pull/41 first?", "小", "大"), Now));
        var inbox = new InboxViewModel(
            hub.Hub, new FakeAgentSessions(), new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
            new Localizer(AppLocale.TraditionalChinese), TimeProvider.System, new FakeChatPanel());

        foreach (var view in new[] { Layout(new WorkspaceDetailView { DataContext = page }), Layout(new InboxView { DataContext = inbox }) })
        {
            var shown = Descendants(view).OfType<TextBlock>().Where(t => AutomationProperties.GetAutomationId(t).Contains("QuestionText-", StringComparison.Ordinal) && t.ActualHeight > 0);
            Assert.All(shown, t => Assert.Empty(t.Inlines.OfType<Hyperlink>()));
            Assert.NotEmpty(shown);
        }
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

    // A pr-phase workshop whose app session waits on the prompts, opened on its 概要.
    private static (WorkspaceDetailViewModel Page, FakeLinkOpener Links, FakeAgentSessions Sessions) Workshop(params PermissionAsked[] prompts)
    {
        var h = new DetailHarness();
        h.List(Ws("w1", "pr"));
        h.Read("w1", Req(), Verify());
        h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        foreach (var prompt in prompts)
        {
            h.Hub.Apply(new PermissionRequested(prompt, Now));
        }

        var links = new FakeLinkOpener();
        var page = new WorkspaceDetailViewModel(
            h.Hub, h.Details, h.Navigation, h.Folders, h.Terminal, new Localizer(AppLocale.TraditionalChinese), h.Time, null,
            null, null, h.Notifications, h.Motion, null, null, links, null, h.Sessions);
        page.Open("w1");
        return (page, links, h.Sessions);
    }

    private static FrameworkElement Element(DependencyObject root, string automationId) =>
        Descendants(root).OfType<FrameworkElement>().FirstOrDefault(e => AutomationProperties.GetAutomationId(e) == automationId)
        ?? throw new Xunit.Sdk.XunitException(automationId + " is not among " + string.Join(", ", Ids(root)));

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
