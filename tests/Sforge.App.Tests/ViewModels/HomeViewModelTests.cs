using System.IO;
using Sforge.App.Core.Bridge;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.SwitchHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The start page while a start runs, after it, and when the app opens something else.</summary>
public sealed class HomeViewModelTests : IDisposable
{
    private readonly SwitchHarness _h = new();

    public void Dispose() => _h.Dispose();

    // A claude that went away before it took the first message: nobody knows more.
    private const string NotStarted = "沒有開始：agent 沒有啟動。文字還在，處理後再按一次「開始」。";

    private void End(bool fails)
    {
        if (fails)
        {
            _h.SendGate!.SetException(new IOException("the pipe is closed"));
        }
        else
        {
            _h.SendGate!.SetResult();
        }
    }

    private HomeViewModel Create() => new(_h.Hub, _h.Localizer, _h.Sessions, new FakeClaudeAvailability(true));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "home.start")]
    public async Task WhileItStarts_TheBoxIsLocked_AndTheButtonSaysSo(bool fails)
    {
        _h.SendGate = new TaskCompletionSource();
        var page = Create();
        page.NewTaskText = "Add a guard";
        var focused = 0;
        page.BoxFocusRequested += (_, _) => focused++;

        var running = page.StartNewTaskCommand.ExecuteAsync(null);

        Assert.Equal((false, "正在開始…", false), (page.IsBoxEnabled, page.NewTaskStartLabel, page.StartNewTaskCommand.CanExecute(null)));
        Assert.Equal("Add a guard", page.NewTaskText);

        End(fails);
        await running;

        Assert.Equal((true, "開始", fails), (page.IsBoxEnabled, page.NewTaskStartLabel, page.StartNewTaskCommand.CanExecute(null)));
        Assert.Equal(fails ? 1 : 0, focused);
        Assert.Equal(fails, page.NewTaskErrorText == NotStarted);
    }

    [Fact]
    [Trait("AC", "home.start")]
    public async Task AfterAStart_TheKeyboardIsInTheMessageBoxOfItsChat()
    {
        var page = Create();
        page.OpenRequested += (_, target) => new OpenTargets(new FakeWorkspaceOpener(), _h.Panel).Show(target);
        var asked = 0;
        _h.Panel.KeyboardRequested += (_, _) => asked++;
        page.NewTaskText = "Add a guard";

        await page.StartNewTaskCommand.ExecuteAsync(null);

        Assert.Equal((1, _h.Claudes[0].SessionId), (asked, _h.Right.Address?.SessionId));
        Assert.Equal(new FocusMessage(ChatFocus.Composer), _h.Page.Posted[^1]);

        // Any other way to a chat leaves the keyboard where it is.
        _h.Panel.ShowSession(_h.Claudes[0].SessionId);
        Assert.Equal(1, asked);
    }

    [Fact]
    [Trait("AC", "home.start-failed")]
    public async Task TheReasonOfAFailure_StaysWithItsText_InItsRepository()
    {
        _h.StartError = new InvalidOperationException("no claude");
        var page = Create();
        page.NewTaskText = "for a";
        await page.StartNewTaskCommand.ExecuteAsync(null);
        var error = page.NewTaskErrorText;
        Assert.NotNull(error);

        _h.Switch(B);
        Assert.Null(page.NewTaskErrorText);

        _h.Switch(A);
        Assert.Equal(("for a", error), (page.NewTaskText, page.NewTaskErrorText));
    }

    [Fact]
    [Trait("AC", "home.start-failed")]
    public async Task AFailureAfterTheSwitch_IsSaidInItsOwnRepository()
    {
        _h.SendGate = new TaskCompletionSource();
        var page = Create();
        page.NewTaskText = "for a";
        var running = page.StartNewTaskCommand.ExecuteAsync(null);
        _h.Switch(B);

        End(fails: true);
        await running;

        Assert.Null(page.NewTaskErrorText);
        _h.Switch(A);
        Assert.Equal(NotStarted, page.NewTaskErrorText);
    }

    [Theory]
    [InlineData("NavChat")]
    [InlineData("NavWorkspaces")]
    [Trait("AC", "home.landing")]
    public async Task AnotherOpening_LandsOnTheStartPage_WhicheverPageShowed(string page)
    {
        using var h = new OneListHarness();
        await h.OpenGroupAsync();
        h.Shell.Show(page);

        await h.OpenSingleAsync();
        Assert.Same(h.Home, h.Shell.CurrentViewModel);

        h.Shell.Show(page);
        await h.OpenGroupAsync();
        Assert.Same(h.Home, h.Shell.CurrentViewModel);
    }
}
