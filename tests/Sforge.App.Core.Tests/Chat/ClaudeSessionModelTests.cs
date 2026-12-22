using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>The model on claude's command line (model-argument).</summary>
public sealed class ClaudeSessionModelTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("3f1f5f0e-52a5-4d39-9b5f-6f4f1f0f7a10");

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private async Task<IReadOnlyList<string>> ArgumentsOf(string? model)
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app.exe", _data),
            starter,
            new FakeEnvironmentSource(ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: false), ClaudeProcessEnvironmentTests.RegistryNames),
            new FakePermissionRegistry("sforge-app-permission-1"),
            TimeProvider.System);
        var spec = ClaudeSessionSpec.New(Id, "demo-lead", @"C:\work", @"C:\tools\sforge.exe", ["--strict-mcp-config"])
            with { PermissionMode = PermissionMode.Auto, Model = model };

        await launcher.Create(spec).StartAsync();
        return [.. Assert.Single(starter.Requests).Arguments];
    }

    [Fact]
    [Trait("AC", "agent-model.start-args")]
    public async Task TheModel_FollowsThePermissionMode_BeforeTheExtraArguments_AndOnlyWhenThereIsOne()
    {
        var with = await ArgumentsOf("sonnet");
        var without = await ArgumentsOf(null);

        Assert.Equal(["--permission-mode", "auto", "--model", "sonnet", "--strict-mcp-config"], with.TakeLast(5));
        Assert.Equal(["--permission-mode", "auto", "--strict-mcp-config"], without.TakeLast(3));
        Assert.DoesNotContain("--model", without);
        Assert.Equal(without.Count + 2, with.Count);
    }
}
