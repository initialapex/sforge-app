using System.Text.Json;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>
/// The review stop files on disk (review-files decision): the lead's .sforge/review-stop.json, read only, and the app's
/// .sforge/review-stop-answers.json, appended to. Each file has one writer.
/// </summary>
public sealed class ReviewStopStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 20, 3, 0, TimeSpan.FromHours(8));

    private const string StopsJson = """
        {
          "stops": [
            { "id": "mockup-v2", "kind": "mockup", "version": 2, "ref": ".sforge/scratch/x-v2.html", "requestedAt": "2026-12-18T19:58:00+08:00" },
            { "id": "spec-final", "kind": "spec-final", "round": 1, "requestedAt": "2026-12-18T22:10:00+08:00" },
            { "id": "spec-mid", "kind": "spec-mid", "round": 3, "requestedAt": "2026-12-18T21:00:00+08:00" }
          ]
        }
        """;

    private readonly string _worktree = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly ReviewStopStore _store = new();

    public ReviewStopStoreTests() => Directory.CreateDirectory(Path.Combine(_worktree, ".sforge"));

    private string StopsFile => Path.Combine(_worktree, ".sforge", ReviewPaths.StopsFileName);

    private string AnswersFile => Path.Combine(_worktree, ".sforge", ReviewPaths.StopAnswersFileName);

    public void Dispose()
    {
        if (Directory.Exists(_worktree))
        {
            Directory.Delete(_worktree, recursive: true);
        }
    }

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    public void ReadStops_ReadsTheLeadsFile()
    {
        File.WriteAllText(StopsFile, StopsJson);

        var stops = _store.ReadStops(_worktree);

        Assert.Equal(
            [
                new ReviewStop("mockup-v2", ReviewStopKind.Mockup, 2, ".sforge/scratch/x-v2.html", null, new DateTimeOffset(2026, 12, 18, 19, 58, 0, TimeSpan.FromHours(8))),
                new ReviewStop("spec-final", ReviewStopKind.SpecFinal, null, null, 1, new DateTimeOffset(2026, 12, 18, 22, 10, 0, TimeSpan.FromHours(8))),
                new ReviewStop("spec-mid", ReviewStopKind.SpecMid, null, null, 3, new DateTimeOffset(2026, 12, 18, 21, 0, 0, TimeSpan.FromHours(8))),
            ],
            stops);
    }

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    public void WithoutFiles_ThereAreNoStopsAndNoAnswers()
    {
        Assert.Empty(_store.ReadStops(_worktree));
        Assert.Empty(_store.ReadAnswers(_worktree));
    }

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    public void RefExists_ChecksTheMockupFileUnderTheWorktree()
    {
        Directory.CreateDirectory(Path.Combine(_worktree, ".sforge", "scratch"));
        File.WriteAllText(Path.Combine(_worktree, ".sforge", "scratch", "x-v2.html"), "<!DOCTYPE html>");

        Assert.True(_store.RefExists(_worktree, ".sforge/scratch/x-v2.html"));
        Assert.False(_store.RefExists(_worktree, ".sforge/scratch/x-v3.html"));
    }

    [Fact]
    [Trait("AC", "mockup-review.accept")]
    public void Append_WritesTheAnswerWithItsStateAndTime_AndKeepsTheEarlierOnes()
    {
        var feedback = new ReviewStopAnswer("mockup-v1", ReviewStopAnswerState.Feedback, 1, null, Now.AddMinutes(-20));
        var accepted = new ReviewStopAnswer("mockup-v2", ReviewStopAnswerState.Accepted, null, null, Now);

        _store.Append(_worktree, feedback);
        _store.Append(_worktree, accepted);

        Assert.Equal([feedback, accepted], _store.ReadAnswers(_worktree));
        using var json = JsonDocument.Parse(File.ReadAllText(AnswersFile));
        var written = json.RootElement.GetProperty("answers");
        Assert.Equal(2, written.GetArrayLength());
        Assert.Equal("mockup-v2", written[1].GetProperty("stopId").GetString());
        Assert.Equal("accepted", written[1].GetProperty("state").GetString());
        Assert.Equal(Now, written[1].GetProperty("at").GetDateTimeOffset());
        Assert.Equal(1, written[0].GetProperty("sketch").GetInt32());
    }

    [Fact]
    [Trait("AC", "mockup-review.accept")]
    public void Append_NeverChangesTheLeadsFile()
    {
        File.WriteAllText(StopsFile, StopsJson);
        var before = File.ReadAllBytes(StopsFile);

        _store.Append(_worktree, new ReviewStopAnswer("mockup-v2", ReviewStopAnswerState.Accepted, null, null, Now));

        Assert.Equal(before, File.ReadAllBytes(StopsFile));
    }

    [Fact]
    [Trait("AC", "spec-review.submit-round")]
    public void AReviewedAnswer_KeepsItsRound()
    {
        _store.Append(_worktree, new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Reviewed, null, 1, Now));

        using var json = JsonDocument.Parse(File.ReadAllText(AnswersFile));
        var written = Assert.Single(json.RootElement.GetProperty("answers").EnumerateArray());
        Assert.Equal("reviewed", written.GetProperty("state").GetString());
        Assert.Equal(1, written.GetProperty("round").GetInt32());
    }

    [Fact]
    [Trait("AC", "spec-review.approve")]
    public void AnApprovedAnswer_IsWrittenAsApproved()
    {
        _store.Append(_worktree, new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Approved, null, 1, Now));

        using var json = JsonDocument.Parse(File.ReadAllText(AnswersFile));
        Assert.Equal("approved", Assert.Single(json.RootElement.GetProperty("answers").EnumerateArray()).GetProperty("state").GetString());
    }
}
