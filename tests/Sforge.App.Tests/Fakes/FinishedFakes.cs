using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Services;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// Answers <c>archive list</c> and <c>archive show</c> as a test sets them, and counts the calls. A gate keeps a list
/// running until the test completes it.
/// </summary>
public sealed class FakeArchiveReader : IArchiveReader
{
    public const string Repo = @"C:\work\repo";

    public int Lists { get; private set; }

    public List<string> Shows { get; } = [];

    public CliResult<IReadOnlyList<ArchivedTask>> ListResult { get; set; } = CliResult<IReadOnlyList<ArchivedTask>>.Ok([], string.Empty);

    public TaskCompletionSource<CliResult<IReadOnlyList<ArchivedTask>>>? ListGate { get; set; }

    public Dictionary<string, ArchivedTaskDetail> Details { get; } = new(StringComparer.Ordinal);

    public void Use(string repository, string exePath)
    {
    }

    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(CancellationToken cancellationToken = default)
    {
        Lists++;
        return ListGate?.Task ?? Task.FromResult(ListResult);
    }

    public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string taskId, CancellationToken cancellationToken = default)
    {
        Shows.Add(taskId);
        return Task.FromResult(Details.TryGetValue(taskId, out var detail)
            ? CliResult<ArchivedTaskDetail>.Ok(detail, string.Empty)
            : CliResult<ArchivedTaskDetail>.Failed("Unknown task " + taskId));
    }

    public string? FolderOf(string taskId) => Repo + @"\.sforge\archive\" + taskId;
}

/// <summary>Records the files and folders opened in their default program.</summary>
public sealed class RecordingFileOpener : IFileOpener
{
    public List<string> Opened { get; } = [];

    public void Open(string path) => Opened.Add(path);
}
