using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Sforge.App.Tests.Fakes;

/// <summary>A view in a window that is never shown on the screen: the keyboard focus needs one. Its elements are found by AutomationId.</summary>
public sealed class ViewHost : IDisposable
{
    private readonly HwndSource _source;

    public ViewHost(FrameworkElement view, int width = 1100, int height = 900)
    {
        View = view;

        // The window counts pixels; the view is as wide on a screen of any scale.
        (view.Width, view.Height) = (width, height);
        _source = new HwndSource(new HwndSourceParameters("view-host", width, height) { WindowStyle = 0 }) { RootVisual = view };
        Drain();
    }

    public FrameworkElement View { get; }

    public static string? Focused
    {
        get
        {
            FocusKeeper.GiveBack();
            return Keyboard.FocusedElement is DependencyObject element ? AutomationProperties.GetAutomationId(element) : null;
        }
    }

    public static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>Presses a key on what has the focus; true when it was handled.</summary>
    public static bool Press(Key key, ModifierKeys modifiers = ModifierKeys.None, bool isRepeat = false)
    {
        FocusKeeper.GiveBack();
        var target = Assert.IsType<UIElement>(Keyboard.FocusedElement, exactMatch: false);
        var source = PresentationSource.FromVisual(target)!;
        var handled = false;
        foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
        {
            var args = new KeyEventArgs(new FakeKeyboard(modifiers, isRepeat ? key : null), source, 0, key) { RoutedEvent = routed };
            if (modifiers.HasFlag(ModifierKeys.Alt))
            {
                // WPF reports a key with Alt as Key.System, and the key itself as SystemKey.
                typeof(KeyEventArgs).GetMethod("MarkSystem", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(args, null);
            }

            if (isRepeat)
            {
                typeof(KeyEventArgs).GetMethod("SetRepeat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(args, [true]);
            }

            target.RaiseEvent(args);
            handled = args.Handled;
            if (handled)
            {
                break;
            }
        }

        Drain();
        return handled;
    }

    /// <summary>The pointer comes to the element, or leaves it.</summary>
    public static void Point(UIElement element, bool isOn)
    {
        element.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = isOn ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent });
        Drain();
    }

    public FrameworkElement this[string id] => Find(id) ?? throw new Xunit.Sdk.XunitException(id + " is not shown.");

    public bool Shows(string id) => Find(id) is not null;

    public void Dispose() => _source.Dispose();

    private FrameworkElement? Find(string id)
    {
        View.UpdateLayout();
        return Descendants(View).OfType<FrameworkElement>().FirstOrDefault(e => e.IsVisible && AutomationProperties.GetAutomationId(e) == id);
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

    // The real one says what the developer holds down while the tests run.
    private sealed class FakeKeyboard(ModifierKeys modifiers, Key? held) : KeyboardDevice(InputManager.Current)
    {
        protected override KeyStates GetKeyStatesFromSystem(Key key) =>
            key == held
            || (key is Key.LeftCtrl && modifiers.HasFlag(ModifierKeys.Control))
            || (key is Key.LeftShift && modifiers.HasFlag(ModifierKeys.Shift))
            || (key is Key.LeftAlt && modifiers.HasFlag(ModifierKeys.Alt))
                ? KeyStates.Down : KeyStates.None;
    }
}
