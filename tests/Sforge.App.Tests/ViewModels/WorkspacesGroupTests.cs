using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The workspaces page while the group, its repositories or their reads change.</summary>
public sealed class WorkspacesGroupTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "workspaces.finished-group")]
    public async Task AnArchiveReadThatEndsAfterTheGroupClosed_IsDropped()
    {
        await _h.OpenGroupAsync();
        var archive = new FakeArchiveReader { ListGate = new() };
        var page = new WorkspacesViewModel(
            _h.Hub, new FakeWorkspaceSource(), _h.Localizer, _h.Time, null, null, archive, null, null, null, null, _h.Open, files: _h.Files);
        page.ShowFinished = true;
        Assert.True(page.IsLoading);

        _h.Open.Close();
        archive.ListGate.SetResult(CliResult<IReadOnlyList<ArchivedTask>>.Ok([Finished("20261220-late")], string.Empty));
        await Task.Yield();

        Assert.False(page.ShowFinished);
        Assert.Empty(page.FinishedGroups);
    }

    [Fact]
    [Trait("AC", "workspaces.finished-group")]
    public async Task ASwitchInsideTheGroup_KeepsTheFinishedListAndItsSearch()
    {
        _h.Archives.Tasks[A] = [Finished("20261220-one")];
        _h.Archives.Tasks[B] = [Finished("20261220-two")];
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        _h.Workspaces.ShowFinished = true;
        _h.Workspaces.SearchText = "two";

        await _h.Window.SwitchRepositoryAsync(B);

        Assert.Equal(B, _h.Hub.State.RepositoryPath);
        Assert.Equal((true, "two"), (_h.Workspaces.ShowFinished, _h.Workspaces.SearchText));
        Assert.Equal(["tools-20261220-two"], _h.Workspaces.FinishedGroups.SelectMany(g => g.Rows).Select(r => r.Key));
    }

    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public async Task AListThatFailsLater_KeepsItsRows_AndSaysHowOldTheyAre()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(C);
        _h.Put(B, new Shop("b-idle"));
        var read = _h.Hub.State.In(B)!;

        _h.Hub.Apply(new RepositoryRead(B, read.Workspaces, true, Now, "sforge list timed out", new Dictionary<string, WorkspaceDetail>(), [], Now));

        var section = Assert.Single(_h.Workspaces.Repositories, s => s.Key == "tools");
        Assert.Equal(["b-idle"], section.Groups.SelectMany(g => g.Rows).Select(r => r.Id));
        Assert.StartsWith("無法讀取工作區：sforge list timed out。下面是 ", section.ErrorText, StringComparison.Ordinal);
        Assert.Null(section.MessageText);
    }

    [Fact]
    [Trait("AC", "workspaces.repo-sections")]
    public async Task ToggleAll_CollapsesEverySectionWithRows_ThenExpandsThem()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("a-idle"));
        _h.Put(B, new Shop("b-idle"));
        _h.Put(C);

        _h.Workspaces.ToggleAllRepositoriesCommand.Execute(null);

        Assert.Equal([true, true, false], _h.Workspaces.Repositories.Select(s => s.IsCollapsed));
        Assert.Equal("全部展開", _h.Workspaces.ToggleAllText);

        _h.Workspaces.ToggleAllRepositoriesCommand.Execute(null);

        Assert.All(_h.Workspaces.Repositories, s => Assert.False(s.IsCollapsed));
    }

    [Fact]
    [Trait("AC", "new-task.repo-choice")]
    public async Task TheChosenRepository_GoesWithTheText_WhenTheAppSwitches()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        _h.Workspaces.NewTaskText = "Write the manual";
        _h.Workspaces.NewTaskRepository = _h.Workspaces.NewTaskRepositories[2];

        await _h.Window.SwitchRepositoryAsync(B);
        Assert.Equal((string.Empty, B), (_h.Workspaces.NewTaskText, _h.Workspaces.NewTaskRepository?.Path));

        await _h.Window.SwitchRepositoryAsync(A);
        Assert.Equal(("Write the manual", C), (_h.Workspaces.NewTaskText, _h.Workspaces.NewTaskRepository?.Path));
    }

    private static ArchivedTask Finished(string id) => new(id, "Finished " + id[9..], "feat", "merged", Now.AddHours(-2), Now.AddHours(-1), null, null, "feat/" + id);
}
