using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Cli;

/// <summary>How a CLI call ended for the app.</summary>
public enum CliStatus
{
    /// <summary>The CLI answered with its JSON envelope; its own exitCode may still be 1 (for example doctor with problems).</summary>
    Ok,

    /// <summary>The exe did not start, did not answer in time, or printed something that is not the JSON envelope.</summary>
    Failed,

    /// <summary>The exe does not know the command: it is older than the app needs.</summary>
    TooOld,
}

/// <summary>The JSON envelope every <c>sforge ... --json</c> prints: <c>{ exitCode, message, data }</c>.</summary>
public sealed record CliResponse(int ExitCode, string Message, JsonElement? Data);

/// <summary>A call's outcome: <see cref="Value"/> is set only when <see cref="Status"/> is <see cref="CliStatus.Ok"/>.</summary>
public sealed record CliResult<T>(CliStatus Status, T? Value, string Message)
    where T : class
{
    public static CliResult<T> Ok(T value, string message) => new(CliStatus.Ok, value, message);

    public static CliResult<T> Failed(string message) => new(CliStatus.Failed, null, message);

    public static CliResult<T> TooOld(string message) => new(CliStatus.TooOld, null, message);
}

/// <summary>
/// The app's client of the sforge CLI (APP-23): it runs one exe with <c>--json</c> and reads only the envelope's
/// exitCode, message and data.
/// </summary>
public sealed class SforgeCli(string exePath, IProcessRunner runner, TimeSpan timeout)
{
    /// <summary>The exit code the CLI uses for a usage error, such as a command it does not know.</summary>
    public const int UsageExitCode = 64;

    // The exit code of a command that stops to ask for confirmation, such as abandon without --yes.
    private const int PreviewExitCode = 3;

