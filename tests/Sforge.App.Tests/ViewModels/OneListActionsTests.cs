using System.IO;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the inbox alone could do, on the detail page's banner and on the 對話 page.</summary>
public sealed class OneListActionsTests : IDisposable
{
    private readonly OneListHarness _h = new();
    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _h.Dispose();
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    [Fact]
    [Trait("AC", "detail.banner-actions")]
    public async Task AMergedWorkspace_IsClosedFromTheBanner_OnlyAfterTheConfirmation()
    {
        await _h.OpenSingleAsync();
        _h.Put(A, new Shop("merged", "pr") { Merged = true });
        _h.Detail.Open("merged");

        var banner = Assert.IsType<BannerViewModel>(_h.Detail.Banner);
        Assert.Equal(("已結案", "PR/MR 已合併進 develop", null), StageBeside.Of(_h.Detail, _h.Hub, _h.Time, _h.Panel).Says);
        Assert.True(banner.CanClose);
        Assert.Equal((false, false), (banner.CanRestart, banner.CanDismiss));

        _h.Detail.AskCloseCommand.Execute(null);
        Assert.True(_h.Detail.IsConfirmingClose);
        _h.Detail.CancelCloseCommand.Execute(null);
        Assert.False(_h.Detail.IsConfirmingClose);
        Assert.Empty(_h.Closer.Closed);

        _h.Closer.Error = "the worktree is in use";
        _h.Detail.AskCloseCommand.Execute(null);
        await _h.Detail.ConfirmCloseCommand.ExecuteAsync(null);
        Assert.Equal("無法收尾：the worktree is in use", _h.Detail.CloseError);

        _h.Closer.Error = null;
        _h.Detail.AskCloseCommand.Execute(null);
        await _h.Detail.ConfirmCloseCommand.ExecuteAsync(null);

        Assert.Equal([(A, "merged"), (A, "merged")], _h.Closer.Closed);
        Assert.Empty(_h.Hub.State.Workspaces);
    }

    [Fact]
    [Trait("AC", "detail.banner-actions")]
    public async Task AFailedAgent_HasItsLog_ARestart_AndADismissal()
    {
        await _h.OpenSingleAsync();
        _h.Put(A, new Shop("stopped"));
        var session = _h.Agent(A, "stopped");
        _h.Fail(session);
        _h.Detail.Open("stopped");

        var banner = Assert.IsType<BannerViewModel>(_h.Detail.Banner);
        Assert.Equal((true, true, false), (banner.CanRestart, banner.CanDismiss, banner.CanClose));
        var stage = StageBeside.Of(_h.Detail, _h.Hub, _h.Time, _h.Panel);
        Assert.Equal("看原因", stage.Says.Go);
        stage.Go();
        Assert.Equal([("stopped", ChatFocus.End)], _h.Panel.Shown);

        _h.Sessions.RestartError = "claude was not found";
        await _h.Detail.RestartAgentCommand.ExecuteAsync(null);
        Assert.Equal([session], _h.Sessions.Restarts);
        Assert.Equal("無法重新啟動 agent：claude was not found", _h.Detail.RestartError);

        _h.Detail.DismissFailureCommand.Execute(null);

        Assert.Equal(AgentSessionState.Stopped, _h.Hub.State.Sessions.Single(s => s.SessionId == session).State);
        Assert.Equal((BannerState.Idle, false, false), (_h.Detail.Banner!.State, _h.Detail.Banner.CanRestart, _h.Detail.Banner.CanDismiss));
    }

    [Fact]
    [Trait("AC", "chats.dismiss-failure")]
    public async Task ADismissedChat_NoLongerCounts_StaysInTheList_AndIsQuietAfterARestart()
    {
        using var writing = new SessionHistory(_h.Hub, _data, _h.Time);
        await _h.OpenSingleAsync();
        _h.Put(A);
        var failed = _h.Chat(A, "Explain the build");
        _h.Fail(failed);
        var other = _h.Chat(A, "Explain the tests");
        _h.Fail(other);
        Assert.Equal(2, _h.Rail("NavChat").Count);
        _h.Chats.Show(failed);

        _h.Chats.DismissFailureCommand.Execute(null);

        Assert.Equal(1, _h.Rail("NavChat").Count);
        Assert.False(Assert.Single(_h.Chats.Rows, r => r.SessionId == failed).IsFailed);
        await writing.FlushAsync();
        writing.Dispose();

        using var next = new OneListHarness();
        using var history = new SessionHistory(next.Hub, _data, next.Time);
        await next.OpenSingleAsync();
        next.Put(A);
        await history.FlushAsync();

        Assert.Equal(1, next.Rail("NavChat").Count);
        Assert.False(Assert.Single(next.Chats.Rows, r => r.SessionId == failed).IsFailed);
    }
}
