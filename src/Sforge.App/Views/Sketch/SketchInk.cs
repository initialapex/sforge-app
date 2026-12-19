using System.Windows;
using System.Windows.Media;

namespace Sforge.App.Views.Sketch;

/// <summary>
/// The colors and measures of a sketch, in sketch units, for the canvas and for the sent PNG alike, so the developer
/// sees what the agent sees (canvas-matches-png). They belong to the sketch, not to the theme: the paper is white in
/// both themes. The grid, the hint and the selection are drawn on the canvas only.
/// </summary>
public static class SketchInk
{
    /// <summary>The opacity of the captured mockup under the sketch.</summary>
    public const double BaseOpacity = 0.75;

    /// <summary>The width of a box's frame, centered on its edges.</summary>
    public const double BoxWidth = 2.5;

    /// <summary>The width of a pen stroke or an arrow.</summary>
    public const double StrokeWidth = 3;

    /// <summary>The font size of a box's label: readable when a 1280-unit canvas is scaled to the tab.</summary>
    public const double LabelSize = 20;

    /// <summary>From a box's edge to the backing of its label.</summary>
    public const double LabelInset = 2;

    /// <summary>From the left and right edge of the backing to the label's text.</summary>
    public const double LabelPad = 2;

    /// <summary>The white sheet under the sketch.</summary>
    public static readonly Brush Paper = Solid(0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>The backing of a label, which keeps it readable over the text of a mockup.</summary>
    public static readonly Brush LabelPaper = Solid(0xE6, 0xFF, 0xFF, 0xFF);

    /// <summary>Box frames and labels.</summary>
    public static readonly Brush Box = Solid(0xFF, 0x15, 0x65, 0xC0);

    /// <summary>Pen strokes and arrows.</summary>
    public static readonly Brush Stroke = Solid(0xFF, 0xD3, 0x2F, 0x2F);

    /// <summary>沒有標籤 in a box without a label.</summary>
    public static readonly Brush Hint = Solid(0xFF, 0x5F, 0x6B, 0x7A);

    /// <summary>The frame and handles of the selected box, its parent's dashes, the halo of the selected stroke.</summary>
    public static readonly Brush Selection = Solid(0xFF, 0xC2, 0x5E, 0x00);

    /// <summary>
    /// The grid lines, with <see cref="GridLight"/> beside each: the dark line shows on white paper, the light one on a
    /// dark mockup, and both on the tones between, where a single tone would vanish. Both are fainter than a box.
    /// </summary>
    public static readonly Brush GridDark = Solid(0x4A, 0x40, 0x5C, 0x7C);

    /// <summary>The light line beside each <see cref="GridDark"/>.</summary>
    public static readonly Brush GridLight = Solid(0x1E, 0xFF, 0xFF, 0xFF);

    /// <summary>The font of a label.</summary>
    public static readonly FontFamily LabelFont = new("Segoe UI, Microsoft JhengHei UI");

    /// <summary>Puts a shape's stroke, drawn inside its bounds, centered on the box's edges.</summary>
    public static readonly Thickness BoxMargin = new(-BoxWidth / 2);

    /// <summary><see cref="LabelInset"/> around the label's backing.</summary>
    public static readonly Thickness LabelMargin = new(LabelInset, LabelInset, LabelInset, 0);

    /// <summary><see cref="LabelPad"/> inside the label's backing.</summary>
    public static readonly Thickness LabelPadding = new(LabelPad, 0, LabelPad, 0);

    /// <summary>The weight of a label.</summary>
    public static FontWeight LabelWeight => FontWeights.SemiBold;

    private static SolidColorBrush Solid(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
