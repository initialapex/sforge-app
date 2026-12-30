namespace Sforge.App.ViewModels;

/// <summary>
/// The action in each bubble of the stage: it stands for <see cref="Least"/> before the newest one takes its place
/// (action-hold decision).
/// </summary>
internal sealed class ActionHold(TimeProvider time)
{
    public static readonly TimeSpan Least = TimeSpan.FromSeconds(2);

    private readonly Dictionary<string, (string Text, long Since)> _shown = new(StringComparer.Ordinal);

    /// <summary>What the bubble of <paramref name="id"/> shows, and how long that still stands before <paramref name="newest"/> may show.</summary>
    public (string Text, TimeSpan Left) Show(string id, string newest)
    {
        if (_shown.TryGetValue(id, out var shown))
        {
            if (shown.Text == newest)
            {
                return (newest, TimeSpan.Zero);
            }

            if (Least - time.GetElapsedTime(shown.Since) is var left && left > TimeSpan.Zero)
            {
                return (shown.Text, left);
            }
        }

        _shown[id] = (newest, time.GetTimestamp());
        return (newest, TimeSpan.Zero);
    }

    /// <summary>Forgets every bubble but those of <paramref name="ids"/>: the others show no action now.</summary>
    public void Keep(IReadOnlyCollection<string> ids)
    {
        foreach (var gone in _shown.Keys.Except(ids).ToList())
        {
            _shown.Remove(gone);
        }
    }
}
