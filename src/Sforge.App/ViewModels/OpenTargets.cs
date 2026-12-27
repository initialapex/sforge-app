using Sforge.App.Core.Bridge;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>What a click opens, after the app switched to <see cref="Repository"/>.</summary>
public abstract record OpenTarget(string Repository);

/// <summary>The repository only; the page stays.</summary>
public sealed record RepositoryTarget(string Repository) : OpenTarget(Repository);

/// <summary>The workspace's content beside the list.</summary>
public sealed record WorkspaceTarget(string Repository, string WorkspaceId) : OpenTarget(Repository);

/// <summary>The workspace's content at the tab where its most urgent matter is handled (row-target).</summary>
public sealed record DetailTarget(string Repository, string WorkspaceId, DetailTab Tab) : OpenTarget(Repository);

/// <summary>The finished workshop, read-only.</summary>
public sealed record FinishedTarget(string Repository, string TaskId) : OpenTarget(Repository);

/// <summary>The conversation of a chat without a workspace, or of a new task, beside the list.</summary>
public sealed record ChatTarget(string Repository, Guid SessionId, ChatFocus Focus = ChatFocus.None) : OpenTarget(Repository);

/// <summary>The workspace's conversation beside the list (對話 of a row).</summary>
public sealed record WorkspaceChatTarget(string Repository, string WorkspaceId) : OpenTarget(Repository);

/// <summary>Shows a target on the page that handles it; the window calls it once the target's repository is the current one.</summary>
public interface IOpenTargets
{
    void Show(OpenTarget target);
}

/// <summary>Opens what a row stands for beside the workspace list.</summary>
public sealed class OpenTargets(IWorkspaceOpener workspaces, IChatPanel chat) : IOpenTargets
{
    public void Show(OpenTarget target)
    {
        switch (target)
        {
            case WorkspaceTarget workspace:
                workspaces.Open(workspace.WorkspaceId);
                break;
            case DetailTarget detail:
                workspaces.Open(detail.WorkspaceId, detail.Tab);
                break;
            case FinishedTarget finished:
                workspaces.OpenFinished(finished.TaskId);
                break;
            case ChatTarget session:
                chat.ShowSession(session.SessionId, session.Focus);
                break;
            case WorkspaceChatTarget workspace:
                chat.Show(workspace.WorkspaceId);
                break;
        }
    }
}
