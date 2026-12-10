using System.Text.Json;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>Builders for the views and slices the inbox reads, and the hub state of the inbox.sections case.</summary>
public static class InboxFixture
{
    public const string Repo = @"C:\work\repo";

    public static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(8));

    public static readonly Guid S1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid S2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static WorkspaceInfo Ws(string id, string phase = "spec", AgentActivity activity = AgentActivity.Idle, DateTimeOffset? updated = null) =>
        new(id, "Title " + id, "feat", phase, "feat/" + id, Repo + @"\.claude\worktrees\" + id, activity, updated);

    public static OpenView Open(string name, string? after = null, string[]? options = null, string? recommend = null, string? why = null, string? question = null) =>
        new(name, question ?? "Question " + name, options ?? ["yes", "no"], recommend, why, null, after, null, new Dictionary<string, string>());

    public static ReqView Req(IReadOnlyList<OpenView>? open = null, string baseBranch = "develop") => new(
        @"C:\w\.sforge\req.md",
        new Dictionary<string, string> { ["base"] = baseBranch },
        "goal",
        [],
        [],
        open ?? [],
        new ProgressView([], null, 0, 0));

    public static CaseVerification Manual(string id, bool ok, bool atHead = true, bool recorded = true) =>
        new(id, "manual", recorded ? new LatestResult("PASS", atHead ? "head" : "old", "developer", null, null, Now) : null, ok && atHead, ok && atHead, ok && atHead ? null : "not verified");

    public static CaseVerification Auto(string id, bool ok) =>
        new(id, "auto", null, false, ok, ok ? null : "not verified");

    public static VerifyList Verify(params CaseVerification[] cases) => new("head", cases, new VerifySummary(cases.Length, 0, 0, 0, 0, 0));

    public static WorkspaceDetail Detail(string id, ReqView? req = null, VerifyList? verify = null) =>
        new(id, req ?? Req(), verify ?? Verify(), Now, null);

    public static PermissionAsked Ask(Guid session, string requestId, string command, PermissionRisk risk, params GuardFinding[] findings)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { command }));
        return new PermissionAsked(session, requestId, "Bash", "tool-" + requestId, input.RootElement.Clone(), risk, findings, null);
    }

    /// <summary>
    /// The hub of inbox.sections: w1 waiting with app session S1 running and permissions P1 (Risky) and P2 (Normal);
    /// w2 with S2 failed (exit 1); w3 waiting in a terminal with nothing else; w4 waiting with Open a, b, and c after b;
    /// w5 in verify with manual m1 not ok, manual m2 ok and auto x not ok; w6 in pr and merged; w7 waiting in a
    /// terminal with one Open entry.
    /// </summary>
    public static class Sections
    {
        public static readonly WorkspaceInfo W1 = Ws("20261211-w1", "implement", AgentActivity.Waiting, Now.AddMinutes(-1));
        public static readonly WorkspaceInfo W2 = Ws("20261211-w2", "implement", AgentActivity.Idle, Now.AddMinutes(-2));
        public static readonly WorkspaceInfo W3 = Ws("20261211-w3", "implement", AgentActivity.Waiting, Now.AddMinutes(-8));
        public static readonly WorkspaceInfo W4 = Ws("20261211-w4", "spec", AgentActivity.Waiting, Now.AddMinutes(-3));
        public static readonly WorkspaceInfo W5 = Ws("20261211-w5", "verify", AgentActivity.Idle, null);
        public static readonly WorkspaceInfo W6 = Ws("20261211-w6", "pr", AgentActivity.Idle, null);
        public static readonly WorkspaceInfo W7 = Ws("20261211-w7", "spec", AgentActivity.Waiting, Now.AddMinutes(-4));

        public static readonly PermissionAsked P1 = Ask(S1, "p1", "git push origin develop", PermissionRisk.Risky,
            new GuardFinding("git-push-protected", "Pushes to the protected branch 'develop'."));

        public static readonly PermissionAsked P2 = Ask(S1, "p2", "dotnet add package X", PermissionRisk.Normal);

        public static IReadOnlyList<WorkspaceInfo> Workspaces => [W1, W2, W3, W4, W5, W6, W7];

        public static IReadOnlyDictionary<string, WorkspaceDetail> Details() => new Dictionary<string, WorkspaceDetail>(StringComparer.Ordinal)
        {
            [W1.Id] = Detail(W1.Id),
            [W2.Id] = Detail(W2.Id),
            [W3.Id] = Detail(W3.Id),
            [W4.Id] = Detail(W4.Id, Req([Open("a"), Open("b"), Open("c", after: "b")])),
            [W5.Id] = Detail(W5.Id, verify: Verify(Manual("m1", ok: false, recorded: false), Manual("m2", ok: true), Auto("x", ok: false))),
            [W6.Id] = Detail(W6.Id),
            [W7.Id] = Detail(W7.Id, Req([Open("q")])),
        };

        public static HubState State() => new HubState(Repo, Workspaces, true, false, Now, null)
        {
            Details = Details(),
            Sessions =
            [
                new AgentSessionInfo(S1, W1.Id, W1.Id + "-lead", AgentSessionState.Running, null, null, Now.AddMinutes(-10)),
                new AgentSessionInfo(S2, W2.Id, W2.Id + "-lead", AgentSessionState.Failed, 1, "boom", Now.AddMinutes(-5)),
            ],
            Permissions = [new PendingPermission(P1, Now.AddMinutes(-2)), new PendingPermission(P2, Now.AddMinutes(-1))],
            Merged = [W6.Id],
        };
    }
}
