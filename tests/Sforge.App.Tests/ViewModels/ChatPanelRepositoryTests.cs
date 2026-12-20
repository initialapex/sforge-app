using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.SwitchHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The chat panel shows and writes to conversations of the current repository of a group only.</summary>
public sealed class ChatPanelRepositoryTests : IDisposable
{
    private readonly SwitchHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task ANewTaskStartedBeforeTheSwitch_DoesNotShowInThePanelOfTheOtherRepository()
    {
        _h.SendGate = new TaskCompletionSource();
        var page = new WorkspacesViewModel(
            _h.Hub, new FakeWorkspaceSource(), _h.Localizer, _h.Time, null, _h.Panel, null, null, _h.Sessions, _h.Sessions, new FakeClaudeAvailability(true))
        { NewTaskText = "Add a guard" };

        var running = page.StartNewTaskCommand.ExecuteAsync(null);
        _h.Switch(B);
        _h.SendGate.SetResult();
        await running;

        Assert.Equal(A, Assert.Single(_h.Hub.State.Sessions).Repository);
        Assert.Equal((null, null), (_h.Header.Title, _h.Header.Conversation));

        _h.Switch(A);
        _h.Panel.ShowSession(_h.Claudes[0].SessionId);
        Assert.Equal("Add a guard", _h.Header.Title);
    }

    [Fact]
    public async Task AChatLinkedToAWorkspaceOfTheOtherRepository_DoesNotShow()
    {
        await _h.Sessions.SendAsync(A, Id, "hi");
        _h.Switch(B);
        _h.Panel.IsExpanded = false;

        _h.Panel.ShowSession(_h.Claudes[0].SessionId);

        Assert.Equal((null, false), (_h.Panel.WorkspaceId, _h.Panel.IsExpanded));
    }

    [Fact]
    public async Task AMessageOfTheConversationThatWasLeft_DoesNotReachTheWorkspaceOfTheSameIdElsewhere()
    {
        await _h.Sessions.SendAsync(A, Id, "hi");
        await _h.Sessions.SendAsync(B, Id, "hi");
        _h.Panel.Show(Id);
        var left = _h.Header.Conversation;
        Assert.NotNull(left);
        _h.Switch(B);
        _h.Panel.Show(Id);
        Assert.NotEqual(left, _h.Header.Conversation);

        // The page wrote these before it heard of the switch.
        _h.Page.Receive(new SendMessage(Id, "for a", false, left));
        _h.Page.Receive(new StopTurnMessage(Id, left));
        _h.Page.Receive(new PermissionModeMessage(Id, PermissionMode.AcceptEdits, left));

        Assert.Equal((1, 1), (_h.Claudes[0].Sent.Count, _h.Claudes[1].Sent.Count));
        Assert.Equal((0, 0), (_h.Claudes[1].Interrupts, _h.Claudes[1].ModeChanges));
        Assert.Equal(new SendResultMessage(Id, false, left), _h.Page.Posted.OfType<SendResultMessage>().Last());

        _h.Page.Receive(new SendMessage(Id, "for b", false, _h.Header.Conversation));
        Assert.Equal("for b", _h.Claudes[1].Sent[^1]);
    }
}
