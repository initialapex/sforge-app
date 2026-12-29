using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The workspace detail's banner does not count the open questions beside the agent's own (detail-banner decision).</summary>
public sealed class BannerQuestionTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");

    [Fact]
    [Trait("AC", "banner.question-no-open-count")]
    [Trait("AC", "stage.says-what-waits")]
    public void TheOpenCount_IsAwayFromTheQuestionUntilTheTurnEnds()
    {
        var h = new DetailHarness();
        h.List(Ws("w1", "spec"));
        h.Read("w1", Req(open: [Open("a"), Open("b")]), Verify());
        var page = h.Create(chat: new FakeChatPanel());
        page.Open("w1");
        var stage = h.Stage(page);
        h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        h.Hub.Apply(new MessageSent(S, "go", Now));

        h.Hub.Apply(new PermissionRequested(ChatPanelAskTests.Question(S, "q"), Now));
        Assert.Equal(("需要你", "lead 問了 2 題", "前往回答"), stage.Says);
        Assert.Equal("agent 等你回答 2 個問題：顏色、水果", h.Row().ReasonText);

        h.Hub.Apply(new PermissionResolved("q", Now) { Answer = PermissionAnswer.Answered(ChatPanelAskTests.BothAnswers()) });
        Assert.Equal(BannerState.Running, page.Banner!.State);

        h.Hub.Apply(new ChatEventReceived(new TurnCompleted(S, "success", false, "ok", 0.1m, 0.1m), Now));
        Assert.Equal(BannerState.Waiting, page.Banner!.State);
        Assert.Equal(("需要你", "有 2 項等你決定", "前往回答"), stage.Says);
    }
}
