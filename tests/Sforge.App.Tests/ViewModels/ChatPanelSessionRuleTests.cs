using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>"Allow for this session" on the permission card in the conversation, as in the inbox (permission-card-shared).</summary>
public sealed class ChatPanelSessionRuleTests : IDisposable
{
    private static readonly SessionRule GitCommit = new("Bash", "git commit *");

    private readonly ChatHarness _h = new();

    public ChatPanelSessionRuleTests()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.Panel.Show(A);
    }

    public void Dispose() => _h.Dispose();

    // A Normal Bash request with the rule the broker derives for it.
    private EntryView Ask()
    {
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(SA, "p", "git commit -m x", PermissionRisk.Normal) with { SessionRule = GitCommit }, Now));
        return _h.Entries[^1];
    }

    [Fact]
    [Trait("AC", "permission.session-offer")]
    public void TheCardInTheStream_OffersTheSameChoice()
    {
        var card = Ask().Permission;

        Assert.NotNull(card);
        Assert.Equal(
            ("這段 session 都允許 git commit *", "git commit *", "允許一次", false),
            (card.AllowSessionLabel, card.SessionRuleText, card.AllowLabel, card.IsDenyDefault));
    }

    [Fact]
    [Trait("AC", "permission.session-offer")]
    public void AllowForTheSessionFromTheStream_AnswersAllowWithTheRule()
    {
        Ask();

        _h.Page.Receive(new AnswerMessage("p", true, null, ForSession: true));

        Assert.Equal([("p", PermissionAnswer.AllowForSession(GitCommit))], _h.Sessions.Answers);
    }

    [Fact]
    [Trait("AC", "permission.session-offer")]
    public void AfterTheAnswer_TheStreamSaysWhatWasAllowedForTheSession()
    {
        var id = Ask().Id;

        _h.Hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowForSession(GitCommit) });

        var entry = _h.Entries[^1];
        Assert.Equal((id, EntryKind.Line, "你允許了這段 session 的 git commit *"), (entry.Id, entry.Kind, entry.Text));
    }
}
