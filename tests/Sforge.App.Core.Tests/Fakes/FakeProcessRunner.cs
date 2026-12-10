using Sforge.App.Core.Processes;
using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>Answers process runs by rules; a run that no rule matches did not start (program not found).</summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private readonly List<(Func<ProcessRequest, bool> Match, Func<ProcessRequest, ProcessResult> Answer)> _rules = [];

    public List<ProcessRequest> Requests { get; } = [];

    public static ProcessResult Exited(int exitCode, string stdOut, string stdErr = "") => new(true, exitCode, stdOut, stdErr, false);

    public static ProcessResult TimedOut { get; } = new(true, -1, string.Empty, string.Empty, true);

    public FakeProcessRunner On(Func<ProcessRequest, bool> match, ProcessResult result) => On(match, _ => result);

    public FakeProcessRunner On(Func<ProcessRequest, bool> match, Func<ProcessRequest, ProcessResult> answer)
    {
        _rules.Add((match, answer));
        return this;
    }

    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        foreach (var (match, answer) in _rules)
        {
            if (match(request))
            {
                return Task.FromResult(answer(request));
            }
        }

        return Task.FromResult(ProcessResult.NotStarted);
    }
}

/// <summary>Folders and files that exist only in memory.</summary>
public sealed class FakeFileSystem : IFileSystem
{
    public HashSet<string> Directories { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool DirectoryExists(string path) => Directories.Contains(path);

    public bool FileExists(string path) => Files.ContainsKey(path);

    public bool DirectoryHasEntries(string path)
    {
        var prefix = path.TrimEnd('\\') + "\\";
        return Directories.Contains(path)
            && (Directories.Any(d => d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                || Files.Keys.Any(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
    }

    public string? ReadAllText(string path) => Files.TryGetValue(path, out var text) ? text : null;

    public void WriteAllText(string path, string text) => Files[path] = text;
}
