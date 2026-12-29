using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.Tests.Views;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What claude wrote goes into the app's sentences: one full stop, and no blank lines after the output.</summary>
public sealed class FailureTextTests
{
    [Theory]
    [InlineData(AppLocale.TraditionalChinese, "The file is missing.", "核可沒送出：The file is missing。規格")]
    [InlineData(AppLocale.TraditionalChinese, "找不到檔案。", "核可沒送出：找不到檔案。規格")]
    [InlineData(AppLocale.English, "The file is missing.", "The approval was not sent: The file is missing. The spec")]
    [InlineData(AppLocale.English, "The file is missing", "The approval was not sent: The file is missing. The spec")]
    public async Task AReasonThatEndsWithAFullStop_GetsNoSecondOne(AppLocale locale, string reason, string expected)
    {
        var s = new StopHarness();
        s.Stops.Write(Worktree, SpecFinal());
        s.Workspace(Req());
        s.Hub.Apply(new AgentSessionEnded(S1, false, -1, reason, Now));
        s.Hub.Apply(new ReviewStopsRead(Id, s.Stops.ReadStops(Worktree), s.Stops.ReadAnswers(Worktree), Now));
        var page = DetailLayout.Create(s, locale);
        page.Open(Id);
        s.Conversations.Result = false;

        await page.Review.ApproveCommand.ExecuteAsync(null);

        Assert.StartsWith(expected, page.Review.ApproveErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOutput_EndsWithItsLastLine_OnTheBanner_InTheCopy_AndInTheConversation()
    {
        const string Tail = "first\n\n  second\n\n \r\n";
        const string Shown = "first\n\n  second";
        var h = new PermissionCardHarness();
        h.H.Hub.Apply(new AgentSessionEnded(PermissionCardHarness.S, false, 1, Tail, Now));
        var failure = Assert.IsType<FailureOutputViewModel>(h.Page().Failure);

        failure.CopyCommand.Execute(null);

        Assert.Equal((Shown, Shown), (failure.Output, h.Clipboard.Text));

        using var chat = new ChatHarness();
        chat.Open(ChatHarness.SA, ChatHarness.A);
        chat.Panel.Show(ChatHarness.A);
        chat.Hub.Apply(new AgentSessionEnded(ChatHarness.SA, false, 1, Tail, ChatHarness.Now));
        Assert.Equal(Shown, chat.Entries.Single(e => e.Kind == EntryKind.Failure).Detail);
    }
}
