using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Notes;

/// <summary>The agent's answer for one note: its project (empty when unsure), category, and tidied sentence.</summary>
public sealed record NoteSorting(string Project, NoteCategory Category, string Text);

/// <summary>Sorts one note; null when it could not (claude missing, failed, too slow, or an answer of the wrong shape).</summary>
public interface INoteSorter
{
    Task<NoteSorting?> SortAsync(string note, IReadOnlyList<string> projects, CancellationToken cancellationToken = default);
}

/// <summary>
/// Sorts a note with one short headless claude session of the app (<see cref="ClaudeSessionLauncher"/>), in the notes
/// folder, with no tools and a JSON schema for the answer; the session is stopped after its first turn.
/// </summary>
public sealed class ClaudeNoteSorter(
    Func<ClaudeSessionSpec, IClaudeSession> createSession,
    string workingFolder,
    TimeProvider time,
    IReadOnlyList<string>? extraArguments = null) : INoteSorter
{
    /// <summary>The name of every sorter session.</summary>
    public const string SessionName = "quick-note-sorter";

    /// <summary>The longest a sort may take; then it counts as failed and the session is stopped.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    // The answer's shape: {project, category, text}, the category one of the enum's names.
    private static readonly string Schema = new JsonObject
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["project"] = new JsonObject { ["type"] = "string" },
            ["category"] = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray([.. NoteCategories.All.Select(c => (JsonNode)JsonValue.Create(c.ToString()))]),
            },
            ["text"] = new JsonObject { ["type"] = "string" },
        },
        ["required"] = new JsonArray("project", "category", "text"),
        ["additionalProperties"] = false,
    }.ToJsonString();

    /// <summary>The claude arguments every sort adds (model, no tools, no saved session, no developer settings, the schema).</summary>
    public static IReadOnlyList<string> SorterArguments { get; } =
    [
        "--model", "haiku",
        "--tools", string.Empty,
        "--no-session-persistence",
        "--setting-sources", "project",
        "--json-schema", Schema,
    ];

    public async Task<NoteSorting?> SortAsync(string note, IReadOnlyList<string> projects, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(projects);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IClaudeSession? session = null;
        try
        {
            EnsureWorkingFolder();
            session = createSession(ClaudeSessionSpec.New(Guid.NewGuid(), SessionName, workingFolder, string.Empty, [.. SorterArguments, .. extraArguments ?? []]));
            var answer = new TaskCompletionSource<NoteSorting?>(TaskCreationOptions.RunContinuationsAsynchronously);
            session.EventReceived += (_, e) =>
            {
                switch (e)
                {
                    case TurnCompleted turn:
                        answer.TrySetResult(turn.IsError ? null : Parse(turn.Result));
                        break;
                    case SessionEnded:
                        answer.TrySetResult(null);
                        break;
                }
            };

            var limit = Task.Delay(Limit, time, stop.Token);
            var work = AskAsync(session, Message(note, projects), answer.Task, stop.Token);
            var first = await Task.WhenAny(work, limit).ConfigureAwait(false);
            return first == work ? await work.ConfigureAwait(false) : null;
        }
        catch (Exception)
        {
            // Every failure (claude missing, not logged in, a broken pipe) means: not sorted.
            return null;
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            if (session is not null)
            {
                await StopQuietlyAsync(session).ConfigureAwait(false);
            }
        }
    }

    private static async Task<NoteSorting?> AskAsync(IClaudeSession session, string message, Task<NoteSorting?> answer, CancellationToken cancellationToken)
    {
        await session.StartAsync(cancellationToken).ConfigureAwait(false);
        await session.SendAsync(message, cancellationToken).ConfigureAwait(false);
        return await answer.ConfigureAwait(false);
    }

    private static async Task StopQuietlyAsync(IClaudeSession session)
    {
        try
        {
            await session.StopAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The answer is already decided; a session that fails to stop changes nothing about it.
        }
    }

    private void EnsureWorkingFolder()
    {
        try
        {
            Directory.CreateDirectory(workingFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // claude's start reports a folder that cannot be used.
        }
    }

    /// <summary>The one message of a sort: the job, the candidate projects, and the note.</summary>
    internal static string Message(string note, IReadOnlyList<string> projects)
    {
        var text = new StringBuilder();
        text.AppendLine("Sort one quick note that a developer jotted down. Answer only with the JSON object {project, category, text}.");
        text.AppendLine();
        text.AppendLine("- text: the note tidied into one clear sentence, in the note's own language. Keep names, numbers and facts; add nothing.");
        text.AppendLine("- project: the candidate project the note belongs to, spelled exactly as listed. Give a new short project name only when the note clearly belongs to something that is not a candidate. Give an empty string when unsure.");
        text.AppendLine("- category, one of:");
        text.AppendLine("  - ToConfirm: waiting for someone else's answer.");
        text.AppendLine("  - ToDo: the developer must do it.");
        text.AppendLine("  - Idea: an idea to consider.");
        text.AppendLine("  - Bug: something that is broken.");
        text.AppendLine("  - Feature: something a program should gain.");
        text.AppendLine("  - Other: anything else.");
        text.AppendLine("  - Unsorted: unsure.");
        text.AppendLine();
        text.AppendLine("Candidate projects:");
        if (projects.Count == 0)
        {
            text.AppendLine("(none)");
        }

        foreach (var project in projects)
        {
            text.Append("- ").AppendLine(project);
        }

        text.AppendLine();
        text.AppendLine("The note:");
        text.Append(note);
        return text.ToString();
    }

    /// <summary>The answer in a turn's result: a JSON object with a string project, a category name, and a string text.</summary>
    internal static NoteSorting? Parse(string? result)
    {
        if (string.IsNullOrWhiteSpace(result))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(result);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("project", out var project) || project.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("category", out var category) || category.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var name = category.GetString();
            var known = NoteCategories.All.Where(c => c.ToString() == name).ToList();
            return known.Count == 1 ? new NoteSorting(project.GetString()!.Trim(), known[0], text.GetString()!.Trim()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
