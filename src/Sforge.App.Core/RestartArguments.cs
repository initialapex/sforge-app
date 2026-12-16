namespace Sforge.App.Core;

/// <summary>The start-up arguments of the app that "restart now" starts.</summary>
public static class RestartArguments
{
    /// <summary>
    /// The arguments of <paramref name="options"/> without <c>--locale</c>, so the saved language applies, and with
    /// <c>--repo <paramref name="folder"/></c> when a folder is open (null: the start screen).
    /// </summary>
    public static IReadOnlyList<string> For(AppOptions options, string? folder) => throw new NotImplementedException();
}
