using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Sforge.App.Services;

namespace Sforge.App.Views.Markdown;

/// <summary>
/// <c>md:MarkdownText.Text="{Binding …}"</c> on a TextBlock shows the markdown rendered (markdown-sections) in place of
/// <c>Text</c>; the TextBlock's text, which UI Automation reads, holds the words without the markdown symbols.
/// </summary>
public static class MarkdownText
{
    private static MarkdownRenderer? _renderer;

    /// <summary>
    /// The link opener of the rendered links, set once by the composition root (App.OnStartup) from the container:
    /// a TextBlock in a template cannot take it through a constructor. Until it is set (view tests), links do nothing.
    /// </summary>
    public static ILinkOpener? Links
    {
        get => _links;
        set
        {
            _links = value;
            _renderer = null;
        }
    }

    private static ILinkOpener? _links;

    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(MarkdownText), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string?)element.GetValue(TextProperty);
    }

    public static void SetText(DependencyObject element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(TextProperty, value);
    }

    internal static MarkdownRenderer Renderer => _renderer ??= new MarkdownRenderer(Links ?? NoLinks.Instance);

    private static void OnTextChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is TextBlock block)
        {
            block.Inlines.Clear();
            block.Inlines.AddRange(Renderer.RenderInlines(e.NewValue as string));
        }
    }

    private sealed class NoLinks : ILinkOpener
    {
        public static readonly NoLinks Instance = new();

        public bool Open(string url) => false;
    }
}

/// <summary>The words of a markdown text without its symbols, for an accessible name (markdown-sections).</summary>
public sealed class MarkdownPlainTextConverter : IValueConverter
{
    public static readonly MarkdownPlainTextConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text ? MarkdownRenderer.PlainText(text) : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
