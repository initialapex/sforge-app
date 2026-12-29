using System.Text;

namespace Sforge.App.Core.Chat;

/// <summary>The last lines of a background command's output; <see cref="Text"/> is null when Claude Code deleted the file.</summary>
public sealed record CommandOutput(string? Text, bool IsCut);

/// <summary>Reads what a background command of a session has written so far (command-output decision).</summary>
public interface ICommandOutputReader
{
    /// <summary>The last <see cref="CommandOutputReader.MaxLines"/> lines of the file.</summary>
    CommandOutput Read(string path);
}

public sealed class CommandOutputReader : ICommandOutputReader
{
    public const int MaxLines = 200;

    // Of an output of one endless line only this much is read.
    private const int MaxBytes = 4 * 1024 * 1024;

    public CommandOutput Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return LastLines(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new CommandOutput(null, false);
        }
    }

    // Reads a larger and larger end of the file until it holds enough lines.
    private static CommandOutput LastLines(FileStream stream)
    {
        var length = stream.Length;
        for (var size = 64 * 1024; ; size *= 4)
        {
            var count = (int)Math.Min(length, Math.Min(size, MaxBytes));
            var bytes = new byte[count];
            stream.Seek(length - count, SeekOrigin.Begin);
            count = stream.ReadAtLeast(bytes, count, throwOnEndOfStream: false);
            var end = count > 0 && bytes[count - 1] == (byte)'\n' ? count - 1 : count;
            var start = end;
            for (var lines = 0; lines < MaxLines && start >= 0; lines++)
            {
                start = start == 0 ? -1 : Array.LastIndexOf(bytes, (byte)'\n', start - 1);
            }

            if (start >= 0 || count == length || count == MaxBytes)
            {
                return new CommandOutput(
                    Encoding.UTF8.GetString(bytes, start + 1, end - start - 1).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\r'),
                    start >= 0 || count < length);
            }
        }
    }
}
