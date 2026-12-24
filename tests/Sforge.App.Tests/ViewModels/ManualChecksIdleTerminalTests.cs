using Sforge.App.Core.Checks;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Tests.Views;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A lead that was last in a terminal: the app cannot tell an idle one from a closed terminal (idle-terminal-lead decision).</summary>
public sealed class ManualChecksIdleTerminalTests
{
    private readonly ChecksHarness _h = new ChecksHarness("m1").Listed(lead: false);

    private void Terminal(AgentActivity activity) => _h.H.List(
        Ws(ChecksHarness.Id, "verify", activity, Now) with { Sessions = new ListedSessions([new ListedSession("terminal-1", activity, Now)]) });

    private ManualChecksViewModel Judged(AppLocale locale = AppLocale.TraditionalChinese)
    {
        Terminal(AgentActivity.Idle);
        _h.Read();
        var checks = ManualCheckButtonRowsTests.ShownIn(_h, locale);
        checks.Cards.Single().PassCommand.Execute(null);
        _h.WaitForTheUndo();
        return checks;
    }

    [Fact]
    public void AfterTheCopy_NothingWaits_AndTheAgentCanStillBeStarted()
    {
        var checks = Judged();
        Assert.Equal(ChecksHarness.A, _h.Handoffs.Read(ChecksHarness.Worktree).Head);

        checks.CopyHandoffCommand.Execute(null);
        Assert.Equal(checks.HandoffMessage, _h.Clipboard.Text);
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
        Assert.Equal((CheckHandoffState.TerminalIdle, "已複製"), (checks.HandoffState, checks.CopyText));

        checks.StartAgentCommand.Execute(null);
        Assert.Single(_h.Conversations.Sent);
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
    }

    [Theory]
    [InlineData(AgentActivity.Running)]
    [InlineData(AgentActivity.Waiting)]
    public void ALeadThatGoesOn_TakesTheStartButtonAway(AgentActivity activity)
    {
        var checks = Judged();
        Terminal(activity);
        Assert.Equal((CheckHandoffState.Terminal, false), (checks.HandoffState, checks.StartAgentCommand.CanExecute(null)));

        checks.CopyHandoffCommand.Execute(null);
        Assert.Equal((CheckHandoffState.Terminal, false), (checks.HandoffState, checks.StartAgentCommand.CanExecute(null)));
    }

    [Theory]
    [InlineData(AppLocale.TraditionalChinese)]
    [InlineData(AppLocale.English)]
    public void InANarrowCard_BothButtonsAreWhole(AppLocale locale) => AppResources.Run(() =>
    {
        var host = ManualCheckButtonRowsTests.Host(Judged(locale), "ManualChecksHandoff");

        ManualCheckButtonRowsTests.AssertLines(host);
        Assert.NotNull(DetailLayout.Find(host, "ChecksHandoffStart"));
        Assert.NotNull(DetailLayout.Find(host, "ChecksHandoffCopy"));
    });
}
