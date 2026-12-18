using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

// Expected texts come from the acceptance cases and the prototype (zh-TW), not from Strings.cs.
public class EnvironmentCheckViewModelTests
{
    private const string Root = @"C:\work\meter-fw";
    private const string Setup = "& \"C:\\p\\tools\\sforge.exe\" setup --repo \"C:\\work\\meter-fw\"";

    private readonly FakeSforgeService _sforge = new();
    private readonly FakeCommandRunner _commands = new();
    private readonly FakeTerminalLauncher _terminal = new();
    private readonly FakeClipboard _clipboard = new();

    private EnvironmentCheckViewModel Create(AppLocale locale = AppLocale.TraditionalChinese) =>
        new(Root, _sforge, _commands, _terminal, _clipboard, new Localizer(locale));

    private async Task<EnvironmentCheckViewModel> Checked(DoctorReport report, AppLocale locale = AppLocale.TraditionalChinese)
    {
        _sforge.Then(report);
        var check = Create(locale);
        await check.CheckAsync();
        return check;
    }

    private static CheckRowViewModel Row(EnvironmentCheckViewModel check, string id) =>
        check.MachineRows.Concat(check.RepoRows).Single(r => r.Id == id);

    // ---- envcheck.items ----

    [Fact]
    [Trait("AC", "envcheck.items")]
    public async Task Items_SplitIntoMachineAndRepo_InDoctorOrder_WithTheAppsTitles()
    {
        var check = await Checked(Doctor.Fresh(Root, Setup));

        Assert.Equal(["claude", "plugin", "cli", "git"], check.MachineRows.Select(r => r.Id));
        Assert.Equal(["git-repo", "sforge-config", "git-hooks", "repo-cli"], check.RepoRows.Select(r => r.Id));
        Assert.Equal(["Claude Code", "sforge plugin", "sforge CLI", "git"], check.MachineRows.Select(r => r.Title));
        Assert.Equal("這個 repo 的 sforge 設定", Row(check, "sforge-config").Title);
        Assert.Equal("meter-fw", check.Name);
        Assert.Equal("進入 meter-fw", check.EnterText);
    }

    [Fact]
    [Trait("AC", "envcheck.items")]
    public async Task Items_OkRow_HasLocalizedDetailAndNoReason()
    {
        var check = await Checked(Doctor.Fresh(Root, Setup));

        var claude = Row(check, "claude");
        Assert.Equal(DoctorStatus.Ok, claude.Status);
        Assert.Equal("2.1.339（需要 2.1.280 以上）", claude.Detail);
        Assert.Null(claude.Why);
        Assert.Equal("2.56.0", Row(check, "git").Detail);
    }

    [Fact]
    [Trait("AC", "envcheck.items")]
    public async Task Items_RowThatIsNotOk_ShowsItsReasonAndLocalizedDetail()
    {
        var check = await Checked(Doctor.Fresh(Root, Setup));

        var config = Row(check, "sforge-config");
        Assert.Equal(DoctorStatus.Block, config.Status);
        Assert.Equal("要先解決", config.StatusText);
        Assert.Equal("還沒啟用 sforge（沒有 .sforge.json）", config.Detail);
        Assert.Equal("設定檔（.sforge.json）告訴 sforge base 分支、平台和 worktree 資料夾；沒有它就不能開始任務。", config.Why);
        Assert.Equal("還沒設定 core.hooksPath：sforge 的 git hooks 不會執行", Row(check, "git-hooks").Detail);
        Assert.Equal("這個 clone 沒有記錄 sforge.exe", Row(check, "repo-cli").Detail);
    }

    [Fact]
    [Trait("AC", "envcheck.items")]
    public async Task Items_WaitRow_SaysWhatItWaitsFor()
    {
        var check = await Checked(Doctor.Report(
        [
            .. Doctor.MachineOk(),
            Doctor.Item("git-repo", DoctorStatus.Block),
            Doctor.Item("git-hooks", DoctorStatus.Wait, waitsFor: ["git-repo"]),
        ]));

        Assert.Equal("這個資料夾不在 git repo 裡", Row(check, "git-repo").Detail);
        var hooks = Row(check, "git-hooks");
        Assert.Equal("等「git repo」", hooks.Detail);
        Assert.Equal("等待中", hooks.StatusText);
    }

