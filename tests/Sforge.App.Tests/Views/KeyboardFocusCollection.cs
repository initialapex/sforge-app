namespace Sforge.App.Tests.Views;

/// <summary>
/// Runs after the parallel tests: they share the STA thread and the keyboard focus, so another window that opens while one of
/// them drains the dispatcher would take the focus.
/// </summary>
[CollectionDefinition(nameof(KeyboardFocusCollection), DisableParallelization = true)]
public sealed class KeyboardFocusCollection;
