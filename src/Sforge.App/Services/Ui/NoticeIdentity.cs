using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Sforge.App.Services.Ui;

/// <summary>
/// What Windows knows the notices of one data folder by, registered for the current user (notice-identity decision). It is
/// for the notices only, never the AppUserModelID of the process, so a pinned taskbar button keeps working.
/// </summary>
/// <param name="Folder">The data folder, normalized.</param>
/// <param name="AppId">The AppUserModelID of the notices.</param>
/// <param name="DisplayName">The name on the notices and in the Windows notification settings.</param>
/// <param name="ActivatorId">The COM class that a click calls.</param>
/// <param name="Command">What Windows starts for a click while no app runs.</param>
public sealed record NoticeIdentity(string Folder, string AppId, string DisplayName, Guid ActivatorId, string Command)
{
    private const string BaseId = "Sforge.App";
    private const string AppIds = @"Software\Classes\AppUserModelId";
    private const string Classes = @"Software\Classes\CLSID";

    // Marks a key as ours, with the data folder it is for.
    private const string FolderValue = "SforgeDataFolder";

    public static NoticeIdentity Of(string dataRoot, string defaultRoot, string exe)
    {
        var folder = Normalize(dataRoot);
        var isDefault = string.Equals(folder, Normalize(defaultRoot), StringComparison.OrdinalIgnoreCase);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("sforge-app-notices|" + folder.ToUpperInvariant()));

        // A backslash before the closing quote would escape it; only a drive's root still ends with one.
        var argument = folder.EndsWith('\\') ? folder + "\\" : folder;
        return new NoticeIdentity(
            folder,
            isDefault ? BaseId : BaseId + "." + Convert.ToHexString(hash)[..16],
            isDefault ? "sforge" : $"sforge ({Path.GetFileName(folder)})",
            new Guid(hash.AsSpan(0, 16)),
            isDefault ? $"\"{exe}\"" : $"\"{exe}\" --data-dir \"{argument}\"");
    }

    /// <summary>Writes the registration below <paramref name="user"/> (HKEY_CURRENT_USER), also over that of another version.</summary>
    /// <param name="icon">The picture on the notices, a file; null shows the one Windows has for any program.</param>
    public void Register(RegistryKey user, string? icon = null)
    {
        using (var type = user.CreateSubKey($@"{Classes}\{ActivatorId:B}"))
        {
            type.SetValue(FolderValue, Folder);
            using var server = type.CreateSubKey("LocalServer32");
            server.SetValue(null, Command);
        }

        using var app = user.CreateSubKey($@"{AppIds}\{AppId}");
        app.SetValue(FolderValue, Folder);
        app.SetValue("DisplayName", DisplayName);
        app.SetValue("CustomActivator", ActivatorId.ToString("B"));
        if (icon is not null)
        {
            app.SetValue("IconUri", icon);
        }
    }

    /// <summary>
    /// Removes the registrations whose data folder is gone, except this one's, and returns their AppIds. Only keys with our
    /// own value are touched.
    /// </summary>
    public IReadOnlyList<string> RemoveOrphans(RegistryKey user, Func<string, bool> folderExists)
    {
        List<string> removed = [];
        using var apps = user.OpenSubKey(AppIds, writable: true);
        foreach (var id in apps?.GetSubKeyNames().Where(n => n.StartsWith(BaseId, StringComparison.OrdinalIgnoreCase)) ?? [])
        {
            string? folder;
            string? activator;
            using (var app = apps!.OpenSubKey(id))
            {
                folder = app?.GetValue(FolderValue) as string;
                activator = app?.GetValue("CustomActivator") as string;
            }

            if (folder is null || string.Equals(folder, Folder, StringComparison.OrdinalIgnoreCase) || folderExists(folder))
            {
                continue;
            }

            using (var classes = user.OpenSubKey(Classes, writable: true))
            {
                if (Guid.TryParse(activator, out var type) && IsOurs(classes, type.ToString("B"), folder))
                {
                    classes!.DeleteSubKeyTree(type.ToString("B"), throwOnMissingSubKey: false);
                }
            }

            apps.DeleteSubKeyTree(id, throwOnMissingSubKey: false);
            removed.Add(id);
        }

        return removed;
    }

    private static bool IsOurs(RegistryKey? classes, string name, string folder)
    {
        using var key = classes?.OpenSubKey(name);
        return string.Equals(key?.GetValue(FolderValue) as string, folder, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
}
