using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The one way the pages append an answer to a review stop, so every path tells the developer about a backup.</summary>
public static class ReviewStopNotices
{
    /// <summary>
    /// Appends <paramref name="answer"/>; when the store first had to back up an answers file it could not fully read
    /// (answers-backup decision), a Snackbar names the backup file.
    /// </summary>
    public static void AppendAnswer(this IReviewStopStore stops, string worktree, ReviewStopAnswer answer, INotificationService? notifications, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(stops);
        ArgumentNullException.ThrowIfNull(localizer);
        if (stops.AppendWithBackup(worktree, answer) is { } backup)
        {
            notifications?.Show(localizer.Format("reviewStop.answersBackup", backup));
        }
    }
}
