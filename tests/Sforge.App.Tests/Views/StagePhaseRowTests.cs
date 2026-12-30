using System.Windows;
using System.Windows.Controls;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The room that the row of phases has in the smallest window.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StagePhaseRowTests
{
    private static readonly (string Id, string Level)[] OneByHand = [("box.case", "agent"), ("box.paste", "manual")];

    [Fact]
    [Trait("AC", "stage.phase-pr-mr-app")]
    public void InEnglish_InTheSmallestWindow_ThePhasesAndTheCheckAreOnOneLine() => Run(
        (b, s) =>
        {
            s.EndTurn();
            b.Resize(800);

            // The bench runs in Chinese: the row gets the phases that an English app builds from the same state.
            var row = b["status-phase"];
            var state = b.Hub.State;
            var english = new StageBuilder(new Localizer(AppLocale.English), b.Time, state, state.Workspaces[0], true, TimeSpan.FromMinutes(10), new HashSet<string>()).Build();
            Assert.IsType<StageViewModel>(row.DataContext).Phases = english.Phases;
            ViewHost.Drain();

            var words = DetailLayout.Descendants(row).OfType<TextBlock>().ToList();
            Assert.Equal(["Spec ✓", "Lock tests ✓", "Build ✓", "Verify ✓", "You check 1", "Integrate", "PR/MR"], words.Select(AppBench.TextOf));
            var places = words.Select(w => DetailLayout.Bounds(w, row)).ToList();
            Assert.All(places, p => Assert.Equal(places[0].Top, p.Top, 1.0));
            Assert.True(places[^1].Right <= row.ActualWidth + .5, $"PR/MR ends at {places[^1].Right}, and the row at {row.ActualWidth}.");
        },
        new BenchWork(Id, "verify") { Cases = OneByHand, Verify = Verified(OneByHand) });
}
