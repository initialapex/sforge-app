using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The permission mode button of the chat panel's composer (mode-switch, gui-design): it shows the session's mode,
/// a pick becomes the default and switches a running claude, and a failed switch says why and can be tried again.
/// </summary>
public sealed class ChatPanelModeTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    // The chat of a running session in mode auto, the default auto.
    private void RunningInAuto()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.EndTurn(SA);
        _h.Conversations.Modes[SA] = PermissionMode.Auto;
        _h.Panel.Show(A);
    }

    // A session whose claude is not running (it was stopped); the default auto.
    private void Stopped()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.EndTurn(SA);
        _h.Hub.Apply(new AgentSessionEnded(SA, true, 0, string.Empty, Now));
        _h.Panel.Show(A);
    }

    private PermissionModeView Mode()
    {
        var mode = _h.Header.Composer?.Mode;
        Assert.NotNull(mode);
        return mode;
    }

    // The page's messages are handled with no synchronization context, so what follows claude's answer to a switch
    // runs when the test gives that answer.
    private static void Inline(Action action)
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            action();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    private void Pick(PermissionMode mode) => Inline(() => _h.Page.Receive(new PermissionModeMessage(A, mode)));

    private void Retry() => Inline(() => _h.Page.Receive(new PermissionModeRetryMessage(A)));

    // claude answers the switch with success: the set completes, and the session's event reaches the hub.
    private void Switched(PermissionMode mode)
    {
        _h.Conversations.CompleteModeSet();
        _h.Chat(new PermissionModeChanged(SA, mode));
    }

    private int ModeLines(string text) => _h.Entries.Count(e => e.Text == text);

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void Header_CarriesTheModeAndTheThreeChoices()
    {
        RunningInAuto();

        var mode = Mode();

        Assert.Equal((PermissionMode.Auto, "自動", false, (string?)null), (mode.Mode, mode.Text, mode.IsSwitching, mode.Error));
        Assert.Equal(("權限", "權限模式 · 也是新 session 的預設"), (mode.Label, mode.MenuTitle));
        Assert.Equal(
            [
                new PermissionModeChoice(PermissionMode.Manual, "手動確認", "每個指令和檔案修改都先問你"),
                new PermissionModeChoice(PermissionMode.AcceptEdits, "自動接受修改", "直接修改檔案，執行指令前問你"),
                new PermissionModeChoice(PermissionMode.Auto, "自動", "安全的動作直接做，有風險的才問你；sforge guard 的 class A 指令一律問你"),
            ],
            mode.Choices);
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void Pick_SavesTheDefault_SwitchesTheSession_AndShowsSwitching()
    {
        RunningInAuto();

        Pick(PermissionMode.AcceptEdits);

        Assert.Equal([PermissionMode.AcceptEdits], _h.Conversations.SavedDefaults);
        Assert.Equal([(SA, PermissionMode.AcceptEdits)], _h.Conversations.ModeSets);
        var mode = Mode();
        Assert.Equal((true, "切換到自動接受修改…"), (mode.IsSwitching, mode.Text));
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void CompletedSwitch_ShowsTheNewMode_AndOneLineInTheStream()
    {
        RunningInAuto();
        Pick(PermissionMode.AcceptEdits);

        Switched(PermissionMode.AcceptEdits);

        var mode = Mode();
        Assert.Equal((PermissionMode.AcceptEdits, "自動接受修改", false, (string?)null), (mode.Mode, mode.Text, mode.IsSwitching, mode.Error));
        Assert.Equal(1, ModeLines("權限模式改為「自動接受修改」"));
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void FailedSwitch_ShowsTheActualModeAndWhy_AndTheDefaultStaysThePick()
    {
        RunningInAuto();
        Pick(PermissionMode.AcceptEdits);
        Switched(PermissionMode.AcceptEdits);

        Pick(PermissionMode.Manual);
        _h.Conversations.FailModeSet("nope");

        var mode = Mode();
        Assert.Equal((PermissionMode.AcceptEdits, "自動接受修改", false), (mode.Mode, mode.Text, mode.IsSwitching));
        Assert.Equal("無法切換到「手動確認」：nope。目前仍是「自動接受修改」。", mode.Error);
        Assert.Equal("再試一次", mode.RetryText);
        Assert.Equal(PermissionMode.Manual, _h.Conversations.DefaultPermissionMode);
        Assert.Equal(0, ModeLines("權限模式改為「手動確認」"));
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void Retry_SendsTheFailedSwitchAgain()
    {
        RunningInAuto();
        Pick(PermissionMode.AcceptEdits);
        Switched(PermissionMode.AcceptEdits);
        Pick(PermissionMode.Manual);
        _h.Conversations.FailModeSet("nope");

        Retry();

        Assert.Equal(
            [(SA, PermissionMode.AcceptEdits), (SA, PermissionMode.Manual), (SA, PermissionMode.Manual)],
            _h.Conversations.ModeSets);
    }

    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public void PickingTheCurrentMode_SendsAndSavesNothing()
    {
        RunningInAuto();

        Pick(PermissionMode.Auto);

        Assert.Empty(_h.Conversations.ModeSets);
        Assert.Empty(_h.Conversations.SavedDefaults);
    }

    [Fact]
    [Trait("AC", "chat-mode.pick-idle")]
    public void ClaudeNotRunning_TheHeaderShowsTheDefault()
    {
        Stopped();

        var mode = Mode();

        Assert.Equal((PermissionMode.Auto, "自動", false), (mode.Mode, mode.Text, mode.IsSwitching));
    }

    [Fact]
    [Trait("AC", "chat-mode.pick-idle")]
    public void ClaudeNotRunning_APickOnlySavesTheDefault()
    {
        Stopped();
        var posted = _h.Page.Posted.Count;

        Pick(PermissionMode.Manual);

        Assert.Equal([PermissionMode.Manual], _h.Conversations.SavedDefaults);
        var mode = Mode();
        Assert.Equal((PermissionMode.Manual, "手動確認", false), (mode.Mode, mode.Text, mode.IsSwitching));
        Assert.Empty(_h.Conversations.ModeSets);
        Assert.Empty(_h.Page.Posted.Skip(posted).OfType<EntryMessage>());
    }
}
