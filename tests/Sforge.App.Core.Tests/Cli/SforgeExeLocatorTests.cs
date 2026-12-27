using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Cli;

public class SforgeExeLocatorTests
{
    private const string Option = @"C:\t\sforge.exe";
    private const string Recorded = @"C:\r\sforge.exe";
    private const string Plugin = @"C:\p\sforge\0.2.0\tools\sforge.exe";
    private const string Folder = @"C:\work\repo";

    private const string PluginList = """
        [
          { "id": "other@market", "version": "1.0.0", "enabled": true, "installPath": "C:\\p\\other\\1.0.0" },
          { "id": "sforge@sforge", "version": "0.2.0", "enabled": true, "installPath": "C:\\p\\sforge\\0.2.0" }
        ]
        """;

    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly FakeProcessRunner _runner = new();

    public SforgeExeLocatorTests()
    {
        _runner
            .On(IsConfigQuery, FakeProcessRunner.Exited(0, "C:/r/sforge.exe\n"))
            .On(IsPluginList, FakeProcessRunner.Exited(0, PluginList));
    }

    private SforgeExeLocator Locator => new(_runner, _files.Contains);

    private static bool IsConfigQuery(ProcessRequest r) =>
        Path.GetFileNameWithoutExtension(r.FileName).Equals("git", StringComparison.OrdinalIgnoreCase) && r.Arguments.Contains("sforge.exe");

    private static bool IsPluginList(ProcessRequest r) =>
        Path.GetFileNameWithoutExtension(r.FileName).Equals("claude", StringComparison.OrdinalIgnoreCase)
        && r.Arguments.Take(2).SequenceEqual(["plugin", "list"]) && r.Arguments.Contains("--json");

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task Option_ThatExists_WinsOverConfigAndPlugin()
    {
        _files.UnionWith([Option, Recorded, Plugin]);

        var found = await Locator.LocateAsync(Option, Folder);

        Assert.Equal(Option, found.Path);
    }

    // An app that opens a repository again must not wait for git and claude.
    [Fact]
    public async Task TheExeFoundLast_IsKnownPerFolder_WhileItExists()
    {
        _files.UnionWith([Recorded, Plugin]);
        var locator = Locator;
        Assert.Null(locator.Known(Folder));

        var found = await locator.LocateAsync(null, Folder);

        Assert.Equal(found.Path, locator.Known(Folder.ToUpperInvariant()));
        Assert.Null(locator.Known(@"C:\work\other"));
        _files.Clear();
        Assert.Null(locator.Known(Folder));
    }

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task NoOption_TakesTheRepositorysConfigValue()
    {
        _files.UnionWith([Recorded, Plugin]);

        var found = await Locator.LocateAsync(null, Folder);

        Assert.Equal(Recorded, Path.GetFullPath(found.Path!));
        Assert.Contains(_runner.Requests, r => IsConfigQuery(r) && (r.WorkingDirectory == Folder || r.Arguments.Contains(Folder)));
    }

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task OptionMissingOnDisk_FallsThroughToTheConfigValue()
    {
        _files.UnionWith([Recorded]);

        var found = await Locator.LocateAsync(Option, Folder);

        Assert.Equal(Recorded, Path.GetFullPath(found.Path!));
    }

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task NoOptionNoConfig_TakesThePluginsPinnedCli()
    {
        _files.UnionWith([Plugin]);

        var found = await Locator.LocateAsync(null, Folder);

        Assert.Equal(Plugin, found.Path);
    }

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task NoFolder_SkipsTheConfigAndTakesThePlugin()
    {
        _files.UnionWith([Recorded, Plugin]);

        var found = await Locator.LocateAsync(null, null);

        Assert.Equal(Plugin, found.Path);
    }

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task DisabledPlugin_DoesNotCount()
    {
        var runner = new FakeProcessRunner().On(IsPluginList, FakeProcessRunner.Exited(0, """
            [ { "id": "sforge@sforge", "version": "0.2.0", "enabled": false, "installPath": "C:\\p\\sforge\\0.2.0" } ]
            """));
        _files.UnionWith([Plugin]);

        var found = await new SforgeExeLocator(runner, _files.Contains).LocateAsync(null, Folder);

        Assert.Null(found.Path);
    }

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task NothingExists_IsNotFound_WithThePlacesLookedAt()
    {
        var found = await Locator.LocateAsync(Option, Folder);

        Assert.Null(found.Path);
        Assert.Equal(3, found.Looked.Count);
    }

    [Fact]
    [Trait("AC", "cli.exe-locator")]
    public async Task ClaudeMissing_IsNotFound_NotAnException()
    {
        var found = await new SforgeExeLocator(new FakeProcessRunner(), _files.Contains).LocateAsync(null, Folder);

        Assert.Null(found.Path);
    }
}
