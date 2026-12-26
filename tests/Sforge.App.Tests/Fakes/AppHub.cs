using System.Reflection;
using System.Windows.Threading;
using Sforge.App.Core.Hub;

namespace Sforge.App.Tests.Fakes;

/// <summary>Makes the hub of a harness take its inputs as the app's does.</summary>
/// <remarks>
/// The app gives the hub the context of its start. WPF hands every dispatcher operation a context of its own, so the hub never
/// finds itself on the one it has and applies every input a moment later, also one from the thread of the views. The hubs of
/// the harnesses have no context and apply at once.
/// </remarks>
internal static class AppHub
{
    /// <summary>From now on an input is applied once the caller has returned to the dispatcher.</summary>
    public static void Defer(ForgeHub hub)
    {
        // The parameter of the primary constructor.
        var context = typeof(ForgeHub).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Single(f => f.FieldType == typeof(SynchronizationContext));
        context.SetValue(hub, new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
    }
}
