using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The permission card in the conversation: the inbox's card and rules (permission-card-shared).</summary>
public sealed class ChatPanelPermissionTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public ChatPanelPermissionTests()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.Panel.Show(A);
    }

    public void Dispose() => _h.Dispose();

    private EntryView Ask(string id, PermissionRisk risk, params GuardFinding[] findings)
    {
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(SA, id, "git push", risk, findings), Now));
        return _h.Entries[^1];
    }

    [Fact]
    [Trait("AC", "chat.permission")]
    public void RiskyPrompt_SaysWhy_AndDenyIsTheDefault()
    {
        var entry = Ask("p", PermissionRisk.Risky, new GuardFinding("r", "Pushes to develop."));

        Assert.Equal(EntryKind.Permission, entry.Kind);
        var reasons = entry.Permission!.Reasons;
        Assert.Equal(
            new PermissionView("p", "有風險的指令，等你允許", "agent 想執行 Bash：", "git push", "Pushes to develop.", true, true, "仍要允許一次") { Reasons = reasons },
            entry.Permission);
        Assert.Equal("Pushes to develop.", Assert.Single(reasons!).Text);
    }

    [Fact]
    [Trait("AC", "chat.permission")]
    public void NormalPrompt_AllowsOnceByDefault()
    {
        var entry = Ask("p", PermissionRisk.Normal);

        Assert.Equal(new PermissionView("p", "等你允許", "agent 想執行 Bash：", "git push", null, false, false, "允許一次"), entry.Permission);
    }

    [Fact]
    [Trait("AC", "chat.permission")]
    public void PageAnswers_GoToTheSamePlaceAsTheInboxs()
    {
        foreach (var id in new[] { "p", "q", "r" })
        {
            Ask(id, PermissionRisk.Normal);
        }

        _h.Page.Receive(new AnswerMessage("p", true));
        _h.Page.Receive(new AnswerMessage("q", false, "  no commits "));
        _h.Page.Receive(new AnswerMessage("r", false, " "));

        Assert.Equal(
            [("p", PermissionAnswer.AllowOnce), ("q", PermissionAnswer.Deny("no commits")), ("r", PermissionAnswer.Deny(null))],
            _h.Sessions.Answers);
    }

    public static TheoryData<bool, string?, string> Outcomes => new()
    {
        { true, null, "你允許了這次執行" },
        { false, "no commits", "你拒絕了：no commits" },
        { false, null, "你拒絕了：（沒寫原因）" },
    };

    // Answered from the inbox: the panel sees only the hub's input.
    [Theory]
    [MemberData(nameof(Outcomes))]
    [Trait("AC", "chat.permission")]
    public void AnsweredAnywhere_TheSameEntryShowsTheAnswer(bool allow, string? reason, string text)
    {
        var id = Ask("p", PermissionRisk.Normal).Id;

        _h.Hub.Apply(new PermissionResolved("p", Now) { Answer = allow ? PermissionAnswer.AllowOnce : PermissionAnswer.Deny(reason) });

        var entry = _h.Entries[^1];
        Assert.Equal((id, EntryKind.Line, text), (entry.Id, entry.Kind, entry.Text));
        Assert.Null(entry.Permission);
    }
}
