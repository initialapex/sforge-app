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

    public CommandOutput Read(string path) => throw new NotImplementedException();
}
