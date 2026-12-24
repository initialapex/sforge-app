using Sforge.App.Core.Hub;
using Sforge.App.Core.Instance;
using Sforge.App.Core.Review;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The borders of the notice rules, the click that starts the app, and what a second start asks of the window.</summary>
public sealed class WaitingNoticesEdgeTests : IDisposable
{
    private readonly NoticeHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task ACardThatTheAgentsQuestionHid_IsNotToldAgain()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.App.Put(A, new Shop("a") { Questions = 1 });
        _h.Settle();
        var session = _h.App.Agent(A, "a");
        _h.App.AskQuestion(session);
        _h.Settle();
        Assert.Equal(2, _h.Windows.Popped.Count);

        _h.Answer("q", session);
        _h.Settle();

        Assert.Equal(2, _h.Windows.Popped.Count);
        Assert.Empty(_h.Windows.Current);
        Assert.Equal(1, _h.Count.Count);
    }

    [Fact]
    public async Task TheLastOfSeveral_KeepsAQuietNoticeOfItsOwn()
    {
        await _h.StartSingleAsync(new Shop("a"), new Shop("b"));
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Stop = ReviewStopKind.SpecFinal });
        _h.Settle();

        _h.App.Put(A, new Shop("a"), new Shop("b") { Stop = ReviewStopKind.SpecFinal });

        Assert.Single(_h.Windows.Popped);
        Assert.Equal("Title b", Assert.Single(_h.Windows.Current).Title);
    }

    [Fact]
    public async Task AWaitThatEndsWithinTheTwoSeconds_IsNotTold()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = _h.App.Agent(A, "a");
        _h.App.AskQuestion(session);

        _h.Answer("q", session);
        _h.Settle();

        Assert.Empty(_h.Windows.Popped);
    }

    [Fact]
    public async Task AClickedNotice_DoesNotComeBack()
    {
        await _h.StartSingleAsync(new Shop("a"), new Shop("b"), new Shop("c"));
        _h.App.Put(A, new Shop("a") { Questions = 1 }, new Shop("b") { Questions = 1 }, new Shop("c") { Questions = 1 });
        _h.Settle();
        await _h.Notices.OpenAsync(Assert.Single(_h.Windows.Popped).Argument);

        _h.App.Put(A, new Shop("a"), new Shop("b") { Questions = 1 }, new Shop("c") { Questions = 1 });

        Assert.Empty(_h.Windows.Current);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClickThatStartsTheApp_OpensTheWork_AndGoesToTheMatterOnceItIsRead(bool group)
    {
        string argument;
        using (var last = new NoticeHarness())
        {
            await (group ? last.StartGroupAsync([], [new Shop("b")]) : last.StartSingleAsync(new Shop("b")));
            last.App.Put(group ? B : A, new Shop("b") { Stop = ReviewStopKind.SpecFinal });
            last.Settle();
            argument = Assert.Single(last.Windows.Popped).Argument;
        }

        _h.Notices.Start();
        await _h.App.Window.StartAsync();

        var opened = _h.Notices.OpenAsync(argument);
        await WaitForAsync(() => _h.App.Window.IsWorkOpen && _h.App.Shell.CurrentViewModel is not null);
        Assert.NotSame(_h.App.Detail, _h.App.Shell.CurrentViewModel);
        _h.App.Put(group ? B : A, new Shop("b") { Stop = ReviewStopKind.SpecFinal });
        await opened.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(group, _h.App.Window.Group is not null);
        Assert.Same(_h.App.Detail, _h.App.Shell.CurrentViewModel);
        Assert.Equal(("b", DetailTab.Spec), (_h.App.Detail.WorkspaceId, _h.App.Detail.SelectedTab));
        Assert.Empty(_h.Messages.Messages);
    }

    [Fact]
    public async Task AQuestionOfAnInterruptedRun_IsNotCalledHandled()
    {
        string argument;
        using (var last = new NoticeHarness())
        {
            await last.StartSingleAsync(new Shop("a"));
            last.App.AskQuestion(last.App.Agent(A, "a"));
            last.Settle();
            argument = Assert.Single(last.Windows.Popped).Argument;
        }

        await _h.StartSingleAsync(new Shop("a"));
        await _h.Notices.OpenAsync(argument);

        Assert.Equal("a", _h.App.Detail.WorkspaceId);
        Assert.Equal(_h.App.Localizer.Get("notice.interrupted"), Assert.Single(_h.Messages.Messages));
    }

    [Fact]
    public async Task AGroupThatIsNotSaved_IsNotTakenAway()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.App.Put(A, new Shop("a") { Questions = 1 });
        _h.Settle();
        var editor = new GroupEditorViewModel(
            null, _h.App.Store, new RecentFolders(@"C:\data", _h.App.Files), new FakeFolderPicker(), _h.App.Files, _h.App.Localizer);
        _h.App.Window.Page = editor;
        Assert.False(_h.App.Window.HasUnsavedChanges);
        editor.Name = "tools";

        await _h.Notices.OpenAsync(Assert.Single(_h.Windows.Popped).Argument);
        await _h.App.Window.OpenRequestAsync(new LaunchRequest(B, null));

        Assert.Same(editor, _h.App.Window.Page);
        Assert.Equal(A, _h.App.Window.RepositoryPath);
        Assert.Equal(2, _h.WindowShown);
        Assert.Equal(_h.App.Localizer.Get("notice.unsaved"), Assert.Single(_h.Messages.Messages));
    }

    [Fact]
    public async Task TextThatIsNoArgument_OnlyShowsTheWindow()
    {
        await _h.StartSingleAsync(new Shop("a"));

        await _h.Notices.OpenAsync("open=a");
        await _h.Notices.OpenAsync("{}");

        Assert.Equal(2, _h.WindowShown);
        Assert.Same(_h.App.Workspaces, _h.App.Shell.CurrentViewModel);
    }

    [Fact]
    public async Task OnlyAClick_AsksForTheFocus()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var focused = 0;
        _h.App.Window.TitleFocusRequested += (_, _) => focused++;
        _h.App.Put(A, new Shop("a") { Questions = 1 });
        _h.Settle();
        Assert.Equal((0, 0), (focused, _h.WindowShown));

        await _h.Notices.OpenAsync(Assert.Single(_h.Windows.Popped).Argument);

        Assert.Equal((1, 1), (focused, _h.WindowShown));
    }

    [Fact]
    public async Task ASecondStart_OpensItsRepository_InTheOpenGroupWhenItIsOne()
    {
        await _h.StartGroupAsync([new Shop("a")], [new Shop("b")]);

        await _h.App.Window.OpenRequestAsync(new LaunchRequest(B, null));

        Assert.Equal((B, "g1"), (_h.App.Window.RepositoryPath, _h.App.Window.Group?.Id));

        await _h.App.Window.OpenRequestAsync(new LaunchRequest(null, null));

        Assert.Equal((B, "g1"), (_h.App.Window.RepositoryPath, _h.App.Window.Group?.Id));
        Assert.Equal(2, _h.WindowShown);
    }

    [Fact]
    public async Task ASecondStart_OpensAGroup_FromTheStartScreen()
    {
        await _h.App.Window.StartAsync();

        await _h.App.Window.OpenRequestAsync(new LaunchRequest(B, "g1"));

        Assert.Equal((B, "g1"), (_h.App.Window.RepositoryPath, _h.App.Window.Group?.Id));
    }

    [Fact]
    public async Task ANewerVersion_EndsTheApp_WithoutAskingAgain()
    {
        await _h.StartSingleAsync(new Shop("a"));
        var session = _h.App.Agent(A, "a");
        _h.App.AskQuestion(session);
        _h.Settle();
        Assert.Equal(1, _h.App.Window.AgentsWorking);
        var ended = 0;
        _h.App.Window.CloseConfirmed += (_, _) => ended++;

        // The fake claude takes no control requests: only the session's own end is waited for.
        await _h.App.Window.EndAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, ended);
        Assert.Null(_h.App.Window.CloseQuestion);
        Assert.Empty(_h.Windows.Current);
    }

    private static async Task WaitForAsync(Func<bool> isTrue)
    {
        for (var i = 0; i < 200 && !isTrue(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(isTrue());
    }
}
