using System.Diagnostics;
using System.Text;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Checks;

/// <summary>What reaches a run command and what comes back from it, whatever characters it holds.</summary>
public sealed class ProgramOutputTests : IDisposable
{
    private readonly TempFolder _worktree = new();

    // Windows lets go of the files of an ended process a moment later.
    public void Dispose()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                _worktree.Dispose();
                return;
            }
            catch (Exception ex) when (attempt < 50 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    [Theory]
    [InlineData("echo \"a b\" && exit 7", 7, "\"a b\"")]
    [InlineData("\"%SystemRoot%\\System32\\cmd.exe\" /c \"echo in & exit 5\"", 5, "in")]
    [InlineData("echo one| findstr one", 0, "one")]
    [InlineData("exit -532462766", -532462766, "")]
    public void QuotesPipesAndExitCodes_StayAsTheyAre(string command, int code, string output)
    {
        var look = Ended(command);
        Assert.Equal((code, output), (look.ExitCode, look.Output.Trim()));
    }

    [Fact]
    public void ACommandThatReadsItsInput_GetsItsEnd() => Assert.Equal(0, Ended("sort").ExitCode);

    [Fact]
    public void ABatchFile_KeepsItsCode()
    {
        _worktree.Write("run it.cmd", "@echo off\r\necho %~1\r\nexit /b 4\r\n");
        var look = Ended("\".\\run it.cmd\" \"x y\"");
        Assert.Equal((4, "x y"), (look.ExitCode, look.Output.Trim()));
    }

    [Fact]
    public void Utf8Lines_AreRead_BesideOtherCodePages()
    {
        // cmd writes these bytes as they are: UTF-8, then a line that is not UTF-8.
        _worktree.Write("utf8.txt", "建置成功\r\n");
        _worktree.Write("other.txt", [0xAB, 0xD8, 0x0D, 0x0A]);
        var lines = Ended("type utf8.txt & type other.txt & echo end").Output.Split('\n');

        Assert.Equal("建置成功", lines[0]);
        Assert.NotEmpty(lines[1]);
        Assert.Equal("end", lines[2]);
    }

    [Fact]
    public void OfALongOutput_TheEndIsKept()
    {
        _worktree.Write("long.txt", string.Concat(Enumerable.Range(0, 40_000).Select(i => $"第 {i} 行\r\n")));
        var output = Ended("type long.txt").Output;

        Assert.InRange(Encoding.UTF8.GetByteCount(output), 1, 64 * 1024);
        Assert.StartsWith("第 ", output, StringComparison.Ordinal);
        Assert.EndsWith("第 39999 行\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingWorktree_IsSaid_AndNotMade()
    {
        var gone = Path.Combine(_worktree.Path, "gone");
        Assert.ThrowsAny<IOException>(() => new ProgramLauncher().Start("echo", gone));
        Assert.False(Directory.Exists(gone));
    }

    private ProgramLook Ended(string command)
    {
        using var run = new ProgramLauncher().Start(command, _worktree.Path);
        var time = Stopwatch.StartNew();
        ProgramLook look;
        while ((look = run.Look()) is { ExitCode: null } or { HasProcesses: true })
        {
            Assert.True(time.Elapsed < TimeSpan.FromSeconds(30), "The command does not end.");
            Thread.Sleep(20);
        }

        return look;
    }
}
