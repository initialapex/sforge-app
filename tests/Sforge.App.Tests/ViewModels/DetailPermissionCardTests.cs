using System.Text.Json;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The permission card on the workshop's 概要: how a risky and a normal prompt read, 拒絕… with its reason, and "allow for
/// this session" (allow-for-session, gui-design), offered only where the broker found a rule.
/// </summary>
public sealed class DetailPermissionCardTests
{
    private static readonly SessionRule GitCommit = new("Bash", "git commit *");

    private readonly DetailHarness _h = new();
    private readonly InboxHub _fixture = new();

    private ForgeHub Hub => _fixture.Hub;

    // The page of w1 with the app's session S1, which waits on these prompts.
    private WorkspaceDetailViewModel Asks(params PermissionAsked[] prompts)
    {
        _fixture.OpenRepository();
        _fixture.List(W1);
        _fixture.Read(W1);
        Hub.Apply(new AgentSessionOpened(S1, W1.Id, W1.Id + "-lead", Now.AddMinutes(-10)));
        foreach (var ask in prompts)
        {
            Hub.Apply(new PermissionRequested(ask, Now.AddMinutes(-1)));
        }

        var page = new WorkspaceDetailViewModel(
            Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time, null,
            null, null, _h.Notifications, null, null, null, null, sessions: _h.Sessions);
        page.Open(W1.Id);
        return page;
    }

    private static PermissionItemViewModel Card(WorkspaceDetailViewModel page) => Assert.IsType<PermissionItemViewModel>(Assert.Single(page.AgentCards));

    // A Normal Bash request, with the rule the broker derives for it.
    private static PermissionAsked GitCommitAsk() => Ask(S1, "p", "git commit -m x", PermissionRisk.Normal) with { SessionRule = GitCommit };

    // Requests the broker gives no rule: a Risky Bash, a PowerShell request, and a chained command.
    private static PermissionAsked WithoutRule(string kind) => kind switch
    {
        "risky" => Ask(S1, "p", "git push --force origin develop", PermissionRisk.Risky, new GuardFinding("git-push-force", "Force push rewrites history.")),
        "powershell" => new PermissionAsked(
            S1, "p", "PowerShell", "tool-p", JsonSerializer.SerializeToElement(new { command = "New-Item x" }), PermissionRisk.Normal, [], null),
        _ => Ask(S1, "p", "cd a && make", PermissionRisk.Normal),
    };

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void RiskyPermission_WarnsAndDefaultsToDeny()
    {
        var p1 = Card(Asks(P1));

        Assert.Equal("有風險的指令，等你允許", p1.KindText);
        Assert.True(p1.IsWarning);
        Assert.Equal("git push --force origin feat/x", p1.CommandText);
        Assert.Equal("強制推送會改寫遠端的歷史。\nForce push rewrites history.", p1.ReasonText);
        Assert.Equal("仍要允許一次", p1.AllowLabel);
        Assert.Equal("拒絕…", p1.DenyLabel);
        Assert.True(p1.IsDenyDefault);
        Assert.False(p1.IsAllowDefault);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void NormalPermission_DefaultsToAllowOnce()
    {
        var p2 = Card(Asks(P2));

        Assert.Equal("等你允許", p2.KindText);
        Assert.False(p2.IsWarning);
        Assert.Equal("dotnet add package X", p2.CommandText);
        Assert.Equal("拒絕…", p2.DenyLabel);
        Assert.Equal("允許一次", p2.AllowLabel);
        Assert.True(p2.IsAllowDefault);
        Assert.False(p2.IsDenyDefault);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void Deny_OpensTheReasonBox_ConfirmAnswersDenyWithTheText()
    {
        var p2 = Card(Asks(P2));

        p2.DenyCommand.Execute(null);

        Assert.True(p2.IsDenying);
        Assert.Equal("拒絕原因（選填，會告訴 agent）", p2.DenyPlaceholder);
        Assert.Equal("取消", p2.DenyCancelLabel);
        Assert.Equal("確定拒絕", p2.DenyConfirmLabel);
        Assert.Empty(_h.Sessions.Answers);

        p2.DenyReason = "use CsvHelper 30";
        p2.DenyConfirmCommand.Execute(null);

        Assert.Equal([("p2", PermissionAnswer.Deny("use CsvHelper 30"))], _h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void DenyCancel_ClosesTheBox_WithoutAnAnswer()
    {
        var p2 = Card(Asks(P2));

        p2.DenyCommand.Execute(null);
        p2.DenyCancelCommand.Execute(null);

        Assert.False(p2.IsDenying);
        Assert.Empty(_h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "inbox.permission-card")]
    public void AllowOnce_Answers_AndTheResolvedItemIsGone()
    {
        var page = Asks(P1, P2);

        page.AgentCards.OfType<PermissionItemViewModel>().Single(p => p.RequestId == "p2").AllowCommand.Execute(null);

        Assert.Equal([("p2", PermissionAnswer.AllowOnce)], _h.Sessions.Answers);
        Hub.Apply(new PermissionResolved("p2", Now));
        Assert.Equal("p1", Card(page).RequestId);
    }

    [Fact]
    [Trait("AC", "permission.session-offer")]
    public void NormalBash_OffersDenyAllowForTheSessionAndAllowOnce()
    {
        var card = Card(Asks(GitCommitAsk()));

        Assert.Equal(
            ("拒絕…", "這段 session 都允許 git commit *", "git commit *", "允許一次"),
            (card.DenyLabel, card.AllowSessionLabel, card.SessionRuleText, card.AllowLabel));
        Assert.True(card.IsAllowDefault);
        Assert.False(card.IsDenyDefault);
    }

    [Fact]
    [Trait("AC", "permission.session-offer")]
    public void AllowForTheSession_AnswersAllowWithTheRule_AndTheCardLeaves()
    {
        var page = Asks(GitCommitAsk());

        Card(page).AllowForSessionCommand.Execute(null);

        Assert.Equal([("p", PermissionAnswer.AllowForSession(GitCommit))], _h.Sessions.Answers);
        Hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowForSession(GitCommit) });
        Assert.Empty(page.AgentCards);
    }

    [Theory]
    [Trait("AC", "permission.session-offer")]
    [InlineData("risky")]
    [InlineData("powershell")]
    [InlineData("chained")]
    public void WithoutARule_OnlyAllowOnce(string kind)
    {
        var card = Card(Asks(WithoutRule(kind)));

        Assert.Null(card.AllowSessionLabel);
        Assert.Null(card.SessionRuleText);
        Assert.False(string.IsNullOrEmpty(card.AllowLabel));
    }
}
