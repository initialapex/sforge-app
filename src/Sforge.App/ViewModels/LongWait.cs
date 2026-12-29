namespace Sforge.App.ViewModels;

/// <summary>A wait that may be longer than a timer takes, which is about 49.7 days: it goes in steps.</summary>
internal static class LongWait
{
    private static readonly TimeSpan Longest = TimeSpan.FromDays(30);

    /// <summary>How long to set the timer for. When it runs out, what is left is read again and takes the next step.</summary>
    public static TimeSpan Step(TimeSpan left) => left < Longest ? left : Longest;
}
