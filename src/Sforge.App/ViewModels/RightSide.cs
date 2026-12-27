using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>What stands beside the workspace list.</summary>
public enum RightSideKind
{
    None,
    Content,
    Chat,
}

/// <summary>
/// What the right of the workspaces page shows, and whose it is (right-side-structure decision). The content and the chat
/// say here that they were opened, from whichever page; the list selects the row of it.
/// </summary>
public sealed class RightSide(INavigationService? navigation = null)
{
    public RightSideKind Kind { get; private set; }

    /// <summary>A finished workshop: its row is one of 已結束.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>The workspace, or the chat without one; null while nothing shows.</summary>
    internal WaitAddress? Address { get; private set; }

    public event EventHandler? Changed;

    /// <summary>Something was opened, also what showed already; after <see cref="Changed"/>.</summary>
    public event EventHandler? Opened;

    /// <summary>Shows it, on the workspaces page.</summary>
    internal void Open(RightSideKind kind, WaitAddress address, bool isFinished = false)
    {
        Set(kind, address, isFinished);
        Opened?.Invoke(this, EventArgs.Empty);
        navigation?.NavigateTo<WorkspacesViewModel>();
    }

    /// <summary>The chat that shows has its workspace now.</summary>
    internal void Rename(WaitAddress address)
    {
        if (Kind == RightSideKind.Chat)
        {
            Set(Kind, address, false);
        }
    }

    /// <summary>Nothing is selected.</summary>
    public void Clear() => Set(RightSideKind.None, null, false);

    private void Set(RightSideKind kind, WaitAddress? address, bool isFinished)
    {
        if ((Kind, Address, IsFinished) == (kind, address, isFinished))
        {
            return;
        }

        (Kind, Address, IsFinished) = (kind, address, isFinished);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
