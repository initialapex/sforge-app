using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>Prompts of AskUserQuestion as claude sends them.</summary>
public static class Questions
{
    /// <summary>One single-select question per text, each with the options a and b.</summary>
    public static PermissionAsked Asked(Guid session, string requestId, params string[] questions) =>
        Asked(session, requestId, multiSelect: false, questions);

    public static PermissionAsked Asked(Guid session, string requestId, bool multiSelect, params string[] questions) =>
        new(session, requestId, "AskUserQuestion", "tool-" + requestId, JsonSerializer.SerializeToElement(new
        {
            questions = questions.Select(q => new { header = "H", question = q, multiSelect, options = new[] { new { label = "a" }, new { label = "b" } } }),
        }), PermissionRisk.Normal, [], null);
}

/// <summary>Takes the answers of prompts and, unless <see cref="Resolves"/> is off, takes the prompt off the hub as the real sessions do.</summary>
public sealed class AnswerRecorder(ForgeHub hub) : IAgentSessions
{
    private readonly Lock _lock = new();
    private readonly List<(string RequestId, PermissionAnswer Answer)> _answers = [];

    public IReadOnlyList<(string RequestId, PermissionAnswer Answer)> Answers
    {
        get
        {
            lock (_lock)
            {
                return [.. _answers];
            }
        }
    }

    public bool Resolves { get; set; } = true;

    public bool Refuses { get; set; }

    public bool AnswerPermission(string requestId, PermissionAnswer answer)
    {
        if (Refuses)
        {
            return false;
        }

        lock (_lock)
        {
            _answers.Add((requestId, answer));
        }

        if (Resolves)
        {
            hub.Apply(new PermissionResolved(requestId, InboxFixture.Now) { Answer = answer });
        }

        return true;
    }

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
