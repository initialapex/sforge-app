using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;

namespace Sforge.App.ViewModels;

/// <summary>
/// The note box: one text box. Enter saves and asks to close at once (the agent sorts in the background); Esc or a lost
/// focus closes and keeps the text for the next opening; a failed write keeps the box open with the reason.
/// </summary>
public sealed partial class NoteBoxViewModel(INoteSubmitter notes, Localizer localizer) : ObservableObject
{
    /// <summary>The box should close (the View hides its window).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>A note was saved (the floating icon flashes its check).</summary>
    public event EventHandler? Saved;

    public string Name => throw new NotImplementedException();

    public string Placeholder => throw new NotImplementedException();

    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>沒有存成功：… while the last Enter failed; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>Enter: saves the text and closes; only white space closes without a note.</summary>
    [RelayCommand]
    private void Submit() => throw new NotImplementedException();

    /// <summary>Esc or a lost focus: closes, the text stays.</summary>
    [RelayCommand]
    private void Dismiss() => throw new NotImplementedException();

    // Keeps the compiler quiet until the commands are written.
    private object Unused => (notes, localizer, CloseRequested, Saved);
}
