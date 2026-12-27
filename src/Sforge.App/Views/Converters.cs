using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace Sforge.App.Views;

/// <summary>Visible when the value is not null and not an empty string; Collapsed otherwise. "Invert" as parameter flips it.</summary>
public sealed class PresenceToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var present = value is not null && (value is not string text || text.Length > 0) && (value is not int count || count > 0);
        if (parameter as string == "Invert")
        {
            present = !present;
        }

        return present ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// True (or Visible, for a Visibility target) when the value equals the parameter. Back: true gives the parameter,
/// false leaves the source alone, so a group of radio buttons selects one enum value.
/// </summary>
public sealed class EqualsParameterConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var match = Equals(value, parameter);
        return targetType == typeof(Visibility) ? match ? Visibility.Visible : Visibility.Collapsed : match;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter : Binding.DoNothing;
}

/// <summary>
/// Keeps key shortcuts such as "Ctrl+Enter" on one line in wrapped text: WPF may break the line before "+", so a WORD
/// JOINER (U+2060, invisible) goes on both sides of a "+" that joins two letters. Display only; the text itself is unchanged.
/// </summary>
public sealed class NoBreakShortcutConverter : IValueConverter
{
    private static readonly System.Text.RegularExpressions.Regex Plus = new(@"(?<=\p{L})\+(?=\p{L})");

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text ? Plus.Replace(text, "\u2060+\u2060") : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// A file name for a narrow card: a long one is shortened in the middle, so its beginning and its extension show. A Chinese
/// character is as wide as two Latin ones.
/// </summary>
public sealed class ShortFileNameConverter : IValueConverter
{
    private const int Room = 14;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string name || WidthOf(name) <= Room)
        {
            return value;
        }

        var extension = Path.GetExtension(name);
        var stem = name[..^extension.Length];
        if (stem.Length < 3 || WidthOf(extension) > Room / 2)
        {
            return name;
        }

        var end = stem[^1] + extension;
        var room = Room - 1 - WidthOf(end);
        var head = string.Concat(stem.TakeWhile(c => (room -= WidthOf(c)) >= 0));
        return head + "…" + end;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    private static int WidthOf(string text) => text.Sum(WidthOf);

    private static int WidthOf(char letter) => letter < 0x1100 ? 1 : 2;
}

/// <summary>Half of a height, for a text that grows until half of the page.</summary>
public sealed class HalfConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double and > 0 and var height ? height / 2 : double.PositiveInfinity;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A zero-based index (ItemsControl.AlternationIndex) as the one-based number people count with.</summary>
public sealed class OrdinalConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int index ? index + 1 : 0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Collapsed when true, Visible when false.</summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The width of a list beside what it opens, in a window of the given width (screen-design decision).</summary>
public sealed class ListWidthConverter : IValueConverter
{
    public double Wide { get; set; }

    /// <summary>In a window narrower than 1100.</summary>
    public double Narrow { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double and > 0 and < 1100 ? Narrow : Wide;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>An enum value as its position (a TabControl's SelectedIndex), and back.</summary>
public sealed class EnumIndexConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Enum ? System.Convert.ToInt32(value, CultureInfo.InvariantCulture) : -1;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int index && index >= 0 ? Enum.ToObject(targetType, index) : Binding.DoNothing;
}

/// <summary>A list of lines (the receipt's "header → answer" lines) as one text, a line each.</summary>
public sealed class LinesConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is IEnumerable<string> lines ? string.Join(Environment.NewLine, lines) : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// The path of a screenshot as a small image; null for a file that is gone or no image. The file is read once and not
/// kept open, so the agent can replace it.
/// </summary>
public sealed class EvidenceThumbConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            // Twice the width on the card, for a scaled screen.
            image.DecodePixelWidth = 336;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
