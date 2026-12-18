using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Core.Sketches;
using Sforge.App.ViewModels;
using Sforge.App.Views.Web;

namespace Sforge.App.Views.Sketch;

/// <summary>
/// The 草圖 tab. View-only code: the canvas's mouse in sketch units goes to the editor's PointerDown/Move/Up, the
/// shortcut keys of the mockup (V R P A G F, Delete, Ctrl+Z/Y, the arrows, F2, Ctrl+N, Ctrl+Enter, Esc) go to its
/// commands, and the keyboard focus moves where the ViewModel asks.
/// </summary>
public partial class SketchTabView : UserControl
{
    // How far from a corner or a stroke a press still hits it, in screen units.
    private const double HitReach = 6;

    public SketchTabView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;

    }

    private SketchTabViewModel? Tab => DataContext as SketchTabViewModel;

    private SketchEditorViewModel? Editor => Tab?.SelectedSketch;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is SketchTabViewModel old)
        {
            old.FocusRequested -= OnFocusRequested;
        }

        if (e.NewValue is SketchTabViewModel tab)
        {
            tab.FocusRequested += OnFocusRequested;
        }
    }

    // After layout: the element may have just become visible (看 mockup selects the tab and the version first).
    private void OnFocusRequested(object? sender, string automationId) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (Descendants(this).OfType<UIElement>().FirstOrDefault(e => e.IsVisible && AutomationProperties.GetAutomationId(e) == automationId) is { } target)
            {
                target.Focus();
            }
        });

    // ---------- the canvas ----------

    private SketchPoint At(MouseEventArgs e)
    {
        var p = e.GetPosition(Surface);
        return new SketchPoint(p.X, p.Y);
    }

    // Screen units per sketch unit: the canvas is scaled to fit.
    private double Scale()
    {
        var corner = Surface.TranslatePoint(new Point(Surface.ActualWidth, 0), this);
        var origin = Surface.TranslatePoint(new Point(0, 0), this);
        return Surface.ActualWidth > 0 ? Math.Max(0.05, (corner.X - origin.X) / Surface.ActualWidth) : 1;
    }

    private void OnCanvasDown(object sender, MouseButtonEventArgs e)
    {
        if (Editor is not { } editor)
        {
            return;
        }

        Canvas.Focus();
        if (e.ClickCount == 2)
        {
            editor.EditLabelCommand.Execute(null);
            e.Handled = true;
            return;
        }

        editor.PointerDown(At(e), HitReach / Scale());
        Canvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnCanvasMove(object sender, MouseEventArgs e)
    {
        if (Canvas.IsMouseCaptured && Editor is { } editor)
        {
            editor.PointerMove(At(e));
        }
    }

    private void OnCanvasUp(object sender, MouseButtonEventArgs e)
    {
        if (!Canvas.IsMouseCaptured || Editor is not { } editor)
        {
            return;
        }

        editor.PointerUp(At(e));
        Canvas.ReleaseMouseCapture();
        e.Handled = true;

        // A new box's label box takes the keys at once, so a label typed right after the drag is not lost.
        if (editor.LabelEditId is not null)
        {
            LabelBox.UpdateLayout();
            if (LabelBox.IsVisible)
            {
                LabelBox.Focus();
                LabelBox.SelectAll();
            }
        }
    }

    // Capture lost mid-drag (another window, Alt+Tab): the drag is dropped. After PointerUp there is none left.
    private void OnCanvasCaptureLost(object sender, MouseEventArgs e) => Editor?.PointerCancel();

    // A new box opens its label box: it takes the focus once it shows; when it closes, the canvas has the keys again.
    private void OnLabelBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                LabelBox.Focus();
                LabelBox.SelectAll();
            });
        }
        else if (LabelBox.IsKeyboardFocusWithin)
        {
            Canvas.Focus();
        }
    }

    // Clicking elsewhere keeps what was typed, as Enter does.
    private void OnLabelBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // The window losing the focus (another program) keeps the label box open.
        if (e.NewFocus is not null && Editor is { LabelEditId: not null } editor)
        {
            editor.CommitLabelCommand.Execute(null);
        }
    }

    // ---------- the keys ----------

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (Tab is not { } tab)
        {
            return;
        }

        // With a Chinese IME on, a letter arrives as ImeProcessed; the key itself is ImeProcessedKey.
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        var modifiers = Keyboard.Modifiers;
        var editor = Editor;

        // Ctrl+Enter sends from anywhere in the tab, the note included; Ctrl+N starts a sketch.
        if (modifiers == ModifierKeys.Control && key == Key.Enter && editor is not null)
        {
            e.Handled = Run(editor.SendCommand);
            return;
        }

        if (modifiers == ModifierKeys.Control && key == Key.N)
        {
            e.Handled = Run(tab.NewSketchCommand);
            return;
        }

        // Every other key belongs to what has the focus when it types: a text box or the mockup's page.
        if (e.OriginalSource is TextBoxBase || IsInWebView(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (modifiers == ModifierKeys.None && key == Key.F)
        {
            e.Handled = Run(tab.ToggleFocusCommand);
            return;
        }

        if (editor is null)
        {
            return;
        }

        e.Handled = (modifiers, key) switch
        {
            (ModifierKeys.None, Key.V) => Run(editor.SelectToolCommand, SketchTool.Select),
            (ModifierKeys.None, Key.R) => Run(editor.SelectToolCommand, SketchTool.Box),
            (ModifierKeys.None, Key.P) => Run(editor.SelectToolCommand, SketchTool.Pen),
            (ModifierKeys.None, Key.A) => Run(editor.SelectToolCommand, SketchTool.Arrow),
            (ModifierKeys.None, Key.G) => Run(editor.ToggleGridCommand),
            (ModifierKeys.None, Key.Delete) => Run(editor.DeleteCommand),
            (ModifierKeys.None, Key.F2) => Run(editor.EditLabelCommand),
            (ModifierKeys.None, Key.Escape) => Run(editor.EscapeCommand),
            (ModifierKeys.Control, Key.Z) => Run(editor.UndoCommand),
            (ModifierKeys.Control, Key.Y) => Run(editor.RedoCommand),
            (ModifierKeys.None or ModifierKeys.Shift, Key.Left) => Nudge(editor, -1, 0, modifiers),
            (ModifierKeys.None or ModifierKeys.Shift, Key.Right) => Nudge(editor, 1, 0, modifiers),
            (ModifierKeys.None or ModifierKeys.Shift, Key.Up) => Nudge(editor, 0, -1, modifiers),
            (ModifierKeys.None or ModifierKeys.Shift, Key.Down) => Nudge(editor, 0, 1, modifiers),
            _ => false,
        };
    }

    private static bool Run(ICommand command, object? parameter = null)
    {
        if (command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }

        return true;
    }

    // The arrows move the selected box; without one they are left to the focus navigation.
    private static bool Nudge(SketchEditorViewModel editor, int dx, int dy, ModifierKeys modifiers)
    {
        if (editor.SelectedId is null || editor.Boxes.All(b => b.Id != editor.SelectedId))
        {
            return false;
        }

        editor.Nudge(dx, dy, modifiers == ModifierKeys.Shift);
        return true;
    }

    private static bool IsInWebView(DependencyObject? element)
    {
        for (var node = element; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is MockupWebView)
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
