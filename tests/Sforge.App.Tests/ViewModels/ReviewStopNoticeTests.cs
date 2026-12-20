using System.IO;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>An answer appended over an answers file the app cannot fully read names the backup in a Snackbar (answers-backup).</summary>
public sealed class ReviewStopNoticeTests : IDisposable
{
    private static readonly ReviewStopAnswer Accepted =
        new("mockup-v3", ReviewStopAnswerState.Accepted, null, null, new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.FromHours(8)));

    private readonly string _worktree = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeNotifications _notifications = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);

    public ReviewStopNoticeTests() => Directory.CreateDirectory(Path.Combine(_worktree, ".sforge"));

    private string AnswersFile => Path.Combine(_worktree, ".sforge", ReviewPaths.StopAnswersFileName);

    public void Dispose()
    {
        if (Directory.Exists(_worktree))
        {
            Directory.Delete(_worktree, recursive: true);
        }
    }

    [Fact]
    public void ABackup_IsNamedInASnackbar()
    {
        File.WriteAllText(AnswersFile, "{ \"answers\": [");

        new ReviewStopStore().AppendAnswer(_worktree, Accepted, _notifications, _localizer);

        var backup = Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(_worktree, ".sforge"), "*.bad-*")));
        var shown = Assert.Single(_notifications.Shown);
        Assert.Contains(backup, shown, StringComparison.Ordinal);
    }

    [Fact]
    public void AHealthyFile_ShowsNothing()
    {
        new ReviewStopStore().AppendAnswer(_worktree, Accepted, _notifications, _localizer);

        Assert.Empty(_notifications.Shown);
        Assert.Empty(_notifications.WithAction);
    }

    [Fact]
    public void AStoreWithoutBackups_StillRecordsTheAnswer()
    {
        var stops = new FakeReviewStopStore();

        stops.AppendAnswer("w1", Accepted, _notifications, _localizer);

        Assert.Equal([Accepted], stops.Written("w1"));
        Assert.Empty(_notifications.Shown);
    }
}
