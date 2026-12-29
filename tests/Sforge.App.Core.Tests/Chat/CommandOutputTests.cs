using System.Text;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>What a background command wrote so far, from the file that Claude Code keeps of it (command-output).</summary>
public sealed class CommandOutputTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly CommandOutputReader _reader = new();

    public CommandOutputTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string File_ => Path.Combine(_root, "b88.output");

    private static string Lines(int from, int to) => string.Join('\n', Enumerable.Range(from, to - from + 1).Select(n => $"line {n}")) + "\n";

    [Fact]
    [Trait("AC", "agent-chat.command")]
    public void AShortOutput_IsWhole_AndGrows()
    {
        File.WriteAllText(File_, Lines(1, 3));
        Assert.Equal(new CommandOutput("line 1\nline 2\nline 3", false), _reader.Read(File_));

        File.AppendAllText(File_, "通過 4\n");
        Assert.Equal(new CommandOutput("line 1\nline 2\nline 3\n通過 4", false), _reader.Read(File_));
    }

    [Fact]
    [Trait("AC", "agent-chat.command")]
    public void ALongOutput_IsItsLast200Lines()
    {
        File.WriteAllText(File_, Lines(1, 100_000));

        var output = _reader.Read(File_);

        var lines = output.Text!.Split('\n');
        Assert.True(output.IsCut);
        Assert.Equal((200, "line 99801", "line 100000"), (lines.Length, lines[0], lines[^1]));
    }

    [Fact]
    [Trait("AC", "agent-chat.command")]
    public void WhileTheCommandStillWrites_ItCanBeRead()
    {
        using var writer = new FileStream(File_, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        writer.Write(Encoding.UTF8.GetBytes("building\n"));
        writer.Flush();

        Assert.Equal("building", _reader.Read(File_).Text);
    }

    [Fact]
    [Trait("AC", "agent-chat.command")]
    public void ADeletedFile_HasNoText_AndAnEmptyOneAnEmptyText()
    {
        Assert.Equal(new CommandOutput(null, false), _reader.Read(File_));
        Assert.Equal(new CommandOutput(null, false), _reader.Read(Path.Combine(_root, "gone", "b1.output")));

        File.WriteAllText(File_, string.Empty);
        Assert.Equal(new CommandOutput(string.Empty, false), _reader.Read(File_));
    }
}
