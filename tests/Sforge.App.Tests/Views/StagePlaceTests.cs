using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>內容 and 對話 have one block above them (shared-stage), which does not move between the two.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StagePlaceTests
{
    [Fact]
    [Trait("AC", "stage.same-place")]
    public void SwitchingBetweenContentAndChat_ItIsTheSameBlockInTheSamePlace() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        string[] ids = ["status-text", "status-phase", "status-stage", "status-figures", "agent-a"];
        var content = ids.Select(id => (Element: b[id], Place: b.Place(id))).ToList();

        s.ShowChat();

        var chat = ids.Select(id => (Element: b[id], Place: b.Place(id))).ToList();
        Assert.Equal(content.Select(c => c.Place), chat.Select(c => c.Place));
        Assert.All(ids.Select((_, i) => i), i => Assert.Same(content[i].Element, chat[i].Element));
        Assert.True(b.Place("ChatWebView").Top >= b.Place("status-stage").Bottom);
    });

    [Fact]
    [Trait("AC", "stage.same-place")]
    public void TheOldBannerAndPhaseBar_AreGone() => Run((b, _) =>
    {
        Assert.True(b.Shows("status-text"));
        Assert.True(b.Place("DetailTabs").Top >= b.Place("status-phase").Bottom);
        Assert.False(b.Shows("DetailBanner"));
        Assert.False(b.Shows("DetailPhaseBar"));
    });

    [Fact]
    [Trait("AC", "detail.one-header-id")]
    public void TheHeader_IsTheOnlyOneWithItsId() => Run((b, _) =>
    {
        var header = Assert.Single(WithId(Window.GetWindow(b["status-text"])!, "DetailHeader"));

        Assert.True(IsIn(b["DetailTitle"], header));
        Assert.True(b.Place("DetailHeader").Bottom <= b.Place("status-text").Top);

        static IEnumerable<DependencyObject> WithId(DependencyObject root, string id) =>
            Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).SelectMany(i => WithId(VisualTreeHelper.GetChild(root, i), id))
                .Concat(AutomationProperties.GetAutomationId(root) == id ? [root] : []);

        static bool IsIn(DependencyObject? element, DependencyObject parent) =>
            element is not null && (element == parent || IsIn(VisualTreeHelper.GetParent(element), parent));
    });
}
