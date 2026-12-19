using Sforge.App.Core.Sketches;

namespace Sforge.App.Services;

/// <summary>
/// Draws a sketch into a PNG for the agent (handoff-format decision): the base image at its own pixel size (a blank
/// base 1280×720) with the boxes, their labels and the strokes on it. WPF does the drawing, so the ViewModels see
/// only this interface.
/// </summary>
public interface ISketchRenderer
{
    /// <summary>The PNG bytes of <paramref name="sketch"/>; <paramref name="baseImage"/> is the captured mockup, null for a blank base.</summary>
    byte[] Render(SketchDocument sketch, byte[]? baseImage);
}
