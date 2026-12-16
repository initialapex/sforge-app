using System.IO;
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
    private static readonly TimeSpan RestartOfferDuration = TimeSpan.FromSeconds(10);

    private readonly LanguageState _state;
    private readonly Localizer _localizer;
    private readonly AppSettings _settings;
    private readonly INotificationService _notifications;

    // The choice this run started with, and the one saved now.
    private readonly LocaleChoice _startChoice;
    private LocaleChoice _saved;

    public LanguageMenuViewModel(LanguageState state, Localizer localizer, AppSettings settings, INotificationService notifications)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(settings);
        _state = state;
        _localizer = localizer;
        _settings = settings;
        _notifications = notifications;
        _startChoice = _saved = settings.LoadLocale();
        Options =
        [
            new(LocaleChoice.System, "LanguageMenuSystem", localizer.Get("language.system"),
                localizer.Format("language.systemNow", NameOf(state.Windows))),
            new(LocaleChoice.TraditionalChinese, "LanguageMenuZhTw", NameOf(AppLocale.TraditionalChinese), null),
            new(LocaleChoice.English, "LanguageMenuEn", NameOf(AppLocale.English), null),
        ];
        UpdateChecks();
    }

    /// <summary>Raised by the Snackbar's "restart now".</summary>
    public event EventHandler? RestartRequested;

    /// <summary>中文 or EN: the language of this run.</summary>
    public string ButtonText =>
        _localizer.Get(_state.Run == AppLocale.TraditionalChinese ? "language.short.zhTW" : "language.short.en");

    /// <summary>Name and tooltip: "介面語言：繁體中文" / "UI language: English".</summary>
    public string ButtonName => _localizer.Format("language.button", NameOf(_state.Run));

    public string HeaderText => _localizer.Get("language.header");

    public IReadOnlyList<LanguageOptionViewModel> Options { get; }

    /// <summary>The pending or --locale note under the choices; null when there is none.</summary>
    public string? NoteText => _state.Option is { } option
        ? _localizer.Format("language.noteOption", option.ToTag())
        : IsPending ? _localizer.Get("language.notePending") : null;

    /// <summary>True while the menu is open.</summary>
    [ObservableProperty]
    private bool _isOpen;

    // The saved choice gives another language than this run's at the next launch. Follow Windows saved before the
    // start is what this run already followed, so it is never pending.
    private bool IsPending =>
        !(_saved == LocaleChoice.System && _startChoice == LocaleChoice.System)
        && _saved.ToLocale(_state.Windows) != _state.Run;

    [RelayCommand]
    private void Pick(LocaleChoice choice)
    {
        IsOpen = false;
        if (choice == _saved)
        {
            return;
        }

        try
        {
            _settings.SaveLocale(choice);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notifications.Show(_localizer.Format("language.saveFailed", ex.Message));
            return;
        }

        _saved = choice;
        UpdateChecks();
        OnPropertyChanged(nameof(NoteText));

        var result = choice.ToLocale(_state.Windows);
        if (result != _state.Run)
        {
            _notifications.Show(
                _localizer.Format("language.savedRestart", NameOf(result)),
                _localizer.Get("language.restartNow"),
                OnRestartRequested,
                RestartOfferDuration);
        }
        else
        {
            _notifications.Show(_localizer.Get("language.saved"));
        }
    }

    private string NameOf(AppLocale locale) =>
        _localizer.Get(locale == AppLocale.TraditionalChinese ? "language.name.zhTW" : "language.name.en");

    private void UpdateChecks()
    {
        foreach (var option in Options)
        {
            option.IsChecked = option.Choice == _saved;
        }
    }

    private void OnRestartRequested() => RestartRequested?.Invoke(this, EventArgs.Empty);
}
