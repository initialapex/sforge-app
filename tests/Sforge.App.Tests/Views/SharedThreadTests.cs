using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Views.DetailLayout;

namespace Sforge.App.Tests.Views;

/// <summary>
/// The view tests share one STA thread. WPF puts all radio buttons that have one group name and no window into one group, so
/// the view of another test must not come up while a test lets the dispatcher work.
/// </summary>
public sealed class SharedThreadTests
{
    [Fact]
    [Trait("AC", "view-tests.keep-selected-tab")]
    public async Task ATestThatWaits_KeepsItsSelectedTab_WhenAnotherTestShowsADetailView()
    {
        Task? other = null;
        var selected = AppResources.Run(() =>
        {
            var page = Page();
            var view = Show(page, Default);
            page.SelectTabCommand.Execute(DetailTab.Sketch);
            Pump(TimeSpan.Zero);
            Assert.Equal(["DetailTab-Sketch"], CheckedTabs(view));

            using var asks = new ManualResetEventSlim();
            other = Task.Factory.StartNew(
                () =>
                {
                    asks.Set();
                    AppResources.Run(() => Show(Page(), Default));
                },
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Assert.True(asks.Wait(TimeSpan.FromSeconds(30)), "The other test did not start.");

            // Long enough for the other test to come in, if it can.
            Pump(TimeSpan.FromMilliseconds(500));
            return CheckedTabs(view);
        });

        // The other test gets its turn afterwards.
        await other!.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(["DetailTab-Sketch"], selected);
    }

    private static WorkspaceDetailViewModel Page()
    {
        var s = new StopHarness();
        s.Workspace(Req("The goal"));
        var page = Create(s, AppLocale.TraditionalChinese);
        page.Open(StopHarness.Id);
        return page;
    }

    private static List<string> CheckedTabs(WorkspaceDetailView view) =>
        [.. Descendants(view).OfType<RadioButton>()
            .Where(r => r.IsChecked == true)
            .Select(AutomationProperties.GetAutomationId)
            .Where(id => id.StartsWith("DetailTab-", StringComparison.Ordinal))];

    private static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(time, DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }
}
