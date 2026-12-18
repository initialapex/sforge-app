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
/// colors are fixed, not the theme's, so the picture reads the same whichever theme the developer uses.
/// </summary>
public sealed class WpfSketchRenderer : ISketchRenderer
{
    private static readonly Brush Paper = Frozen(new SolidColorBrush(Colors.White));
    private static readonly Brush LabelPaper = Frozen(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush BoxInk = Frozen(new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)));
    private static readonly Brush StrokeInk = Frozen(new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)));
    private static readonly Typeface LabelFace = new(new FontFamily("Segoe UI, Microsoft JhengHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // The opacity of the captured mockup under the sketch, as on the canvas.
    private const double BaseOpacity = 0.75;

    public byte[] Render(SketchDocument sketch, byte[]? baseImage)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        var width = Math.Max(1, sketch.Base.PixelWidth);
        var height = Math.Max(1, sketch.Base.PixelHeight);
        var scale = sketch.Base.Scale > 0 ? sketch.Base.Scale : 1;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Paper, null, new Rect(0, 0, width, height));
            if (Decode(baseImage) is { } image)
            {
                dc.PushOpacity(BaseOpacity);
                dc.DrawImage(image, new Rect(0, 0, width, height));
                dc.Pop();
            }

            // Boxes and strokes are in sketch units: base pixels ÷ scale (capture-scale).
            dc.PushTransform(new ScaleTransform(scale, scale));
            var boxPen = Frozen(new Pen(BoxInk, 2.5));
            foreach (var box in sketch.Boxes.OrderByDescending(b => b.W * b.H))
            {
                dc.DrawRectangle(null, boxPen, new Rect(box.X, box.Y, box.W, box.H));
            }

            // Labels after every box, so a child's frame never crosses its parent's label.
            foreach (var box in sketch.Boxes.Where(b => b.Label.Length > 0))
            {
                var text = new FormattedText(box.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, SketchGeometry.LabelSize, BoxInk, scale)
                {
                    MaxTextWidth = Math.Max(1, box.W - 8),
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis,
                };
                dc.DrawRectangle(LabelPaper, null, new Rect(box.X + 2, box.Y + 2, text.WidthIncludingTrailingWhitespace + 4, text.Height));
                dc.DrawText(text, new Point(box.X + 4, box.Y + 2));
            }

            var strokePen = Frozen(new Pen(StrokeInk, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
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
