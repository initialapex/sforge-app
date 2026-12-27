using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The screens after a workspace ended, whoever ended it: its page leaves with one notice, the chat panel keeps the
/// conversation, and a linked chat stays with an 已結束 chip.
/// </summary>
public sealed class EndedWorkspaceScreensTests : IDisposable
{
    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");

    private readonly ChatHarness _h = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly RightSide _right;
    private readonly FakeNotifications _notifications = new();
    private readonly FakeWorkspaceAbandoner _abandoner = new();
    private readonly FakeWorkspaceOpener _workspaces = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public EndedWorkspaceScreensTests() => _right = new RightSide(_navigation);

    public void Dispose()
    {
        _theme.Dispose();
        _h.Dispose();
    }

    // The page of A, beside the list.
    private WorkspaceDetailViewModel OpenPageOfA(bool isShown = true)
    {
        var page = new WorkspaceDetailViewModel(
            _h.Hub, new FakeWorkspaceDetailSource(), _navigation, new RecordingFolderOpener(), new FakeTerminalLauncher(), _localizer, _h.Time, _h.Panel,
            id => new WorkspaceAbandonDialogViewModel(id, _h.Hub, _abandoner, _h.Sessions, _navigation, _notifications, _localizer),
            _h.Conversations,
            _notifications,
            null, null, null, null, null,
            right: _right);
        page.Open(A);
        page.IsShown = isShown;
        _navigation.Requested.Clear();
        return page;
    }

    private void EndA() => _h.List(Ws(B, "設定視窗"));

    [Fact]
    [Trait("AC", "delete-sync.page-leaves")]
    public void WorkspaceEndsElsewhere_ThePageLeavesTheList_AndSaysSoOnce()
    {
        OpenPageOfA();
        _h.Hub.Apply(new ListFailed("locked", Now));
        Assert.Equal(RightSideKind.Content, _right.Kind);

        EndA();
        EndA();

        Assert.Equal(RightSideKind.None, _right.Kind);
        Assert.Equal(["量測匯出 已結束"], _notifications.Shown);
    }

    [Fact]
    [Trait("AC", "delete-sync.page-leaves")]
    public async Task AbandonedOnThePage_OnlyTheAbandonNoticeShows_AndADialogOfAnotherEndDoesNotStay()
    {
        var page = OpenPageOfA();
        page.AbandonCommand.Execute(null);
        _abandoner.AbandonGate = new TaskCompletionSource<string?>();
        var confirm = page.AbandonDialog!.ConfirmCommand.ExecuteAsync(null);
        EndA();
        _abandoner.AbandonGate.SetResult(null);
        await confirm;
        Assert.Equal(["已放棄 量測匯出"], _notifications.Shown);
        Assert.Equal([typeof(WorkspacesViewModel)], _navigation.Requested);

        // The dialog was only open when somebody else ended the workspace.
        _h.List(Ws(A, "量測匯出"), Ws(B, "設定視窗"));
        var again = OpenPageOfA();
        again.AbandonCommand.Execute(null);
        EndA();
        Assert.Null(again.AbandonDialog);
        Assert.Equal(["已放棄 量測匯出", "量測匯出 已結束"], _notifications.Shown);
    }

    [Fact]
    [Trait("AC", "delete-sync.page-leaves")]
    public void WhileAnotherPageShows_NothingMovesAndNothingIsSaid()
    {
        var shell = new MainViewModel(new FakeNavigationService(), _localizer, _h.Hub);
        var page = OpenPageOfA(isShown: false);
        shell.CurrentViewModel = new WorkspacesViewModel(
            _h.Hub, new FakeWorkspaceSource(), _localizer, _h.Time, page, _h.Panel, null, null, null, right: _right);
        Assert.True(page.IsShown);
        shell.CurrentViewModel = new object();
        Assert.False(page.IsShown);

        EndA();

        Assert.Empty(_navigation.Requested);
        Assert.Empty(_notifications.Shown);
    }

    [Fact]
    [Trait("AC", "delete-sync.panel-kept")]
    public void ThePageLeaves_ThePanelKeepsTheConversation_UntilAnotherWorkspaceOpens()
    {
        _h.Open(SA, A);
        _h.Say(SA, "to a");
        _h.Open(SB, B);
        _h.Say(SB, "to b");
        _h.Panel.Show(A);
        OpenPageOfA();

        EndA();

        Assert.Equal(RightSideKind.None, _right.Kind);
        Assert.Equal("to a", Assert.Single(_h.Entries).Text);
        Assert.Contains("已經結束", _h.Header.Notice, StringComparison.Ordinal);
        Assert.False(_h.Header.Composer!.IsEnabled);

        _h.Panel.Show(B);
        Assert.Equal("to b", Assert.Single(_h.Entries).Text);
        Assert.Equal((B, true), (_h.Header.WorkspaceId, _h.Header.Composer!.IsEnabled));
    }

    [Fact]
    [Trait("AC", "delete-sync.chat-ended-label")]
    public void ALinkedChatOfAnEndedWorkspace_Stays_AndItsChipSaysEndedAndOpensNothing()
    {
        // Another repository is open and not listed yet.
        const string repository = @"C:\work\second";
        _h.Hub.Apply(new RepositoryOpened(repository, Now));
        _h.Hub.Apply(new AgentSessionOpened(C1, A, "chat", Now) { IsChat = true, WorkingDirectory = repository });
        _h.Say(C1, "do it");
        var web = new FakeWebBridge();
        var chats = new ChatsViewModel(
            _h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), _localizer, _h.Time, _theme, _h.Links, _workspaces, _navigation);
        chats.Page!.Attach(web);
        web.Receive(new ReadyMessage());
        web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        var row = Assert.Single(chats.Rows);
        chats.Selected = row;
        Assert.Equal(("a", false), (row.WorkspaceChip, row.IsWorkspaceEnded));

        _h.List();

        Assert.Same(row, Assert.Single(chats.Rows));
        Assert.Equal(("已結束", true), (row.WorkspaceChip, row.IsWorkspaceEnded));
        Assert.Equal("已結束", HeaderOf(web).Page!.Workspace!.EndedText);
        chats.OpenWorkspaceCommand.Execute(row);
        web.Receive(new OpenWorkspaceMessage(A));
        Assert.Empty(_workspaces.Opened);
    }

    private static HeaderView HeaderOf(FakeWebBridge web) => web.Posted.Select(m => m switch
    {
        ConversationMessage c => c.Header,
        HeaderMessage h => h.Header,
        _ => null,
    }).Last(h => h is not null)!;
}
