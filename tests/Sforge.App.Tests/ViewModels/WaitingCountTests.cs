using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The number on the tray and the taskbar, and the choices of the tray menu about the notices.</summary>
public sealed class WaitingCountTests : IDisposable
{
    private readonly NoticeHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "waiting-count.source")]
    public async Task TheCount_IsTheNumberOfTheRail_AndGoesWithTheRepository()
    {
        await _h.StartGroupAsync([new Shop("a1") { Questions = 2 }, new Shop("a2", "pr") { Merged = true }], [new Shop("b") { Questions = 1 }]);
        var changed = new List<string?>();
        _h.Count.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal((3, 3, "3"), (_h.Count.Count, _h.App.Rail("NavWorkspaces").Count, _h.Count.Badge));

        _h.App.Put(B, new Shop("b"));

        Assert.Equal((2, 2, "2"), (_h.Count.Count, _h.App.Rail("NavWorkspaces").Count, _h.Count.Badge));
        Assert.Contains("Badge", changed);
        Assert.Contains("ToolTipText", changed);

        // Without a group or a repository to open, the app shows its start screen.
        await _h.App.Window.StartAsync();

        Assert.False(_h.App.Window.IsShellVisible);
        Assert.Equal((0, null), (_h.Count.Count, _h.Count.Badge));
    }

    [Theory]
    [InlineData(0, null, "sforge")]
    [InlineData(3, "3", "sforge：3 件等你")]
    [InlineData(9, "9", "sforge：9 件等你")]
    [InlineData(12, "9+", "sforge：12 件等你")]
    [Trait("AC", "waiting-count.tray-icon")]
    public async Task TheBadgeAndTheTooltip_SayHowMany(int waiting, string? badge, string toolTip)
    {
        await _h.StartSingleAsync([.. Enumerable.Range(1, waiting).Select(i => new Shop("w" + i) { Questions = 1 }), new Shop("idle")]);

        Assert.Equal((badge, toolTip), (_h.Count.Badge, _h.Count.ToolTipText));
    }

    [Fact]
    [Trait("AC", "tray-menu.notice-options")]
    public async Task PausedNotices_AreNotMadeUpFor_WhileTheCountGoesOn()
    {
        await _h.StartSingleAsync(new Shop("a"), new Shop("b"));
        _h.Notices.IsPaused = true;

        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b"));
        _h.Settle();

        Assert.Empty(_h.Windows.Popped);
        Assert.Equal(1, _h.Count.Count);
        Assert.Contains("1 件等你", _h.Count.ToolTipText, StringComparison.Ordinal);
        Assert.Contains("通知已暫停", _h.Count.ToolTipText, StringComparison.Ordinal);

        _h.Notices.IsPaused = false;
        _h.Settle();
        Assert.Empty(_h.Windows.Popped);
        Assert.DoesNotContain("通知已暫停", _h.Count.ToolTipText, StringComparison.Ordinal);

        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Questions = 1 });
        _h.Settle();
        Assert.Equal("Title b", Assert.Single(_h.Windows.Popped).Title);
    }

    [Fact]
    [Trait("AC", "tray-menu.notice-options")]
    public async Task NamesOnly_LeavesOutTheQuestion_AndIsKept_UnlikeThePause()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.Notices.NamesOnly = true;
        _h.Notices.IsPaused = true;
        _h.Notices.IsPaused = false;

        _h.App.AskQuestion(_h.App.Agent(A, "a"));
        _h.Settle();

        var notice = Assert.Single(_h.Windows.Popped);
        Assert.Equal("Title a", notice.Title);
        Assert.DoesNotContain("要叫什麼？", notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("名稱", notice.Text, StringComparison.Ordinal);

        _h.Notices.IsPaused = true;
        var next = _h.NewRun();
        Assert.Equal((true, false), (next.NamesOnly, next.IsPaused));
    }
}
