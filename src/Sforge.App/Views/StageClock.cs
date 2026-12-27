using Sforge.App.Services;

namespace Sforge.App.Views;

/// <summary>
/// The one timer of the figures (figure-frames decision): it draws them <see cref="FramesPerSecond"/> times a second, and
/// not at all while nobody can see the stage, no figure moves, or Windows' animation effects are off.
/// </summary>
public sealed class StageClock
{
    public const int FramesPerSecond = 8;

    public StageClock(TimeProvider time, IMotionPreference motion)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(motion);
    }

    /// <summary>How often the moving figures were drawn since the app started.</summary>
    public int Frames => throw new NotImplementedException();
}
