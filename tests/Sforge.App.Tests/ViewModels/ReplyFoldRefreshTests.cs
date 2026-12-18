using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>An expanded reply stays expanded when the workspace refreshes (found by the verifier in the running app).</summary>
public sealed class ReplyFoldRefreshTests
{
    private const string Id = "w1";

    private static readonly Guid S1 = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly DecisionView Store = Decision("store", "keep it in review.json", "drafts survive a restart");

    private readonly DetailHarness _h = new();
    private readonly FakeConversations _conversations = new();
    private readonly FakeReviewStore _store = new();

    private static ReqView Spec() => Req("The goal", [Store], [], []);

    private static string LongReply => string.Join("\n", Enumerable.Range(1, 30).Select(i => $"Reply line {i}."));

    [Fact]
    [Trait("AC", "spec-review.reply-fold")]
    public async Task AnExpandedReply_StaysExpanded_WhenTheWorkspaceRefreshes()
    {
        _h.List(Ws(Id, "spec"));
        _h.Read(Id, Spec(), Verify());
        _h.Hub.Apply(new AgentSessionOpened(S1, Id, Id + "-lead", Now));
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time, null, null,
            _conversations, _h.Notifications, null, _store);
        page.Open(Id);
        var review = page.Review;
        var line = review.Line("Decision-store");
        line.StartCommentCommand.Execute(null);
        line.NewText = "Why a file?";
        line.AddCommentCommand.Execute(null);
        review.SubmitCommand.Execute(null);
        await review.ConfirmSubmitCommand.ExecuteAsync(null);
        _store.Reply(Ws(Id, "spec").Path, "c1", LongReply);
        _h.Read(Id, Spec(), Verify());

        Reply(review).ToggleCommand.Execute(null);
        _h.Read(Id, Spec(), Verify());

        Assert.True(Reply(review).IsExpanded);
        Assert.Equal("收合", Reply(review).ToggleText);
    }

    private static ReplyViewModel Reply(SpecReviewViewModel review) =>
        Assert.Single(Assert.Single(Assert.Single(review.Line("Decision-store").Threads).Comments).ReplyItems);
}
