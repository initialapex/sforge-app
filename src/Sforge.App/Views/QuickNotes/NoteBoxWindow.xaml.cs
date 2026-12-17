using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.QuickNotes;

/// <summary>
/// The note box window. Enter submits (unless the IME is composing: Windows then sends ImeProcessed, not Enter),
/// Shift+Enter adds a line, Esc and a lost focus dismiss; the ViewModel decides what each means.
/// </summary>
public partial class NoteBoxWindow : Window
{
    public NoteBoxWindow()
    {
        InitializeComponent();
        Deactivated += (_, _) =>
        {
            // Hiding the box deactivates it too; only a focus lost while it shows dismisses it.
            if (IsVisible && DataContext is NoteBoxViewModel box)
            {
                box.DismissCommand.Execute(null);
            }
        };
    }

    /// <summary>Puts the caret at the end of the text (the draft) and the focus in the box.</summary>
    public void FocusText()
    {
        QuickNoteNative.ForceForeground(this.Handle());
        Activate();
        NoteText.Focus();
        Keyboard.Focus(NoteText);
        NoteText.CaretIndex = NoteText.Text.Length;
    }

    // The box is reused: closing it (Alt+F4) only hides it.
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is NoteBoxViewModel box)
        {
            e.Cancel = true;
            box.DismissCommand.Execute(null);
        }
    }

    private void OnTextPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not NoteBoxViewModel box)
        {
            return;
        }

        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            box.SubmitCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            box.DismissCommand.Execute(null);
            e.Handled = true;
        }
    }
}
