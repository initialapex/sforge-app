using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the chat's message box did as a part of the web page, it does as the shared one (shared-composer).</summary>
public sealed class MessageBoxBehaviorTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    private void Type(string text) => _h.Panel.Box.Type(text, text.Length);

    private Task Send() => _h.Panel.Box.SendCommand.ExecuteAsync(null);

    [Fact]
    [Trait("AC", "message-box.behavior-kept")]
    public void EachConversation_KeepsItsUnsentText_AndAnUntouchedOneStartsWithForge()
    {
        _h.Panel.Show(A);
        Assert.Equal(("/sforge:forge", "啟動"), (_h.Panel.Box.Text, _h.Panel.Box.ButtonText));
        Type("one");

        _h.Panel.Show(B);
        Assert.Equal("/sforge:forge", _h.Panel.Box.Text);

        _h.Panel.Show(A);
        Assert.Equal("one", _h.Panel.Box.Text);
    }

    [Fact]
    [Trait("AC", "message-box.behavior-kept")]
    public async Task ASecondAgent_IsAskedAbout_AndAChangedTextAsksAgain()
    {
        _h.List(Ws(A, "量測匯出", AgentActivity.Running));
        _h.Panel.Show(A);
        Assert.Equal("終端機裡已有 agent 在這個工作區工作，再啟動一個會兩個同時改檔案。", _h.Panel.Box.Warning);
        Type("go");

        await Send();
        Assert.Equal("終端機裡已有 agent 在這個工作區工作，仍要再啟動一個？", _h.Panel.Box.Question);
        Assert.Empty(_h.Conversations.Sent);

        Type("go now");
        Assert.Null(_h.Panel.Box.Question);
        await Send();
        await _h.Panel.Box.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal([(A, "go now")], _h.Conversations.Sent);
        Assert.Null(_h.Panel.Box.Question);
    }

    [Fact]
    [Trait("AC", "message-box.behavior-kept")]
    public async Task WhatIsTypedWhileSending_Stays()
    {
        _h.Open(SA, A);
        _h.Panel.Show(A);
        Type("one");
        _h.Conversations.SendGate = new TaskCompletionSource<bool>();
        var sending = Send();

        Type("one two");
        _h.Conversations.SendGate.SetResult(true);
        await sending;

        Assert.Equal("two", _h.Panel.Box.Text);
    }

    [Fact]
    [Trait("AC", "message-box.behavior-kept")]
    public async Task ASendThatFailed_KeepsTheText()
    {
        _h.Open(SA, A);
        _h.Panel.Show(A);
        Type("one");
        _h.Conversations.Result = false;

        await Send();

        Assert.Equal("one", _h.Panel.Box.Text);
    }

    [Fact]
    [Trait("AC", "message-box.behavior-kept")]
    public void AModeSwitch_ShowsThatItRuns_ThatItFailed_AndIsTriedAgain()
    {
        _h.Open(SA, A);
        _h.Conversations.Modes[SA] = PermissionMode.Auto;
        _h.Panel.Show(A);
        Assert.Equal(PermissionMode.Auto, _h.Panel.Box.Mode!.Mode);

        _h.Panel.Box.PickModeCommand.Execute(PermissionMode.Manual);
        Assert.True(_h.Panel.Box.Mode!.IsSwitching);
        Assert.Equal([PermissionMode.Manual], _h.Conversations.SavedDefaults);

        _h.Conversations.FailModeSet("no");
        Assert.Contains("無法切換到「手動確認」", _h.Panel.Box.Mode!.Error, StringComparison.Ordinal);

        _h.Panel.Box.RetryModeCommand.Execute(null);
        _h.Conversations.CompleteModeSet();
        Assert.Equal((PermissionMode.Manual, null), (_h.Panel.Box.Mode!.Mode, _h.Panel.Box.Mode.Error));
    }
}
