using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class NotesView : UserControl
{
    public NotesView()
    {
        InitializeComponent();

        // Showing the page reads the notes again (relative times stay current); leaving it clears the search, so a
        // later visit does not hide notes behind an old search.
        Loaded += (_, _) => (DataContext as NotesViewModel)?.Refresh();
        Unloaded += (_, _) => (DataContext as NotesViewModel)?.ClearSearchCommand.Execute(null);
    }

    // Ctrl+F moves to the search box.
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    // A project picked from the list commits when the list closes.
    private void OnProjectDropDownClosed(object? sender, EventArgs e)
    {
        if (sender is ComboBox { DataContext: NoteRowViewModel row, SelectedItem: string picked } && picked != row.ProjectName)
        {
            row.MoveToProjectCommand.Execute(picked);
        }
    }

    // A typed project commits on Enter; Esc puts the current project back.
    private void OnProjectKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not ComboBox { DataContext: NoteRowViewModel row } box)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            row.MoveToProjectCommand.Execute(box.Text);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !box.IsDropDownOpen)
        {
            box.Text = row.ProjectName;
            row.ProjectError = null;
            e.Handled = true;
        }
    }
}
