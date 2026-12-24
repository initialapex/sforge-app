using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The numbers of the rail and the cards count the rows that wait, and the app stays on the page it opened on.</summary>
public sealed class OneListCountsTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    // Three rows of A wait: two workspaces (one with three matters) and a chat. A new task that only answered does not (new-task-text).
    private void FillA()
    {
        _h.Put(A, new Shop("a-decide") { Questions = 2 }, new Shop("a-merged", "pr") { Merged = true }, new Shop("a-idle"));
        _h.AskPermission(_h.Agent(A, "a-decide"));
        _h.AskPermission(_h.Chat(A, "A question"));
        _h.EndTurn(_h.Chat(A, "Add an option", newTask: true));
    }

    [Fact]
    [Trait("AC", "waiting.counts")]
    public async Task InAGroup_TheCards_TheOverviewNumber_AndTheWaitingRows_Agree()
    {
        await _h.OpenGroupAsync();
        FillA();
        _h.Put(B, new Shop("b-decide") { Questions = 1 }, new Shop("b-merged", "pr") { Merged = true });
        _h.Fail(_h.Chat(B, "Another question"));
        _h.Put(C, new Shop("c-idle"));

        Assert.Equal([3, 3, 0], _h.Overview.Repositories.Select(r => r.WaitingCount));
        Assert.Equal(["3 件等你", "3 件等你", "沒有事等你"], _h.Overview.Repositories.Select(r => r.StateText));
        Assert.Equal(6, _h.Overview.Workspaces.Count(r => r.IsWaiting));
        Assert.Equal((6, "6 件等你"), (_h.Overview.WaitingCount, _h.Overview.WaitingText));
        Assert.Equal(6, _h.Rail("NavOverview").Count);
        Assert.Equal(1, _h.Rail("NavChat").Count);
        Assert.False(_h.Rail("NavWorkspaces").HasCount);
    }

    [Fact]
    [Trait("AC", "waiting.counts")]
    public async Task InASingleRepository_TheWorkspacesAndTheChats_CountTheirOwnRows()
    {
        await _h.OpenSingleAsync();
        FillA();

        Assert.Equal(2, _h.Rail("NavWorkspaces").Count);
        Assert.Equal(1, _h.Rail("NavChat").Count);
        var waiting = _h.Workspaces.Groups.Single(g => g.Key == "waiting");
        Assert.Equal(2, waiting.Rows.Count + waiting.PendingRows.Count);
    }

    [Theory]
    [InlineData(false, "NavWorkspaces")]
    [InlineData(true, "NavOverview")]
    [Trait("AC", "waiting.no-inbox")]
    public async Task ThereIsNoInbox_AndWhatWaitsMovesNobody(bool group, string page)
    {
        await (group ? _h.OpenGroupAsync() : _h.OpenSingleAsync());
        Assert.Equal(page, _h.Shell.SelectedNavigationItem?.AutomationId);

        FillA();
        if (group)
        {
            _h.Put(B, new Shop("b-decide") { Questions = 1 });
            _h.Put(C);
        }

        Assert.DoesNotContain(_h.Shell.NavigationItems, i => i.AutomationId == "NavInbox");
        Assert.Equal(page, _h.Shell.SelectedNavigationItem?.AutomationId);
        Assert.Same(group ? _h.Overview : _h.Workspaces, _h.Shell.CurrentViewModel);
    }
}
