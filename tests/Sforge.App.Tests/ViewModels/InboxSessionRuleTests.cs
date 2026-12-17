using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// "Allow for this session" on the inbox's permission card (allow-for-session, gui-design): 拒絕… | 這段 session 都允許
/// &lt;rule&gt; | 允許一次, offered only where the broker found a rule.
/// </summary>
public sealed class InboxSessionRuleTests
{
    private static readonly SessionRule GitCommit = new("Bash", "git commit *");

    private readonly FakeTimeProvider _time = new(Now);
    private readonly InboxHub _fixture = new();
    private readonly FakeAgentSessions _sessions = new();

    private ForgeHub Hub => _fixture.Hub;

    private InboxViewModel Create() =>
        new(Hub, _sessions, new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
            new Localizer(AppLocale.TraditionalChinese), _time, new FakeChatPanel(), new FakeConversations());

    // w1 with the app's session S1, which asks.
    private void Asks(PermissionAsked ask)
    {
        _fixture.OpenRepository();
        _fixture.List(W1);
        _fixture.Read(W1);
        Hub.Apply(new AgentSessionOpened(S1, W1.Id, W1.Id + "-lead", Now.AddMinutes(-10)));
        Hub.Apply(new PermissionRequested(ask, Now.AddMinutes(-1)));
    }

    private static IEnumerable<PermissionItemViewModel> Items(InboxViewModel page) =>
        page.Sections.SelectMany(s => s.Items).OfType<PermissionItemViewModel>();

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
    [Trait("AC", "permission.session-offer")]
    public void NormalBash_OffersDenyAllowForTheSessionAndAllowOnce()
    {
        Asks(GitCommitAsk());

        var item = Assert.Single(Items(Create()));

        Assert.Equal(
            ("拒絕…", "這段 session 都允許 git commit *", "git commit *", "允許一次"),
            (item.DenyLabel, item.AllowSessionLabel, item.SessionRuleText, item.AllowLabel));
        Assert.True(item.IsAllowDefault);
        Assert.False(item.IsDenyDefault);
    }

    [Fact]
    [Trait("AC", "permission.session-offer")]
    public void AllowForTheSession_AnswersAllowWithTheRule_AndTheCardLeaves()
    {
        Asks(GitCommitAsk());
        var page = Create();

        Assert.Single(Items(page)).AllowForSessionCommand.Execute(null);

        Assert.Equal([("p", PermissionAnswer.AllowForSession(GitCommit))], _sessions.Answers);
        Hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowForSession(GitCommit) });
        Assert.Empty(Items(page));
    }

    [Theory]
    [Trait("AC", "permission.session-offer")]
    [InlineData("risky")]
    [InlineData("powershell")]
    [InlineData("chained")]
    public void WithoutARule_OnlyAllowOnce(string kind)
    {
        Asks(WithoutRule(kind));

        var item = Assert.Single(Items(Create()));

        Assert.Null(item.AllowSessionLabel);
        Assert.Null(item.SessionRuleText);
        Assert.False(string.IsNullOrEmpty(item.AllowLabel));
    }
}
