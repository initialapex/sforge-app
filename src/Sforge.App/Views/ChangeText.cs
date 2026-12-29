using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Sforge.App.Core.Bridge;

namespace Sforge.App.Views;

/// <summary>
/// <c>views:ChangeText.Lines="{Binding ChangeLines}"</c> on a RichTextBox shows a change line by line (readable-input):
/// − on red for what goes, + on green for what comes. The signs are part of the text, so the colour never says it alone.
/// </summary>
public static class ChangeText
{
    private const double SignWidth = 18;

    public static readonly DependencyProperty LinesProperty = DependencyProperty.RegisterAttached(
        "Lines", typeof(IReadOnlyList<PermissionLine>), typeof(ChangeText), new PropertyMetadata(null, OnLinesChanged));

    public static IReadOnlyList<PermissionLine>? GetLines(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (IReadOnlyList<PermissionLine>?)element.GetValue(LinesProperty);
    }

    public static void SetLines(DependencyObject element, IReadOnlyList<PermissionLine>? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(LinesProperty, value);
    }

    private static void OnLinesChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not RichTextBox box)
        {
            return;
        }

        // The font and the ink come from the box.
        var document = new FlowDocument { PagePadding = new Thickness(0), TextAlignment = TextAlignment.Left };
        document.Blocks.AddRange((e.NewValue as IReadOnlyList<PermissionLine> ?? []).Select(Paragraph));
        box.Document = document;
    }

    private static Paragraph Paragraph(PermissionLine line)
    {
        var (sign, colour) = line.Kind switch
        {
            PermissionLineKind.Removed => ("− ", "Failed"),
            PermissionLineKind.Added => ("+ ", "Ok"),
            _ => ("  ", null),
        };

        // A line that wraps goes on below its text, not below its sign.
        var paragraph = new Paragraph(new Run(sign + line.Text)) { Margin = new Thickness(0), Padding = new Thickness(12 + SignWidth, 0, 12, 0), TextIndent = -SignWidth };
        if (colour is not null)
        {
            paragraph.SetResourceReference(TextElement.ForegroundProperty, $"App.Brush.{colour}");
            paragraph.SetResourceReference(TextElement.BackgroundProperty, $"App.Brush.{colour}Background");
        }

        return paragraph;
    }
}
