using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using Sforge.App.Services;
using Sforge.App.ViewModels;
using Sforge.App.Views.Markdown;

namespace Sforge.App.Views;

/// <summary>
/// The texts of a decision card, which are the agent's markdown below <see cref="IsMarkdownProperty"/>. It changes what
/// shows only: the agent gets its own text back.
/// </summary>
public static class DecisionText
{
    /// <summary>A text on a TextBlock, with its line breaks.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(DecisionText), new PropertyMetadata(null, OnTextChanged));

    /// <summary>The title before the text on its first line, such as 原因.</summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.RegisterAttached(
        "Title", typeof(string), typeof(DecisionText), new PropertyMetadata(null, OnTextChanged));

    /// <summary>The PR / MR address in the text, which shows as the link that opens it; null for any other text.</summary>
    public static readonly DependencyProperty LinkProperty = DependencyProperty.RegisterAttached(
        "Link", typeof(QuestionLink), typeof(DecisionText), new PropertyMetadata(null, OnTextChanged));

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

    public static string? GetText(DependencyObject element) => (string?)Checked(element).GetValue(TextProperty);

    public static void SetText(DependencyObject element, string? value) => Checked(element).SetValue(TextProperty, value);

    public static string? GetTitle(DependencyObject element) => (string?)Checked(element).GetValue(TitleProperty);

    public static void SetTitle(DependencyObject element, string? value) => Checked(element).SetValue(TitleProperty, value);

    public static QuestionLink? GetLink(DependencyObject element) => (QuestionLink?)Checked(element).GetValue(LinkProperty);

    public static void SetLink(DependencyObject element, QuestionLink? value) => Checked(element).SetValue(LinkProperty, value);

    public static bool GetIsMarkdown(DependencyObject element) => (bool)Checked(element).GetValue(IsMarkdownProperty);

    public static void SetIsMarkdown(DependencyObject element, bool value) => Checked(element).SetValue(IsMarkdownProperty, value);

    public static string? GetName(DependencyObject element) => (string?)Checked(element).GetValue(NameProperty);

    public static void SetName(DependencyObject element, string? value) => Checked(element).SetValue(NameProperty, value);

    public static string? GetHelp(DependencyObject element) => (string?)Checked(element).GetValue(HelpProperty);

    public static void SetHelp(DependencyObject element, string? value) => Checked(element).SetValue(HelpProperty, value);

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock block)
        {
            Render(block);
        }
    }

    private static void OnIsMarkdownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock block && GetText(block) is not null)
        {
            Render(block);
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
    private static void Render(TextBlock target)
    {
        var text = GetText(target) ?? string.Empty;
        var title = GetTitle(target);
        target.Inlines.Clear();
        if (!string.IsNullOrEmpty(title))
        {
            var run = new Run(title) { FontWeight = FontWeights.SemiBold };
            run.SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Ink");
            target.Inlines.Add(run);
            target.Inlines.Add(new Run("  "));
        }

        if (GetLink(target) is { } link)
        {
            target.Inlines.AddRange(LinkedInlines(text, link));
        }
        else if (GetIsMarkdown(target))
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

        AutomationProperties.SetName(target, string.IsNullOrEmpty(title) ? Words(target, text) : $"{title}: {Words(target, text)}");
    }

    private static IReadOnlyList<Inline> LinkedInlines(string text, QuestionLink link)
    {
        var renderer = new MarkdownRenderer(new PrLink(link));
        var inlines = renderer.RenderInlines(text);
        if (FindLink(inlines, link.Url) is not { } address)
        {
            // A bare address is no link in CommonMark, nor is one in backticks.
            var isCode = link.Before.EndsWith('`') && link.After.StartsWith('`');
            inlines = renderer.RenderInlines(isCode ? $"{link.Before[..^1]}<{link.Url}>{link.After[1..]}" : $"{link.Before}<{link.Url}>{link.After}");
            address = FindLink(inlines, link.Url);
        }

        if (address is not null)
        {
            address.SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Running");
            AutomationProperties.SetName(address, link.Url);
            address.SetBinding(AutomationProperties.AutomationIdProperty, new Binding
            {
                Path = new PropertyPath(AgentCards.IdPrefixProperty),
                RelativeSource = RelativeSource.Self,
                StringFormat = "{0}Link-" + link.Id,
            });
        }

        return inlines;
    }

    private static Hyperlink? FindLink(IEnumerable<Inline> inlines, string url) => inlines
        .Select(i => i is Hyperlink link && link.NavigateUri?.OriginalString == url ? link : i is Span span ? FindLink(span.Inlines, url) : null)
        .FirstOrDefault(l => l is not null);

    // Any other link of the text opens as everywhere.
    private sealed class PrLink(QuestionLink link) : ILinkOpener
    {
        public bool Open(string url)
        {
            if (url != link.Url)
            {
                return MarkdownText.Links?.Open(url) ?? false;
            }

            link.Open.Execute(null);
            return true;
        }
    }
}

/// <summary>A preview that is wider than its place scrolls sideways; the mouse wheel over it still scrolls the page.</summary>
public sealed class PreviewScrollViewer : ScrollViewer
{
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
    }
}
