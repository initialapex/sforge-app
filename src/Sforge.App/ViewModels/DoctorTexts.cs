using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;

namespace Sforge.App.ViewModels;

/// <summary>
/// The app's own texts for <c>sforge doctor</c> items (doctor-text decision): titles, reasons, and details by item id,
/// built from the item's facts; anything the table does not know shows the CLI's text as it is.
/// </summary>
internal static class DoctorTexts
{
    public static string Title(Localizer localizer, DoctorItem item) => AppTitle(localizer, item.Id, item.Facts) ?? item.Title;

    /// <summary>The title of an item id that may not be in the report (the target of waitsFor).</summary>
    public static string TitleOf(Localizer localizer, string id, DoctorReport report)
    {
        var item = report.Items.FirstOrDefault(i => i.Id == id);
        return item is null ? AppTitle(localizer, id, null) ?? id : Title(localizer, item);
    }

    public static string? Why(Localizer localizer, DoctorItem item)
    {
        if (item.Status == DoctorStatus.Ok)
        {
            return null;
        }

        return Text(localizer, "why." + item.Id) ?? (string.IsNullOrWhiteSpace(item.Why) ? null : item.Why);
    }

    public static string Status(Localizer localizer, string status) => Text(localizer, "check.status." + status) ?? status;

    /// <summary>
    /// The detail of an item. <paramref name="appExePath"/> and <paramref name="appExeVersion"/> are the CLI the app runs:
    /// the cli row names it when it is another file or another version than the doctor's cli item.
    /// </summary>
    public static string Detail(Localizer localizer, DoctorItem item, DoctorReport report, string? appExePath = null, string? appExeVersion = null)
    {
        if (item.Status == DoctorStatus.Wait && item.WaitsFor.Count > 0)
        {
            return localizer.Format("check.waitsFor", TitleOf(localizer, item.WaitsFor[0], report));
        }

        var detail = (item.Status == DoctorStatus.Ok ? OkDetail(localizer, item) : ProblemDetail(localizer, item)) ?? item.Detail;
        return item.Id == "cli" && appExeVersion is not null && IsOtherCli(item, appExePath, appExeVersion)
            ? detail + localizer.Format("detail.cli.app", appExeVersion)
            : detail;
    }

    // True when the CLI the app runs is another file or another version than the one the cli item checked.
    private static bool IsOtherCli(DoctorItem item, string? appExePath, string appExeVersion) =>
        !string.Equals(SlashFree(appExePath), SlashFree(Fact(item, "path")), StringComparison.OrdinalIgnoreCase)
        || !string.Equals(appExeVersion, Fact(item, "version"), StringComparison.Ordinal);

    /// <summary>The warning-red text when the CLI gave no report.</summary>
    public static string CliError(Localizer localizer, CheckOutcome outcome) => outcome.Problem switch
    {
        CheckProblem.CliNotFound => localizer.Format("check.cliNotFound", string.Join(" · ", outcome.Looked)),
        CheckProblem.CliTooOld => localizer.Format("check.cliTooOld", outcome.ExePath ?? string.Empty),
        _ => localizer.Format("check.cliFailed", outcome.Message),
    };

    /// <summary>A fact, or null when the CLI did not give it.</summary>
    public static string? Fact(DoctorItem item, string name) =>
        item.Facts.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    /// <summary>The text of a key, or null when the table has no such key.</summary>
    public static string? Text(Localizer localizer, string key, params object[] args) =>
        Strings.Keys.Contains(key) ? localizer.Format(key, args) : null;

    private static string? AppTitle(Localizer localizer, string id, IReadOnlyDictionary<string, string>? facts)
    {
        if (id != "host-login")
        {
            return Text(localizer, "doctor." + id);
        }

        var tool = facts is not null && facts.TryGetValue("tool", out var t) ? t : null;
        return tool is "gh" or "glab" ? Text(localizer, "doctor.host-login." + tool) : Text(localizer, "doctor.host-login.platform");
    }

    private static string? OkDetail(Localizer localizer, DoctorItem item) => item.Id switch
    {
        "claude" when Fact(item, "version") is { } version && Fact(item, "minimum") is { } minimum => localizer.Format("detail.claude.ok", version, minimum),
        "plugin" when Fact(item, "id") is { } id && Fact(item, "version") is { } version => localizer.Format("detail.plugin.ok", id, version),
        "cli" when Fact(item, "version") is { } version && Fact(item, "pinned") is { } pinned => localizer.Format("detail.cli.ok", version, pinned),
        "git" => Fact(item, "version"),
        "host-login" when (Fact(item, "host") ?? Fact(item, "platform")) is { } host => localizer.Format("detail.host-login.ok", host),
        "git-repo" => Fact(item, "root"),
        "sforge-config" => localizer.Get("detail.sforge-config.ok"),
        "git-hooks" => Fact(item, "hooksPath"),
        "repo-cli" => Fact(item, "recorded"),
        _ => null,
    };

    private static string? ProblemDetail(Localizer localizer, DoctorItem item) => (item.Id, item.Status) switch
    {
        ("git-repo", DoctorStatus.Block) => localizer.Get("detail.git-repo.block"),
        ("sforge-config", DoctorStatus.Block) => localizer.Get("detail.sforge-config.block"),
        ("sforge-config", DoctorStatus.Need) when Fact(item, "branch") is { } branch => localizer.Format("detail.sforge-config.need", branch),
        ("git-hooks", DoctorStatus.Need) => HooksDetail(localizer, item),
        ("repo-cli", DoctorStatus.Need) => Fact(item, "recorded") is { } recorded
            ? localizer.Format("detail.repo-cli.other", recorded, Fact(item, "expected") ?? string.Empty)
            : localizer.Get("detail.repo-cli.none"),
        _ => null,
    };

    private static string HooksDetail(Localizer localizer, DoctorItem item)
    {
        var hooksPath = Fact(item, "hooksPath");
        if (hooksPath is null)
        {
            return localizer.Get("detail.git-hooks.notSet");
        }

        return string.Equals(SlashFree(hooksPath), SlashFree(Fact(item, "expected")), StringComparison.OrdinalIgnoreCase)
            ? localizer.Get("detail.git-hooks.old")
            : localizer.Format("detail.git-hooks.other", hooksPath);
    }

    private static string? SlashFree(string? path) => path?.Replace('\\', '/').TrimEnd('/');
}
