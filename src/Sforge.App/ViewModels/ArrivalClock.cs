namespace Sforge.App.ViewModels;

/// <summary>
/// Says whether a card that appeared or moved by itself still refuses presses (arrival-guard): for half a second, so a
/// click meant for what was there before does not answer it.
/// </summary>
public sealed class ArrivalClock(TimeProvider time)
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(500);

    /// <summary>True while presses do not count.</summary>
    public bool IsHolding => throw new NotImplementedException();

    /// <summary>The card appeared or moved without the developer.</summary>
    public void Arrive() => throw new NotImplementedException(time.ToString());
}

/// <summary>A card that <c>views:ArrivalGuard</c> protects.</summary>
public interface IArriving
{
    ArrivalClock Arrival { get; }

    /// <summary>A press came while <see cref="ArrivalClock.IsHolding"/> and did not count.</summary>
    void OnEarlyPress();
}
