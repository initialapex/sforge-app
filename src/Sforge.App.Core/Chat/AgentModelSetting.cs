using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Chat;

/// <summary>
/// The model of the agents this run starts from now on: the saved choice, and the one that <c>--claude-args</c> names,
/// which wins for the whole run (launch-override). The title bar's menu changes it; <see cref="Hub.AgentSessions"/>
/// reads it at each start.
/// </summary>
public sealed class AgentModelSetting
{
    private const string ModelOption = "--model";

    private readonly AppSettings _settings;

    // Volatile: open_task starts agents on the permission broker's thread, the menu saves on the UI thread.
    private volatile AgentModel _saved;

    /// <param name="settings">Where the choice is kept.</param>
    /// <param name="launchArguments">The arguments of <c>--claude-args</c>.</param>
    public AgentModelSetting(AppSettings settings, IReadOnlyList<string>? launchArguments = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _saved = settings.LoadModel();
        LaunchModel = LastModelOf(launchArguments ?? []);
    }

    /// <summary>The saved choice.</summary>
    public AgentModel Saved => _saved;

    /// <summary>The model that <c>--claude-args</c> names, as it was typed; null when it names none.</summary>
    public string? LaunchModel { get; }

    /// <summary>Saves the choice for the agents started from now on; a failed write throws and keeps the old choice.</summary>
    public void Save(AgentModel model)
    {
        _settings.SaveModel(model);
        _saved = model;
    }

    // claude takes the last --model it gets, in either spelling.
    private static string? LastModelOf(IReadOnlyList<string> arguments)
    {
        string? model = null;
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] == ModelOption && i + 1 < arguments.Count)
            {
                model = arguments[++i];
            }
            else if (arguments[i].StartsWith(ModelOption + "=", StringComparison.Ordinal))
            {
                model = arguments[i][(ModelOption.Length + 1)..];
            }
        }

        return string.IsNullOrWhiteSpace(model) ? null : model;
    }
}
