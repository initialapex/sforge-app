using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>Opens what a row of 總覽 stands for, on the page of the repository that handles it.</summary>
public sealed class OverviewTargets(MainViewModel shell, IssuesViewModel issues, IWorkspaceOpener workspaces, IChatsPage chats, IChatPanel panel, InboxViewModel? inbox = null) : IOverviewTargets
{
    public void Show(OverviewTarget target)
    {
        switch (target)
        {
            case InboxTarget item:
                shell.Show("NavInbox");
                inbox?.ShowItem(item.Section, item.WorkspaceId, item.SessionId);
                break;
            case WorkspaceTarget workspace:
                shell.ShowUnder("NavWorkspaces", () => workspaces.Open(workspace.WorkspaceId));
                break;
            case IssueTarget issue:
                issues.ShowIssue(issue.Number);
                shell.Show("NavIssues");
                break;
            case DetailTarget or FinishedTarget or ChatTarget or WorkspaceChatTarget:
                throw new NotImplementedException($"{chats} {panel}");
        }
    }
}
