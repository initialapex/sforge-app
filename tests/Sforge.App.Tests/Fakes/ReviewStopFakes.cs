using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Core.Sketches;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// The review stop files in memory, by worktree (or archive folder): <see cref="Stops"/> stands for the lead's
/// review-stop.json, <see cref="Answers"/> for the app's review-stop-answers.json. A ref listed in
/// <see cref="MissingRefs"/> has no file.
/// </summary>
public sealed class FakeReviewStopStore : IReviewStopStore
{
    public Dictionary<string, List<ReviewStop>> Stops { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, List<ReviewStopAnswer>> Answers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> MissingRefs { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<ReviewStop> ReadStops(string worktree) => [.. Stops.GetValueOrDefault(worktree) ?? []];

    public IReadOnlyList<ReviewStopAnswer> ReadAnswers(string worktree) => [.. Answers.GetValueOrDefault(worktree) ?? []];

    public void Append(string worktree, ReviewStopAnswer answer)
    {
        if (!Answers.TryGetValue(worktree, out var answers))
        {
            answers = [];
            Answers[worktree] = answers;
        }

        answers.Add(answer);
    }

    public bool RefExists(string worktree, string reference) => !MissingRefs.Contains(reference);

    /// <summary>The lead wrote <paramref name="stops"/> as the whole review-stop.json of <paramref name="worktree"/>.</summary>
    public void Write(string worktree, params ReviewStop[] stops) => Stops[worktree] = [.. stops];

    /// <summary>What the app wrote to review-stop-answers.json of <paramref name="worktree"/>.</summary>
    public IReadOnlyList<ReviewStopAnswer> Written(string worktree) => [.. Answers.GetValueOrDefault(worktree) ?? []];
}

/// <summary>
/// The sketches in memory, by worktree (or archive folder). A sent sketch replaces its draft, as the real store's
/// <see cref="ISketchStore.WriteSent"/> does; <see cref="Png"/> keeps the bytes written with it.
/// </summary>
public sealed class FakeSketchStore : ISketchStore
{
    public Dictionary<string, Dictionary<int, SketchDocument>> Drafts { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Dictionary<int, SketchDocument>> Sent { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Dictionary<int, byte[]>> Png { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<SketchDocument> List(string worktree)
    {
        var sent = Sent.GetValueOrDefault(worktree) ?? [];
        var drafts = Drafts.GetValueOrDefault(worktree) ?? [];
        return [.. sent.Values.Concat(drafts.Values.Where(d => !sent.ContainsKey(d.Number))).OrderBy(s => s.Number)];
    }

    public void SaveDraft(string worktree, SketchDocument sketch) => Of(Drafts, worktree)[sketch.Number] = sketch;

    public void DeleteDraft(string worktree, int number) => Of(Drafts, worktree).Remove(number);

    public void WriteSent(string worktree, SketchDocument sketch, byte[] png)
    {
        Of(Sent, worktree)[sketch.Number] = sketch;
        Of(Png, worktree)[sketch.Number] = png;
        Of(Drafts, worktree).Remove(sketch.Number);
    }

    /// <summary>The draft of <paramref name="number"/>; null when there is none.</summary>
    public SketchDocument? Draft(string worktree, int number) => Drafts.GetValueOrDefault(worktree)?.GetValueOrDefault(number);

    private static Dictionary<int, T> Of<T>(Dictionary<string, Dictionary<int, T>> all, string worktree)
    {
        if (!all.TryGetValue(worktree, out var of))
        {
            of = [];
            all[worktree] = of;
        }

        return of;
    }
}

/// <summary>Draws every sketch into the same PNG bytes and records what it drew.</summary>
public sealed class FakeSketchRenderer : ISketchRenderer
{
    public byte[] Png { get; } = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    public List<SketchDocument> Rendered { get; } = [];

    public byte[] Render(SketchDocument sketch, byte[]? baseImage)
    {
        Rendered.Add(sketch);
        return Png;
    }
}

/// <summary>Records the threads the inbox asked to open on a workspace's 規格 tab.</summary>
public sealed class FakeSpecThreadOpener : ISpecThreadOpener
{
    public List<(string WorkspaceId, string CommentId)> Opened { get; } = [];

    public void OpenThread(string workspaceId, string commentId) => Opened.Add((workspaceId, commentId));
}

/// <summary>
/// The detail page of workspace w1 with the review stop and sketch stores: a <see cref="DetailHarness"/>, a chat
/// panel, conversations, the review, stop and sketch stores and the renderer. The hub gets the stop files with the
/// details and the page reads the sketch files when it builds, so a test writes them before <see cref="Page"/> or reads
/// the details again after a change.
/// </summary>
public sealed class StopHarness
{
    public const string Id = "w1";

    /// <summary>The app's own session in w1.</summary>
    public static readonly Guid S1 = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public DetailHarness H { get; } = new();

    public FakeConversations Conversations { get; } = new();

    public FakeChatPanel Chat { get; } = new();

    public FakeReviewStore Reviews { get; } = new();

    public FakeReviewStopStore Stops { get; } = new();

    public FakeSketchStore Sketches { get; } = new();

    public FakeSketchRenderer Renderer { get; } = new();

    public FakeArchiveReader Archive { get; } = new();

    public RecordingFileOpener Files { get; } = new();

    public Localizer Localizer { get; } = new(AppLocale.TraditionalChinese);

    public ForgeHub Hub => H.Hub;

    public static string Worktree => DetailHarness.Ws(Id).Path;

    /// <summary>w1 in <paramref name="phase"/> with <paramref name="req"/>; with the app's session when <paramref name="session"/>.</summary>
    public void Workspace(ReqView req, bool session = true, string phase = "spec", AgentActivity activity = AgentActivity.Idle)
    {
        H.List(DetailHarness.Ws(Id, phase, activity, activity == AgentActivity.Idle ? null : DetailHarness.Now));
        Reread(req);
        if (session)
        {
            Hub.Apply(new AgentSessionOpened(S1, Id, Id + "-lead", DetailHarness.Now));
        }
    }

    /// <summary>The agent changed a file of w1: the details are read again.</summary>
    public void Reread(ReqView req) =>
        Hub.Apply(new DetailsRead(Id, req, DetailHarness.Verify(), H.Time.GetUtcNow())
        {
            Stops = Stops.ReadStops(Worktree),
            StopAnswers = Stops.ReadAnswers(Worktree),
        });

    /// <summary>The developer's clock reads UTC+8, like <see cref="DetailHarness.Now"/> (12:00).</summary>
    public void TaipeiClock() =>
        H.Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8"));

    /// <summary>A detail page over the stores, not opened yet.</summary>
    public WorkspaceDetailViewModel Create() =>
        new(
            Hub, H.Details, H.Navigation, H.Folders, H.Terminal, Localizer, H.Time, Chat, null, Conversations, H.Notifications, null,
            Archive, Files, new FakeLinkOpener(), Reviews, H.Sessions, stops: Stops, sketches: Sketches, renderer: Renderer);

    /// <summary>The detail page of w1, opened.</summary>
    public WorkspaceDetailViewModel Page()
    {
        // The stops a test wrote after the workspace, as the watcher would bring them.
        Hub.Apply(new ReviewStopsRead(Id, Stops.ReadStops(Worktree), Stops.ReadAnswers(Worktree), H.Time.GetUtcNow()));
        var page = Create();
        page.Open(Id);
        return page;
    }

    public FakeTimeProvider Time => H.Time;

    public static ReviewStop MockupStop(int version, string? reference = null) =>
        new($"mockup-v{version}", ReviewStopKind.Mockup, version, reference ?? $".sforge/scratch/x-v{version}.html", null, DetailHarness.Now.AddMinutes(-version));

    public static ReviewStop SpecFinal(int round = 1, string id = "spec-final") =>
        new(id, ReviewStopKind.SpecFinal, null, null, round, DetailHarness.Now.AddMinutes(-1));

    public static ReviewStop SpecMid(int round = 1, string id = "spec-mid") =>
        new(id, ReviewStopKind.SpecMid, null, null, round, DetailHarness.Now.AddMinutes(-1));

    /// <summary>A Decision marked low confidence: review: needed, and review-why when given (decision-review-field).</summary>
    public static DecisionView NeededDecision(string name, string decision, string? why = null)
    {
        var fields = new Dictionary<string, string> { ["decision"] = decision, ["why"] = "R", ["by"] = "agent", ["review"] = "needed" };
        if (why is not null)
        {
            fields["review-why"] = why;
        }

        return new DecisionView(name, decision, "R", "agent", null, null, fields);
    }

    /// <summary>An acceptance case with review: needed.</summary>
    public static CaseView NeededCase(string id) =>
        new(id, "auto", "needed", "A workspace", ["do -> see"], null, new Dictionary<string, string> { ["review"] = "needed" });
}
