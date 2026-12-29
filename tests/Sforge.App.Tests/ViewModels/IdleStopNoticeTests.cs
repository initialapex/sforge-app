using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A claude that the app stopped because it was idle is no failure and tells nobody.</summary>
public sealed class IdleStopNoticeTests : IDisposable
{
    private readonly NoticeHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "idle-stop.quiet")]
    public async Task AnIdleStop_ShowsNoNotice()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = _h.App.Agent(A, "a");

        _h.App.Hub.Apply(new AgentSessionEnded(session, true, 0, string.Empty, OneListHarness.Now) { IsIdle = true });
        _h.Settle();

        Assert.True(_h.App.Hub.State.Sessions.Single(s => s.SessionId == session).IsAsleep);
        Assert.Empty(_h.Windows.Popped);
    }
}
