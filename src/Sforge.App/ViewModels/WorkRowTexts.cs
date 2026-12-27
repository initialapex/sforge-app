using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;

namespace Sforge.App.ViewModels;

/// <summary>What a row of the work list says and where it opens, in the same words on every page that lists the rows.</summary>
internal static class WorkRowTexts
{
    /// <summary>waiting, failed, close, paused, running, or idle: the color of the row and its dot.</summary>
    public static string StateKey(WorkRow row) =>
        row.Activity == SessionActivity.Failed ? "failed"
        : row.Section == InboxSectionKey.Close ? "close"
        : row.IsWaiting ? "waiting"
        : row.Pause is not null ? "paused"
        : WorkspacesViewModel.StateKey(row.Activity);

    public static string State(Localizer localizer, WorkRow row) => localizer.Get("workspaces.state." + StateKey(row));

    /// <summary>
    /// The most urgent matter, or that the agent stopped; null when neither is, except of a new task that is not at work: it
    /// has no workspace.
    /// </summary>
    public static string? Reason(Localizer localizer, WorkRow row) => row switch
    {
        { Kind: WorkRowKind.NewTask, Pause: not null } => localizer.Get("workspaces.pending.paused"),
        { Pause: not null } => localizer.Get("wsSummary.now.stopped"),
        { Kind: WorkRowKind.NewTask, IsWaiting: false, Activity: not SessionActivity.Working } => localizer.Get("workspaces.pending.noWorkspace"),
        { IsWaiting: false } => null,
        { Kind: WorkRowKind.NewTask, Item: FailedSessionItem failed } => localizer.Format("workspaces.pending.failed", WorkspacesViewModel.Reason(localizer, failed.Session)),
        { Item: { } item } => Reason(localizer, item),
        { Section: InboxSectionKey.Verify, Attention.Rule: AttentionRule.ChecksUndelivered } => localizer.Get("wsSummary.now.undelivered"),
        { Section: InboxSectionKey.Verify, Attention: { } attention } => localizer.Format("row.verify", attention.ManualCases),
        { Attention: { Rule: AttentionRule.PrOpen, PullRequest: { } card } } => PrOpen(localizer, card),
        _ => localizer.Get("wsSummary.now.visitorWaiting"),
    };

    /// <summary>"PR #62 已開好，還沒合併": all that the app knows of a PR or MR without asking the platform (pr-mergeable decision).</summary>
    public static string PrOpen(Localizer localizer, PrCard card) => localizer.Format("wsSummary.now.prOpen", card.Name ?? string.Empty);

    /// <summary>
    /// What a Windows notice says of a matter of the row (notice-on-new-wait decision): the question itself, only the tool's
    /// name of a permission prompt, and the row's own words for everything else.
    /// </summary>
    /// <param name="told">The keys of the matters that the notice is about.</param>
    public static string Notice(Localizer localizer, WorkRow row, WaitingMatter matter, IReadOnlySet<string> told)
    {
        switch (matter.Item)
        {
            case PermissionItem { Permission.Ask.Questions: { Count: > 0 } questions }:
                return questions.Count == 1 ? questions[0].Question : localizer.Format("notice.questions", questions[0].Question, questions.Count);
            case PermissionItem permission:
                return localizer.Format("row.permission", permission.Permission.Ask.ToolName);
            case DecisionGroupItem group when group.Cards.Where(c => told.Contains(WaitingMatters.CardKey(group.Workspace.Id, c))).ToList() is [{ Question: { Length: > 0 } question }]:
                return question;
            default:
                return Reason(localizer, row with { Item = matter.Item }) ?? string.Empty;
        }
    }

    /// <summary>
    /// 已等 … since the row began to wait (waiting-order decision); null when nobody knows since when (unknown-start decision).
    /// </summary>
    public static string? Waited(Localizer localizer, TimeProvider time, DateTimeOffset? since)
    {
        if (since is not { } at)
        {
            return null;
        }

        var age = time.GetUtcNow() - at;
        return age < TimeSpan.FromMinutes(1) ? localizer.Get("time.waiting.justNow")
            : age < TimeSpan.FromHours(1) ? localizer.Format("time.waiting.minutes", (int)age.TotalMinutes)
            : age < TimeSpan.FromDays(1) ? localizer.Format("time.waiting.hours", (int)age.TotalHours)
            : localizer.Format("time.waiting.days", (int)age.TotalDays);
    }

    /// <summary>"12 分": how long the row waits, as short as the list needs it; null when nobody knows since when.</summary>
    public static string? WaitedShort(Localizer localizer, TimeProvider time, DateTimeOffset? since)
    {
        if (since is not { } at)
        {
            return null;
        }

        var age = time.GetUtcNow() - at;
        return age < TimeSpan.FromMinutes(1) ? localizer.Get("time.justNow")
            : age < TimeSpan.FromHours(1) ? localizer.Format("time.short.minutes", (int)age.TotalMinutes)
            : age < TimeSpan.FromDays(1) ? localizer.Format("time.short.hours", (int)age.TotalHours)
            : localizer.Format("time.short.days", (int)age.TotalDays);
    }

