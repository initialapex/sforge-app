using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// 放棄 on the workspace detail page and its confirmation (abandon-placement, abandon-reason, abandon-running-agent,
/// abandon-uncommitted, abandon-read-failure, abandon-mockup).
/// </summary>
public sealed class WorkspaceAbandonDialogTests
{
    private const string Title = "Settings import";

    private static readonly Guid S = Guid.Parse("abababab-1111-1111-1111-111111111111");

    private static readonly AbandonPreviewResult TwoCommits = new(new AbandonPreview(["813dc6f feat: one", "9a1b2c3 fix: two"], 0), null);

    private static readonly AbandonPreviewResult Nothing = new(new AbandonPreview([], 0), null);

    private readonly DetailHarness _h = new();

    private WorkspaceInfo W1 { get; set; } = Ws("w1", title: Title);

    // The workspace listed, its req read with base develop.
    private void Show(AgentActivity activity = AgentActivity.Idle)
    {
        W1 = Ws("w1", activity: activity, updated: activity == AgentActivity.Idle ? null : Now, title: Title);
        _h.List(W1);
        var req = Req() with { Frontmatter = new Dictionary<string, string> { ["base"] = "develop" } };
        _h.Read("w1", req, Verify());
    }

    private void OpenAppSession() => _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));

    private async Task<WorkspaceAbandonDialogViewModel> ReadDialog(AbandonPreviewResult preview, AppLocale locale = AppLocale.TraditionalChinese)
    {
        _h.Abandoner.PreviewResult = preview;
        var dialog = _h.Dialog("w1", locale);
        await dialog.ReadAsync();
        return dialog;
    }

    // ---------- detail.abandon-button ----------

    [Fact]
    [Trait("AC", "detail.abandon-button")]
    public void Abandon_IsEnabled_AndOpensTheDialogForTheWorkspace()
    {
        Show();
        var page = _h.Create();
        page.Open("w1");

        Assert.Equal("放棄", page.AbandonText);
        Assert.True(page.AbandonCommand.CanExecute(null));
        page.AbandonCommand.Execute(null);

        Assert.NotNull(page.AbandonDialog);
        Assert.Equal("w1", page.AbandonDialog.WorkspaceId);
        Assert.True(page.AbandonDialog.IsOpen);
        Assert.Equal([("w1", W1.Path)], _h.Abandoner.Previews);
    }

    [Fact]
    [Trait("AC", "detail.abandon-button")]
    public void WorkspaceLeavesTheList_DisablesAbandon_LikeOpenFolderAndOpenTerminal()
    {
        Show();
        var page = _h.Create();
        page.Open("w1");
        var changed = false;
        page.AbandonCommand.CanExecuteChanged += (_, _) => changed = true;

        _h.List();

        Assert.True(page.IsGone);
        Assert.False(page.OpenFolderCommand.CanExecute(null));
        Assert.False(page.OpenTerminalCommand.CanExecute(null));
        Assert.False(page.AbandonCommand.CanExecute(null));
        Assert.True(changed);
    }

    // ---------- detail.abandon-dialog ----------

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task Opening_StartsOnePreview_ShowsReading_AndKeepsConfirmDisabledUntilItAnswers()
    {
        Show();
        var gate = new TaskCompletionSource<AbandonPreviewResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _h.Abandoner.PreviewGate = gate;
        var dialog = _h.Dialog("w1");

        var read = dialog.ReadAsync();

        Assert.Equal([("w1", W1.Path)], _h.Abandoner.Previews);
        Assert.Equal("正在檢查會遺失哪些 commit…", dialog.ReadingText);
        Assert.False(dialog.ConfirmCommand.CanExecute(null));

        gate.SetResult(TwoCommits);
        await read;

        Assert.Single(_h.Abandoner.Previews);
        Assert.Null(dialog.ReadingText);
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task TwoLostCommits_ShowTheCount_AndOneShaSubjectLineEach()
    {
        Show();

        var dialog = await ReadDialog(TwoCommits);

        Assert.Equal("會遺失 2 個 commit", dialog.CommitCountText);
        Assert.Equal(["813dc6f feat: one", "9a1b2c3 fix: two"], dialog.Commits);
        Assert.Null(dialog.NoCommitsText);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task TwoLostCommits_InEnglish()
    {
        Show();

        var dialog = await ReadDialog(TwoCommits, AppLocale.English);

        Assert.Equal("2 commits would be lost", dialog.CommitCountText);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task NoLostCommits_SayEveryCommitIsInTheBase()
    {
        Show();

        var dialog = await ReadDialog(Nothing);

        Assert.Equal("沒有會遺失的 commit：分支上的 commit 都已經在 develop 裡。", dialog.NoCommitsText);
        Assert.Null(dialog.CommitCountText);
        Assert.Empty(dialog.Commits);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task ThreeUncommittedFiles_ShowTheUncommittedLine()
    {
        Show();

        var dialog = await ReadDialog(new(new AbandonPreview([], 3), null));

        Assert.Equal("另有 3 個檔案的修改還沒 commit，也會遺失。", dialog.UncommittedText);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task ThreeUncommittedFiles_InEnglish()
    {
        Show();

        var dialog = await ReadDialog(new(new AbandonPreview([], 3), null), AppLocale.English);

        Assert.Equal("3 files have changes that are not committed; they are lost too.", dialog.UncommittedText);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task NoUncommittedFiles_ShowNoUncommittedLine()
    {
        Show();

        var dialog = await ReadDialog(TwoCommits);

        Assert.Null(dialog.UncommittedText);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task FailedPreview_ShowsTheReadError_KeepsConfirmDisabled_AndOffersRetry()
    {
        Show();

        var dialog = await ReadDialog(new(null, "fatal: bad object refs/heads/feat/w1"));

        Assert.Equal(
            "無法檢查會遺失哪些 commit：fatal: bad object refs/heads/feat/w1。沒有這份清單就不能放棄；可以重試，或在終端機執行 sforge abandon。",
            dialog.ReadErrorText);
        Assert.False(dialog.ConfirmCommand.CanExecute(null));
        Assert.True(dialog.CanRetry);
        Assert.True(dialog.RetryCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task Retry_ReadsAgain_AndAGoodAnswerEnablesConfirmAndHidesRetry()
    {
        Show();
        var dialog = await ReadDialog(new(null, "fatal: bad object refs/heads/feat/w1"));
        _h.Abandoner.PreviewResult = TwoCommits;

        await dialog.RetryCommand.ExecuteAsync(null);

        Assert.Equal(2, _h.Abandoner.Previews.Count);
        Assert.Null(dialog.ReadErrorText);
        Assert.False(dialog.CanRetry);
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
        Assert.Equal("會遺失 2 個 commit", dialog.CommitCountText);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task AppSessionInTheWorkspace_ShowsTheAgentNote()
    {
        Show();
        OpenAppSession();

        var dialog = await ReadDialog(TwoCommits);

        Assert.Equal("這個工作區有 app 的 agent 對話，放棄前會先停止它。", dialog.AgentNoteText);
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task NoAppSession_NoAgentNote()
    {
        Show();

        var dialog = await ReadDialog(TwoCommits);

        Assert.Null(dialog.AgentNoteText);
    }

    [Theory]
    [Trait("AC", "detail.abandon-dialog")]
    [InlineData(AgentActivity.Running, "終端機裡的 agent 正在這個工作區工作。app 不會停止它；先在終端機結束它，否則刪除資料夾可能失敗，或它之後會寫進已刪除的資料夾。")]
    [InlineData(AgentActivity.Waiting, "終端機裡的 agent 正在這個工作區等你回覆。app 不會停止它；先在終端機結束它，否則刪除資料夾可能失敗，或它之後會寫進已刪除的資料夾。")]
    public async Task TerminalAgentWorksOrWaits_ShowsItsWarning_AndConfirmStaysEnabled(AgentActivity activity, string warning)
    {
        Show(activity);

        var dialog = await ReadDialog(TwoCommits);

        Assert.Equal(warning, dialog.TerminalWarningText);
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "detail.abandon-dialog")]
    public async Task IdleTerminalAgent_ShowsNoWarning()
    {
        Show(AgentActivity.Idle);

        var dialog = await ReadDialog(TwoCommits);

        Assert.Null(dialog.TerminalWarningText);
    }

    // ---------- detail.abandon-confirm ----------

    [Fact]
    [Trait("AC", "detail.abandon-confirm")]
    public async Task Confirm_EndsTheAppSessionFirst_ThenAbandonsWithTheReason_AndIsBusyMeanwhile()
    {
        Show();
        OpenAppSession();
        var dialog = await ReadDialog(TwoCommits);
        var calls = new List<string>();
        _h.Sessions.OnCall = calls.Add;
        _h.Abandoner.OnCall = calls.Add;
        var gate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _h.Abandoner.AbandonGate = gate;
        dialog.Reason = "x";

        var run = dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["end:w1", "abandon:w1:x"], calls);
        Assert.True(dialog.IsBusy);
        Assert.Equal("正在放棄…（停止 agent、封存、刪除 worktree 和分支）", dialog.BusyText);
        Assert.False(dialog.ConfirmCommand.CanExecute(null));
        Assert.False(dialog.CancelCommand.CanExecute(null));
        Assert.False(dialog.RetryCommand.CanExecute(null));
        Assert.True(dialog.IsOpen);

        gate.SetResult("folder in use");
        await run;
    }

    [Fact]
    [Trait("AC", "detail.abandon-confirm")]
    public async Task AbandonFails_KeepsTheDialogOpen_WithTheReasonAndTheError()
    {
        Show();
        var dialog = await ReadDialog(TwoCommits);
        _h.Abandoner.AbandonResult = "folder in use";
        dialog.Reason = "x";

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal([("w1", (string?)"x")], _h.Abandoner.Abandons);
        Assert.True(dialog.IsOpen);
        Assert.Equal("x", dialog.Reason);
        Assert.Equal("無法放棄：folder in use。關閉使用這個資料夾的程式後再試一次。", dialog.ErrorText);
        Assert.False(dialog.IsBusy);
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
        Assert.Empty(_h.Notifications.Shown);
    }

    [Fact]
    [Trait("AC", "detail.abandon-confirm")]
    public async Task AbandonSucceeds_ClosesTheDialog_ShowsTheWorkspaceList_AndTheSnackbar()
    {
        Show();
        _h.Abandoner.PreviewResult = TwoCommits;
        var page = _h.Create();
        page.Open("w1");
        page.AbandonCommand.Execute(null);
        var dialog = page.AbandonDialog;
        Assert.NotNull(dialog);

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Single(_h.Abandoner.Abandons);
        Assert.False(dialog.IsOpen);
        Assert.Equal(typeof(WorkspacesViewModel), _h.Navigation.Requested[^1]);
        Assert.Equal(["已放棄 Settings import"], _h.Notifications.Shown);
    }

    [Fact]
    [Trait("AC", "detail.abandon-confirm")]
    public async Task Cancel_BeforeConfirming_RunsNothing_AndClosesTheDialog()
    {
        Show();
        OpenAppSession();
        var dialog = await ReadDialog(TwoCommits);

        dialog.CancelCommand.Execute(null);

        Assert.False(dialog.IsOpen);
        Assert.Empty(_h.Abandoner.Abandons);
        Assert.Empty(_h.Sessions.EndedWorkspaces);
    }
}
