using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Tests.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>What claude is given of the reference copies (reference-rules and reference-note decisions).</summary>
public sealed class ClaudeSessionReferencesTests : IDisposable
{
    private const string Sforge = @"C:\tools\sforge.exe";
    private static readonly Guid Id = Guid.Parse("0f3c1f4e-9f1d-4a77-9d2e-2b1b1c1d1e1f");
    private static readonly ReferenceCopy Cli = new("cli", @"C:\work\cli", @"C:\data dir\references\cli-ab12", "origin/develop", "abc1234");
    private static readonly ReferenceCopy Plugin = new("plugin", @"C:\work\plugin", @"C:\data dir\references\plugin-cd34", "origin/main", "def5678");

    // The blank is on purpose: the hook's command must survive it.
    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge refs " + Guid.NewGuid().ToString("N")[..8]);

    private string NotePath => Path.Combine(_data, "sessions", Id.ToString(), "references.md");

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private async Task<JsonNode> SettingsAsync(ClaudeSessionSpec spec)
    {
        var starter = new FakeInteractiveProcessStarter();
        var environment = new FakeEnvironmentSource(
            ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: false), ClaudeProcessEnvironmentTests.RegistryNames);
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\app\sforge-app.exe", _data), starter, environment, new FakePermissionRegistry("pipe"), TimeProvider.System);
        await launcher.Create(spec).StartAsync();
        var arguments = Assert.Single(starter.Requests).Arguments.ToList();
        Assert.DoesNotContain("--add-dir", arguments);
        return JsonNode.Parse(await File.ReadAllTextAsync(arguments[arguments.IndexOf("--settings") + 1]))!;
    }

    private static string[] Rules(JsonNode settings, string kind) =>
        [.. (settings["permissions"]?[kind]?.AsArray() ?? []).Select(r => (string)r!)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "references.session")]
    public async Task TheCopies_MayBeReadButNotEdited_AndTheAgentIsTold(bool resume)
    {
        var spec = resume
            ? ClaudeSessionSpec.ResumeOf(Id, "n", @"C:\work\app", Sforge, 0.1m)
            : ClaudeSessionSpec.New(Id, "n", @"C:\work\app", Sforge);

        var settings = await SettingsAsync(spec with { References = [Cli, Plugin] });

        Assert.Equal(["Read(//c/data dir/references/cli-ab12/**)", "Read(//c/data dir/references/plugin-cd34/**)"], Rules(settings, "allow"));
        Assert.Equal(["Edit(//c/data dir/references/cli-ab12/**)", "Edit(//c/data dir/references/plugin-cd34/**)"], Rules(settings, "deny"));
        Assert.NotNull(settings["hooks"]!["PreToolUse"]);

        var hook = settings["hooks"]!["SessionStart"]![0]!["hooks"]![0]!;
        Assert.Equal("command", (string?)hook["type"]);
        var command = (string)hook["command"]!;
        Assert.DoesNotContain("\\", command, StringComparison.Ordinal);
        Assert.Contains($"\"{NotePath.Replace('\\', '/')}\"", command, StringComparison.Ordinal);
        var note = await File.ReadAllTextAsync(NotePath);
        foreach (var copy in (ReferenceCopy[])[Cli, Plugin])
        {
            Assert.All([copy.Name, copy.Path, copy.Ref, copy.Commit], text => Assert.Contains(text, note, StringComparison.Ordinal));
        }
    }

    [Fact]
    [Trait("AC", "references.session")]
    public async Task WithoutCopies_TheSettingsHoldTheGuardOnly_AlsoAfterASessionThatHadSome()
    {
        await SettingsAsync(ClaudeSessionSpec.New(Id, "n", @"C:\work\app", Sforge) with { References = [Cli] });
        Assert.True(File.Exists(NotePath));

        var settings = await SettingsAsync(ClaudeSessionSpec.ResumeOf(Id, "n", @"C:\work\app", Sforge, 0.1m));

        Assert.Equal(["hooks"], settings.AsObject().Select(p => p.Key));
        Assert.Equal(["PreToolUse"], settings["hooks"]!.AsObject().Select(p => p.Key));
    }

    [Fact]
    [Trait("AC", "mention.send")]
    public async Task AMarkedFileOfAnotherRepository_MayBeRead_ButTheCheckoutIsNeverChanged()
    {
        await SettingsAsync(ClaudeSessionSpec.New(Id, "n", @"C:\work\app", Sforge) with { References = [Cli] });

        var rule = Assert.Single(await File.ReadAllLinesAsync(NotePath), line => line.Contains(@"`C:\work\cli`", StringComparison.Ordinal));
        Assert.Contains("do not read or change it, except", rule, StringComparison.Ordinal);
        Assert.Contains("read a file the developer marked with @", rule, StringComparison.Ordinal);
    }
}
