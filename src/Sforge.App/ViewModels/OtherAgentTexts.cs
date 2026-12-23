using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>What the app says before a message starts a second agent in a workspace, by whose agent works there already (visiting-agent-link).</summary>
internal static class OtherAgentTexts
{
    /// <summary>The composer's warning; null when no other agent works there.</summary>
    public static string? Warning(Localizer localizer, OtherAgent agent) => agent switch
    {
        OtherAgent.Terminal => localizer.Get("chat.terminalWarning"),
        OtherAgent.AppChat => localizer.Get("chat.visitorWarning"),
        _ => null,
    };

    /// <summary>The question before the send.</summary>
    public static string Question(Localizer localizer, OtherAgent agent) =>
        localizer.Get(agent == OtherAgent.AppChat ? "chat.confirm.visitorQuestion" : "chat.confirm.question");
}