    private const string UnknownCommand = "unknown command";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new StringMapConverter() },
    };

    public string ExePath { get; } = exePath;

    /// <summary>Runs <c>sforge &lt;arguments&gt; --json</c> in <paramref name="workingDirectory"/>.</summary>
    public async Task<CliResult<CliResponse>> RunAsync(string? workingDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var request = new ProcessRequest(ExePath, [.. arguments, "--json"], workingDirectory, timeout);
        var result = await runner.RunAsync(request, cancellationToken).ConfigureAwait(false);
        if (!result.Started)
        {
            return CliResult<CliResponse>.Failed($"{ExePath} could not be started.");
        }

        if (result.TimedOut)
        {
            return CliResult<CliResponse>.Failed($"{ExePath} timed out after {timeout.TotalSeconds:0} s.");
        }

        var envelope = ReadEnvelope(result.StdOut);
        if (envelope is not null)
        {
            return CliResult<CliResponse>.Ok(envelope, envelope.Message);
        }

        if (result.ExitCode == UsageExitCode || IsUnknownCommand(result.StdOut) || IsUnknownCommand(result.StdErr))
        {
            return CliResult<CliResponse>.TooOld(FirstLine(result.StdOut, result.StdErr) ?? $"{ExePath} exited with code {result.ExitCode}.");
        }

        return CliResult<CliResponse>.Failed(FirstLine(result.StdOut, result.StdErr) ?? $"{ExePath} exited with code {result.ExitCode} without output.");
    }

    /// <summary><c>sforge --version</c>: the first non-empty line it prints, or null when it did not answer with exit code 0.</summary>
    public async Task<string?> VersionAsync(CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(new ProcessRequest(ExePath, ["--version"], null, timeout), cancellationToken).ConfigureAwait(false);
        return result is { Started: true, TimedOut: false, ExitCode: 0 } ? FirstLine(result.StdOut) : null;
    }

    /// <summary><c>sforge doctor --repo &lt;folder&gt; --json</c>: a report even when items are not ok.</summary>
    public async Task<CliResult<DoctorReport>> DoctorAsync(string folder, CancellationToken cancellationToken = default)
    {
        // No working folder: --repo names it, and a folder that does not exist must still get a report.
        var run = await RunAsync(null, ["doctor", "--repo", folder], cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return new CliResult<DoctorReport>(run.Status, null, run.Message);
        }

        var response = run.Value!;
        if (response.ExitCode == UsageExitCode || IsUnknownCommand(response.Message))
        {
            return CliResult<DoctorReport>.TooOld(response.Message);
        }

        var report = Read<DoctorReport>(response.Data);
        return report?.Items is null
            ? CliResult<DoctorReport>.Failed(Fallback(response.Message, "sforge doctor gave no report."))
            : CliResult<DoctorReport>.Ok(Normalize(report), response.Message);
    }

    /// <summary><c>sforge list --json</c>, run inside <paramref name="folder"/> (list has no --repo option).</summary>
    public async Task<CliResult<IReadOnlyList<WorkshopSummary>>> ListAsync(string folder, CancellationToken cancellationToken = default)
    {
        var run = await RunAsync(folder, ["list"], cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return new CliResult<IReadOnlyList<WorkshopSummary>>(run.Status, null, run.Message);
        }

        var response = run.Value!;
        if (response.ExitCode != 0)
        {
            return CliResult<IReadOnlyList<WorkshopSummary>>.Failed(Fallback(response.Message, $"sforge list exited with code {response.ExitCode}."));
        }

        var list = Read<WorkshopList>(response.Data);
        return list?.Workshops is null
            ? CliResult<IReadOnlyList<WorkshopSummary>>.Failed(Fallback(response.Message, "sforge list gave no workshops."))
            : CliResult<IReadOnlyList<WorkshopSummary>>.Ok(list.Workshops, response.Message);
    }

    /// <summary><c>sforge req show --json</c>, run inside the workshop's <paramref name="worktree"/> (no --repo option).</summary>
    public Task<CliResult<ReqView>> ReqShowAsync(string worktree, CancellationToken cancellationToken = default) =>
        ReadWorkshopAsync<ReqView>(worktree, ["req", "show"], Normalize, cancellationToken);

    /// <summary><c>sforge verify list --json</c>, run inside the workshop's <paramref name="worktree"/> (no --repo option).</summary>
    public Task<CliResult<VerifyList>> VerifyListAsync(string worktree, CancellationToken cancellationToken = default) =>
        ReadWorkshopAsync<VerifyList>(worktree, ["verify", "list"], Normalize, cancellationToken);

    /// <summary>
    /// <c>sforge archive list --json</c>, run inside the main checkout <paramref name="repository"/>: the finished
    /// workshops, newest closed first; TooOld when the exe has no archive command.
    /// </summary>
    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ArchiveListAsync(string repository, CancellationToken cancellationToken = default) =>
        ReadWorkshopAsync<IReadOnlyList<ArchivedTask>>(repository, ["archive", "list"], list => list, cancellationToken);

    /// <summary>
    /// <c>sforge archive show &lt;id&gt; --json</c>, run inside the main checkout <paramref name="repository"/>; TooOld when
    /// the exe has no archive command.
    /// </summary>
    public Task<CliResult<ArchivedTaskDetail>> ArchiveShowAsync(string repository, string taskId, CancellationToken cancellationToken = default) =>
        ReadWorkshopAsync<ArchivedTaskDetail>(
            repository,
            ["archive", "show", taskId],
            detail => detail with { Req = Normalize(detail.Req), Verify = detail.Verify is null ? null : Normalize(detail.Verify) },
            cancellationToken);

    /// <summary>
    /// <c>sforge close &lt;id&gt; --json</c>, run inside the main checkout <paramref name="repository"/>: the envelope as the
    /// CLI printed it (its exitCode is 0 when the workshop was closed). With <paramref name="discardUncommitted"/> it adds
    /// <c>--discard-uncommitted</c>: since 0.7.0 the CLI refuses to delete uncommitted files without it, and an older one
    /// ignores the option and deletes them.
    /// </summary>
    public Task<CliResult<CliResponse>> CloseAsync(string repository, string workspaceId, bool discardUncommitted, CancellationToken cancellationToken = default) =>
        RunAsync(repository, discardUncommitted ? ["close", workspaceId, "--discard-uncommitted"] : ["close", workspaceId], cancellationToken);

    /// <summary>
    /// <c>sforge abandon &lt;id&gt; --json</c> without <c>--yes</c>, run inside the main checkout <paramref name="repository"/>:
    /// what abandoning would delete. The CLI answers it with exit code 3 and its data; any other answer is a failure
    /// with the CLI's message (abandon-runs-cli).
    /// </summary>
    public async Task<CliResult<AbandonView>> AbandonPreviewAsync(string repository, string workspaceId, CancellationToken cancellationToken = default)
    {
        var run = await RunAsync(repository, ["abandon", workspaceId], cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return new CliResult<AbandonView>(run.Status, null, run.Message);
        }

        var response = run.Value!;
        if (response.ExitCode != PreviewExitCode)
        {
            return CliResult<AbandonView>.Failed(Fallback(response.Message, $"sforge abandon exited with code {response.ExitCode}."));
        }

        var view = Read<AbandonView>(response.Data);
        return view is null
            ? CliResult<AbandonView>.Failed(Fallback(response.Message, "sforge abandon printed no data."))
            : CliResult<AbandonView>.Ok(view with { LostCommits = view.LostCommits ?? [] }, response.Message);
    }

    /// <summary>
    /// <c>sforge abandon &lt;id&gt; --yes [--reason &lt;reason&gt;] --json</c>, run inside the main checkout
    /// <paramref name="repository"/>: the envelope as the CLI printed it (its exitCode is 0 when the workshop was
    /// abandoned). <c>--reason</c> is passed only when <paramref name="reason"/> is given.
    /// </summary>
    public Task<CliResult<CliResponse>> AbandonAsync(string repository, string workspaceId, string? reason, CancellationToken cancellationToken = default) =>
        RunAsync(
            repository,
            reason is null ? ["abandon", workspaceId, "--yes"] : ["abandon", workspaceId, "--yes", "--reason", reason],
            cancellationToken);

    /// <summary>
    /// <c>sforge issue list [--assignee @me] --json</c>, run inside the main checkout <paramref name="repository"/>: the
    /// tracker's open issues; TooOld when the exe has no issue command, Failed with the CLI's message on exit code 1.
    /// </summary>
    public Task<CliResult<IssueList>> IssueListAsync(string repository, bool assignedToMe, CancellationToken cancellationToken = default) =>
        ReadWorkshopAsync<IssueList>(
            repository,
            assignedToMe ? ["issue", "list", "--assignee", "@me"] : ["issue", "list"],
            list => list with { Issues = [.. (list.Issues ?? []).Select(Normalize)] },
            cancellationToken);

    /// <summary><c>sforge issue show &lt;n&gt; --json</c>, run inside the main checkout <paramref name="repository"/>.</summary>
    public Task<CliResult<IssueDetail>> IssueShowAsync(string repository, int number, CancellationToken cancellationToken = default) =>
        ReadWorkshopAsync<IssueDetail>(
            repository,
            ["issue", "show", number.ToString(CultureInfo.InvariantCulture)],
            issue => issue with { Labels = issue.Labels ?? [], Assignees = issue.Assignees ?? [], Body = issue.Body ?? string.Empty },
            cancellationToken);

    /// <summary>
    /// <c>sforge issue create --title &lt;title&gt; [--body &lt;body&gt;] --json</c>, run inside the main checkout
    /// <paramref name="repository"/>; <c>--body</c> only when <paramref name="body"/> is not blank.
    /// </summary>
    public Task<CliResult<CreatedIssue>> IssueCreateAsync(string repository, string title, string? body, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        string[] arguments = string.IsNullOrWhiteSpace(body)
            ? ["issue", "create", "--title", title]
            : ["issue", "create", "--title", title, "--body", body];
        return ReadWorkshopAsync<CreatedIssue>(repository, arguments, created => created, cancellationToken);
    }

    // A view read in the worktree (or the main checkout for archive); an exe that does not know the command is too old.
    private async Task<CliResult<T>> ReadWorkshopAsync<T>(string worktree, string[] arguments, Func<T, T> normalize, CancellationToken cancellationToken)
        where T : class
    {
        var run = await RunAsync(worktree, arguments, cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return new CliResult<T>(run.Status, null, run.Message);
        }

        var response = run.Value!;
        var command = "sforge " + string.Join(' ', arguments);
        if (response.ExitCode == UsageExitCode || IsUnknownCommand(response.Message))
        {
            return CliResult<T>.TooOld(Fallback(response.Message, $"{command} is not known to {ExePath}."));
        }

        if (response.ExitCode != 0)
        {
            return CliResult<T>.Failed(Fallback(response.Message, $"{command} exited with code {response.ExitCode}."));
        }

        var view = Read<T>(response.Data);
        return view is null
            ? CliResult<T>.Failed($"{command} printed no data.")
            : CliResult<T>.Ok(normalize(view), response.Message);
    }

    private static CliResponse? ReadEnvelope(string output)
    {
        var text = output.Trim();
        if (!text.StartsWith('{'))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("exitCode", out var exitCode)
                || exitCode.ValueKind != JsonValueKind.Number)
            {
                return null;
            }

            var message = root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() ?? string.Empty : string.Empty;
            JsonElement? data = root.TryGetProperty("data", out var d) && d.ValueKind != JsonValueKind.Null ? d.Clone() : null;
            return new CliResponse(exitCode.GetInt32(), message, data);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static T? Read<T>(JsonElement? data)
        where T : class
    {
        if (data is null)
        {
            return null;
        }

        try
        {
            return data.Value.Deserialize<T>(Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Fills the lists and maps a CLI may leave out, so the screens never meet a null collection.
    private static DoctorReport Normalize(DoctorReport report) => report with
    {
        Minimums = report.Minimums ?? new Dictionary<string, string>(),
        Summary = report.Summary ?? new DoctorSummary(0, 0, 0, 0),
        Items = [.. report.Items.Select(item => item with
        {
            Title = item.Title ?? item.Id,
            Detail = item.Detail ?? string.Empty,
            Why = item.Why ?? string.Empty,
            WaitsFor = item.WaitsFor ?? [],
            Facts = item.Facts ?? new Dictionary<string, string>(),
            Fix = item.Fix is null ? null : item.Fix with { Commands = item.Fix.Commands ?? [], Label = item.Fix.Label ?? string.Empty },
        })],
    };

    private static ReqView Normalize(ReqView req) => req with
    {
        Frontmatter = req.Frontmatter ?? new Dictionary<string, string>(),
        Goal = req.Goal ?? string.Empty,
        Decisions = [.. (req.Decisions ?? []).Select(d => d with { Fields = d.Fields ?? new Dictionary<string, string>() })],
        Acceptance = [.. (req.Acceptance ?? []).Select(c => c with { Steps = c.Steps ?? [], Fields = c.Fields ?? new Dictionary<string, string>() })],
        Open = [.. (req.Open ?? []).Select(o => o with { Options = o.Options ?? [], Fields = o.Fields ?? new Dictionary<string, string>() })],
        Progress = req.Progress is null ? new ProgressView([], null, 0, 0) : req.Progress with { Steps = req.Progress.Steps ?? [] },
    };

    // An issue without labels or assignees may leave its lists out.
    private static IssueSummary Normalize(IssueSummary issue) => issue with { Labels = issue.Labels ?? [], Assignees = issue.Assignees ?? [] };

    private static VerifyList Normalize(VerifyList list) => list with
    {
        Cases = list.Cases ?? [],
        Summary = list.Summary ?? new VerifySummary(0, 0, 0, 0, 0, 0),
    };

    private static bool IsUnknownCommand(string? text) =>
        text?.Contains(UnknownCommand, StringComparison.OrdinalIgnoreCase) == true;

    private static string? FirstLine(params string[] outputs) =>
        outputs.SelectMany(o => o.Split('\n')).Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);

    private static string Fallback(string message, string fallback) =>
        string.IsNullOrWhiteSpace(message) ? fallback : message;

    private sealed record WorkshopList(IReadOnlyList<WorkshopSummary> Workshops);

    /// <summary>Reads a JSON object of facts as strings, whatever the type of each value (numbers, booleans).</summary>
    private sealed class StringMapConverter : JsonConverter<IReadOnlyDictionary<string, string>>
    {
        public override IReadOnlyDictionary<string, string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return root.ValueKind == JsonValueKind.Null ? null : throw new JsonException("Expected an object of facts.");
            }

            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
            {
                switch (property.Value.ValueKind)
                {
                    case JsonValueKind.Null:
                    case JsonValueKind.Undefined:
                        break;
                    case JsonValueKind.String:
                        map[property.Name] = property.Value.GetString()!;
                        break;
                    default:
                        map[property.Name] = property.Value.GetRawText();
                        break;
                }
            }

            return map;
        }

        public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.ToDictionary(p => p.Key, p => p.Value), options);
    }
}
