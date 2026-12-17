using Sforge.App.Core.Clone;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public class CloneViewModelTests
{
    private const string Data = @"C:\data";
    private const string Profile = @"C:\Users\dev";
    private const string DefaultParent = @"C:\Users\dev\source\repos";
    private const string Ssh = "git@github.com:acme/meter-fw.git";
    private const string GitSsh = @"C:\Program Files\Git\usr\bin\ssh.exe";

    private readonly FakeGitCloner _cloner = new();
    private readonly FakeSshHostKeys _keys = new();
    private readonly FakeFileSystem _files = new();
    private readonly FakeFolderPicker _picker = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly FakeTerminalLauncher _terminal = new();
    private readonly List<ClonedFolder> _cloned = [];
    private int _backs;

    private CloneViewModel Create()
    {
        var clone = new CloneViewModel(
            _cloner, _keys, new CloneSettings(Data, _files), new RecentFolders(Data, _files), _files, _picker, _clipboard, _terminal,
            new Localizer(AppLocale.TraditionalChinese), Profile);
        clone.Cloned += (_, folder) => _cloned.Add(folder);
        clone.BackRequested += (_, _) => _backs++;
        return clone;
    }

    private CloneViewModel Filled(string url = Ssh)
    {
        var clone = Create();
        clone.Url = url;
        return clone;
    }

    // ---- clone.form ----

    [Fact]
    [Trait("AC", "clone.form")]
    public void FirstOpen_SuggestsSourceRepos_AndExplainsTheAddress()
    {
        var clone = Create();

        Assert.Equal(DefaultParent, clone.Parent);
        Assert.Equal(string.Empty, clone.Url);
        Assert.Equal("SSH（git@github.com:org/repo.git、ssh://…）或 HTTPS 都可以。", clone.UrlInfo);
        Assert.False(clone.UrlInfoIsError);
        Assert.False(clone.CanClone);
        Assert.False(clone.CloneCommand.CanExecute(null));
        Assert.Equal(CloneState.Form, clone.State);
        Assert.True(clone.IsFormEnabled);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void SavedParent_IsSuggested()
    {
        new CloneSettings(Data, _files).SaveLastParent(@"D:\src");

        Assert.Equal(@"D:\src", Create().Parent);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void Address_IsParsedAsTyped_AndNamesTheFolder()
    {
        var clone = Filled();

        Assert.Equal("SSH · github.com · acme/meter-fw", clone.UrlInfo);
        Assert.False(clone.UrlInfoIsError);
        Assert.Equal("meter-fw", clone.Name);
        Assert.Equal(@"會 clone 到 C:\Users\dev\source\repos\meter-fw", clone.DestinationText);
        Assert.False(clone.DestinationIsError);
        Assert.True(clone.CanClone);
        Assert.True(clone.CloneCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void HttpsAddress_IsParsedToo()
    {
        var clone = Filled("https://github.com/initialapex/sforge-app.git");

        Assert.Equal("HTTPS · github.com · initialapex/sforge-app", clone.UrlInfo);
        Assert.Equal("sforge-app", clone.Name);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void TextThatIsNotAnAddress_IsAWarning_AndBlocksTheClone()
    {
        var clone = Filled("github.com/acme/x");

        Assert.StartsWith("看不出是 git 位址。", clone.UrlInfo);
        Assert.True(clone.UrlInfoIsError);
        Assert.False(clone.CanClone);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void EditedName_StaysWhenTheAddressChanges()
    {
        var clone = Filled();
        clone.Name = "x";

        clone.Url = "git@github.com:acme/other.git";

        Assert.Equal("x", clone.Name);
        Assert.Equal(@"會 clone 到 C:\Users\dev\source\repos\x", clone.DestinationText);
    }

    [Theory]
    [Trait("AC", "clone.form")]
    [InlineData("a:b", "資料夾名稱不能有 \\ / : * ? \" < > |")]
    [InlineData("CON", "「CON」是 Windows 保留的名稱")]
    [InlineData("x.", "資料夾名稱不能以空白或句點結尾")]
    public void UnusableName_IsAWarning_AndBlocksTheClone(string name, string message)
    {
        var clone = Filled();

        clone.Name = name;

        Assert.Equal(message, clone.DestinationText);
        Assert.True(clone.DestinationIsError);
        Assert.False(clone.CanClone);
        Assert.False(clone.CloneCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void FolderThatHasFiles_BlocksTheClone()
    {
        var destination = DefaultParent + @"\meter-fw";
        _files.Directories.Add(destination);
        _files.Files[destination + @"\readme.md"] = "x";

        var clone = Filled();

        Assert.Equal(destination + " 已經存在而且不是空的。換個名稱，或回開始畫面直接開啟那個資料夾。", clone.DestinationText);
        Assert.True(clone.DestinationIsError);
        Assert.False(clone.CanClone);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void EmptyExistingFolder_IsAllowed()
    {
        _files.Directories.Add(DefaultParent + @"\meter-fw");

        var clone = Filled();

        Assert.False(clone.DestinationIsError);
        Assert.True(clone.CanClone);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void EmptyParent_BlocksTheClone()
    {
        var clone = Filled();

        clone.Parent = "  ";

        Assert.False(clone.CanClone);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void Browse_TakesThePickedFolder_AndCancelKeepsTheParent()
    {
        var clone = Filled();
        _picker.Answer = @"D:\src";

        clone.BrowseCommand.Execute(null);
        Assert.Equal(@"D:\src", clone.Parent);
        Assert.Equal(@"會 clone 到 D:\src\meter-fw", clone.DestinationText);

        _picker.Answer = null;
        clone.BrowseCommand.Execute(null);
        Assert.Equal(@"D:\src", clone.Parent);
    }

    [Fact]
    [Trait("AC", "clone.form")]
    public void Back_AsksToLeave()
    {
        var clone = Create();

        clone.BackCommand.Execute(null);

        Assert.Equal(1, _backs);
    }

    // ---- clone.flow ----

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task Clone_ShowsConnectingThenProgress_WithTheFieldsDisabled()
    {
        var clone = Filled();
        _cloner.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var run = clone.CloneCommand.ExecuteAsync(null);
        await Eventually.Until(() => _cloner.Calls.Count == 1, "the clone to start");

        Assert.Equal((Ssh, DefaultParent + @"\meter-fw"), _cloner.Calls[0]);
        Assert.Equal(CloneState.Connecting, clone.State);
        Assert.False(clone.IsFormEnabled);
        Assert.True(clone.IsRunning);
        Assert.Equal("連線 github.com…", clone.StatusText);

        _cloner.Progress!.Report(new CloneProgress(ClonePhase.Receiving, 45, 134, 297));
        await Eventually.Until(() => clone.State == CloneState.Receiving, "receiving");
        Assert.Equal("下載中 45%", clone.StatusText);
        Assert.Equal(45, clone.ProgressPercent);
        Assert.Equal("Receiving objects 134/297", clone.ProgressDetail);

        _cloner.Progress.Report(new CloneProgress(ClonePhase.CheckingOut, 12, 14, 109));
        await Eventually.Until(() => clone.State == CloneState.CheckingOut, "checking out");
        Assert.Equal("下載完成", clone.StatusText);
        Assert.Equal("取出檔案…", clone.ProgressDetail);

        _cloner.Gate.SetResult();
        await run;
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task Success_RemembersTheParentAndTheFolder_AndRaisesCloned()
    {
        var destination = DefaultParent + @"\meter-fw";
        var clone = Filled();
        _cloner.Then(CloneFailure.None, branch: "develop");

        await clone.CloneCommand.ExecuteAsync(null);
        _files.Directories.Add(destination);

        var cloned = Assert.Single(_cloned);
        Assert.Equal(destination, cloned.Folder);
        Assert.Equal("develop", cloned.Branch);
        Assert.Equal(Ssh, cloned.Address.Url);
        Assert.Equal(destination, new RecentFolders(Data, _files).Load()[0]);
        Assert.Equal(DefaultParent, new CloneSettings(Data, _files).LoadLastParent());
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task UnknownHost_ShowsTheFingerprint_AndTrustClonesAgain()
    {
        var clone = Filled();
        _cloner.Then(CloneFailure.HostKeyUnknown, "Host key verification failed.").Then(CloneFailure.None, branch: "main");

        await clone.CloneCommand.ExecuteAsync(null);

        Assert.Equal(CloneState.HostKey, clone.State);
        Assert.Equal("第一次連 github.com", clone.HostKeyTitle);
        Assert.Equal("SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU", clone.Fingerprint);
        Assert.Equal("ED25519", clone.KeyType);
        Assert.False(clone.IsFormEnabled);
        Assert.Empty(_keys.Trusted);
        Assert.True(clone.TrustCommand.CanExecute(null));

        await clone.TrustCommand.ExecuteAsync(null);

        Assert.Equal([_keys.Key!], _keys.Trusted);
        Assert.Equal(2, _cloner.Calls.Count);
        Assert.Single(_cloned);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task UnknownHost_Cancel_TrustsNothing()
    {
        var clone = Filled();
        _cloner.Then(CloneFailure.HostKeyUnknown, "Host key verification failed.");
        await clone.CloneCommand.ExecuteAsync(null);

        clone.HostKeyCancelCommand.Execute(null);

        Assert.Equal(CloneState.Form, clone.State);
        Assert.True(clone.IsFormEnabled);
        Assert.Empty(_keys.Trusted);
        Assert.Single(_cloner.Calls);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task UnknownHost_ThatCannotBeScanned_ShowsTheFailure()
    {
        _keys.Key = null;
        var clone = Filled();
        _cloner.Then(CloneFailure.HostKeyUnknown, "Host key verification failed.\nfatal: Could not read from remote repository.");

        await clone.CloneCommand.ExecuteAsync(null);

        Assert.Equal(CloneState.Failed, clone.State);
        Assert.Contains("Host key verification failed.", clone.ErrorText);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task ChangedHostKey_IsAWarning_WithoutTrust()
    {
        var clone = Filled();
        _cloner.Then(CloneFailure.HostKeyChanged, "WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED!");

        await clone.CloneCommand.ExecuteAsync(null);

        Assert.Equal(CloneState.HostChanged, clone.State);
        Assert.Equal("SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU", clone.Fingerprint);
        Assert.False(clone.TrustCommand.CanExecute(null));
        Assert.Empty(_keys.Trusted);

        clone.UseHttpsCommand.Execute(null);

        Assert.Equal("https://github.com/acme/meter-fw.git", clone.Url);
        Assert.Equal(CloneState.Form, clone.State);
        Assert.Empty(_keys.Trusted);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task LoginFailure_GivesTheSshTest_CopyAndTerminal()
    {
        var clone = Filled();
        _cloner.Then(CloneFailure.AuthFailed, "git@github.com: Permission denied (publickey).");

        await clone.CloneCommand.ExecuteAsync(null);

        const string test = "& \"C:\\Program Files\\Git\\usr\\bin\\ssh.exe\" -T git@github.com";
        Assert.Equal(CloneState.AuthFailed, clone.State);
        Assert.Equal("SSH 驗證失敗", clone.AuthTitle);
        Assert.Equal(test, clone.SshTestCommand);

        clone.CopyTestCommand.Execute(null);
        Assert.Equal(test, _clipboard.Text);
        Assert.Equal("已複製指令", clone.Message);

        clone.OpenTerminalTestCommand.Execute(null);
        Assert.Equal([test], Assert.Single(_terminal.Opened).Commands);
    }

    [Fact]
    [Trait("AC", "clipboard.clone-failure")]
    public async Task CopyTest_WhenTheClipboardRefuses_SaysSo()
    {
        var clone = Filled();
        _cloner.Then(CloneFailure.AuthFailed, "git@github.com: Permission denied (publickey).");
        await clone.CloneCommand.ExecuteAsync(null);
        _clipboard.Refuses = true;

        clone.CopyTestCommand.Execute(null);

        Assert.Equal("沒有複製成功：剪貼簿目前無法使用，請再按一次", clone.Message);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task LoginFailure_WithAPort_TestsThatPort()
    {
        var clone = Filled("ssh://git@git.corp.local:2222/fw/meter-fw");
        _cloner.Then(CloneFailure.AuthFailed, "git@git.corp.local: Permission denied (publickey).");

        await clone.CloneCommand.ExecuteAsync(null);

        Assert.Equal("& \"C:\\Program Files\\Git\\usr\\bin\\ssh.exe\" -T git@git.corp.local -p 2222", clone.SshTestCommand);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task LoginFailure_UseHttps_RewritesTheAddress()
    {
        var clone = Filled();
        _cloner.Then(CloneFailure.AuthFailed, "git@github.com: Permission denied (publickey).");
        await clone.CloneCommand.ExecuteAsync(null);

        clone.UseHttpsCommand.Execute(null);

        Assert.Equal("https://github.com/acme/meter-fw.git", clone.Url);
        Assert.Equal("meter-fw", clone.Name);
        Assert.Equal(CloneState.Form, clone.State);
        Assert.Equal("已改成 HTTPS 位址；登入會由 Git Credential Manager 的視窗處理", clone.Message);
        Assert.True(clone.CanClone);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task LoginFailure_Retry_ClonesAgain()
    {
        var clone = Filled();
        _cloner.Then(CloneFailure.AuthFailed, "git@github.com: Permission denied (publickey).");
        await clone.CloneCommand.ExecuteAsync(null);

        await clone.RetryCommand.ExecuteAsync(null);

        Assert.Equal(2, _cloner.Calls.Count);
        Assert.Single(_cloned);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task OtherFailure_ShowsGitsOutput_AndRetry()
    {
        var clone = Filled("https://github.com/acme/meter-fw.git");
        _cloner.Then(CloneFailure.Other, "Cloning into 'x'...\nremote: Repository not found.\nfatal: repository 'https://github.com/acme/meter-fw.git/' not found\n");

        await clone.CloneCommand.ExecuteAsync(null);

        Assert.Equal(CloneState.Failed, clone.State);
        Assert.StartsWith("clone 沒有成功：", clone.ErrorText);
        Assert.Contains("fatal: repository 'https://github.com/acme/meter-fw.git/' not found", clone.ErrorText);
        Assert.Empty(_cloned);

        await clone.RetryCommand.ExecuteAsync(null);
        Assert.Equal(2, _cloner.Calls.Count);
    }

    [Fact]
    [Trait("AC", "clone.flow")]
    public async Task Stop_CancelsTheClone_AndReturnsToTheForm()
    {
        var clone = Filled();
        _cloner.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = clone.CloneCommand.ExecuteAsync(null);
        await Eventually.Until(() => _cloner.Calls.Count == 1, "the clone to start");

        clone.StopCommand.Execute(null);
        await run;

        Assert.True(_cloner.Token.IsCancellationRequested);
        Assert.Equal(CloneState.Form, clone.State);
        Assert.True(clone.IsFormEnabled);
        Assert.Equal("已取消，下載到一半的資料夾會刪掉", clone.Message);
        Assert.Empty(_cloned);
    }
}
