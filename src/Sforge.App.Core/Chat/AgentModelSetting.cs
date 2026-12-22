using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Chat;

/// <summary>
/// The model of the agents this run starts from now on: the saved choice, and the one that <c>--claude-args</c> names,
/// which wins for the whole run (launch-override). The title bar's menu changes it; <see cref="Hub.AgentSessions"/>
/// reads it at each start.
/// </summary>
public sealed class AgentModelSetting
{
    /// <param name="settings">Where the choice is kept.</param>
    /// <param name="launchArguments">The arguments of <c>--claude-args</c>.</param>
    public AgentModelSetting(AppSettings settings, IReadOnlyList<string>? launchArguments = null)
    {
    }

    /// <summary>The saved choice.</summary>
    public AgentModel Saved => throw new NotImplementedException();

    /// <summary>The model that <c>--claude-args</c> names, as it was typed; null when it names none.</summary>
    public string? LaunchModel => throw new NotImplementedException();

    /// <summary>Saves the choice for the agents started from now on; a failed write throws and keeps the old choice.</summary>
    public void Save(AgentModel model) => throw new NotImplementedException();
}
