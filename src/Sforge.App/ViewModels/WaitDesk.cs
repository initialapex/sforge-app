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
public sealed class WaitDesk
{
    /// <param name="conversations">Takes the answers to the Open entries and the replies to an agent that stopped.</param>
    /// <param name="checks">The manual checks; null shows none.</param>
    /// <param name="reviews">The line comments of the 規格 tab, which an answer in place does not send (decision-send decision).</param>
    public WaitDesk(
        ForgeHub hub,
        IAgentSessions sessions,
        IConversations conversations,
        QuestionDesk questions,
        IFolderOpener folders,
        Localizer localizer,
        TimeProvider time,
        ManualCheckDesk? checks = null,
        IReviewStore? reviews = null,
        ILinkOpener? links = null,
        IClipboardService? clipboard = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
    }

    /// <summary>Answers a prompt that waits at <paramref name="address"/>.</summary>
    /// <returns>Why it was not sent, such as a prompt that waits somewhere else; null when it was.</returns>
    public string? Answer(WaitAddress address, string requestId, PermissionAnswer answer) => throw new NotImplementedException();
}
