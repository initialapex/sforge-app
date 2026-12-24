namespace Sforge.App.Core.Hub;

/// <summary>What the agent wrote before it asked, for a question that does not say its cause (background-source decision).</summary>
public static class QuestionBackground
{
    /// <summary>A shorter text only announces the question.</summary>
    public const int MinLength = 20;

    /// <summary>
    /// The last text of the lead before the prompt, in the same turn; null when there is none, it is short, or it still
    /// grows. The text of a subagent is a step of its call, never an entry, so it is no candidate.
    /// </summary>
    public static string? Of(HubState state, Guid sessionId, string requestId)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Transcripts.GetValueOrDefault(sessionId)?.Entries is not { } entries)
        {
            return null;
        }

        for (var at = entries.FindLastIndex(e => e is PermissionEntry p && p.Ask.RequestId == requestId) - 1; at >= 0; at--)
        {
            switch (entries[at])
            {
                case AgentMessage message when !string.IsNullOrWhiteSpace(message.Text):
                    var text = message.Text.Trim();
                    return message.IsComplete && text.Length >= MinLength ? text : null;
                case DeveloperMessage or TurnEndEntry or SessionFailedEntry:
                    return null;
            }
        }

        return null;
    }
}
