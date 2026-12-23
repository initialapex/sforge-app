using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Sforge.App.ViewModels;

/// <summary>What the line below the manual cards says about the lead.</summary>
public enum CheckHandoffState
{
    /// <summary>Cards are left to judge.</summary>
    Open,

    Sending,

    /// <summary>已通知 lead.</summary>
    Delivered,

    /// <summary>The message could not be sent: 再通知一次.</summary>
    NotDelivered,

    /// <summary>The app has no session of the workspace: a button says that it starts an agent.</summary>
    NoSession,

    /// <summary>The lead runs in a terminal: a sentence to copy, no start button (terminal-lead decision).</summary>
    Terminal,
}

/// <summary>The manual cases of one workspace and what the lead was told; one instance serves every screen that shows them.</summary>
public sealed class ManualChecksViewModel : ObservableObject
{
    internal ManualChecksViewModel(string workspaceId) => WorkspaceId = workspaceId;

    public string WorkspaceId { get; }

    /// <summary>The manual cases in req order.</summary>
    public IReadOnlyList<ManualCheckCardViewModel> Cards => throw new NotImplementedException();

    public CheckHandoffState HandoffState => throw new NotImplementedException();

    public string HandoffText => throw new NotImplementedException();

    /// <summary>The sentence to copy for a lead in a terminal; null otherwise.</summary>
    public string? HandoffMessage => throw new NotImplementedException();

    public IAsyncRelayCommand RetryHandoffCommand => throw new NotImplementedException();

    public IAsyncRelayCommand StartAgentCommand => throw new NotImplementedException();

    public IRelayCommand CopyHandoffCommand => throw new NotImplementedException();

    /// <summary>The cards came into sight: each one stays on the version HEAD has now (pinned-version decision).</summary>
    public void Enter() => throw new NotImplementedException();

    /// <summary>The cards went out of sight: a pending 通過 is written now (leave-scope decision).</summary>
    public Task LeaveAsync() => throw new NotImplementedException();
}
