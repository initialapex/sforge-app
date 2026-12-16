using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>One choice of the language menu.</summary>
public sealed partial class LanguageOptionViewModel(LocaleChoice choice, string automationId, string text, string? detail)
    : ObservableObject
{
    public LocaleChoice Choice { get; } = choice;

    /// <summary>LanguageMenuSystem, LanguageMenuZhTw or LanguageMenuEn.</summary>
    public string AutomationId { get; } = automationId;

    /// <summary>跟隨 Windows (translated), 繁體中文 or English (each in itself).</summary>
    public string Text { get; } = text;

    /// <summary>"目前是 {Windows language}" under follow Windows; null for the others.</summary>
    public string? Detail { get; } = detail;

    /// <summary>True on the saved choice.</summary>
    [ObservableProperty]
    private bool _isChecked;
}

/// <summary>
/// The language button on the title bar and its menu: the button tells the language of this run, the menu the saved
/// choice. A pick is saved at once and applies at the next launch (locale-setting).
/// </summary>
public sealed partial class LanguageMenuViewModel : ObservableObject
{
    public LanguageMenuViewModel(LanguageState state, Localizer localizer, AppSettings settings, INotificationService notifications)
    {
        throw new NotImplementedException();
    }

    /// <summary>Raised by the Snackbar's "restart now".</summary>
    public event EventHandler? RestartRequested;

    /// <summary>中文 or EN: the language of this run.</summary>
    public string ButtonText => throw new NotImplementedException();

    /// <summary>Name and tooltip: "介面語言：繁體中文" / "UI language: English".</summary>
    public string ButtonName => throw new NotImplementedException();

    public string HeaderText => throw new NotImplementedException();

    public IReadOnlyList<LanguageOptionViewModel> Options => throw new NotImplementedException();

    /// <summary>The pending or --locale note under the choices; null when there is none.</summary>
    public string? NoteText => throw new NotImplementedException();

    /// <summary>True while the menu is open.</summary>
    [ObservableProperty]
    private bool _isOpen;

    [RelayCommand]
    private void Pick(LocaleChoice choice) => throw new NotImplementedException();

    private void OnRestartRequested() => RestartRequested?.Invoke(this, EventArgs.Empty);
}
