using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Where the click on a Windows notice leads.</summary>
public sealed class WaitingNoticeClickTests : IDisposable
{
    private readonly NoticeHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "waiting-notice.click-target")]
    public async Task ANoticeOfAnotherRepository_SwitchesToIt_AtTheTabOfItsRow()
    {
        await _h.StartGroupAsync([new Shop("a")], [new Shop("b")]);
        _h.App.Put(B, new Shop("b") { Stop = ReviewStopKind.SpecFinal });
        _h.Settle();

        await _h.Notices.OpenAsync(Assert.Single(_h.Windows.Popped).Argument);

        Assert.Equal(B, _h.App.Window.RepositoryPath);
        Assert.Same(_h.App.Detail, _h.App.Shell.CurrentViewModel);
        Assert.Equal(("b", DetailTab.Spec), (_h.App.Detail.WorkspaceId, _h.App.Detail.SelectedTab));
        Assert.Equal(1, _h.WindowShown);
        Assert.Empty(_h.Messages.Messages);
    }

    [Fact]
    [Trait("AC", "waiting-notice.click-target")]
    public async Task AClickInWindows_ShowsTheWindow()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.App.Put(A, new Shop("a") { Questions = 1 });
        _h.Settle();
        Assert.Equal(0, _h.WindowShown);

        _h.Windows.Click(Assert.Single(_h.Windows.Popped));

        Assert.Equal(1, _h.WindowShown);
        Assert.Equal(("a", DetailTab.Spec), (_h.App.Detail.WorkspaceId, _h.App.Detail.SelectedTab));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "waiting-notice.click-target")]
    public async Task ANoticeOfSeveral_OpensTheListOfWork(bool group)
    {
        Shop[] idle = [new Shop("a"), new Shop("b")];
        await (group ? _h.StartGroupAsync(idle, []) : _h.StartSingleAsync(idle));
        _h.App.Shell.Show("NavNotes");
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Questions = 1 });
        _h.Settle();

        await _h.Notices.OpenAsync(Assert.Single(_h.Windows.Popped).Argument);

        Assert.Same(group ? _h.App.Overview : _h.App.Workspaces, _h.App.Shell.CurrentViewModel);
        Assert.Equal(1, _h.WindowShown);
    }

    [Fact]
    [Trait("AC", "waiting-notice.click-stale")]
    public async Task AHandledMatter_OpensItsWorkspace_AndSaysSo()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = _h.App.Agent(A, "a");
        _h.App.AskQuestion(session);
        _h.Settle();
        var notice = Assert.Single(_h.Windows.Popped);
        _h.Answer("q", session);
        _h.Settle();

        await _h.Notices.OpenAsync(notice.Argument);

        Assert.Same(_h.App.Detail, _h.App.Shell.CurrentViewModel);
        Assert.Equal("a", _h.App.Detail.WorkspaceId);
        Assert.Contains("已處理", Assert.Single(_h.Messages.Messages), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "waiting-notice.click-stale")]
    public async Task AnEndedWorkspace_OpensTheListOfWork_AndSaysSo(bool group)
    {
        Shop[] idle = [new Shop("a"), new Shop("b")];
        await (group ? _h.StartGroupAsync(idle, []) : _h.StartSingleAsync(idle));
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b"));
        _h.Settle();
        var notice = Assert.Single(_h.Windows.Popped);
        _h.App.Hub.Apply(new WorkspaceEnded(A, "a", Now));
        _h.App.Put(A, new Shop("b"));
        _h.App.Shell.Show("NavNotes");

        await _h.Notices.OpenAsync(notice.Argument);

        Assert.Same(group ? _h.App.Overview : _h.App.Workspaces, _h.App.Shell.CurrentViewModel);
        Assert.Contains("已結束", Assert.Single(_h.Messages.Messages), StringComparison.Ordinal);
    }
}
