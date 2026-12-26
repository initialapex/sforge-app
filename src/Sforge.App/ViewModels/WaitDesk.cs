using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// Where something waits: a workspace of a repository, or a session of it without a workspace. Two repositories may hold a
/// workspace with the same id, so every action in place names all of it (action-address decision).
/// </summary>
public sealed record WaitAddress(string Repository, string? WorkspaceId, Guid? SessionId = null);

/// <summary>
/// What waits in every workspace, and in every session without one, and the card that shows it: the one source of the
/// detail page and of the rows that expand in place (shared-source decision). It never changes the current repository.
/// </summary>
/// <remarks>Each screen has a <see cref="WaitPlace"/> of its own; what the developer has begun is kept in the hub and here.</remarks>
public sealed class WaitDesk
{
    // What went wrong with the last answer from a place that does not show it any more, for its row.
    private readonly Dictionary<WaitKey, (string Text, string? RequestId)> _errors = [];

    // The replies that are typed and not sent, to agents that stopped.
    private readonly Dictionary<WaitKey, string> _replies = [];

    /// <param name="sessions">Null shows no prompts, as on a page without agents.</param>
    /// <param name="conversations">Takes the answers to the Open entries and the replies to an agent that stopped.</param>
    /// <param name="questions">Answers the questions; null without <paramref name="sessions"/>.</param>
    /// <param name="checks">The manual checks; null shows none.</param>
    /// <param name="reviews">The line comments of the 規格 tab, which an answer in place does not send (decision-send decision).</param>
    public WaitDesk(
        ForgeHub hub,
        IAgentSessions? sessions,
        IConversations? conversations,
        QuestionDesk? questions,
        IFolderOpener folders,
        Localizer localizer,
        TimeProvider time,
        ManualCheckDesk? checks = null,
        IReviewStore? reviews = null,
        ILinkOpener? links = null,
        IClipboardService? clipboard = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        Hub = hub;
        Sessions = sessions;
        Conversations = conversations;
        Questions = questions;
        Folders = folders;
        Localizer = localizer;
        Time = time;
        Checks = checks;
        Reviews = reviews;
        Links = links;
        Clipboard = clipboard;
    }

    /// <summary>What a row says of its address changed, and the hub did not.</summary>
    internal event EventHandler? Changed;

    internal ForgeHub Hub { get; }

    internal IAgentSessions? Sessions { get; }

    internal IConversations? Conversations { get; }

    internal QuestionDesk? Questions { get; }

    internal IFolderOpener Folders { get; }

    internal Localizer Localizer { get; }

    internal TimeProvider Time { get; }

    internal ManualCheckDesk? Checks { get; }

    internal IReviewStore? Reviews { get; }

    internal ILinkOpener? Links { get; }

    internal IClipboardService? Clipboard { get; }

    /// <summary>Answers a prompt that waits at <paramref name="address"/>.</summary>
    /// <returns>Why it was not sent, such as a prompt that waits somewhere else; null when it was.</returns>
    public string? Answer(WaitAddress address, string requestId, PermissionAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(answer);
        return Answer(new RepositoryHome(Hub, address.Repository), address.WorkspaceId, address.SessionId, requestId, answer);
    }

    internal string? Answer(RepositoryHome home, string? workspaceId, Guid? sessionId, string requestId, PermissionAnswer answer)
    {
        var prompt = home.State is { } state && SessionAt(state, workspaceId, sessionId) is { } session
            ? state.Permissions.FirstOrDefault(p => p.Ask.RequestId == requestId && p.Ask.SessionId == session.SessionId)
            : null;
        var error = prompt is null ? Localizer.Get("inPlace.notHere")
            : (prompt.Ask.Questions is null ? Sessions?.AnswerPermission(requestId, answer) : Questions?.Answer(requestId, answer)) == true ? null
            : Localizer.Get("ask.notReceived");

        ShowError(new WaitKey(home.Repository, workspaceId, sessionId), error is null || IsRefused(requestId) ? null : error, requestId);
        return error;
    }

