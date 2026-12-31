using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Sforge.App.Services;
using Sforge.App.ViewModels;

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

/// <summary>
/// The answer to a question (first value) as its card shows it: the names of the options without markdown symbols, and at
/// its end what the developer typed in 其他 (second value, or null) as typed.
/// </summary>
public sealed class MarkdownAnswerConverter : IMultiValueConverter
{
    public static readonly MarkdownAnswerConverter Instance = new();

    public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is not [string answer, var other])
        {
            return null;
        }

        return MarkdownAnswer.Words(answer, other as string);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Lines that quote answers, as <see cref="MarkdownAnswerConverter"/> shows one; the parameter goes between them.</summary>
public sealed class AnswerLinesConverter : IValueConverter
{
    public static readonly AnswerLinesConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is IEnumerable<AnswerLine> lines ? string.Join(parameter as string, lines.Select(l => MarkdownAnswer.Words(l.Text, l.TypedText))) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

internal static class MarkdownAnswer
{
    /// <summary>The words of <paramref name="answer"/>, but what the developer typed, at its end, as typed.</summary>
    public static string Words(string answer, string? typed)
    {
        typed = typed?.Trim() ?? string.Empty;
        if (typed.Length == 0 || !answer.EndsWith(typed, StringComparison.Ordinal))
        {
            return MarkdownRenderer.PlainText(answer);
        }

        // The space before what was typed is no part of a markdown text.
        var quoted = answer[..^typed.Length];
        var end = quoted.TrimEnd().Length;
        return MarkdownRenderer.PlainText(quoted[..end]) + quoted[end..] + typed;
    }
}
