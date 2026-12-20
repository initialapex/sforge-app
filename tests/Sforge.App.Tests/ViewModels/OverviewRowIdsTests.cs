using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Every row of 總覽 has a name of its own, and a list that gets the same name twice still shows both rows.</summary>
public sealed class OverviewRowIdsTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;

    private readonly GroupHarness _h = new();

    public OverviewRowIdsTests()
    {
        _h.Open.Open(GroupHarness.Group);
        _h.Open.Enter(A);
        _h.Hub.Apply(new RepositoryOpened(A, GroupHarness.Now));
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task RowsOfOneWorkspaceOrIssueId_HaveDifferentNames()
    {
        // A worktree that was copied by hand lists its id twice; another one has the name the second row would get.
        _h.Read(B, [GroupHarness.Ws(B, "w"), GroupHarness.Ws(B, "w"), GroupHarness.Ws(B, "w-2")]);
        _h.Issues.Set(B, (7, "T", GroupHarness.Now), (7, "T", GroupHarness.Now));
        await _h.Overview.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(3, _h.Overview.Workspaces.Count);
        Assert.Equal(3, _h.Overview.Workspaces.Select(w => w.AutomationId).Distinct().Count());
        Assert.Equal("OverviewWorkspace-b-w", _h.Overview.Workspaces[0].AutomationId);
        Assert.Equal(["OverviewIssue-b-7", "OverviewIssue-b-7-2"], _h.Overview.Issues.Select(i => i.AutomationId));
    }

    [Fact]
    public void ARowList_ShowsBothRowsOfOneName()
    {
        Exception? failure = null;
        var counts = new List<int>();
        var thread = new Thread(() =>
        {
            try
            {
                var list = new RowList { Rows = [new Row("x"), new Row("x")] };
                counts.Add(list.Items.Count);
                list.Rows = [new Row("x"), new Row("y"), new Row("x")];
                counts.Add(list.Items.Count);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.Equal([2, 3], counts);
    }

    private sealed record Row(string AutomationId) : IOverviewRow
    {
        public string AccessibleName => AutomationId;

        public IRelayCommand OpenCommand { get; } = new RelayCommand(() => { });
    }
}
