using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media.Animation;

namespace Sforge.App.Tests;

/// <summary>
/// Keeps animations from starving the shared UI thread. The text boxes of closed views keep listening to its layout (the
/// toolkit's SmartHintBehavior), so late in a run one frame of a progress bar takes longer than the time between two frames,
/// and a test that waits for the thread to be idle waits forever.
/// </summary>
internal static class AnimationRate
{
    // The default can be set only before the first animation of the process, so no test helper is early enough.
    [ModuleInitializer]
    internal static void Lower() =>
        Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(5));
}
