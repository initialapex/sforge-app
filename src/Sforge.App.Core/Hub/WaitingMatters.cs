using System.Globalization;
using Sforge.App.Core.Cli;

namespace Sforge.App.Core.Hub;

/// <summary>
/// One thing that waits in a row of the work list. <see cref="Key"/> stays the same while it waits and names it within its
/// repository; <see cref="Item"/> is null for what waits without an item of its own.
/// </summary>
public sealed record WaitingMatter(string Key, InboxItem? Item);

/// <summary>Tells the things that wait apart, so that a new one is known from one that was there before (notice-rules-detail decision).</summary>
public static class WaitingMatters
{
    private const string PromptPrefix = "prompt:";
    private const string StopPrefix = "paused:";

    /// <summary>
    /// What waits in the row, most urgent first, or else that its agent stopped (<see cref="IsStop"/>). A merged branch is left out (merged-notice decision), and so is the wait of
    /// another workspace's chat, which that chat's own row has.
    /// </summary>
    public static IReadOnlyList<WaitingMatter> Of(WorkRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        List<WaitingMatter> matters = [.. (row.Item is null ? row.Others : row.Others.Prepend(row.Item)).SelectMany(Of)];
        if (row is { IsWaiting: true, Item: null })
        {
            if (row is { Kind: WorkRowKind.NewTask, SessionId: { } session })
            {
                matters.Insert(0, new WaitingMatter("answered:" + session.ToString("D"), null));
            }
            else if (row.Attention is { Rule: AttentionRule.PrOpen, PullRequest.Url: { } url })
            {
                matters.Insert(0, new WaitingMatter($"pr:{row.WorkspaceId}:{url}", null));
            }
            else if (row is { Section: InboxSectionKey.Verify, WorkspaceId: { } workspace } && !matters.Exists(m => m.Item is VerifyItem))
            {
                // What the lead was not told of is another matter than the cases, which are judged then.
                var isUndelivered = row.Attention?.Rule == AttentionRule.ChecksUndelivered;
                matters.Insert(0, new WaitingMatter(isUndelivered ? "undelivered:" + workspace : VerifyKey(workspace), null));
            }
        }

        if (row.Pause is { } pause)
        {
            matters.Add(new WaitingMatter(string.Create(CultureInfo.InvariantCulture, $"{StopPrefix}{row.WorkspaceId ?? row.SessionId?.ToString("D")}:{pause.At.UtcTicks}"), null));
        }

        return matters;
    }

    /// <summary>
    /// The keys of what waits in the workspace while something else that waits hides it from the row: the Open cards behind
    /// the agent's own question, without those whose answer is on its way, and the agent that waits in a terminal behind a stop or a card.
    /// </summary>
    public static IEnumerable<string> Behind(HubState state, string workspaceId)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Details.GetValueOrDefault(workspaceId)?.Req is { } req)
        {
            foreach (var card in WorkspaceAttention.ToAnswer(state, workspaceId, req))
            {
                yield return CardKey(workspaceId, card);
            }
        }

        if (state.Workspaces.FirstOrDefault(w => w.Id == workspaceId) is { } workspace
            && WorkspaceSessions.TerminalAgentOf(state, workspace) is { Activity: AgentActivity.Waiting })
        {
            yield return TerminalKey(workspaceId);
        }
    }

    /// <summary>True for the key of a question or a permission that an agent of the app waits on.</summary>
    public static bool IsPrompt(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.StartsWith(PromptPrefix, StringComparison.Ordinal);
    }

    /// <summary>True for the key of one stop of an agent that asked nothing: it does not wait (quiet-stop-notice decision).</summary>
    public static bool IsStop(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.StartsWith(StopPrefix, StringComparison.Ordinal);
    }

    /// <summary>The key of one Open entry.</summary>
    public static string CardKey(string workspaceId, OpenView card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return $"open:{workspaceId}:{card.Name}";
    }

    private static IEnumerable<WaitingMatter> Of(InboxItem item) => item switch
    {
        PermissionItem prompt => [new(PromptPrefix + prompt.Permission.Ask.RequestId, item)],
        FailedSessionItem { Session: var session } => [new(string.Create(CultureInfo.InvariantCulture, $"failed:{session.SessionId:D}:{session.At.UtcTicks}"), item)],
        ReviewStopItem { Stop: var stop } => [new(string.Create(CultureInfo.InvariantCulture, $"stop:{item.WorkspaceId}:{stop.Id}:{stop.Round}"), item)],
        DecisionGroupItem group => group.Cards.Select(c => new WaitingMatter(CardKey(group.Workspace.Id, c), item)),
        VerifyItem => [new(VerifyKey(item.WorkspaceId!), item)],

        // Without its time: a session that goes on waiting may write its state again.
        TerminalWaitItem => [new(TerminalKey(item.WorkspaceId!), item)],
        _ => [],
    };

    private static string VerifyKey(string workspaceId) => "verify:" + workspaceId;

    private static string TerminalKey(string workspaceId) => "terminal:" + workspaceId;
}
