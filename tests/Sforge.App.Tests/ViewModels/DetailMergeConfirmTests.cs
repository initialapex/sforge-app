using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The confirm panel of a Merge card on the workshop (workshop-answer-design): it names the merge of the task branch
/// into the base, as the mockup does, and shows the Esc 返回 hint.
/// </summary>
public sealed class DetailMergeConfirmTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-6666-6666-6666-666666666666");

    private readonly DetailHarness _h = new();

    private QuestionItemViewModel OpenMergeCard(AppLocale locale)
    {
        _h.List(Ws("w1", "pr", AgentActivity.Waiting, Now, branch: "feat/workshop-pr-answers"));
        _h.Read("w1", Req() with { Frontmatter = new Dictionary<string, string> { ["base"] = "develop" } }, Verify());
        _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(locale), _h.Time, null,
            null, null, _h.Notifications, _h.Motion, null, null, new FakeLinkOpener(), null, _h.Sessions);
        page.Open("w1");
        _h.Hub.Apply(new PermissionRequested(Card(S, "m1", "Merge", "Merge it now?", "合併", "先不要"), Now));
        var card = Assert.IsType<QuestionItemViewModel>(Assert.Single(page.AgentCards));
        card.Cards[0].Options[0].IsSelected = true;
        Assert.True(card.IsConfirming);
        return card;
    }

    [Fact]
    [Trait("AC", "answer.merge-two-step")]
    public void TheConfirm_NamesTheMergeOfTheTaskBranch_IntoTheBase()
    {
        var card = OpenMergeCard(AppLocale.TraditionalChinese);

        Assert.Equal("git merge --no-ff feat/workshop-pr-answers", card.ConfirmCommandText);
        Assert.Equal(
            "會在本機執行 git merge --no-ff feat/workshop-pr-answers 到 develop，merge commit 的訊息是 PR/MR 內容。之後 agent 推送 develop 並收尾。",
            card.ConfirmNoteText);
        Assert.Equal(card.ConfirmNoteText, card.ConfirmNoteBefore + card.ConfirmCommandText + card.ConfirmNoteAfter);
        Assert.Equal("Esc 返回", card.ConfirmEscText);
    }

    [Fact]
    [Trait("AC", "answer.merge-two-step")]
    public void TheConfirm_InEnglish()
    {
        var card = OpenMergeCard(AppLocale.English);

        Assert.Equal(
            "Runs git merge --no-ff feat/workshop-pr-answers into develop on this computer, with the PR/MR body as the merge commit's message. The agent then pushes develop and closes the task.",
            card.ConfirmNoteText);
        Assert.Equal("Esc to go back", card.ConfirmEscText);
    }
}
