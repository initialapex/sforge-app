using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public class StartViewModelTests
{
    private const string Data = @"C:\data";
    private const string MachineFolder = @"C:\Users\dev";

    private readonly FakeFileSystem _files = new();
    private readonly FakeSforgeService _sforge = new();
    private readonly FakeFolderPicker _picker = new();
    private readonly List<string> _chosen = [];

    private StartViewModel Create()
    {
        var start = new StartViewModel(new RecentFolders(Data, _files), _sforge, _picker, _files, new Localizer(AppLocale.TraditionalChinese), MachineFolder);
        start.FolderChosen += (_, folder) => _chosen.Add(folder);
        return start;
    }

    private string Folder(string name)
    {
        var path = @"C:\work\" + name;
        _files.Directories.Add(path);
        return path;
    }

    // ---- start.recent-list ----

    [Fact]
    [Trait("AC", "start.recent-list")]
    public async Task Recent_ShowsNamePathAndBadge_NewestFirst()
    {
        var a = Folder("device-app");
        var b = Folder("firmware-x");
        var c = Folder("meter-fw");
        var recent = new RecentFolders(Data, _files);
        recent.Add(c);
        recent.Add(b);
        recent.Add(a);
        _sforge.Badges[a] = new FolderBadge(true, 2);
        _sforge.Badges[b] = new FolderBadge(true, 0);
        _sforge.Badges[c] = new FolderBadge(false, null);
        _sforge.Then(Doctor.Report(Doctor.MachineOk()));
        var start = Create();

        await start.LoadAsync();

        Assert.Equal(["device-app", "firmware-x", "meter-fw"], start.Recent.Select(r => r.Name));
        Assert.Equal([a, b, c], start.Recent.Select(r => r.Path));
        Assert.Equal(["StartRecent0", "StartRecent1", "StartRecent2"], start.Recent.Select(r => r.AutomationId));
        Assert.Equal(["2 個工作區", "沒有工作區", "還沒啟用 sforge"], start.Recent.Select(r => r.Badge));
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public async Task Recent_Clicked_ChoosesThatFolder()
    {
        var a = Folder("device-app");
        new RecentFolders(Data, _files).Add(a);
        _sforge.Then(Doctor.Report(Doctor.MachineOk()));
        var start = Create();
        await start.LoadAsync();

        start.Recent[0].OpenCommand.Execute(null);

        Assert.Equal([a], _chosen);
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public async Task Recent_FolderThatNoLongerExists_IsNotShown()
    {
        var a = Folder("device-app");
        var gone = Folder("gone");
        var recent = new RecentFolders(Data, _files);
        recent.Add(gone);
        recent.Add(a);
        _files.Directories.Remove(gone);
        _sforge.Then(Doctor.Report(Doctor.MachineOk()));
        var start = Create();

        await start.LoadAsync();

        Assert.Equal([a], start.Recent.Select(r => r.Path));
    }

    // ---- start.machine-line ----

    [Fact]
    [Trait("AC", "start.machine-line")]
    public async Task MachineLine_AllOk_NamesTheVersions()
    {
        _sforge.Then(Doctor.Report([.. Doctor.MachineOk(), Doctor.Item("git-repo", DoctorStatus.Block)]));
        var start = Create();

        await start.LoadAsync();

        Assert.Equal("這台電腦：Claude Code 2.1.339 · sforge 0.2.0 · git 2.56.0", start.MachineStatus);
        Assert.False(start.MachineStatusIsWarning);
        Assert.Equal([MachineFolder], _sforge.Checked);
    }

    [Fact]
    [Trait("AC", "start.machine-line")]
    public async Task MachineLine_MachineProblems_AreAWarning_RepoItemsDoNotCount()
    {
        _sforge.Then(Doctor.Report(
            Doctor.Machine("claude", DoctorStatus.Ok, new() { ["version"] = "2.1.339", ["minimum"] = "2.1.280" }),
            Doctor.Machine("plugin", DoctorStatus.Block),
            Doctor.Machine("cli", DoctorStatus.Wait),
            Doctor.Machine("git", DoctorStatus.Ok, new() { ["version"] = "2.56.0" }),
            Doctor.Item("git-repo", DoctorStatus.Block)));
        var start = Create();

        await start.LoadAsync();

        Assert.Equal("這台電腦有 2 項要處理，開啟資料夾後會列出來。", start.MachineStatus);
        Assert.True(start.MachineStatusIsWarning);
    }

    [Fact]
    [Trait("AC", "start.machine-line")]
    public async Task MachineLine_CliMissing_IsAWarning()
    {
        _sforge.Then(new CheckOutcome(null, CheckProblem.CliNotFound, null, ["sforge plugin"], string.Empty));
        var start = Create();

        await start.LoadAsync();

        Assert.StartsWith("找不到 sforge CLI。", start.MachineStatus, StringComparison.Ordinal);
        Assert.True(start.MachineStatusIsWarning);
    }

    // ---- start.drop-folder ----

    [Fact]
    [Trait("AC", "start.drop-folder")]
    public void Drop_AFolder_ChoosesIt()
    {
        var a = Folder("device-app");

        Create().Drop([a]);

        Assert.Equal([a], _chosen);
    }

    [Fact]
    [Trait("AC", "start.drop-folder")]
    public void Drop_AFile_ChoosesItsFolder()
    {
        var a = Folder("device-app");
        _files.Files[a + @"\README.md"] = "x";

        Create().Drop([a + @"\README.md"]);

        Assert.Equal([a], _chosen);
    }

    [Fact]
    [Trait("AC", "start.drop-folder")]
    public void Drop_SeveralFolders_ChoosesTheFirst()
    {
        var a = Folder("device-app");
        var b = Folder("firmware-x");

        Create().Drop([a, b]);

        Assert.Equal([a], _chosen);
    }

    [Fact]
    [Trait("AC", "start.drop-folder")]
    public void Drop_NothingThatExists_ChoosesNothing()
    {
        Create().Drop([@"C:\nowhere"]);

        Assert.Empty(_chosen);
    }

    [Fact]
    [Trait("AC", "start.drop-folder")]
    public void OpenFolder_PickerAnswer_IsChosen_CancelIsNot()
    {
        var start = Create();

        start.OpenFolderCommand.Execute(null);
        _picker.Answer = Folder("device-app");
        start.OpenFolderCommand.Execute(null);

        Assert.Equal([@"C:\work\device-app"], _chosen);
        Assert.Equal("選擇 repo 資料夾", _picker.Titles[0]);
    }
}
