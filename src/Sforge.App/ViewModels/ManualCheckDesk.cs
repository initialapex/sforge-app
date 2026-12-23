using Sforge.App.Core.Checks;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The manual checks of every workspace the developer looked at in this run: the pinned versions, the drafts of 你看到什麼
/// and the pending verdicts live here, not on a page (reusable-card, return-version decisions).
/// </summary>
public sealed class ManualCheckDesk(
    ForgeHub hub,
    IWorkspaceDetailSource details,
    ICheckRecorder recorder,
    ICheckHandoffStore handoffs,
    ICheckEvidence evidence,
    IConversations conversations,
    IFileOpener files,
    IFolderOpener folders,
    IClipboardService clipboard,
    Localizer localizer,
    TimeProvider time)
{
    /// <summary>How long 復原 is offered (pass-undo decision).</summary>
    public static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(5);

    /// <summary>What the desk works with; used once it is implemented.</summary>
    internal object[] Services { get; } = [hub, details, recorder, handoffs, evidence, conversations, files, folders, clipboard, localizer, time];

    /// <summary>The checks of a workspace of <paramref name="repository"/> (null: the current one); the same instance every time.</summary>
    public ManualChecksViewModel For(string? repository, string workspaceId) => throw new NotImplementedException();

    /// <summary>The window went to the tray or the app ends: every pending verdict is written; completes when all are.</summary>
    public Task LeaveAllAsync() => throw new NotImplementedException();
}
