namespace Sforge.App.Core.Chat;

/// <summary>
/// The permission modes of claude that the app offers (mode-list): ask for everything, accept file edits, or let
/// claude's classifier pass safe actions (auto, the default for new sessions: default-mode).
/// </summary>
public enum PermissionMode
{
    Manual,
    AcceptEdits,
    Auto,
}

/// <summary>The way claude names a <see cref="PermissionMode"/> on its command line and in <c>set_permission_mode</c>.</summary>
public static class PermissionModes
{
    /// <summary>The value of <c>--permission-mode</c> and of <c>set_permission_mode</c>: <c>manual</c>, <c>acceptEdits</c> or <c>auto</c>.</summary>
    public static string ToCliValue(this PermissionMode mode) => mode switch
    {
        PermissionMode.Manual => "manual",
        PermissionMode.AcceptEdits => "acceptEdits",
        PermissionMode.Auto => "auto",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    /// <summary>The mode a CLI value names; null for any other value (such as <c>bypassPermissions</c>).</summary>
    public static PermissionMode? Parse(string? value) => value switch
    {
        "manual" => PermissionMode.Manual,
        "acceptEdits" => PermissionMode.AcceptEdits,
        "auto" => PermissionMode.Auto,
        _ => null,
    };
}

/// <summary>
/// Where the default mode of new sessions is kept (default-source, settings-file): the key <c>permissionMode</c> of the
/// app's settings.json.
/// </summary>
public interface IPermissionModeStore
{
    /// <summary>The saved default; <see cref="PermissionMode.Auto"/> when nothing usable is saved.</summary>
    PermissionMode LoadPermissionMode();

    /// <summary>Saves the default and keeps the file's other settings; a failed write throws the file system's exception.</summary>
    void SavePermissionMode(PermissionMode mode);
}

/// <summary>
/// A switch of a running session's permission mode that did not happen (live-switch): claude answered with an error,
/// did not answer within 10 s, or does not run. <see cref="Reason"/> says which, in claude's words when it gave some.
/// </summary>
public sealed class PermissionModeException : Exception
{
    public PermissionModeException()
        : this("The permission mode was not switched.")
    {
    }

    public PermissionModeException(string reason)
        : base(reason)
    {
    }

    public PermissionModeException(string reason, Exception innerException)
        : base(reason, innerException)
    {
    }

    /// <summary>Why the switch did not happen.</summary>
    public string Reason => Message;
}
