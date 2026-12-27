using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Sforge.App.Views;

/// <summary>
/// <c>views:PictureSource.Path="{Binding Attachment.Path}"</c> on an Image: the picture is read and decoded off this thread, not
/// larger than <c>views:PictureSource.Width</c>, and its file is not kept open. A file that is no picture leaves the image empty.
/// </summary>
public static class PictureSource
{
    public static readonly DependencyProperty PathProperty = DependencyProperty.RegisterAttached(
        "Path", typeof(string), typeof(PictureSource), new PropertyMetadata(null, OnPathChanged));

    public static readonly DependencyProperty WidthProperty = DependencyProperty.RegisterAttached(
        "Width", typeof(int), typeof(PictureSource), new PropertyMetadata(76));

    public static string? GetPath(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string?)element.GetValue(PathProperty);
    }

    public static void SetPath(DependencyObject element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(PathProperty, value);
    }

    public static int GetWidth(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (int)element.GetValue(WidthProperty);
    }

    public static void SetWidth(DependencyObject element, int value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(WidthProperty, value);
    }

    private static async void OnPathChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Image image)
        {
            return;
        }

        image.Source = null;
        if (e.NewValue is not string path)
        {
            return;
        }

        var width = GetWidth(image);
        var picture = await Task.Run(() => Read(path, width));
        if (GetPath(image) == path)
        {
            image.Source = picture;
        }
    }

    private static BitmapImage? Read(string path, int width)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var size = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
            file.Position = 0;
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = file;
            picture.DecodePixelWidth = Math.Min(size, width);
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
