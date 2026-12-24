using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Sforge.App.Views.Markdown;

/// <summary>
/// Shows a markdown text in the TextBlock of its ScrollViewer: folded, at most the last 3 lines as they are displayed at
/// the width it has, behind "… " when something is left out (screens decision). Only the view knows where lines wrap.
/// </summary>
public sealed class FoldedMarkdown : Decorator
{
    private const int FoldedLines = 3;
    private const int LongestWord = 40;
    private const string Ellipsis = "… ";

    public static readonly DependencyProperty TextProperty = Input<string?>(nameof(Text), null);
    public static readonly DependencyProperty TailTextProperty = Input<string?>(nameof(TailText), null);
    public static readonly DependencyProperty IsTailCutProperty = Input(nameof(IsTailCut), false);
    public static readonly DependencyProperty IsExpandedProperty = Input(nameof(IsExpanded), false);

    private static readonly DependencyPropertyKey IsCutPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsCut), typeof(bool), typeof(FoldedMarkdown), new PropertyMetadata(false));

    public static readonly DependencyProperty IsCutProperty = IsCutPropertyKey.DependencyProperty;

    // Lays candidates out. The shown block cannot: its content must not change while it is measured.
    private readonly TextBlock _probe = new() { TextWrapping = TextWrapping.Wrap };
    private Fold? _fold;
    private int _start;
    private (string? Text, int Start, bool IsCut)? _shown;

    /// <summary>What shows while the text is expanded.</summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The end of the text, of which the last displayed lines show while it is folded.</summary>
    public string? TailText
    {
        get => (string?)GetValue(TailTextProperty);
        set => SetValue(TailTextProperty, value);
    }

    /// <summary>True when <see cref="TailText"/> already leaves something of the text out.</summary>
    public bool IsTailCut
    {
        get => (bool)GetValue(IsTailCutProperty);
        set => SetValue(IsTailCutProperty, value);
    }

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>True when the folded text leaves something out at this width, also while it is expanded.</summary>
    public bool IsCut => (bool)GetValue(IsCutProperty);

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is ScrollViewer { Content: TextBlock block })
        {
            // Every other pass, such as one for the scroll bar, keeps what is there.
            var fold = new Fold(TailText ?? string.Empty, IsTailCut, constraint.Width, block.FontFamily, block.FontSize, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (_fold != fold)
            {
                _fold = fold;
                _start = StartOf(fold, block);
                SetValue(IsCutPropertyKey, fold.IsTailCut || _start > 0);
            }

            var shown = IsExpanded ? (Text, 0, false) : (TailText, _start, IsCut);
            if (_shown != shown)
            {
                _shown = shown;
                Fill(block, shown.Item1, shown.Item2, shown.Item3);
            }
        }

        return base.MeasureOverride(constraint);
    }

    // Where the folded text starts, in characters as displayed.
    private int StartOf(Fold fold, TextBlock block)
    {
        if (fold.Text.Length == 0 || double.IsInfinity(fold.Width))
        {
            return 0;
        }

        _probe.FontFamily = block.FontFamily;
        _probe.FontSize = block.FontSize;
        _probe.FontWeight = block.FontWeight;
        _probe.Language = block.Language;
        TextOptions.SetTextFormattingMode(_probe, TextOptions.GetTextFormattingMode(block));
        VisualTreeHelper.SetRootDpi(_probe, VisualTreeHelper.GetDpi(this));

        var text = MarkdownRenderer.PlainText(fold.Text);
        if (text.Length < 2 || Fits(0, fold.IsTailCut))
        {
            return 0;
        }

        // The first start from which the rest fits.
        var (low, high) = (1, text.Length - 1);
        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = Fits(middle, isCut: true) ? (low, middle) : (middle + 1, high);
        }

        // From there the next word, unless it is far: inside a long address the text starts anywhere.
        for (var at = low; at < Math.Min(text.Length, low + LongestWord); at++)
        {
            if (IsWordStart(text, at))
            {
                return at;
            }
        }

        return char.IsLowSurrogate(text[low]) ? low + 1 : low;

        bool Fits(int start, bool isCut)
        {
            Fill(_probe, fold.Text, start, isCut);
            _probe.Measure(new Size(fold.Width, double.PositiveInfinity));
            _probe.Arrange(new Rect(0, 0, fold.Width, _probe.DesiredSize.Height));
            _probe.ContentEnd.GetLineStartPosition(-FoldedLines, out var moved);
            return moved > -FoldedLines;
        }
    }

    // Chinese has no spaces: any of its characters starts a word, but no line starts with a closing mark.
    private static bool IsWordStart(string text, int at) =>
        !char.IsWhiteSpace(text[at]) && !char.IsLowSurrogate(text[at])
        && (char.IsWhiteSpace(text[at - 1])
            || ((IsWide(text[at]) || IsWide(text[at - 1]))
                && CharUnicodeInfo.GetUnicodeCategory(text[at]) is not (UnicodeCategory.OtherPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation)));

    private static bool IsWide(char c) => c >= '\u2E80';

    private static void Fill(TextBlock block, string? markdown, int start, bool isCut)
    {
        block.Inlines.Clear();
        block.Inlines.AddRange(MarkdownText.Renderer.RenderInlines(markdown));
        CutStart(block.Inlines, start);
        if (isCut)
        {
            var ellipsis = new Run(Ellipsis);
            if (block.Inlines.FirstInline is { } first)
            {
                block.Inlines.InsertBefore(first, ellipsis);
            }
            else
            {
                block.Inlines.Add(ellipsis);
            }
        }
    }

    // Takes characters away from the front, counted as MarkdownRenderer.PlainText does; returns how many are still to go.
    private static int CutStart(InlineCollection inlines, int count)
    {
        while (count > 0 && inlines.FirstInline is { } first)
        {
            if (first is Run run && run.Text.Length > count)
            {
                run.Text = run.Text[count..];
                return 0;
            }

            count = first switch
            {
                Run whole => count - whole.Text.Length,
                Span span => CutStart(span.Inlines, count),
                _ => count - 1,
            };
            if (first is Span { Inlines.Count: > 0 })
            {
                return count;
            }

            inlines.Remove(first);
        }

        return count;
    }

    private static DependencyProperty Input<T>(string name, T value) => DependencyProperty.Register(
        name, typeof(T), typeof(FoldedMarkdown), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsMeasure));

    // What the start of the folded text depends on.
    private sealed record Fold(string Text, bool IsTailCut, double Width, FontFamily Font, double FontSize, double PixelsPerDip);
}
