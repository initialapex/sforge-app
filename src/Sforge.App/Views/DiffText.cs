using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Sforge.App.Core.Review;

namespace Sforge.App.Views;

/// <summary>
/// <c>views:DiffText.Tokens="{Binding TextDiff}"</c> on a TextBlock shows a word diff (diff-view decision): same words
/// plain, inserted ones muted green, deleted ones muted red and struck through. The brushes follow the theme.
/// </summary>
public static class DiffText
{
    public static readonly DependencyProperty TokensProperty = DependencyProperty.RegisterAttached(
        "Tokens", typeof(IReadOnlyList<DiffToken>), typeof(DiffText), new PropertyMetadata(null, OnTokensChanged));

    public static IReadOnlyList<DiffToken>? GetTokens(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (IReadOnlyList<DiffToken>?)element.GetValue(TokensProperty);
    }

    public static void SetTokens(DependencyObject element, IReadOnlyList<DiffToken>? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(TokensProperty, value);
    }

    private static void OnTokensChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock block)
        {
            return;
        }

        block.Inlines.Clear();
        foreach (var token in e.NewValue as IReadOnlyList<DiffToken> ?? [])
        {
            var run = new Run(token.Text);
            if (token.Op == DiffOp.Inserted)
            {
                run.SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Ok");
                run.SetResourceReference(TextElement.BackgroundProperty, "App.Brush.OkBackground");
            }
            else if (token.Op == DiffOp.Deleted)
            {
                run.SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Failed");
                run.SetResourceReference(TextElement.BackgroundProperty, "App.Brush.FailedBackground");
                run.TextDecorations = TextDecorations.Strikethrough;
            }

            block.Inlines.Add(run);
        }
    }
}
