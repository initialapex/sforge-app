using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.Views.Markdown;

namespace Sforge.App.Views;

/// <summary>
/// The texts of a decision card. Those of a req file are markdown and those of a question are not, but both cards share
/// their templates: <see cref="IsMarkdownProperty"/>, set on the card, says which it is.
/// </summary>
public static class DecisionText
{
    /// <summary>A text on a TextBlock, with its line breaks.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(DecisionText), new PropertyMetadata(null, OnTextChanged));

    /// <summary>The title before the text on its first line, such as 原因.</summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.RegisterAttached(
        "Title", typeof(string), typeof(DecisionText), new PropertyMetadata(null, OnTextChanged));

    /// <summary>True below a card whose texts are markdown (inherited).</summary>
    public static readonly DependencyProperty IsMarkdownProperty = DependencyProperty.RegisterAttached(
        "IsMarkdown", typeof(bool), typeof(DecisionText),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, OnIsMarkdownChanged));

    /// <summary>The accessible name of a control, without markdown symbols.</summary>
    public static readonly DependencyProperty NameProperty = DependencyProperty.RegisterAttached(
        "Name", typeof(string), typeof(DecisionText), new PropertyMetadata(null, OnNameChanged));

    /// <summary>The help text of a control, without markdown symbols.</summary>
    public static readonly DependencyProperty HelpProperty = DependencyProperty.RegisterAttached(
        "Help", typeof(string), typeof(DecisionText), new PropertyMetadata(null, OnNameChanged));

    /// <summary>The height that a TextBlock has while it is folded; <see cref="IsCutProperty"/> says whether its text is higher.</summary>
    public static readonly DependencyProperty FoldedHeightProperty = DependencyProperty.RegisterAttached(
        "FoldedHeight", typeof(double), typeof(DecisionText), new PropertyMetadata(0d, OnFoldedHeightChanged));

    /// <summary>True on a TextBlock whose text does not fit in <see cref="FoldedHeightProperty"/>, folded or not.</summary>
    public static readonly DependencyProperty IsCutProperty = DependencyProperty.RegisterAttached(
        "IsCut", typeof(bool), typeof(DecisionText), new PropertyMetadata(false));

    public static string? GetText(DependencyObject element) => (string?)Checked(element).GetValue(TextProperty);

    public static void SetText(DependencyObject element, string? value) => Checked(element).SetValue(TextProperty, value);

    public static string? GetTitle(DependencyObject element) => (string?)Checked(element).GetValue(TitleProperty);

    public static void SetTitle(DependencyObject element, string? value) => Checked(element).SetValue(TitleProperty, value);

    public static bool GetIsMarkdown(DependencyObject element) => (bool)Checked(element).GetValue(IsMarkdownProperty);

    public static void SetIsMarkdown(DependencyObject element, bool value) => Checked(element).SetValue(IsMarkdownProperty, value);

    public static string? GetName(DependencyObject element) => (string?)Checked(element).GetValue(NameProperty);

    public static void SetName(DependencyObject element, string? value) => Checked(element).SetValue(NameProperty, value);

    public static string? GetHelp(DependencyObject element) => (string?)Checked(element).GetValue(HelpProperty);

    public static void SetHelp(DependencyObject element, string? value) => Checked(element).SetValue(HelpProperty, value);

    public static double GetFoldedHeight(DependencyObject element) => (double)Checked(element).GetValue(FoldedHeightProperty);

    public static void SetFoldedHeight(DependencyObject element, double value) => Checked(element).SetValue(FoldedHeightProperty, value);

    public static bool GetIsCut(DependencyObject element) => (bool)Checked(element).GetValue(IsCutProperty);

    public static void SetIsCut(DependencyObject element, bool value) => Checked(element).SetValue(IsCutProperty, value);

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock block)
        {
            Render(block, block);
            if (GetFoldedHeight(block) > 0)
            {
                // Another text of the same height raises no SizeChanged.
                block.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ShowIsCut(block));
            }
        }
    }

    private static void OnIsMarkdownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock block && GetText(block) is not null)
        {
            Render(block, block);
        }

        ShowName(d);
    }

    private static void OnNameChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ShowName(d);

    private static void ShowName(DependencyObject d)
    {
        if (GetName(d) is { } name)
        {
            AutomationProperties.SetName(d, Words(d, name));
        }

        if (GetHelp(d) is { } help)
        {
            AutomationProperties.SetHelpText(d, Words(d, help));
        }
    }

    private static string Words(DependencyObject d, string text) =>
        GetIsMarkdown(d) ? string.Join("\n", Lines(text).Select(MarkdownRenderer.PlainText)) : text;

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    // The Text of a TextBlock with inlines is empty, and its accessible name with it.
    private static void Render(TextBlock target, TextBlock source)
    {
        var text = GetText(source) ?? string.Empty;
        var title = GetTitle(source);
        target.Inlines.Clear();
        if (!string.IsNullOrEmpty(title))
        {
            var run = new Run(title) { FontWeight = FontWeights.SemiBold };
            run.SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Ink");
            target.Inlines.Add(run);
            target.Inlines.Add(new Run("  "));
        }

        if (GetIsMarkdown(source))
        {
            foreach (var (line, index) in Lines(text).Select((l, i) => (l, i)))
            {
                if (index > 0)
                {
                    target.Inlines.Add(new LineBreak());
                }

                target.Inlines.AddRange(MarkdownText.Renderer.RenderInlines(line));
            }
        }
        else
        {
            target.Inlines.Add(new Run(text));
        }

        AutomationProperties.SetName(target, string.IsNullOrEmpty(title) ? Words(source, text) : $"{title}: {Words(source, text)}");
    }

    private static void OnFoldedHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock block)
        {
            block.SizeChanged -= OnSizeChanged;
            block.SizeChanged += OnSizeChanged;
        }
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e) => ShowIsCut((TextBlock)sender);

    // A folded TextBlock does not know how high it would be, so a second one that is not shown measures it.
    private static void ShowIsCut(TextBlock block)
    {
        if (block.ActualWidth <= 0)
        {
            return;
        }

        var whole = new TextBlock
        {
            FontFamily = block.FontFamily,
            FontSize = block.FontSize,
            FontWeight = block.FontWeight,
            LineHeight = block.LineHeight,
            LineStackingStrategy = block.LineStackingStrategy,
            TextWrapping = block.TextWrapping,
        };
        Render(whole, block);
        whole.Measure(new Size(block.ActualWidth, double.PositiveInfinity));
        SetIsCut(block, whole.DesiredSize.Height > GetFoldedHeight(block) + 0.5);
    }
}

/// <summary>A preview that is wider than its place scrolls sideways; the mouse wheel over it still scrolls the page.</summary>
public sealed class PreviewScrollViewer : ScrollViewer
{
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
    }
}
