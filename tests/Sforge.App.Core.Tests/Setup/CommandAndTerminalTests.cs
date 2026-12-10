using Sforge.App.Core.Processes;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Setup;

public class TerminalLauncherTests
{
    [Fact]
    [Trait("AC", "envcheck.terminal-fix")]
    public void WtArguments_NewWindowInTheFolder_CommandsJoinedWithEscapedSemicolons()
    {
        var args = TerminalLauncher.WtArguments(["git switch develop", "git merge --no-ff chore/sforge-setup"], @"C:\r");

        Assert.Equal(
            ["-w", "new", "-d", @"C:\r", "powershell", "-NoExit", "-Command", @"git switch develop\; git merge --no-ff chore/sforge-setup"],
            args);
    }

    [Fact]
    [Trait("AC", "envcheck.terminal-fix")]
    public void WtArguments_SemicolonInsideACommand_IsEscapedToo()
    {
        var args = TerminalLauncher.WtArguments(["a; b"], null);

        Assert.Equal(["-w", "new", "powershell", "-NoExit", "-Command", @"a\; b"], args);
    }
}

public class PowerShellCommandRunnerTests
{
    private readonly FakeProcessRunner _runner = new();

    private static bool IsPowerShell(ProcessRequest r) =>
        Path.GetFileNameWithoutExtension(r.FileName).Equals("powershell", StringComparison.OrdinalIgnoreCase);

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task Run_EachCommandInOrder_ThroughPowerShellInTheFolder()
    {
        _runner.On(IsPowerShell, r => FakeProcessRunner.Exited(0, "did " + r.Arguments[2] + "\n"));

        var outcome = await new PowerShellCommandRunner(_runner, TimeSpan.FromMinutes(5)).RunAsync(["first", "second"], @"C:\r");

        Assert.True(outcome.Success);
        Assert.Equal(2, _runner.Requests.Count);
        Assert.All(_runner.Requests, r =>
        {
            Assert.Equal(["-NoProfile", "-Command"], r.Arguments.Take(2));
            Assert.Equal(@"C:\r", r.WorkingDirectory);
        });
        Assert.StartsWith("first", _runner.Requests[0].Arguments[2], StringComparison.Ordinal);
        Assert.StartsWith("second", _runner.Requests[1].Arguments[2], StringComparison.Ordinal);
        Assert.Contains("did first", outcome.Output, StringComparison.Ordinal);
        Assert.Contains("did second", outcome.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "envcheck.app-fix")]
    public async Task Run_StopsAtTheFirstFailure_WithItsOutput()
    {
        _runner.On(IsPowerShell, FakeProcessRunner.Exited(1, "half done\n", "boom\n"));

        var outcome = await new PowerShellCommandRunner(_runner, TimeSpan.FromMinutes(5)).RunAsync(["first", "second"], null);

        Assert.False(outcome.Success);
        Assert.Single(_runner.Requests);
        Assert.Contains("boom", outcome.Output, StringComparison.Ordinal);
        Assert.Contains("half done", outcome.Output, StringComparison.Ordinal);
    }
}
