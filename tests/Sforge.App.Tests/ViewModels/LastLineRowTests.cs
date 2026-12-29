using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The last line of an agent keeps its pace, and the rows show it while the agent works (last-line-rules decision).</summary>
public sealed class LastLineRowTests
{
    private static readonly DateTimeOffset Now = OneListHarness.Now;

    [Fact]
    public void TheLine_ChangesOnceInTwoSeconds_ToTheNewest_AndItsTimeGoesOn()
    {
        // Without the test runner's context, which would run the timer's work some time later.
        SynchronizationContext.SetSynchronizationContext(null);
        var time = new FakeTimeProvider(Now);
        LastLine? said = null;
        using var line = new LastLineViewModel(() => said, new Localizer(AppLocale.TraditionalChinese), time);
        Assert.Null(line.Text);

        void Say(string text)
        {
            said = new LastLine(text, time.GetUtcNow());
            line.Refresh();
        }

        Say("a");
        Assert.Equal(("lead：a", "· 剛剛 ›"), (line.Text, line.AgeText));
        time.Advance(TimeSpan.FromSeconds(0.5));
        Say("b");
        Say("c");
        time.Advance(TimeSpan.FromSeconds(1.4));
        Assert.Equal("lead：a", line.Text);
        time.Advance(TimeSpan.FromSeconds(0.1));
        Assert.Equal("lead：c", line.Text);

        time.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(("lead：c", "· 3 分鐘前 ›"), (line.Text, line.AgeText));
        Say("d");
        Assert.Equal(("lead：d", "· 剛剛 ›"), (line.Text, line.AgeText));
    }
}
