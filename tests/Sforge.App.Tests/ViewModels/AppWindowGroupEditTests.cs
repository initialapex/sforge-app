using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The window after the open group was changed or deleted.</summary>
public sealed class AppWindowGroupEditTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private const string C = GroupHarness.C;
    private const string New = @"C:\work\new";

    private readonly GroupHarness _h = new();

    public void Dispose() => _h.Dispose();

    private async Task<AppWindowViewModel> OpenedAsync()
    {
        var window = _h.Window();
        await window.OpenGroupAsync(GroupHarness.Group);
        return window;
    }

    private static GroupEditorViewModel Edit(AppWindowViewModel window)
    {
        window.RepoMenu!.EditGroupCommand.Execute(null);
        return Assert.IsType<GroupEditorViewModel>(window.Page);
    }

    private void Pick(string repository, string id)
    {
        _h.Read(repository, [GroupHarness.Ws(repository, id)], [GroupHarness.Asks(id, 1)]);
        _h.Hub.Apply(new DraftAnswerSet(id, "q1", new CardAnswer(0, null), GroupHarness.Now) { Repository = repository });
    }

    [Theory]
    [InlineData(false, B)]
    [InlineData(true, New)]
    public async Task RemovingTheCurrentRepository_KeepsThePicksOfThoseThatStay(bool isReplaced, string expected)
    {
        var window = await OpenedAsync();
        Pick(B, "b1");
        Pick(C, "c1");
        if (isReplaced)
        {
            _h.Files.Directories.Add(New);
            _h.Store.Save(GroupHarness.Group with { Folders = [New, A, B, C] });
            await window.OpenGroupAsync(GroupHarness.Group with { Folders = [New, A, B, C] }, A);
            Pick(B, "b1");
            Pick(C, "c1");
        }

        var editor = Edit(window);
        editor.Repositories.Single(r => r.Path == A).RemoveCommand.Execute(null);
        editor.SaveCommand.Execute(null);

        Assert.Equal((expected, true, "g1"), (window.RepositoryPath, window.IsShellVisible, window.Group?.Id));
        Assert.Null(_h.Hub.State.In(A));
        Assert.Single(_h.Hub.State.In(B)!.Drafts["b1"].Answers);
        Assert.Single(_h.Hub.State.In(C)!.Drafts["c1"].Answers);
        Assert.Equal(
            window.Group!.Folders.Where(f => f != expected).Order(),
            _h.Feeds.Where(f => !f.Value.Disposed).Select(f => f.Key).Order());
        Assert.Equal("NavOverview", _h.Shell.SelectedNavigationItem?.AutomationId);
    }

    [Fact]
    public async Task AfterTheGroupIsDeleted_TheEnvironmentPageIsThatOfASingleRepository()
    {
        var window = await OpenedAsync();
        var editor = Edit(window);
        editor.DeleteCommand.Execute(null);
        editor.ConfirmDeleteCommand.Execute(null);

        window.ShowEnvironmentCommand.Execute(null);
        var check = Assert.IsType<EnvironmentCheckViewModel>(window.Page);
        Assert.Equal(_h.Localizer.Get("check.back"), check.BackText);

        check.EnterCommand.Execute(null);
        Assert.Equal((A, true), (window.RepositoryPath, window.IsShellVisible));
        Assert.NotEqual(typeof(OverviewViewModel), _h.Navigation.Requested[^1]);

        window.ShowEnvironmentCommand.Execute(null);
        ((EnvironmentCheckViewModel)window.Page!).BackCommand.Execute(null);
        Assert.IsType<StartViewModel>(window.Page);
    }
}
