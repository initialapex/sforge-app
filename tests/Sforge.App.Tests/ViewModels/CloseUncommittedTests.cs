using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>收尾 deletes the worktree: wherever it is pressed, it first says which files no commit has.</summary>
public sealed class CloseUncommittedTests : IDisposable
{
    private const string Id = "same";
    private const string CleanText = "收尾會刪除這個工作區的 worktree 和本機分支。已確認分支合併進 develop，也沒有還沒提交的檔案。被 git 忽略的檔案（例如建置產出）會一起刪除。";
    private static readonly string[] Files = ["feature.txt", "newdir/a.txt", "newdir/b.txt", "筆記 1.md"];

    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "close.dirty-list")]
    public async Task UncommittedFiles_AreListed_AndTheFolderOpensWithoutAClose()
    {
        var page = await MergedAsync();
        _h.Closer.Uncommitted = new(Files, null);

        await page.Ask();

        var strip = page.Strip();
        Assert.NotNull(strip);
        Assert.Equal((CloseStep.Dirty, "有 4 個檔案還沒提交，收尾會刪除它們", "仍要刪除並收尾"), (strip.Step, strip.Text, strip.ConfirmLabel));
        Assert.Equal(Files, strip.Files);
        Assert.Equal([Worktree(A)], _h.Closer.Reads);

        page.OpenFolder();
        Assert.Equal([Worktree(A)], _h.Folders.Opened);
        Assert.Equal(CloseStep.Dirty, page.Strip()?.Step);

        page.Cancel();
        Assert.Null(page.Strip());
        Assert.Empty(_h.Closer.Closed);
    }

    [Fact]
    [Trait("AC", "close.clean-once")]
    public async Task ACleanWorkspace_IsClosedAfterOneConfirmation()
    {
        var page = await MergedAsync();

        await page.Ask();
        var strip = page.Strip();
        Assert.NotNull(strip);
        Assert.Equal((CloseStep.Clean, CleanText, "確定收尾"), (strip.Step, strip.Text, strip.ConfirmLabel));
        await page.Confirm();

        Assert.Equal([(A, Id)], _h.Closer.Closed);
        Assert.Empty(_h.Hub.State.Workspaces);
    }

    [Fact]
    [Trait("AC", "close.discard-confirmed")]
    public async Task ConfirmedFiles_AreDeletedByOneClose()
    {
        var page = await MergedAsync();
        _h.Closer.Uncommitted = new(Files, null);

        await page.Ask();
        Assert.Equal(CloseStep.Dirty, page.Strip()?.Step);
        await page.Confirm();

        Assert.Equal([(A, Id)], _h.Closer.Closed);
        Assert.Empty(_h.Hub.State.Workspaces);
    }

    [Fact]
    [Trait("AC", "close.read-failed")]
    public async Task WithoutTheList_NothingCanBeClosed_UntilARetryReadsIt()
    {
        var page = await MergedAsync();
        _h.Closer.ReadGate = new TaskCompletionSource();
        _h.Closer.Uncommitted = new(null, "git could not be started.");

        var asking = page.Ask();
        Assert.Equal((CloseStep.Reading, "正在檢查還沒提交的檔案…"), (page.Strip()?.Step, page.Strip()?.Text));
        await page.Confirm();
        Assert.Empty(_h.Closer.Closed);
        _h.Closer.ReadGate.SetResult();
        await asking;

        Assert.Equal(
            (CloseStep.Unreadable, "無法檢查還沒提交的檔案：git could not be started。沒有這份清單就不能收尾。"),
            (page.Strip()?.Step, page.Strip()?.Text));
        await page.Confirm();
        Assert.Empty(_h.Closer.Closed);

        _h.Closer.Uncommitted = new(["feature.txt"], null);
        await page.Retry();
        Assert.Equal(CloseStep.Dirty, page.Strip()?.Step);
    }

    [Fact]
    [Trait("AC", "close.changed-while-asking")]
    public async Task AFileThatWasNotListed_StopsTheClose_AndIsListed()
    {
        var page = await MergedAsync();
        await page.Ask();
        Assert.Equal(CloseStep.Clean, page.Strip()?.Step);

        _h.Closer.Uncommitted = new(["a.txt"], null);
        await page.Confirm();
        Assert.Empty(_h.Closer.Closed);
        Assert.Equal(["a.txt"], page.Strip()?.Files);

        _h.Closer.Uncommitted = new(["a.txt", "b.txt"], null);
        await page.Confirm();
        Assert.Empty(_h.Closer.Closed);
        Assert.Equal(["a.txt", "b.txt"], page.Strip()?.Files);

        _h.Closer.Uncommitted = new(null, "locked");
        await page.Confirm();
        Assert.Empty(_h.Closer.Closed);
        Assert.Equal(CloseStep.Unreadable, page.Strip()?.Step);
    }

    [Fact]
    [Trait("AC", "close.changed-while-asking")]
    public async Task FewerFilesThanListed_AreClosed()
    {
        var page = await MergedAsync();
        _h.Closer.Uncommitted = new(Files, null);
        await page.Ask();
        Assert.Equal(CloseStep.Dirty, page.Strip()?.Step);

        _h.Closer.Uncommitted = new(["feature.txt"], null);
        await page.Confirm();

        Assert.Equal([(A, Id)], _h.Closer.Closed);
    }

    [Fact]
    [Trait("AC", "close.other-repo")]
    public async Task ARowOfAnotherRepository_UsesItsOwnFolderAndRepository()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop(Id, "pr") { Merged = true });
        _h.Put(B, new Shop(Id, "pr") { Merged = true });
        _h.Put(C);
        _h.Workspaces.OpenCommand.Execute(_h.Workspaces.Rows().Single(r => r.Repository == B));
        for (var i = 0; i < 100 && _h.Detail.WorkspaceId is null; i++)
        {
            await Task.Delay(20);
        }

        var page = Shown();
        _h.Closer.Uncommitted = new(Files, null);

        await page.Ask();
        Assert.Equal(CloseStep.Dirty, page.Strip()?.Step);
        page.OpenFolder();
        await page.Confirm();

        Assert.NotEmpty(_h.Closer.Reads);
        Assert.All(_h.Closer.Reads, folder => Assert.Equal(Worktree(B), folder));
        Assert.Equal([Worktree(B)], _h.Folders.Opened);
        Assert.Equal([(B, Id)], _h.Closer.Closed);
        Assert.Equal([A], _h.Workspaces.Rows().Select(r => r.Repository));
    }

    [Fact]
    [Trait("AC", "close.other-repo")]
    public async Task ThePageOfARepositoryThatWasLeft_ReadsAndClosesThere()
    {
        using var h = new SwitchHarness("pr", asks: 0);
        var page = h.DetailPage();
        page.Open(SwitchHarness.Id);
        await page.AskCloseCommand.ExecuteAsync(null);
        Assert.Equal(CloseStep.Clean, page.CloseStrip?.Step);
        h.Switch(SwitchHarness.B);

        await page.ConfirmCloseCommand.ExecuteAsync(null);

        var git = h.Runner.Requests.Where(r => r.FileName == "git").ToList();
        Assert.NotEmpty(git);
        Assert.All(git, r => Assert.Equal(SwitchHarness.Ws(SwitchHarness.A).Path, r.WorkingDirectory));
        Assert.Equal([(SwitchHarness.A, SwitchHarness.Exe(SwitchHarness.A), "close")], h.Runner.Cli);
    }

    private static string Worktree(string repository) => GroupHarness.Ws(repository, Id).Path;

    // One merged workspace in the current repository, with the page that shows it.
    private async Task<Page> MergedAsync()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop(Id, "pr") { Merged = true });
        _h.Put(B);
        _h.Put(C);
        _h.Detail.Open(Id);
        return Shown();
    }

    // What the developer does in the banner.
    private Page Shown() => new(
        () => _h.Detail.CloseStrip,
        () => _h.Detail.AskCloseCommand.ExecuteAsync(null),
        () => _h.Detail.ConfirmCloseCommand.ExecuteAsync(null),
        () => _h.Detail.RetryCloseCommand.ExecuteAsync(null),
        () => _h.Detail.CancelCloseCommand.Execute(null),
        () => _h.Detail.OpenFolderCommand.Execute(null));

    private sealed record Page(Func<CloseStrip?> Strip, Func<Task> Ask, Func<Task> Confirm, Func<Task> Retry, Action Cancel, Action OpenFolder);
}
