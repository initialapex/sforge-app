using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The conversation's summary of a question card the app answered itself (auto-answer-on-merge, receipt): it reads as
/// the workshop's receipt, app 已替你回答 &lt;header&gt; 卡, not 你回答了.
/// </summary>
public sealed class ChatPanelAskByAppTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public ChatPanelAskByAppTests()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.Panel.Show(A);
    }

    public void Dispose() => _h.Dispose();

    private int AskPrCard()
    {
        var ask = PrCardAsk(SA, "pr1");
        _h.Chat(new ToolCalled(SA, ask.ToolUseId ?? "tool-pr1", "AskUserQuestion", ask.Input));
        _h.Hub.Apply(new PermissionRequested(ask, Now));
        return _h.Entries[^1].Id;
    }

    private static PermissionAnswer Merged(bool byApp) =>
        PermissionAnswer.Answered(new Dictionary<string, string> { [PrQuestion] = "已合併，結案" }) with { ByApp = byApp };

    [Fact]
    [Trait("AC", "answer.receipt")]
    public void TheAppsAnswer_ReadsAsTheReceipt()
    {
        var id = AskPrCard();

        _h.Hub.Apply(new PermissionResolved("pr1", Now) { Answer = Merged(byApp: true) });

        var summary = _h.Entries.Single(e => e.Id == id);
        Assert.Equal((EntryKind.Answered, "app 已替你回答 PR 卡"), (summary.Kind, summary.Ask!.Title));
        Assert.Equal([("PR", "已合併，結案")], summary.Ask.Questions.Select(q => (q.Header, q.Answer)));
    }

    [Fact]
    [Trait("AC", "answer.receipt")]
    public void TheDevelopersAnswer_Keeps你回答了()
    {
        var id = AskPrCard();

        _h.Hub.Apply(new PermissionResolved("pr1", Now) { Answer = Merged(byApp: false) });

        Assert.Equal("你回答了", _h.Entries.Single(e => e.Id == id).Ask!.Title);
    }
}
