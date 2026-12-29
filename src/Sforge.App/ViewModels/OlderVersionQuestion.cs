using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>The question of a newer version while an older one runs on the same data folder (old-version-running decision).</summary>
public sealed class OlderVersionQuestion(Localizer localizer, string version, int agents)
{
    public string TitleText { get; } = localizer.Get("instance.older.title");

    public string QuestionText { get; } = localizer.Format("instance.older.text", version);

    /// <summary>How many agents stop with the older version; null when none works.</summary>
    public string? AgentsText { get; } = agents > 0 ? localizer.Format("instance.older.agents", agents) : null;

    public string EndText { get; } = localizer.Get("instance.older.end");

    public string CancelText { get; } = localizer.Get("instance.older.cancel");

    /// <summary>The same question about versions before 0.6.0, which tell only how many conversations are open (old-app-conversations).</summary>
    public static OlderVersionQuestion ForConversations(Localizer localizer, string version, int conversations) =>
        throw new NotImplementedException();
}
