using System.Globalization;
using Sforge.App.Core.Localization;

namespace Sforge.App.Core;

/// <summary>
/// The start-up options of the app. <c>--data-dir &lt;folder&gt;</c> moves every file the app writes (so a test run
/// never touches the developer's own data); <c>--locale zh-TW|en</c> fixes the UI language instead of following
/// Windows; <c>--repo &lt;folder&gt;</c> opens that folder at start instead of the start screen; <c>--sforge &lt;exe&gt;</c>
/// is the sforge CLI to run before any other; <c>--group &lt;id&gt;</c> opens that repository group, at <c>--repo</c>.
/// </summary>
public sealed record AppOptions(string DataRoot, AppLocale? Locale, string? Repo = null, string? Sforge = null)
{
    /// <summary>The id of the repository group to open at start; null opens none.</summary>
    public string? Group { get; init; }

    /// <summary>
    /// Arguments added to every claude session (<c>--claude-args "&lt;arguments&gt;"</c>, split at spaces): the live checks
    /// keep the developer's Claude settings out with them. Empty in normal use.
    /// </summary>
    public IReadOnlyList<string> ClaudeArguments { get; init; } = [];

    /// <summary>
    /// After how long without a new action an agent counts as quiet (<c>--quiet-after &lt;seconds&gt;</c>), so that the live
    /// checks need not wait for the normal time.
    /// </summary>
    public TimeSpan QuietAfter { get; init; } = Hub.AgentStage.DefaultQuietAfter;

    /// <summary>
    /// The quick notes folder: <c>%USERPROFILE%\.sforge\notes</c>, or <c>&lt;data-dir&gt;\notes</c> when <c>--data-dir</c> is given.
    /// </summary>
    public string NotesFolder
    {
        // Parse sets it, as it knows whether --data-dir was given; a record built directly keeps the notes under DataRoot.
        get => field ?? Path.Combine(DataRoot, "notes");
        init;
    }

    /// <summary>The WebView2 user data folder.</summary>
    public string WebView2Folder => Path.Combine(DataRoot, "webview2");

    /// <summary>The data folder without <c>--data-dir</c>.</summary>
    public static string DefaultDataRoot(string userProfile) => Path.Combine(userProfile, ".sforge", "app");

    /// <summary>
    /// Reads the options from the command-line arguments (without the program path). Unknown arguments are
    /// ignored; a known option with a missing or wrong value throws <see cref="ArgumentException"/>.
    /// </summary>
    public static AppOptions Parse(IReadOnlyList<string> args, string userProfile)
    {
        ArgumentNullException.ThrowIfNull(args);
        var dataRoot = DefaultDataRoot(userProfile);
        var notesFolder = Path.Combine(userProfile, ".sforge", "notes");
        AppLocale? locale = null;
        string? repo = null;
        string? sforge = null;
        string? group = null;
        var quietAfter = Hub.AgentStage.DefaultQuietAfter;
        IReadOnlyList<string> claudeArguments = [];
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--data-dir":
                    dataRoot = Path.GetFullPath(ValueOf(args, ref i));
                    notesFolder = Path.Combine(dataRoot, "notes");
                    break;
                case "--locale":
                    locale = ValueOf(args, ref i) switch
                    {
                        "zh-TW" => AppLocale.TraditionalChinese,
                        "en" => AppLocale.English,
                        var other => throw new ArgumentException($"--locale takes zh-TW or en, not '{other}'."),
                    };
                    break;
                case "--repo":
                    repo = Path.GetFullPath(ValueOf(args, ref i));
                    break;
                case "--sforge":
                    sforge = Path.GetFullPath(ValueOf(args, ref i));
                    break;
                case "--group":
                    group = ValueOf(args, ref i);
                    break;
                case "--quiet-after":
                    var text = ValueOf(args, ref i);
                    quietAfter = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
                        ? TimeSpan.FromSeconds(seconds)
                        : throw new ArgumentException($"--quiet-after takes a number of seconds above 0, not '{text}'.");
                    break;
                case "--claude-args":
                    // Its value is a list of claude options, so it may start with "--".
                    claudeArguments = ValueOf(args, ref i, mayStartWithDashes: true).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    break;
            }
        }

        return new AppOptions(dataRoot, locale, repo, sforge) { Group = group, ClaudeArguments = claudeArguments, NotesFolder = notesFolder, QuietAfter = quietAfter };
    }

    private static string ValueOf(IReadOnlyList<string> args, ref int i, bool mayStartWithDashes = false)
    {
        var name = args[i];
        if (i + 1 >= args.Count || (!mayStartWithDashes && args[i + 1].StartsWith("--", StringComparison.Ordinal)))
        {
            throw new ArgumentException($"{name} needs a value.");
        }

        i++;
        return args[i];
    }
}
