namespace Sforge.App.Core.Hub;

/// <summary>Whether the main window is the active one; every workspace source lists less often while it is not (foreground-signal decision).</summary>
public interface IAppForeground
{
    bool IsForeground { get; }

    /// <summary>Raised after <see cref="IsForeground"/> changed, on the thread that changed it.</summary>
    event EventHandler? Changed;
}

/// <summary>Holds what the main window last said of itself.</summary>
public sealed class AppForeground : IAppForeground
{
    private volatile bool _isForeground;

    public event EventHandler? Changed;

    public bool IsForeground => _isForeground;

    public void Set(bool isForeground)
    {
        if (_isForeground != isForeground)
        {
            _isForeground = isForeground;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
