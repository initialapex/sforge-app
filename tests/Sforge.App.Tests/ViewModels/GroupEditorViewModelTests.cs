using Sforge.App.Core.Groups;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public sealed class GroupEditorViewModelTests
{
    private const string Data = @"C:\data";
    private const string App = @"C:\work\app";
    private const string Cli = @"C:\work\cli";
    private const string Plugin = @"C:\work\plugin";

    private readonly FakeFileSystem _files = new();
    private readonly FakeFolderPicker _picker = new();
    private readonly GroupStore _store;
    private readonly RecentFolders _recent;
    private readonly List<RepositoryGroup> _saved = [];
    private int _closed;

    public GroupEditorViewModelTests()
    {
        _store = new GroupStore(Data, _files);
        _recent = new RecentFolders(Data, _files);
        foreach (var folder in (string[])[Plugin, Cli, App])
        {
            Repository(folder);
            _recent.Add(folder);
        }
    }

    private void Repository(string folder)
    {
        _files.Directories.Add(folder);
        _files.Directories.Add(folder + @"\.git");
    }

    private GroupEditorViewModel Create(RepositoryGroup? group = null)
    {
        var editor = new GroupEditorViewModel(group, _store, _recent, _picker, _files, new Localizer(AppLocale.TraditionalChinese));
        editor.Saved += (_, saved) => _saved.Add(saved);
        editor.Closed += (_, _) => _closed++;
        return editor;
    }

    private static void Add(GroupEditorViewModel editor, string path) => editor.Recent.Single(r => r.Path == path).AddCommand.Execute(null);

    private static string[] Paths(GroupEditorViewModel editor) => [.. editor.Repositories.Select(r => r.Path)];

    [Fact]
    [Trait("AC", "groups.edit")]
    public void ANewGroup_IsSavedWithItsRepositoriesInOrder()
    {
        var editor = Create();
        Assert.True(editor.IsNew);
        Assert.Equal([App, Cli, Plugin], editor.Recent.Select(r => r.Path));
        Assert.True(editor.AgentsRead);

        Add(editor, App);
        Add(editor, Cli);
        Assert.Equal([Plugin], editor.Recent.Select(r => r.Path));
        Assert.Equal(["app", "cli"], editor.Repositories.Select(r => r.Name));
        editor.Name = "  sforge ";
        editor.SaveCommand.Execute(null);

        var saved = Assert.Single(_saved);
        Assert.Equal(("sforge", true), (saved.Name, saved.AgentsRead));
        Assert.Equal([App, Cli], saved.Folders);
        Assert.NotEmpty(saved.Id);
        Assert.Equal(saved.Id, Assert.Single(_store.Load()).Id);
    }

    [Fact]
    [Trait("AC", "groups.edit")]
    public void AnIncompleteGroup_IsNotSaved_AndTheFieldsSayWhy()
    {
        var editor = Create();
        Add(editor, App);

        editor.SaveCommand.Execute(null);

        Assert.Equal("輸入專案組的名稱。", editor.NameError);
        Assert.Equal("專案組至少要 2 個 repo，再加入 1 個。", editor.RepositoriesError);
        Assert.Empty(_saved);
        Assert.Empty(_store.Load());

        editor.Name = "sforge";
        Add(editor, Cli);
        Assert.Null(editor.NameError);
        Assert.Null(editor.RepositoriesError);
    }

    [Fact]
    [Trait("AC", "groups.edit")]
    public void ANameOfAnotherGroup_IsRefused_ItsOwnIsNot()
    {
        _store.Save(new RepositoryGroup("g1", "sforge", [App, Cli]));
        _store.Save(new RepositoryGroup("g2", "meter", [App, Plugin]));
        var editor = Create(_store.Load()[1]);
        Assert.False(editor.IsNew);

        editor.Name = "SFORGE";
        editor.SaveCommand.Execute(null);
        Assert.Equal("已經有叫「SFORGE」的專案組，換一個名稱。", editor.NameError);

        editor.Name = "meter";
        editor.SaveCommand.Execute(null);
        Assert.Equal("g2", Assert.Single(_saved).Id);
    }

    [Fact]
    [Trait("AC", "groups.edit")]
    public void FoldersFromThePickerOrADrop_AreAddedOnce_AndOnlyRepositories()
    {
        _files.Directories.Add(@"C:\work\plain");
        var editor = Create();

        _picker.Answer = Cli;
        editor.PickCommand.Execute(null);
        editor.Drop([App, Cli.ToUpperInvariant(), App]);
        Assert.Equal([Cli, App], Paths(editor));
        Assert.Null(editor.PickError);

        _picker.Answer = @"C:\work\plain";
        editor.PickCommand.Execute(null);
        Assert.Equal("「plain」不是 git repo，沒有加入。", editor.PickError);
        Assert.Equal([Cli, App], Paths(editor));

        _picker.Answer = null;
        editor.PickCommand.Execute(null);
        Assert.Equal([Cli, App], Paths(editor));
    }

    [Fact]
    [Trait("AC", "groups.edit")]
    public void TheList_CanBeReorderedAndShortened_AndAMissingFolderLocatedAgain()
    {
        _store.Save(new RepositoryGroup("g1", "sforge", [App, @"C:\old\cli", Plugin], AgentsRead: false) { Last = Plugin });
        var editor = Create(_store.Load()[0]);
        Assert.False(editor.AgentsRead);
        Assert.Equal([false, true, false], editor.Repositories.Select(r => r.IsMissing));
        Assert.False(editor.Repositories[0].UpCommand.CanExecute(null));
        Assert.False(editor.Repositories[2].DownCommand.CanExecute(null));

        editor.Repositories[2].UpCommand.Execute(null);
        Assert.Equal([App, Plugin, @"C:\old\cli"], Paths(editor));
        editor.Repositories[0].DownCommand.Execute(null);
        Assert.Equal([Plugin, App, @"C:\old\cli"], Paths(editor));
        _picker.Answer = Cli;
        editor.Repositories[2].LocateCommand.Execute(null);
        Assert.Equal([Plugin, App, Cli], Paths(editor));
        Assert.All(editor.Repositories, r => Assert.False(r.IsMissing));
        editor.Repositories[1].RemoveCommand.Execute(null);
        Assert.Contains(App, editor.Recent.Select(r => r.Path));
        editor.SaveCommand.Execute(null);

        Assert.Equal([Plugin, Cli], _store.Load()[0].Folders);
        Assert.Equal(Plugin, _store.Load()[0].Last);
    }

    [Fact]
    [Trait("AC", "groups.edit")]
    public void Cancel_ChangesNothing_AndDeleteAsksFirst()
    {
        _store.Save(new RepositoryGroup("g1", "sforge", [App, Cli]));
        var editor = Create(_store.Load()[0]);
        editor.Name = "other";
        editor.CancelCommand.Execute(null);
        Assert.Equal(1, _closed);
        Assert.Equal("sforge", _store.Load()[0].Name);

        editor = Create(_store.Load()[0]);
        editor.DeleteCommand.Execute(null);
        Assert.Equal("刪除「sforge」？只刪除這份清單，repo 和資料夾都會留著。", editor.DeleteQuestion);
        editor.CancelDeleteCommand.Execute(null);
        Assert.Null(editor.DeleteQuestion);
        Assert.Single(_store.Load());

        editor.DeleteCommand.Execute(null);
        editor.ConfirmDeleteCommand.Execute(null);
        Assert.Empty(_store.Load());
        Assert.Equal(2, _closed);
        Assert.Empty(_saved);
    }
}
