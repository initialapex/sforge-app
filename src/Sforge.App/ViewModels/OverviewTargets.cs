using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>Opens what a row of 總覽 stands for, on the page of the repository that handles it.</summary>
public sealed class OverviewTargets(MainViewModel shell, IssuesViewModel issues, IWorkspaceOpener workspaces, IChatsPage chats, IChatPanel panel) : IOverviewTargets
{
    public void Show(OverviewTarget target)
    {
        switch (target)
        {
            case WorkspaceTarget workspace:
                shell.ShowUnder("NavWorkspaces", () => workspaces.Open(workspace.WorkspaceId));
                break;
            case IssueTarget issue:
                issues.ShowIssue(issue.Number);
                shell.Show("NavIssues");
                break;
            case DetailTarget detail:
                shell.ShowUnder("NavWorkspaces", () => workspaces.Open(detail.WorkspaceId, detail.Tab));
                break;
            case FinishedTarget finished:
                shell.ShowUnder("NavWorkspaces", () => workspaces.OpenFinished(finished.TaskId));
                break;
            case ChatTarget chat:
                chats.Show(chat.SessionId);
                break;
            case WorkspaceChatTarget chat:
                if (!shell.IsChatPanelShown)
                {
                    shell.ShowUnder("NavWorkspaces", () => workspaces.Open(chat.WorkspaceId));
                }

                panel.Show(chat.WorkspaceId);
                break;
            case SessionChatTarget chat:
                panel.ShowSession(chat.SessionId);
                break;
        }
    }
}
