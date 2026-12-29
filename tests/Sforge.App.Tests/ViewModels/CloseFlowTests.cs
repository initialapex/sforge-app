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

    private Task AskAsync(string id)
    {
        _h.Detail.Open(id);
        return _h.Detail.AskCloseCommand.ExecuteAsync(null);
    }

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
        var page = _h.Detail.AskCloseCommand.ExecuteAsync(null);

        _h.Detail.CancelCloseCommand.Execute(null);
        gate.SetResult();
        await page;

        Assert.Null(_h.Detail.CloseStrip);
    }

    [Fact]
    public async Task AReadThatThrows_IsUnreadable()
    {
        await OpenAsync();
        _h.Closer.ReadGate = new TaskCompletionSource();
        _h.Closer.ReadGate.SetException(new InvalidOperationException("boom"));

        await AskAsync("one");

        Assert.Equal(CloseStep.Unreadable, _h.Detail.CloseStrip?.Step);
        Assert.Contains("boom", _h.Detail.CloseStrip!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABrokenGitLink_IsSaidInTheLanguageOfTheApp()
    {
        await OpenAsync();
        _h.Closer.Uncommitted = new(null, "The .git link may be broken.") { IsLinkBroken = true };

        await AskAsync("one");

        Assert.Equal("無法檢查還沒提交的檔案：這個資料夾的 git 連結可能壞了。沒有這份清單就不能收尾。", _h.Detail.CloseStrip?.Text);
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
