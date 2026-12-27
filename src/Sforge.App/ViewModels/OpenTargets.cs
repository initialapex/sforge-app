using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>What a click opens, after the app switched to <see cref="Repository"/>.</summary>
public abstract record OpenTarget(string Repository);

/// <summary>The repository only; the page stays.</summary>
public sealed record RepositoryTarget(string Repository) : OpenTarget(Repository);

/// <summary>The workspace's detail page.</summary>
public sealed record WorkspaceTarget(string Repository, string WorkspaceId) : OpenTarget(Repository);

/// <summary>The workspace's detail page at the tab where its most urgent matter is handled (row-target).</summary>
public sealed record DetailTarget(string Repository, string WorkspaceId, DetailTab Tab) : OpenTarget(Repository);

/// <summary>The finished workshop, read-only.</summary>
public sealed record FinishedTarget(string Repository, string TaskId) : OpenTarget(Repository);

/// <summary>The 對話 page with the session selected (row-target).</summary>
public sealed record ChatTarget(string Repository, Guid SessionId) : OpenTarget(Repository);

/// <summary>The workspace's conversation in the chat panel (對話 of a row, and its last line); a page without the panel gives way to the workspace's.</summary>
public sealed record WorkspaceChatTarget(string Repository, string WorkspaceId) : OpenTarget(Repository);

/// <summary>The conversation of a session in the chat panel (對話 of a new task's row); the page stays.</summary>
public sealed record SessionChatTarget(string Repository, Guid SessionId) : OpenTarget(Repository);

/// <summary>The issue on the Issues page, selected.</summary>
public sealed record IssueTarget(string Repository, int Number) : OpenTarget(Repository);

/// <summary>Shows a target on the page that handles it; the window calls it once the target's repository is the current one.</summary>
public interface IOpenTargets
{
    void Show(OpenTarget target);
}

/// <summary>Opens what a row stands for, on the page of the repository that handles it.</summary>
public sealed class OpenTargets(MainViewModel shell, IssuesViewModel issues, IWorkspaceOpener workspaces, IChatsPage chats, IChatPanel panel) : IOpenTargets
{
    public void Show(OpenTarget target)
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
