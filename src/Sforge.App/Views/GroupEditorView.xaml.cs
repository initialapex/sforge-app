using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>The page of a repository group. View concerns only: dropped folders, and where the keyboard focus goes.</summary>
public partial class GroupEditorView : UserControl
{
    public GroupEditorView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;

        // The page opens to type a name, or to change it.
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.CaretIndex = NameBox.Text.Length;
        };
    }

    private GroupEditorViewModel? Editor => DataContext as GroupEditorViewModel;

    // Ctrl+Enter saves from every control. A key binding would come too late: a focused button takes Enter with Ctrl too.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!e.Handled && e is { Key: Key.Enter, IsRepeat: false } && Keyboard.Modifiers == ModifierKeys.Control && Editor is { } editor)
        {
            e.Handled = true;
            if (editor.SaveCommand.CanExecute(null))
            {
                editor.SaveCommand.Execute(null);
            }
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is GroupEditorViewModel old)
        {
            old.FocusRequested -= OnFocusRequested;
        }

        if (e.NewValue is GroupEditorViewModel editor)
        {
            editor.FocusRequested += OnFocusRequested;
        }
    }

    // After layout: the rows are made again by the change that asks for the focus.
    private void OnFocusRequested(object? sender, string automationId) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (Find(this, automationId) is { } target)
            {
                target.Focus();
                (target as FrameworkElement)?.BringIntoView();
            }
        });

    private static UIElement? Find(DependencyObject parent, string automationId)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            var found = child is UIElement { IsVisible: true } element && AutomationProperties.GetAutomationId(element) == automationId
                ? element
                : Find(child, automationId);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    // Leaving the page needs no valid name, and neither does a look at another window (no new focus).
    private void OnNameLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is DependencyObject next && AutomationProperties.GetAutomationId(next) is not ("GroupEditorCancel" or "GroupEditorBack"))
        {
            Editor?.CheckName();
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            Editor?.Drop(paths);
        }
    }
}
