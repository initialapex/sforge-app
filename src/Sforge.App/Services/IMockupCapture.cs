namespace Sforge.App.Services;

/// <summary>
/// The mockup as MockupView shows it right now (mockup-host, capture-scale): a PNG in physical pixels and the display
/// scale it was taken at, so the sketch can record DPI-independent units (pixels ÷ scale).
/// </summary>
public sealed record MockupShot(byte[] Png, int PixelWidth, int PixelHeight, double Scale);

/// <summary>Captures what MockupView (WebView2) shows; the ViewModels see only this interface.</summary>
public interface IMockupCapture
{
    /// <summary>The visible part of the shown mockup; null when no mockup is shown or loaded.</summary>
    Task<MockupShot?> CaptureAsync();
}
