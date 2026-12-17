using System.IO;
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

    public string Name => localizer.Get("noteBox.name");

    public string Placeholder => localizer.Get("noteBox.placeholder");

    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>沒有存成功：… while the last Enter failed; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>Enter: saves the text and closes; only white space closes without a note.</summary>
    [RelayCommand]
    private void Submit()
    {
        if (!string.IsNullOrWhiteSpace(Text))
        {
            try
            {
                notes.Submit(Text);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The box stays open with the text, so Enter can try again.
                ErrorText = localizer.Format("noteBox.saveFailed", e.Message.TrimEnd('.', '。'));
                return;
            }

            Saved?.Invoke(this, EventArgs.Empty);
        }

        Text = string.Empty;
        ErrorText = null;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Esc or a lost focus: closes, the text stays.</summary>
    [RelayCommand]
    private void Dismiss() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
