using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>收尾 while something else happens: 取消 or another page during a read, and a read that throws.</summary>
public sealed class CloseFlowTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    private WorkspaceRowViewModel Row(string id) => _h.Workspaces.Rows().Single(r => r.Id == id);

    private async Task OpenAsync()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("one", "pr") { Merged = true }, new Shop("two", "pr") { Merged = true });
        _h.Put(B);
        _h.Put(C);
    }

    [Fact]
    public async Task AReadThatEndsAfterCancel_DoesNotAskAgain()
    {
        await OpenAsync();
        _h.Detail.Open("one");
        var gate = _h.Closer.ReadGate = new TaskCompletionSource();
        var row = _h.Workspaces.CloseCommand.ExecuteAsync(Row("one"));
        var page = _h.Detail.AskCloseCommand.ExecuteAsync(null);

        _h.Workspaces.CancelCloseCommand.Execute(Row("one"));
        _h.Detail.CancelCloseCommand.Execute(null);
        gate.SetResult();
        await Task.WhenAll(row, page);

        Assert.Null(Row("one").CloseStrip);
        Assert.Null(_h.Detail.CloseStrip);
    }

    [Fact]
    public async Task AReadThatThrows_IsUnreadable()
    {
        await OpenAsync();
        _h.Closer.ReadGate = new TaskCompletionSource();
        _h.Closer.ReadGate.SetException(new InvalidOperationException("boom"));

        await _h.Workspaces.CloseCommand.ExecuteAsync(Row("one"));

        Assert.Equal(CloseStep.Unreadable, Row("one").CloseStrip?.Step);
        Assert.Contains("boom", Row("one").CloseStrip!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABrokenGitLink_IsSaidInTheLanguageOfTheApp()
    {
        await OpenAsync();
        _h.Closer.Uncommitted = new(null, "The .git link may be broken.") { IsLinkBroken = true };

        await _h.Workspaces.CloseCommand.ExecuteAsync(Row("one"));

        Assert.Equal("無法檢查還沒提交的檔案：這個資料夾的 git 連結可能壞了。沒有這份清單就不能收尾。", Row("one").CloseStrip?.Text);
        Assert.Equal("the git link of this folder may be broken", new Localizer(AppLocale.English).Get("inbox.close.linkBroken"));
    }

    [Fact]
    public async Task AConfirmedClose_GoesOn_WhenThePageShowsAnotherWorkspace_AndShowsAgainOnItsOwn()
    {
        await OpenAsync();
        _h.Closer.Error = "in use";
        _h.Detail.Open("one");
        await _h.Detail.AskCloseCommand.ExecuteAsync(null);
        var gate = _h.Closer.ReadGate = new TaskCompletionSource();
        var closing = _h.Detail.ConfirmCloseCommand.ExecuteAsync(null);
        Assert.True(_h.Detail.CloseStrip?.IsClosing);
        _h.Detail.CancelCloseCommand.Execute(null);
        Assert.True(_h.Detail.CloseStrip?.IsClosing);

        _h.Detail.Open("two");
        Assert.Null(_h.Detail.CloseStrip);
        _h.Detail.Open("one");
        Assert.True(_h.Detail.CloseStrip?.IsClosing);
        _h.Detail.Open("two");
        gate.SetResult();
        await closing;

        Assert.Equal([(A, "one")], _h.Closer.Closed);
        Assert.Null(_h.Detail.CloseStrip);
        Assert.Null(_h.Detail.CloseError);
    }
}
