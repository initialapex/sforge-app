using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Sforge.App.Views;

/// <summary>
/// Folds a read-only text box: at most <see cref="HeightProperty"/> high until <see cref="IsExpandedProperty"/>. The box
/// keeps its whole text, so select all, copy and a screen reader get all of it also while it is folded. The element that
/// sets <see cref="IsScopeProperty"/> above the boxes gets <see cref="IsCutProperty"/> while one of them is higher than that.
/// </summary>
public static class Fold
{
    public static readonly DependencyProperty HeightProperty = DependencyProperty.RegisterAttached(
        "Height", typeof(double), typeof(Fold), new PropertyMetadata(double.NaN, OnHeightChanged));

    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.RegisterAttached(
        "IsExpanded", typeof(bool), typeof(Fold), new PropertyMetadata(false, (box, _) => Refresh(box as TextBoxBase)));

    public static readonly DependencyProperty IsScopeProperty = DependencyProperty.RegisterAttached(
        "IsScope", typeof(bool), typeof(Fold), new PropertyMetadata(false, OnIsScopeChanged));

    public static readonly DependencyProperty IsCutProperty = DependencyProperty.RegisterAttached(
        "IsCut", typeof(bool), typeof(Fold), new PropertyMetadata(false));

    // What is below the scope inherits it.
    private static readonly DependencyProperty ScopeProperty = DependencyProperty.RegisterAttached(
        "Scope", typeof(Scope), typeof(Fold), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static double GetHeight(DependencyObject element) => (double)Checked(element).GetValue(HeightProperty);

    public static void SetHeight(DependencyObject element, double value) => Checked(element).SetValue(HeightProperty, value);

    public static bool GetIsExpanded(DependencyObject element) => (bool)Checked(element).GetValue(IsExpandedProperty);

    public static void SetIsExpanded(DependencyObject element, bool value) => Checked(element).SetValue(IsExpandedProperty, value);

    public static bool GetIsScope(DependencyObject element) => (bool)Checked(element).GetValue(IsScopeProperty);

    public static void SetIsScope(DependencyObject element, bool value) => Checked(element).SetValue(IsScopeProperty, value);

    public static bool GetIsCut(DependencyObject element) => (bool)Checked(element).GetValue(IsCutProperty);

    public static void SetIsCut(DependencyObject element, bool value) => Checked(element).SetValue(IsCutProperty, value);

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    private static void OnIsScopeChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) =>
        element.SetValue(ScopeProperty, e.NewValue is true ? new Scope(element) : null);

    private static void OnHeightChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBoxBase box)
        {
            return;
        }

        box.RemoveHandler(ScrollViewer.ScrollChangedEvent, (ScrollChangedEventHandler)OnScrollChanged);
        box.AddHandler(ScrollViewer.ScrollChangedEvent, (ScrollChangedEventHandler)OnScrollChanged);
        box.PreviewMouseWheel -= OnPreviewMouseWheel;
        box.PreviewMouseWheel += OnPreviewMouseWheel;
        Refresh(box);
    }

    // Raised when the text or the width makes the text higher or lower.
    private static void OnScrollChanged(object sender, ScrollChangedEventArgs e) => Refresh((TextBoxBase)sender);

    // A text box takes the wheel also when it cannot scroll, and the page under the pointer would stand still.
    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (((FrameworkElement)sender).Parent is UIElement parent)
        {
            e.Handled = true;
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        }
    }

    private static void Refresh(TextBoxBase? box)
    {
        if (box is null || GetHeight(box) is not (> 0 and var height))
        {
            return;
        }

        box.MaxHeight = GetIsExpanded(box) ? double.PositiveInfinity : height;
        (box.GetValue(ScopeProperty) as Scope)?.Set(box, box.ExtentHeight + box.Padding.Top + box.Padding.Bottom > height + 0.5);
    }

    private sealed class Scope(DependencyObject owner)
    {
        private readonly HashSet<TextBoxBase> _cut = [];

        public void Set(TextBoxBase box, bool isCut)
        {
            _ = isCut ? _cut.Add(box) : _cut.Remove(box);
            SetIsCut(owner, _cut.Count > 0);
        }
    }
}