    /// <summary>Why the last answer from there did not arrive; null when it did, or once the developer looked at it again.</summary>
    internal string? ErrorAt(WaitKey key)
    {
        if (!_errors.TryGetValue(key, out var error))
        {
            return null;
        }

        // The hub may hear of the refusal only after the answer has returned.
        if (error.RequestId is { } request && IsRefused(request))
        {
            _errors.Remove(key);
            return null;
        }

        return error.Text;
    }

    // An answer to a prompt that was gone already says so on its card (refused-in-hub).
    private bool IsRefused(string requestId) => Hub.State.Refused.Any(p => p.Ask.RequestId == requestId);

    /// <param name="requestId">The prompt whose answer it was; null for a message.</param>
    internal void ShowError(WaitKey key, string? error, string? requestId = null)
    {
        if (ErrorAt(key) == error)
        {
            return;
        }

        if (error is null)
        {
            _errors.Remove(key);
        }
        else
        {
            _errors[key] = (error, requestId);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Nothing waits there any more, so nothing has to be sent again.</summary>
    internal void ForgetError(WaitKey key) => _errors.Remove(key);

    /// <summary>The reply that is typed there; empty when none is.</summary>
    internal string ReplyAt(WaitKey key) => _replies.GetValueOrDefault(key) ?? string.Empty;

    internal void KeepReply(WaitKey key, string text)
    {
        if (text.Length == 0)
        {
            _replies.Remove(key);
        }
        else
        {
            _replies[key] = text;
        }
    }

    /// <summary>The app's session whose prompts and stops belong there.</summary>
    internal static AgentSessionInfo? SessionAt(HubState state, string? workspaceId, Guid? sessionId) =>
        workspaceId is not null ? WorkspaceSessions.Find(state, workspaceId) : state.Sessions.FirstOrDefault(s => s.SessionId == sessionId);

    /// <summary>Why the last message did not reach the agent.</summary>
    internal string ReasonAt(RepositoryHome home, string? id) =>
        id is null ? Localizer.Get("inbox.send.noAnswer") : DecisionGroupViewModel.FailureReason(home, id, Localizer);

    /// <summary>無法送出：… when the agent did not get the message; null when it did.</summary>
    internal async Task<string?> SendAsync(RepositoryHome home, string id, string text) =>
        await DeliverAsync(home, id, text).ConfigureAwait(true) is { } reason ? Localizer.Format("inbox.send.error", reason) : null;

    /// <summary>The reason alone.</summary>
    internal async Task<string?> DeliverAsync(RepositoryHome home, string id, string text) =>
        Conversations is not null && await Conversations.SendAsync(home.Repository, id, text).ConfigureAwait(true)
            ? null
            : DecisionGroupViewModel.FailureReason(home, id, Localizer);

    /// <summary>The same as <see cref="SendAsync"/> to a session without a workspace.</summary>
    internal async Task<string?> SendAsync(Guid sessionId, string text) =>
        Conversations is not null && await Conversations.SendToSessionAsync(sessionId, text).ConfigureAwait(true)
            ? null
            : Localizer.Format("inbox.send.error", Localizer.Get("inbox.send.noAnswer"));

    /// <summary>send-beside-terminal: the question before a message starts a second agent; null when none works there.</summary>
    internal string? OtherAgentQuestion(RepositoryHome home, string? id) =>
        id is not null && home.OtherAgentActiveIn(id) is not OtherAgent.None and var other ? OtherAgentTexts.Question(Localizer, other) : null;
}

/// <summary>A <see cref="WaitAddress"/> to keep things by: the case of the repository's path does not matter.</summary>
internal sealed record WaitKey(string? Repository, string? WorkspaceId, Guid? SessionId)
{
    public bool Equals(WaitKey? other) =>
        other is not null && WorkspaceId == other.WorkspaceId && SessionId == other.SessionId && RepositoryPaths.Same(Repository, other.Repository);

    public override int GetHashCode() => HashCode.Combine(WorkspaceId, SessionId);
}
