using System.IO;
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
    private readonly AgentModelSetting _setting;
    private readonly Localizer _localizer;
    private readonly INotificationService _notifications;

    public ModelMenuViewModel(AgentModelSetting setting, Localizer localizer, INotificationService notifications)
    {
        ArgumentNullException.ThrowIfNull(setting);
        ArgumentNullException.ThrowIfNull(localizer);
        _setting = setting;
        _localizer = localizer;
        _notifications = notifications;
        Options =
        [
            new(AgentModel.Default, "ModelMenuDefault", localizer.Get("model.default"), localizer.Get("model.defaultDetail")),
            new(AgentModel.Fable, "ModelMenuFable", "Fable", null),
            new(AgentModel.Opus, "ModelMenuOpus", "Opus", null),
            new(AgentModel.Sonnet, "ModelMenuSonnet", "Sonnet", null),
            new(AgentModel.Haiku, "ModelMenuHaiku", "Haiku", null),
        ];
        UpdateChecks();
    }

    /// <summary>"新 agent：Opus": the model the next agent starts with.</summary>
    public string ButtonText => _localizer.Format("model.button", NextModelText);

    /// <summary>Name and tooltip: "新開 agent 的模型：Opus".</summary>
    public string ButtonName => _localizer.Format("model.buttonName", NextModelText);

    public string HeaderText => _localizer.Get("model.header");

    /// <summary>"已啟動的 agent 和舊對話不變".</summary>
    public string ScopeText => _localizer.Get("model.scope");

    public IReadOnlyList<ModelOptionViewModel> Options { get; }

    /// <summary>Says that --claude-args sets the model of this run; null when it does not.</summary>
    public string? NoteText => _setting.LaunchModel is { } model ? _localizer.Format("model.noteArgs", model) : null;

    /// <summary>True while the menu is open.</summary>
    [ObservableProperty]
    private bool _isOpen;

    // What the next agent really starts with: the model of --claude-args as it was typed, else the saved choice.
    private string NextModelText => _setting.LaunchModel ?? TextOf(_setting.Saved);

    // The button shows the new model at once, so a pick needs no message; with a model in --claude-args the button
    // stays as it is, and the message says that the choice was saved.
    [RelayCommand]
    private void Pick(AgentModel model)
    {
        IsOpen = false;
        if (model == _setting.Saved)
        {
            return;
        }

        try
        {
            _setting.Save(model);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notifications.Show(_localizer.Format("model.saveFailed", NextModelText, ex.Message));
            return;
        }

        UpdateChecks();
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(ButtonName));
        if (_setting.LaunchModel is { } launchModel)
        {
            _notifications.Show(_localizer.Format("model.savedArgs", TextOf(model), launchModel));
        }
    }

    private string TextOf(AgentModel model) => Options.Single(option => option.Model == model).Text;

    private void UpdateChecks()
    {
        foreach (var option in Options)
        {
            option.IsChecked = option.Model == _setting.Saved;
        }
    }
}
