namespace Sforge.App.Core.Chat;

/// <summary>The model of newly started agents, as the title bar's menu offers it (model-list).</summary>
public enum AgentModel
{
    /// <summary>No <c>--model</c>: claude follows the developer's Claude Code settings.</summary>
    Default,
    Fable,
    Opus,
    Sonnet,
    Haiku,
}

/// <summary>The way claude names an <see cref="AgentModel"/> on its command line.</summary>
public static class AgentModels
{
    /// <summary>The alias for <c>--model</c>, which claude resolves to the newest model of the family; null for <see cref="AgentModel.Default"/>.</summary>
    public static string? ToCliValue(this AgentModel model) => model switch
    {
        AgentModel.Default => null,
        AgentModel.Fable => "fable",
        AgentModel.Opus => "opus",
        AgentModel.Sonnet => "sonnet",
        AgentModel.Haiku => "haiku",
        _ => throw new ArgumentOutOfRangeException(nameof(model), model, null),
    };

    /// <summary>The model an alias names; null for any other value (such as a full model name).</summary>
    public static AgentModel? Parse(string? value) => value switch
    {
        "fable" => AgentModel.Fable,
        "opus" => AgentModel.Opus,
        "sonnet" => AgentModel.Sonnet,
        "haiku" => AgentModel.Haiku,
        _ => null,
    };
}