    [Fact]
    [Trait("AC", "envcheck.items")]
    public async Task Items_UnknownIdOrState_FallsBackToTheCliText()
    {
        var check = await Checked(Doctor.Report(
            Doctor.Item("future-check", DoctorStatus.Need, title: "A future check", detail: "Something new.", why: "Because."),
            Doctor.Machine("claude", DoctorStatus.Block) with { Detail = "Claude Code is not installed or not on PATH." }));

        var future = Row(check, "future-check");
        Assert.Equal("A future check", future.Title);
        Assert.Equal("Something new.", future.Detail);
        Assert.Equal("Because.", future.Why);
        Assert.Equal("Claude Code is not installed or not on PATH.", Row(check, "claude").Detail);
    }

    // ---- envcheck.enter-rule ----

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task EnterRule_RedItem_BlocksEnter()
    {
        var check = await Checked(Doctor.Fresh(Root, Setup));

        Assert.False(check.CanEnter);
        Assert.False(check.EnterCommand.CanExecute(null));
        Assert.Equal("有 1 項要先解決（紅色），app 才能啟動 agent。", check.Summary);
        Assert.True(check.SummaryIsWarning);
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task EnterRule_OnlyOrangeItems_AllowEnter()
    {
        var check = await Checked(Doctor.Report(
        [
            .. Doctor.MachineOk(),
            Doctor.Item("git-repo", DoctorStatus.Ok),
            Doctor.Item("git-hooks", DoctorStatus.Need, fix: Doctor.AppFix("setup", Setup)),
            Doctor.Item("repo-cli", DoctorStatus.Need, fix: Doctor.AppFix("setup", Setup)),
        ]));

        Assert.True(check.CanEnter);
        Assert.Equal("還有 2 項要處理。", check.Summary);
        Assert.False(check.SummaryIsWarning);
        Assert.Equal(2, check.NeedCount);
        Assert.False(check.AllOk);
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task EnterRule_AllOk_AllowsEnter()
    {
        var check = await Checked(Doctor.AllOk(Root));

        Assert.True(check.AllOk);
        Assert.True(check.CanEnter);
        Assert.Equal("都準備好了。", check.Summary);
        Assert.Equal(0, check.NeedCount);
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task Enter_RaisesEnterRequested_BackRaisesBackRequested()
    {
        var check = await Checked(Doctor.AllOk(Root));
        var entered = 0;
        var back = 0;
        check.EnterRequested += (_, _) => entered++;
        check.BackRequested += (_, _) => back++;

        check.EnterCommand.Execute(null);
        check.BackCommand.Execute(null);

        Assert.Equal(1, entered);
        Assert.Equal(1, back);
    }

    // ---- envcheck.app-fix ----

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task AppFix_SameCommands_OneButtonOnTheFirstRow_OthersSayTheyGoTogether()
    {
        var check = await Checked(Doctor.Fresh(Root, Setup));

        Assert.Equal("啟用 sforge…", Row(check, "sforge-config").FixLabel);
        foreach (var id in new[] { "git-hooks", "repo-cli" })
        {
            Assert.Null(Row(check, id).FixLabel);
            Assert.Equal("和「這個 repo 的 sforge 設定」一起處理", Row(check, id).SharedHint);
        }
    }

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task AppFix_SetupOfARedItem_ExplainsFirst_CancelRunsNothing()
    {
        var check = await Checked(Doctor.Fresh(Root, Setup));

        await Row(check, "sforge-config").FixCommand!.ExecuteAsync(null);

        Assert.StartsWith("啟用 sforge 會做這些事", check.ConfirmText, StringComparison.Ordinal);
        Assert.Equal("啟用", check.ConfirmOkText);
        Assert.Empty(_commands.Runs);

        check.ConfirmCancelCommand.Execute(null);

        Assert.Null(check.ConfirmText);
        Assert.Empty(_commands.Runs);
    }

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task AppFix_Confirmed_RunsTheCommandsInTheirFolder_ThenChecksAgain()
    {
        _sforge.Then(Doctor.Fresh(Root, Setup)).Then(Doctor.AfterSetup(Root));
        var check = Create();
        await check.CheckAsync();

        await Row(check, "sforge-config").FixCommand!.ExecuteAsync(null);
        await check.ConfirmOkCommand.ExecuteAsync(null);

        var run = Assert.Single(_commands.Runs);
        Assert.Equal([Setup], run.Commands);
        Assert.Equal(2, _sforge.Checked.Count);
        Assert.Equal(DoctorStatus.Need, Row(check, "sforge-config").Status);
        Assert.Equal(DoctorStatus.Ok, Row(check, "git-hooks").Status);
        Assert.True(check.CanEnter);
    }

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task AppFix_OfAnOrangeItem_RunsAtOnce_WithASpinner()
    {
        var fix = Doctor.AppFix("setup", Setup);
        _sforge.Then(Doctor.Report([.. Doctor.MachineOk(), Doctor.Item("git-repo", DoctorStatus.Ok), Doctor.Item("git-hooks", DoctorStatus.Need, fix: fix)]))
            .Then(Doctor.AllOk(Root));
        var check = Create();
        await check.CheckAsync();
        var hooks = Row(check, "git-hooks");
        Assert.Equal("設定這台電腦", hooks.FixLabel);

        _commands.Gate = new TaskCompletionSource();
        var running = hooks.FixCommand!.ExecuteAsync(null);

        Assert.Null(check.ConfirmText);
        Assert.True(hooks.IsBusy);
        _commands.Gate.SetResult();
        await running;
        Assert.Single(_commands.Runs);
        Assert.True(check.AllOk);
    }

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task AppFix_WithConfirmText_AsksFirst()
    {
        var fix = Doctor.AppFix("setup", Setup + " --replace-hooks-path", confirm: "core.hooksPath is already '.husky'. ...");
        var check = await Checked(Doctor.Report(
        [
            .. Doctor.MachineOk(),
            Doctor.Item("git-repo", DoctorStatus.Ok),
            Doctor.Item("git-hooks", DoctorStatus.Need, facts: new() { ["hooksPath"] = ".husky", ["expected"] = "C:/r/.git/sforge-hooks" }, fix: fix),
        ]));
        var hooks = Row(check, "git-hooks");
        Assert.Equal("取代成 sforge 的 hooks", hooks.FixLabel);
        Assert.Equal("core.hooksPath 目前是 .husky，sforge 會取代它", hooks.Detail);

        await hooks.FixCommand!.ExecuteAsync(null);

        Assert.Equal("core.hooksPath 目前是 .husky。git 只會執行一個 hooks 資料夾，取代後原本的 hook 不會再執行。要換成 sforge 的 hooks 嗎？", check.ConfirmText);
        Assert.Equal("取代", check.ConfirmOkText);
        Assert.Empty(_commands.Runs);

        await check.ConfirmOkCommand.ExecuteAsync(null);

        Assert.Single(_commands.Runs);
    }

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task AppFix_ThatFails_ShowsItsOutputUnderTheRow()
    {
        var report = Doctor.Fresh(Root, Setup);
        _sforge.Then(report).Then(report);
        var check = Create();
        await check.CheckAsync();
        _commands.Outcome = new CommandOutcome(false, "boom");

        await Row(check, "sforge-config").FixCommand!.ExecuteAsync(null);
        await check.ConfirmOkCommand.ExecuteAsync(null);

        var output = Row(check, "sforge-config").Output;
        Assert.NotNull(output);
        Assert.StartsWith("沒有成功：", output, StringComparison.Ordinal);
        Assert.Contains("boom", output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task AppFix_ThatLeavesItsItemNotOk_ShowsTheOutput()
    {
        var report = Doctor.Fresh(Root, Setup);
        _sforge.Then(report).Then(report);
        var check = Create();
        await check.CheckAsync();
        _commands.Outcome = new CommandOutcome(true, "Warnings:\n- The base branch 'develop' exists neither locally nor on 'origin'.");

        await Row(check, "sforge-config").FixCommand!.ExecuteAsync(null);
        await check.ConfirmOkCommand.ExecuteAsync(null);

        var output = Row(check, "sforge-config").Output;
        Assert.NotNull(output);
        Assert.StartsWith("執行結果：", output, StringComparison.Ordinal);
        Assert.Contains("develop", output, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("AC", "envcheck.app-fix")]
    [InlineData("github", "推送並開 PR")]
    [InlineData("gitlab", "推送並開 MR")]
    public async Task AppFix_OpenSetupPr_IsLabelledByPlatform(string platform, string label)
    {
        var check = await Checked(Doctor.Report(
            Doctor.Item("sforge-config", DoctorStatus.Need, facts: new() { ["branch"] = "chore/sforge-setup", ["platform"] = platform, ["worktree"] = @"C:\w" },
                fix: Doctor.AppFix("open-setup-pr", "git push -u origin chore/sforge-setup", cwd: @"C:\w"))));

        Assert.Equal(label, Row(check, "sforge-config").FixLabel);
        Assert.Equal("設定在 chore/sforge-setup，等合併進 base 分支", Row(check, "sforge-config").Detail);
    }

    // ---- envcheck.terminal-fix ----

    [Fact]
    [Trait("AC", "envcheck.terminal-fix")]
    public async Task TerminalFix_ShowsItsCommands_CopyPutsThemOnTheClipboard()
    {
        var check = await Checked(Doctor.AfterSetup(Root));
        var config = Row(check, "sforge-config");

        Assert.Null(config.FixLabel);
        Assert.Equal(["git switch develop", "git merge --no-ff chore/sforge-setup"], config.TerminalCommands!.ReplaceLineEndings("\n").Split('\n'));

        config.CopyCommand!.Execute(null);

        Assert.Equal(["git switch develop", "git merge --no-ff chore/sforge-setup"], _clipboard.Text!.ReplaceLineEndings("\n").Split('\n'));
    }

    [Theory]
    [Trait("AC", "clipboard.envcheck-feedback")]
    [InlineData(AppLocale.TraditionalChinese, "沒有複製成功：剪貼簿目前無法使用，請再按一次", "已複製指令")]
    [InlineData(AppLocale.English, "Not copied: the clipboard is not available. Try again.", "Commands copied")]
    public async Task TerminalFix_Copy_SaysItsResultInTheRow(AppLocale locale, string refused, string copied)
    {
        var check = await Checked(Doctor.AfterSetup(Root), locale);
        var config = Row(check, "sforge-config");
        var rows = check.MachineRows.Concat(check.RepoRows).ToList();
        Assert.All(rows, r => Assert.Null(r.CopyMessage));

        _clipboard.Refuses = true;
        config.CopyCommand!.Execute(null);
        Assert.Equal(refused, config.CopyMessage);

        _clipboard.Refuses = false;
        config.CopyCommand.Execute(null);
        Assert.Equal(copied, config.CopyMessage);
        Assert.All(rows.Where(r => r != config), r => Assert.Null(r.CopyMessage));
    }

    [Fact]
    [Trait("AC", "envcheck.terminal-fix")]
    public async Task TerminalFix_OpenTerminal_StartsItInTheFolder_AndWaitsForTheDeveloper()
    {
        var check = await Checked(Doctor.AfterSetup(Root));
        var config = Row(check, "sforge-config");

        config.OpenTerminalCommand!.Execute(null);

        var opened = Assert.Single(_terminal.Opened);
        Assert.Equal(["git switch develop", "git merge --no-ff chore/sforge-setup"], opened.Commands);
        Assert.Equal(Root, opened.WorkingDirectory);
        Assert.True(config.IsWaitingForTerminal);
    }

    [Fact]
    [Trait("AC", "envcheck.terminal-fix")]
    public async Task TerminalFix_WindowActivatedAfterATerminalWasOpened_ChecksAgainOnce()
    {
        _sforge.Then(Doctor.AfterSetup(Root)).Then(Doctor.AllOk(Root));
        var check = Create();
        await check.CheckAsync();

        await check.OnWindowActivatedAsync();
        Assert.Single(_sforge.Checked);

        Row(check, "sforge-config").OpenTerminalCommand!.Execute(null);
        await check.OnWindowActivatedAsync();
        await check.OnWindowActivatedAsync();

        Assert.Equal(2, _sforge.Checked.Count);
        Assert.True(check.AllOk);
    }

    [Fact]
    [Trait("AC", "envcheck.terminal-fix")]
    public async Task TerminalFix_WithoutCommands_ShowsGuidance()
    {
        var check = await Checked(Doctor.Report(
            Doctor.Machine("host-login", DoctorStatus.Need, new() { ["platform"] = "unknown", ["host"] = "git.corp.local" },
                new DoctorFix(DoctorFixKind.Terminal, null, "Set \"platform\" in .sforge.json to github, gitlab, or none", [], null, null))));

        var row = Row(check, "host-login");
        Assert.Equal("代管平台", row.Title);
        Assert.Null(row.TerminalCommands);
        Assert.Equal("在 .sforge.json 把 platform 設成 github、gitlab 或 none", row.Guidance);
    }

    [Fact]
    [Trait("AC", "envcheck.terminal-fix")]
    public async Task InstallPlugin_WithoutCommands_IsHandedToATerminal_WithTheMarketplaceCommands()
    {
        var check = await Checked(Doctor.Report(
            Doctor.Machine("plugin", DoctorStatus.Block, fix: new DoctorFix(DoctorFixKind.App, "install-plugin", "Install the sforge plugin", [], null, null))));

        var row = Row(check, "plugin");
        Assert.Null(row.FixLabel);
        Assert.Equal(["claude plugin marketplace add initialapex/sforge", "claude plugin install sforge@sforge"],
            row.TerminalCommands!.ReplaceLineEndings("\n").Split('\n'));
    }

    // ---- envcheck.cli-problem ----

    [Fact]
    [Trait("AC", "envcheck.cli-problem")]
    public async Task CliNotFound_IsAWarning_NamingThePlacesLookedAt()
    {
        _sforge.Then(new CheckOutcome(null, CheckProblem.CliNotFound, null, ["--sforge", "git config sforge.exe", "sforge plugin"], string.Empty));
        var check = Create();
        await check.CheckAsync();

        Assert.NotNull(check.CliError);
        Assert.StartsWith("找不到 sforge CLI。", check.CliError, StringComparison.Ordinal);
        Assert.Contains("git config sforge.exe", check.CliError, StringComparison.Ordinal);
        Assert.Contains("sforge plugin", check.CliError, StringComparison.Ordinal);
        Assert.False(check.CanEnter);
        Assert.Empty(check.MachineRows);
    }

    [Fact]
    [Trait("AC", "envcheck.cli-problem")]
    public async Task CliTooOld_SaysWhichExeAndTheVersionNeeded()
    {
        _sforge.Then(new CheckOutcome(null, CheckProblem.CliTooOld, @"C:\p\tools\sforge.exe", [], "Unknown command 'doctor'."));
        var check = Create();
        await check.CheckAsync();

        Assert.Equal(@"這個 sforge CLI（C:\p\tools\sforge.exe）太舊，app 需要 0.3.0 以上。", check.CliError);
        Assert.False(check.CanEnter);
    }

    [Fact]
    [Trait("AC", "envcheck.cli-problem")]
    public async Task CliFailed_ShowsItsMessage_RecheckClearsIt()
    {
        _sforge.Then(new CheckOutcome(null, CheckProblem.CliFailed, @"C:\t\sforge.exe", [], "timed out"))
            .Then(Doctor.AllOk(Root));
        var check = Create();
        await check.CheckAsync();

        Assert.Equal("sforge doctor 沒有回應：timed out", check.CliError);

        await check.RecheckCommand.ExecuteAsync(null);

        Assert.Null(check.CliError);
        Assert.True(check.AllOk);
    }

    // ---- envcheck.app-cli-version ----

    private static DoctorReport PinnedCli() => Doctor.Report(
    [
        Doctor.Machine("claude", DoctorStatus.Ok, new() { ["version"] = "2.1.339", ["minimum"] = "2.1.280" }),
        Doctor.Machine("cli", DoctorStatus.Ok, new() { ["version"] = "0.3.0", ["pinned"] = "0.3.0", ["path"] = @"C:\p\tools\sforge.exe" }),
        .. Doctor.RepoOk(Root),
    ]);

    private async Task<string> CliDetail(string? exePath, string? exeVersion)
    {
        _sforge.Then(new CheckOutcome(PinnedCli(), CheckProblem.None, exePath, [], string.Empty, exeVersion));
        var check = Create();
        await check.CheckAsync();
        return Row(check, "cli").Detail;
    }

    [Fact]
    [Trait("AC", "envcheck.app-cli-version")]
    public async Task AppCli_AnotherExeAndVersion_IsNamedOnTheCliRow()
    {
        Assert.Equal("0.3.0（plugin 指定 0.3.0）· app 用 0.3.0-alpha5-6-gbb5ff57", await CliDetail(@"C:\a\sforge.exe", "0.3.0-alpha5-6-gbb5ff57"));
    }

    [Fact]
    [Trait("AC", "envcheck.app-cli-version")]
    public async Task AppCli_ThePinnedExeItself_LeavesTheRowUnchanged()
    {
        Assert.Equal("0.3.0（plugin 指定 0.3.0）", await CliDetail("c:/P/tools/sforge.exe", "0.3.0"));
    }

    [Fact]
    [Trait("AC", "envcheck.app-cli-version")]
    public async Task AppCli_AnotherExeOfTheSameVersion_IsStillNamed()
    {
        Assert.Equal("0.3.0（plugin 指定 0.3.0）· app 用 0.3.0", await CliDetail(@"C:\a\sforge.exe", "0.3.0"));
    }

    [Fact]
    [Trait("AC", "envcheck.app-cli-version")]
    public async Task AppCli_VersionNotRead_LeavesTheRowUnchanged()
    {
        Assert.Equal("0.3.0（plugin 指定 0.3.0）", await CliDetail(@"C:\a\sforge.exe", null));
    }
}
