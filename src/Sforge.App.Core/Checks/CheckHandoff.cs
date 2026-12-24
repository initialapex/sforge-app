using System.Text.Json;

namespace Sforge.App.Core.Checks;

/// <summary>
/// The verdicts of every manual case are recorded at <see cref="Head"/> and the lead has not heard of it
/// (undelivered-place decision). It holds only while HEAD is still that commit.
/// </summary>
public sealed record CheckHandoff(string? Head, DateTimeOffset At)
{
    /// <summary>Nothing is left to tell the lead.</summary>
    public static CheckHandoff None { get; } = new(null, default);
}

/// <summary>Keeps the handoff in the worktree's <c>.sforge</c> folder, so it survives a restart (handoff-state decision).</summary>
public interface ICheckHandoffStore
{
    /// <summary><see cref="CheckHandoff.None"/> when there is no file or it cannot be read.</summary>
    CheckHandoff Read(string worktree);

    /// <summary>Replaces the file; <see cref="CheckHandoff.None"/> removes it. Throws when the disk refuses it.</summary>
    void Write(string worktree, CheckHandoff handoff);
}

/// <inheritdoc />
public sealed class CheckHandoffStore : ICheckHandoffStore
{
    public const string FileName = "check-handoff.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public CheckHandoff Read(string worktree)
    {
        var path = PathOf(worktree);
        try
        {
            return File.Exists(path) && JsonSerializer.Deserialize<CheckHandoff>(File.ReadAllText(path), Json) is { Head.Length: > 0 } handoff
                ? handoff
                : CheckHandoff.None;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return CheckHandoff.None;
        }
    }

    public void Write(string worktree, CheckHandoff handoff)
    {
        ArgumentNullException.ThrowIfNull(handoff);
        var path = PathOf(worktree);
        if (handoff.Head is null)
        {
            // Also when the worktree is gone: nothing is left to tell then either.
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return;
        }

        // Write beside the file, then replace it, so a crash never leaves half a handoff.
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(handoff, Json));
        File.Move(temp, path, overwrite: true);
    }

    private static string PathOf(string worktree)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        return Path.Combine(worktree, ".sforge", FileName);
    }
}
