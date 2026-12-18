using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>
/// An answers file the app cannot fully read (answers-backup decision): readable answers are kept, and before a rewrite
/// that would drop anything the original file is copied to review-stop-answers.json.bad-*.
/// </summary>
public sealed class ReviewStopAnswersBackupTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.FromHours(8));

    private const string Truncated = """{ "answers": [ { "stopId": "mockup-v1", "state": "feedback", "sketch": 1, "at": "2026-12-18T20:00:00+08:00" }""";

    private const string WithUnknownState = """
        {
          "answers": [
            { "stopId": "mockup-v1", "state": "feedback", "sketch": 1, "at": "2026-12-18T20:00:00+08:00" },
            { "stopId": "mockup-v2", "state": "rejected", "at": "2026-12-18T20:05:00+08:00" }
          ]
        }
        """;

    private static readonly ReviewStopAnswer V1Feedback =
        new("mockup-v1", ReviewStopAnswerState.Feedback, 1, null, new DateTimeOffset(2026, 12, 18, 20, 0, 0, TimeSpan.FromHours(8)));

    private static readonly ReviewStopAnswer V3Accepted = new("mockup-v3", ReviewStopAnswerState.Accepted, null, null, Now);

    private readonly string _worktree = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly ReviewStopStore _store = new();

    public ReviewStopAnswersBackupTests() => Directory.CreateDirectory(Folder);

    private string Folder => Path.Combine(_worktree, ".sforge");

    private string AnswersFile => Path.Combine(Folder, ReviewPaths.StopAnswersFileName);

    private string[] Backups => Directory.GetFiles(Folder, ReviewPaths.StopAnswersFileName + ".bad-*");

    public void Dispose()
    {
        if (Directory.Exists(_worktree))
        {
            Directory.Delete(_worktree, recursive: true);
        }
    }

    [Fact]
    [Trait("AC", "spec-review.answers-backup")]
    public void AnUnknownState_SkipsThatAnswerOnly()
    {
        File.WriteAllText(AnswersFile, WithUnknownState);

        Assert.Equal([V1Feedback], _store.ReadAnswers(_worktree));
    }

    [Fact]
    [Trait("AC", "spec-review.answers-backup")]
    public void AppendingToAnUnreadableFile_KeepsTheOriginalAsABackup()
    {
        File.WriteAllText(AnswersFile, Truncated);

        _store.Append(_worktree, V3Accepted);

        Assert.Equal([V3Accepted], _store.ReadAnswers(_worktree));
        var backup = Assert.Single(Backups);
        Assert.Equal(Truncated, File.ReadAllText(backup));
    }

    [Fact]
    [Trait("AC", "spec-review.answers-backup")]
    public void AppendingToAFileWithASkippedAnswer_KeepsTheReadableOnes_AndABackup()
    {
        File.WriteAllText(AnswersFile, WithUnknownState);

        _store.Append(_worktree, V3Accepted);

        Assert.Equal([V1Feedback, V3Accepted], _store.ReadAnswers(_worktree));
        var backup = Assert.Single(Backups);
        Assert.Equal(WithUnknownState, File.ReadAllText(backup));
    }

    [Fact]
    [Trait("AC", "spec-review.answers-backup")]
    public void AppendingToAHealthyFile_MakesNoBackup()
    {
        _store.Append(_worktree, V1Feedback);

        _store.Append(_worktree, V3Accepted);

        Assert.Equal([V1Feedback, V3Accepted], _store.ReadAnswers(_worktree));
        Assert.Empty(Backups);
    }
}
