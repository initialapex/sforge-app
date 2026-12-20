using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the real window does around the overview while the hub changes.</summary>
public sealed class OverviewLiveTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private const string C = GroupHarness.C;

    private readonly GroupHarness _h = new();

    public void Dispose() => _h.Dispose();

    // A TabControl without a selection selects the first item that is inserted: after a start with --group that is
    // 總覽, at the hub's change and so before the group says that it opened.
    [Fact]
    public async Task TheIssuesLoad_WhenThePageShowsBeforeTheGroupSaysItOpened()
    {
        _h.Issues.Set(B, (7, "From b", GroupHarness.Now));
        var isShown = false;
        _h.Hub.Changed += (_, e) =>
        {
            if (!isShown && e.State.Others.Count > 0)
            {
                isShown = true;
                _ = _h.Overview.ShowAsync();
            }
        };

        await _h.Window().OpenGroupAsync(GroupHarness.Group);

        Assert.True(isShown);
        Assert.Null(_h.Overview.IssuesLoadingText);
        Assert.Equal("From b", Assert.Single(_h.Overview.Issues).Title);
        Assert.Equal([A, B, C], _h.Issues.Read.Order());
    }

    [Fact]
    public async Task NothingWaits_IsSaidOnlyOnceEveryRepositoryWasRead()
    {
        await _h.Window().OpenGroupAsync(GroupHarness.Group);

        _h.Hub.Apply(new WorkspacesListed([], GroupHarness.Now));
        _h.Read(B, []);
        Assert.Null(_h.Overview.WaitingEmptyText);
        Assert.Equal(_h.Localizer.Format("overview.loading", 1), _h.Overview.WaitingLoadingText);

        _h.Read(C, []);
        Assert.NotNull(_h.Overview.WaitingEmptyText);
        Assert.Null(_h.Overview.WaitingLoadingText);
    }

    // New items in an open menu take the focused one away, which closes the menu.
    [Fact]
    public async Task TheRepositoryMenuKeepsItsItems_WhenACountChanges()
    {
        var window = _h.Window();
        await window.OpenGroupAsync(GroupHarness.Group);
        var menu = window.RepoMenu!;
        var before = menu.Repositories;
        var items = before.ToList();
        var changed = new List<string?>();
        items[1].PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _h.Read(B, [GroupHarness.Ws(B, "b1")], [GroupHarness.Asks("b1", 1)]);

        Assert.Same(menu, window.RepoMenu);
        Assert.Same(before, menu.Repositories);
        Assert.Equal(items, menu.Repositories);
        Assert.Equal(1, items[1].WaitingCount);
        Assert.StartsWith("b, ", items[1].AccessibleName);
        Assert.Contains(nameof(RepoMenuRepository.WaitingCount), changed);
        Assert.Contains(nameof(RepoMenuRepository.AccessibleName), changed);
    }
}
