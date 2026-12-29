namespace Sforge.App.ViewModels;

/// <summary>
/// Says whether a card that appeared or moved by itself still refuses presses (arrival-guard): for half a second, so a
/// click meant for what was there before does not answer it.
/// </summary>
public sealed class ArrivalClock(TimeProvider time)
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(500);

    private long? _arrived;

    /// <summary>True while presses do not count.</summary>
    public bool IsHolding => _arrived is { } at && time.GetElapsedTime(at) < HoldTime;

    /// <summary>The card appeared or moved without the developer.</summary>
    public void Arrive() => _arrived = time.GetTimestamp();

    /// <summary>
    /// Call before a list changes from <paramref name="shown"/> to <paramref name="wanted"/> by itself: a card that is new,
    /// or that no longer has the same cards above it, arrives. So do the cards of <paramref name="changed"/>, whose content
    /// moved by itself, and what is below them.
    /// </summary>
    internal static void Mark(IReadOnlyList<object> shown, IReadOnlyList<object> wanted, IReadOnlyCollection<object> changed)
    {
        var isSame = true;
        for (var i = 0; i < wanted.Count; i++)
        {
            isSame = isSame && i < shown.Count && ReferenceEquals(shown[i], wanted[i]) && !changed.Contains(wanted[i]);
            if (!isSame && wanted[i] is IArriving card)
            {
                card.Arrival.Arrive();
            }
        }
    }
}

/// <summary>A card that <c>views:ArrivalGuard</c> protects.</summary>
public interface IArriving
{
    ArrivalClock Arrival { get; }

    /// <summary>A press came while <see cref="ArrivalClock.IsHolding"/> and did not count.</summary>
    void OnEarlyPress();
}
