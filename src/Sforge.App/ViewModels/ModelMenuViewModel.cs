using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>One choice of the model menu.</summary>
public sealed partial class ModelOptionViewModel(AgentModel model, string automationId, string text, string? detail)
    : ObservableObject
{
    public AgentModel Model { get; } = model;

    /// <summary>ModelMenuDefault, ModelMenuFable, ModelMenuOpus, ModelMenuSonnet or ModelMenuHaiku.</summary>
    public string AutomationId { get; } = automationId;

    public string Text { get; } = text;

    /// <summary>"跟隨 Claude Code 設定" under the default; null for the others.</summary>
    public string? Detail { get; } = detail;

    /// <summary>True on the saved choice.</summary>
    [ObservableProperty]
    private bool _isChecked;
}

/// <summary>
/// The model button on the title bar and its menu: the model of the agents started from now on (gui-design). Agents
/// that run and conversations that resume keep theirs.
/// </summary>
public sealed partial class ModelMenuViewModel : ObservableObject
{
    public ModelMenuViewModel(AgentModelSetting setting, Localizer localizer, INotificationService notifications)
    {
    }

    /// <summary>"新 agent：Opus": the model the next agent starts with.</summary>
    public string ButtonText => throw new NotImplementedException();

    /// <summary>Name and tooltip: "新開 agent 的模型：Opus".</summary>
    public string ButtonName => throw new NotImplementedException();

    public string HeaderText => throw new NotImplementedException();

    /// <summary>"已啟動的 agent 和舊對話不變".</summary>
    public string ScopeText => throw new NotImplementedException();

    public IReadOnlyList<ModelOptionViewModel> Options => throw new NotImplementedException();

    /// <summary>Says that --claude-args sets the model of this run; null when it does not.</summary>
    public string? NoteText => throw new NotImplementedException();

    /// <summary>True while the menu is open.</summary>
    [ObservableProperty]
    private bool _isOpen;

    [RelayCommand]
    private void Pick(AgentModel model) => throw new NotImplementedException();
}
