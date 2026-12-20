using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>The optional summary of a mockup stop in the lead's review-stop.json (mockup-summary decision).</summary>
public sealed class ReviewStopSummaryTests : IDisposable
{
    private const string StopsJson = """
        {
          "stops": [
            { "id": "mockup-v1", "kind": "mockup", "version": 1, "ref": ".sforge/scratch/x-v1.html", "requestedAt": "2026-12-18T19:30:00+08:00" },
            { "id": "mockup-v2", "kind": "mockup", "version": 2, "ref": ".sforge/scratch/x-v2.html", "requestedAt": "2026-12-18T19:58:00+08:00", "summary": "篩選列移到清單上方" }
          ]
        }
        """;

    private readonly string _worktree = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public ReviewStopSummaryTests() => Directory.CreateDirectory(Path.Combine(_worktree, ".sforge"));

    public void Dispose()
    {
        if (Directory.Exists(_worktree))
        {
            Directory.Delete(_worktree, recursive: true);
        }
    }

    [Fact]
    [Trait("AC", "mockup-review.summary")]
    public void ReadStops_KeepsTheSummary_AndNullWithoutOne()
    {
        File.WriteAllText(Path.Combine(_worktree, ".sforge", ReviewPaths.StopsFileName), StopsJson);

        var stops = new ReviewStopStore().ReadStops(_worktree);

        Assert.Equal([null, "篩選列移到清單上方"], stops.Select(s => s.Summary));
    }
}
