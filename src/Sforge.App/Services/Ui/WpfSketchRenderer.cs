using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sforge.App.Core.Sketches;
using Sforge.App.Views.Sketch;

namespace Sforge.App.Services.Ui;

/// <summary>
/// Draws a sketch as the PNG the agent reads (handoff-format): the size of the base in pixels (1280×720 for a blank
/// base), the captured mockup faded under it, then the boxes with their labels, the pen strokes and the arrows. The
/// colors are the canvas's (<see cref="SketchInk"/>), fixed, so the picture reads the same whichever theme the developer uses.
/// </summary>
public sealed class WpfSketchRenderer : ISketchRenderer
{
    private static readonly Typeface LabelFace = new(SketchInk.LabelFont, FontStyles.Normal, SketchInk.LabelWeight, FontStretches.Normal);

    public byte[] Render(SketchDocument sketch, byte[]? baseImage)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        var width = Math.Max(1, sketch.Base.PixelWidth);
        var height = Math.Max(1, sketch.Base.PixelHeight);
        var scale = sketch.Base.Scale > 0 ? sketch.Base.Scale : 1;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(SketchInk.Paper, null, new Rect(0, 0, width, height));
            if (Decode(baseImage) is { } image)
            {
                dc.PushOpacity(SketchInk.BaseOpacity);
                dc.DrawImage(image, new Rect(0, 0, width, height));
                dc.Pop();
            }

            // Boxes and strokes are in sketch units: base pixels ÷ scale (capture-scale).
            dc.PushTransform(new ScaleTransform(scale, scale));
            var boxPen = Frozen(new Pen(SketchInk.Box, SketchInk.BoxWidth));
            foreach (var box in sketch.Boxes.OrderByDescending(b => b.W * b.H))
            {
                dc.DrawRectangle(null, boxPen, new Rect(box.X, box.Y, box.W, box.H));
            }

            // Labels after every box, so a child's frame never crosses its parent's label.
            const double textInset = SketchInk.LabelInset + SketchInk.LabelPad;
            foreach (var box in sketch.Boxes.Where(b => b.Label.Length > 0))
            {
                var text = new FormattedText(box.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, SketchInk.LabelSize, SketchInk.Box, scale)
                {
                    MaxTextWidth = Math.Max(1, box.W - (2 * textInset)),
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis,
                };
                dc.DrawRectangle(SketchInk.LabelPaper, null, new Rect(
                    box.X + SketchInk.LabelInset, box.Y + SketchInk.LabelInset, text.WidthIncludingTrailingWhitespace + (2 * SketchInk.LabelPad), text.Height));
                dc.DrawText(text, new Point(box.X + textInset, box.Y + SketchInk.LabelInset));
            }

            var strokePen = Frozen(new Pen(SketchInk.Stroke, SketchInk.StrokeWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
            foreach (var stroke in sketch.Strokes)
            {
                dc.DrawGeometry(null, strokePen, SketchGeometry.Of(stroke.Kind, stroke.Points));
            }

            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapSource? Decode(byte[]? png)
    {
        if (png is not { Length: > 0 })
        {
            return null;
        }

        try
        {
            var decoder = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return decoder.Frames[0];
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException)
        {
            return null;
        }
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
