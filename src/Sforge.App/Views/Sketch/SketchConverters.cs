using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using Sforge.App.Core.Sketches;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Sketch;

/// <summary>The geometry of a <see cref="SketchStrokeItem"/> or a <see cref="SketchStroke"/> (the preview).</summary>
public sealed class StrokeGeometryConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        SketchStrokeItem item => SketchGeometry.Of(item.Kind, item.Points),
        SketchStroke stroke => SketchGeometry.Of(stroke.Kind, stroke.Points),
        _ => null,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>PNG bytes as an image source (the captured mockup a sketch is drawn on); null stays null.</summary>
public sealed class PngImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not byte[] { Length: > 0 } png)
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// True when the tool in use is the parameter, for the tool radio buttons. Back: a checked button gives its tool, so a
/// UI Automation Select picks the tool as a click does.
/// </summary>
public sealed class ToolPressedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is SketchTool tool && parameter is SketchTool wanted && tool == wanted;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is SketchTool tool ? tool : Binding.DoNothing;
}
