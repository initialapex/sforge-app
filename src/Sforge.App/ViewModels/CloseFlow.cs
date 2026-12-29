using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The workspace that a <see cref="CloseFlow"/> closes; its id alone may also name one of another repository.</summary>
/// <param name="Repository">Null: the one opened last.</param>
internal sealed record CloseTarget(string? Repository, string Id, string Worktree, string Title, string? BaseBranch);

/// <summary>
/// 收尾 of one workspace, for every page that offers it: reads what no commit has, asks, reads again, closes. A page takes a
/// new flow each time 收尾 or 重試 is pressed and drops it on 取消, so a read that ends late changes nothing it shows.
/// </summary>
/// <param name="changed">Called after each change of <see cref="Strip"/> or <see cref="Error"/>.</param>
internal sealed class CloseFlow(IWorkspaceCloser closer, Localizer localizer, INotificationService? notifications, CloseTarget target, Action changed)
{
    public CloseTarget Target => target;

    /// <summary>The confirmation; null once the close ended.</summary>
    public CloseStrip? Strip { get; private set; }

    /// <summary>無法收尾：…; null otherwise.</summary>
    public string? Error { get; private set; }

    public bool IsClosing => Strip is { IsClosing: true };

    /// <summary>收尾 and 重試: reads the files, then asks.</summary>
    public async Task AskAsync()
    {
        Show(new CloseStrip(CloseStep.Reading, localizer.Get("inbox.close.reading")));
        Show(await ReadAsync().ConfigureAwait(true));
    }

    /// <summary>
    /// 確定收尾 and 仍要刪除並收尾: closes the workspace, unless it has a file by now that the developer did not see in the
    /// list. Does nothing while there is no list to agree to.
    /// </summary>
    public async Task ConfirmAsync()
    {
        if (Strip is not { IsClosing: false, Step: CloseStep.Clean or CloseStep.Dirty } shown)
        {
            return;
        }

        Show(shown with { IsClosing = true, ConfirmLabel = localizer.Get("inbox.close.closing") });
        var now = await ReadAsync().ConfigureAwait(true);
        if (now.Step == CloseStep.Unreadable || now.Files.Except(shown.Files, StringComparer.Ordinal).Any())
        {
            Show(now);
            return;
        }

        string? error;
        try
        {
            error = await closer.CloseAsync(target.Repository, target.Id, now.Step == CloseStep.Dirty).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex.Message;
        }

        Error = error is null ? null : localizer.Format("inbox.close.error", error);
        Show(null);
        if (error is null)
        {
            notifications?.Show(localizer.Format("inbox.close.done", target.Title));
        }
    }

    private async Task<CloseStrip> ReadAsync()
    {
        UncommittedFiles read;
        try
        {
            read = await closer.ReadUncommittedAsync(target.Worktree).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            read = new UncommittedFiles(null, ex.Message);
        }

        var reason = read.IsLinkBroken ? localizer.Get("inbox.close.linkBroken") : read.Error ?? string.Empty;
        return read.Files switch
        {
            // The reason is inside a sentence that goes on after it.
            null => new(CloseStep.Unreadable, localizer.Format("inbox.close.unreadable", reason.Trim().TrimEnd('.', '。'))),
            [] => new(CloseStep.Clean, localizer.Format("inbox.close.confirmText", target.BaseBranch ?? localizer.Get("inbox.close.baseUnknown")))
            {
                ConfirmLabel = localizer.Get("inbox.close.confirm"),
            },
            var files => new(CloseStep.Dirty, localizer.Format("inbox.close.dirty", files.Count))
            {
                Files = files,
                ConfirmLabel = localizer.Get("inbox.close.discard"),
            },
        };
    }

    private void Show(CloseStrip? strip)
    {
        Strip = strip;
        changed();
    }
}
