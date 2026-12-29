using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The small panel at a quiet agent (quiet-agent decision): look at its conversation, ask the lead, or stop it, which is
/// asked for once more.
/// </summary>
/// <param name="show">Shows the conversation of an agent.</param>
/// <param name="asked">The lead got the message.</param>
public sealed partial class QuietPanelViewModel(AgentActions actions, Localizer localizer, INotificationService notifications, Action<string> show, Action asked) : ObservableObject
{
    private StageAgent? _agent;
    private string? _workspaceId;

    /// <summary>The agent it is about; null while it is closed.</summary>
    public string? AgentId => _agent?.Id;

    [ObservableProperty]
    private bool _isOpen;

    /// <summary>True for the question before the stop.</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>True while a message or a stop is on its way.</summary>
    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _nameText = string.Empty;

    [ObservableProperty]
    private string _taskText = string.Empty;

    /// <summary>"12 分鐘沒有新動作。…"</summary>
    [ObservableProperty]
    private string _quietText = string.Empty;

    /// <summary>Where one of a terminal is stopped; null for the others.</summary>
    [ObservableProperty]
    private string? _terminalText;

    [ObservableProperty]
    private string _confirmTitle = string.Empty;

    [ObservableProperty]
    private string _confirmText = string.Empty;

    /// <summary>Why the message was not sent, or the agent still runs; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    [ObservableProperty]
    private bool _canAsk;

    [ObservableProperty]
    private bool _canStop;

    public string ShowText { get; } = localizer.Get("stage.act.chat");

    public string AskText { get; } = localizer.Get("agentAct.askLead");

    public string StopText { get; } = localizer.Get("agentAct.stop");

    public string NoText { get; } = localizer.Get("agentAct.confirm.no");

    public string YesText { get; } = localizer.Get("agentAct.confirm.yes");

    internal void Open(StageAgent agent, StageSubject subject, DateTimeOffset now)
    {
        (_agent, _workspaceId) = (agent, subject.Workspace.Id);
        var hasLead = AgentActions.HasLead(subject.State, subject.Workspace) && subject.HasWorkspace;
        var isTerminals = agent.Kind == StageAgentKind.Terminal
            || (agent.Kind == StageAgentKind.Subagent && subject.Workspace.Sessions?.Any(s => s.Id == agent.ListedSessionId && s.Role is null or "lead") == true);
        NameText = agent.Name;
        TaskText = agent.Task;
        QuietText = localizer.Format("agentAct.quiet", (int)(now - (agent.LastActionAt ?? now)).TotalMinutes);
        TerminalText = isTerminals ? localizer.Get("agentAct.terminal") : null;
        CanAsk = hasLead && !isTerminals;
        CanStop = subject.HasWorkspace && (agent.Kind == StageAgentKind.Role || agent is { Kind: StageAgentKind.Subagent, ListedSessionId: null });
        ConfirmTitle = localizer.Format("agentAct.confirm", agent.Task.Length == 0 ? agent.Name + " " : localizer.Format("agentAct.agent", agent.Name, agent.Task));
        ConfirmText = localizer.Get("agentAct.confirm.keeps") + localizer.Get(
            agent.Kind != StageAgentKind.Role ? "agentAct.confirm.agent" : hasLead ? "agentAct.confirm.lead" : "agentAct.confirm.terminal");
        ErrorText = null;
        IsConfirming = false;
        IsOpen = true;
    }

    [RelayCommand]
    internal void Close()
    {
        (_agent, _workspaceId) = (null, null);
        IsOpen = false;
    }

    [RelayCommand]
    private void ShowChat()
    {
        if (_agent is { Id: var id })
        {
            Close();
            show(id);
        }
    }

    [RelayCommand]
    private Task AskLeadAsync() => ActAsync(actions.AskLeadAsync, asked);

    [RelayCommand]
    private void BeginStop()
    {
        ErrorText = null;
        IsConfirming = true;
    }

    [RelayCommand]
    private Task StopAsync() => ActAsync(actions.StopAsync, null);

    // What went wrong is said here, or in a notice when the panel is gone meanwhile.
    private async Task ActAsync(Func<string, StageAgent, CancellationToken, Task<string?>> act, Action? done)
    {
        if (IsBusy || (_agent, _workspaceId) is not ({ } agent, { } workspace))
        {
            return;
        }

        IsBusy = true;
        ErrorText = null;
        string? error;
        try
        {
            error = await act(workspace, agent, CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }

        var isHere = IsOpen && AgentId == agent.Id;
        if (error is null)
        {
            if (isHere)
            {
                Close();
            }

            done?.Invoke();
        }
        else if (isHere)
        {
            ErrorText = error;
        }
        else
        {
            notifications.Show(error);
        }
    }
}
