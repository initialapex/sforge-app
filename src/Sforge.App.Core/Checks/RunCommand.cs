namespace Sforge.App.Core.Checks;

/// <summary>The command that opens the program to check: <c>runCommand</c> of <c>.sforge.json</c> (setting-name decision).</summary>
public static class RunCommand
{
    /// <summary>
    /// The command of <paramref name="worktree"/>'s own file, else that of the main checkout <paramref name="repository"/>; null
    /// when neither has one that is not blank, or cannot be read. Never throws for a file.
    /// </summary>
    public static string? Read(string worktree, string? repository) => throw new NotImplementedException();
}
