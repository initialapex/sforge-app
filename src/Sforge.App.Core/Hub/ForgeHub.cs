namespace Sforge.App.Core.Hub;

/// <summary>Applies one input to a snapshot: the only place the hub's state changes.</summary>
public static class HubReducer
{
    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input) =>
        throw new NotImplementedException();
}

/// <summary>
/// The app's state hub (APP-17, APP-24): sources hand it inputs, screens subscribe to <see cref="Changed"/>. Inputs
/// are applied on the SynchronizationContext the hub was created on (inline when there is none), so handlers run
/// on that thread in input order.
/// </summary>
public sealed class ForgeHub
{
    public ForgeHub(SynchronizationContext? context) => throw new NotImplementedException();

    public event EventHandler<HubChangedEventArgs>? Changed;

    public HubState State => throw new NotImplementedException();

    public void Apply(HubInput input) => throw new NotImplementedException();

    // Keeps the compiler quiet about the unused event until the hub is implemented.
    private void Raise(HubChangedEventArgs args) => Changed?.Invoke(this, args);
}
