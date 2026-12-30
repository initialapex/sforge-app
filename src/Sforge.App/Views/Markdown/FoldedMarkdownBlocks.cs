using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Sforge.App.Views.Markdown;

/// <summary>
/// Shows a markdown text block by block, tables as tables, after a title on its first line. Folded, it is at most
/// <see cref="FoldedHeight"/> high and shows the lines and rows that fit there as a whole. One TextBlock cannot hold a table.
/// </summary>
public sealed class FoldedMarkdownBlocks : StackPanel
{
    public static readonly DependencyProperty TitleProperty = Content<string?>(nameof(Title));
    public static readonly DependencyProperty TextProperty = Content<string?>(nameof(Text));
    public static readonly DependencyProperty TextStyleProperty = Content<Style?>(nameof(TextStyle));

    public static readonly DependencyProperty FoldedHeightProperty = DependencyProperty.Register(
        nameof(FoldedHeight), typeof(double), typeof(FoldedMarkdownBlocks),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(FoldedMarkdownBlocks),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private static readonly DependencyPropertyKey IsCutPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsCut), typeof(bool), typeof(FoldedMarkdownBlocks), new PropertyMetadata(false));

    public static readonly DependencyProperty IsCutProperty = IsCutPropertyKey.DependencyProperty;

    /// <summary>The bold title before the text on its first line.</summary>
    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The style of the texts outside the tables; it sets their LineHeight.</summary>
    public Style? TextStyle
    {
        get => (Style?)GetValue(TextStyleProperty);
        set => SetValue(TextStyleProperty, value);
    }

    public double FoldedHeight
    {
        get => (double)GetValue(FoldedHeightProperty);
        set => SetValue(FoldedHeightProperty, value);
    }

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>True when the text does not fit in <see cref="FoldedHeight"/>, folded or not.</summary>
    public bool IsCut => (bool)GetValue(IsCutProperty);

    private bool HidesText => IsCut && !IsExpanded;

    protected override Size MeasureOverride(Size constraint)
    {
        var whole = base.MeasureOverride(constraint);
        SetValue(IsCutPropertyKey, whole.Height > FoldedHeight + 0.5);

        // A link that is out of sight must be no tab stop.
        KeyboardNavigation.SetTabNavigation(this, HidesText ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
        return HidesText ? new Size(whole.Width, FoldedHeight) : whole;
    }

    protected override Geometry? GetLayoutClip(Size layoutSlotSize) =>
        HidesText ? new RectangleGeometry(new Rect(0, 0, ActualWidth, WholeHeight())) : base.GetLayoutClip(layoutSlotSize);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    // Where the last line or table row ends that fits in the folded height.
    private double WholeHeight()
    {
        var bottom = 0.0;
        foreach (FrameworkElement block in InternalChildren)
        {
            var top = bottom + block.Margin.Top;
            if (bottom + block.DesiredSize.Height <= FoldedHeight + 0.5)
            {
                bottom += block.DesiredSize.Height;
                continue;
            }

            var room = FoldedHeight + 0.5 - top;
            var fits = block switch
            {
                MarkdownTable table => table.WholeRows(room),
                TextBlock text => Math.Floor(room / text.LineHeight) * text.LineHeight,
                _ => 0,
            };
            bottom = fits > 0 ? top + fits : bottom;
            break;
        }

        return bottom > 0 ? bottom : FoldedHeight;
    }

    private void Render()
    {
        InternalChildren.Clear();
        var blocks = MarkdownText.Renderer.RenderBlocks(Text).ToList();
        if (!string.IsNullOrEmpty(Title))
        {
            if (blocks.FirstOrDefault() is not TextBlock)
            {
                blocks.Insert(0, new TextBlock());
            }

            var title = new Run(Title) { FontWeight = FontWeights.SemiBold };
            title.SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Ink");
            var line = ((TextBlock)blocks[0]).Inlines;
            Inline[] start = [title, new Run("  ")];
            if (line.FirstInline is { } first)
            {
                line.InsertBefore(first, start[0]);
                line.InsertBefore(first, start[1]);
            }
            else
            {
                line.AddRange(start);
            }
        }

        foreach (var block in blocks)
        {
            if (block is TextBlock)
            {
                block.Style = TextStyle;
            }

            InternalChildren.Add(block);
        }

        AutomationProperties.SetName(this, string.Join("\n", Words(this)));
    }

    private static IEnumerable<string> Words(Panel panel) => panel.Children.OfType<FrameworkElement>().SelectMany(child => child switch
    {
        MarkdownTable table => Words(table),
        Border { Child: TextBlock cell } => [MarkdownRenderer.PlainText(cell.Inlines)],
        TextBlock text => [MarkdownRenderer.PlainText(text.Inlines)],
        _ => Enumerable.Empty<string>(),
    });

    private static DependencyProperty Content<T>(string name) => DependencyProperty.Register(
        name, typeof(T), typeof(FoldedMarkdownBlocks), new PropertyMetadata(null, (d, _) => ((FoldedMarkdownBlocks)d).Render()));

    // A panel has no automation peer of its own, so nothing would find it by its AutomationId.
    private sealed class Peer(FoldedMarkdownBlocks owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(FoldedMarkdownBlocks);
    }
}
