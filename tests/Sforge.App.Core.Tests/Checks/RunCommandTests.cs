using Sforge.App.Core.Checks;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Checks;

/// <summary>Where the command that opens the program comes from.</summary>
[Trait("AC", "open-program.setting")]
public sealed class RunCommandTests : IDisposable
{
    private readonly TempFolder _worktree = new();
    private readonly TempFolder _main = new();

    public void Dispose()
    {
        _worktree.Dispose();
        _main.Dispose();
    }

    [Fact]
    public void TheWorktreesOwnCommand_ComesFirst()
    {
        _worktree.Write(".sforge.json", """{ "version": 1, "runCommand": "dotnet run --project a" }""");
        _main.Write(".sforge.json", """{ "version": 1, "runCommand": "dotnet run --project b" }""");

        Assert.Equal("dotnet run --project a", RunCommand.Read(_worktree.Path, _main.Path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "version": 1 }""")]
    [InlineData("""{ "version": 1, "runCommand": "  " }""")]
    public void WithoutOneInTheWorktree_TheMainCheckoutsIsTaken(string? own)
    {
        if (own is not null)
        {
            _worktree.Write(".sforge.json", own);
        }

        _main.Write(".sforge.json", """{ "version": 1, "runCommand": "tools\\run.cmd" }""");

        Assert.Equal(@"tools\run.cmd", RunCommand.Read(_worktree.Path, _main.Path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "version": 1 }""")]
    [InlineData("""{ "runCommand": "" }""")]
    [InlineData("""{ "runCommand": 3 }""")]
    [InlineData("{ broken")]
    public void WithoutAnyCommand_ThereIsNone(string? text)
    {
        if (text is not null)
        {
            _worktree.Write(".sforge.json", text);
            _main.Write(".sforge.json", text);
        }

        Assert.Null(RunCommand.Read(_worktree.Path, _main.Path));
        Assert.Null(RunCommand.Read(_worktree.Path, null));
    }
}
