using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Tests.Setup;

/// <summary>A plain terminal in a folder (the repository menu's "open terminal here") runs no command.</summary>
public class TerminalLauncherNoCommandsTests
{
    [Fact]
    public void WtArguments_NoCommands_OpensAPlainPowerShellInTheFolder()
    {
        var args = TerminalLauncher.WtArguments([], @"C:\work\device-app");

        Assert.Equal(["-w", "new", "-d", @"C:\work\device-app", "powershell", "-NoExit"], args);
    }

    [Fact]
    public void WtArguments_WithCommands_StillRunsThem()
    {
        var args = TerminalLauncher.WtArguments(["git status", "git log"], @"C:\r");

        Assert.Equal(["-w", "new", "-d", @"C:\r", "powershell", "-NoExit", "-Command", @"git status\; git log"], args);
    }
}