    /// <summary>What stands beside the reason: what else waits, and that the agent did not take the answers; null without either.</summary>
    public static string? Others(Localizer localizer, WorkRow row)
    {
        var notTaken = row is { IsWaiting: true, Attention.NotTaken.Count: > 0 } ? localizer.Get("wsSummary.now.notTaken") : null;
        return AlsoWaits(localizer, row) is not { } others ? notTaken : notTaken is null ? others : others + " · " + notTaken;
    }

    // "另有 …", one short text per kind.
    private static string? AlsoWaits(Localizer localizer, WorkRow row)
    {
        if (row.Others.Count == 0)
        {
            return null;
        }

        var prompts = row.Others.OfType<PermissionItem>().Count();
        List<string> texts = [];
        if (prompts > 0)
        {
            texts.Add(localizer.Format("workspaces.badge.permission", prompts));
        }

        if (row.Others.Any(i => i is FailedSessionItem))
        {
            texts.Add(localizer.Get("inbox.failed.title"));
        }

        foreach (var item in row.Others)
        {
            switch (item)
            {
                case ReviewStopItem stop:
                    texts.Add(ReviewStopTexts.Badge(localizer, stop.Stop, stop.LowConfidenceCount));
                    break;
                case TerminalWaitItem:
                    texts.Add(localizer.Get("inbox.terminal.title"));
                    break;
                case DecisionGroupItem group:
                    texts.Add(localizer.Format("workspaces.badge.decide", group.Cards.Count));
                    break;
                case VerifyItem verify:
                    texts.Add(localizer.Format("workspaces.badge.verify", verify.ManualCaseIds.Count));
                    break;
                case CloseItem:
                    texts.Add(localizer.Get("workspaces.badge.merged"));
                    break;
            }
        }

        return localizer.Format("row.others", string.Join(localizer.Get("inbox.verify.separator"), texts));
    }

    /// <summary>The tab of the detail page where the row's most urgent matter is handled (row-target).</summary>
    private static DetailTab Tab(WorkRow row) => row switch
    {
        { Item: ReviewStopItem { Stop.Kind: ReviewStopKind.Mockup } } => DetailTab.Sketch,
        { Item: ReviewStopItem or DecisionGroupItem } => DetailTab.Spec,
        { Item: VerifyItem } or { Item: null, Section: InboxSectionKey.Verify } => DetailTab.Checks,
        _ => DetailTab.Summary,
    };

    /// <summary>What a click on the row opens (row-target); a row that waits for nothing opens its page as the list does.</summary>
    public static OpenTarget Target(string repository, WorkRow row) =>
        row.SessionId is { } session ? new ChatTarget(repository, session)
        : row.IsWaiting ? new DetailTarget(repository, row.WorkspaceId!, Tab(row))
        : new WorkspaceTarget(repository, row.WorkspaceId!);

    /// <summary>The PR / MR card that waits in the row, or the PR / MR that waits to be merged; null without either.</summary>
    public static PrCard? PrCardOf(WorkRow row) =>
        (row.Item is null ? row.Others : row.Others.Prepend(row.Item))
            .OfType<PermissionItem>()
            .Select(i => i.Permission.Ask.Questions is { } questions ? PrCard.Read(questions) : null)
            .FirstOrDefault(c => c?.Url is not null)
        ?? (row.Attention is { Rule: AttentionRule.PrOpen, PullRequest: { } open } ? open : null);

    /// <summary>The questions' headers joined with 、, at most three, then 等 (ask-mockup).</summary>
    public static string Headers(Localizer localizer, IReadOnlyList<AskQuestion> questions)
    {
        const int Shown = 3;
        var headers = string.Join(localizer.Get("ask.headerSep"), questions.Take(Shown).Select(q => q.Header));
        return questions.Count > Shown ? localizer.Format("ask.headersMore", headers) : headers;
    }

    private static string Reason(Localizer localizer, InboxItem item) => item switch
    {
        PermissionItem { Permission.Ask.Questions: { } questions } => localizer.Format("wsSummary.now.question", questions.Count, Headers(localizer, questions)),
        PermissionItem permission => localizer.Format("row.permission", Command(localizer, permission.Permission.Ask)),
        FailedSessionItem failed => localizer.Format("row.runFailed", failed.Session.ExitCode ?? 0),
        TerminalWaitItem => localizer.Get("inbox.terminal.title"),
        ReviewStopItem stop => ReviewStopTexts.Sentence(localizer, stop.Stop, stop.LowConfidenceCount),
        DecisionGroupItem group => localizer.Format("inbox.decide.count", group.Cards.Count),
        VerifyItem verify => localizer.Format("row.verify", verify.ManualCaseIds.Count),
        CloseItem close => localizer.Format("row.merged", close.BaseBranch ?? localizer.Get("inbox.close.baseUnknown")),
        _ => throw new ArgumentException($"The work list does not know the item {item.GetType().Name}.", nameof(item)),
    };

    // "Bash · git push": the tool and the first line of what it would run.
    private static string Command(Localizer localizer, PermissionAsked ask) =>
        ConversationText.Permission(ask, localizer).CommandText?.Split('\n', 2)[0].Trim() is { Length: > 0 } line && line != ask.ToolName
            ? $"{ask.ToolName} · {line}"
            : ask.ToolName;
}
