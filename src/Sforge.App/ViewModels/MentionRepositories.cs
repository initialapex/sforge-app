using Sforge.App.Core.Hub;
using Sforge.App.Core.Mentions;

namespace Sforge.App.ViewModels;

/// <summary>The repositories whose files a message box can mark (mention-search-folders).</summary>
internal static class MentionRepositories
{
    /// <summary>
    /// The repository at <paramref name="own"/> first, searched in <paramref name="folder"/>, then the other ones of the open
    /// group in the developer's own folders, by the names the app shows. Empty while no repository is open.
    /// </summary>
    /// <param name="own">Null: the current repository.</param>
    /// <param name="folder">Where the agent works, as a workspace's worktree; null: the repository's own folder.</param>
    public static IReadOnlyList<MentionRepository> Of(HubState state, string? own = null, string? folder = null)
    {
        if ((own ?? state.RepositoryPath) is not { } first || state.RepositoryPath is not { } current)
        {
            return [];
        }

        string[] folders = [current, .. state.Others.Keys.Order(StringComparer.OrdinalIgnoreCase)];
        var names = RepositoryNames.Keys(folders);
        return [.. folders
            .Select((path, i) => RepositoryPaths.Same(path, first) ? new MentionRepository(names[i], folder ?? path) : new MentionRepository(names[i], path))
            .OrderBy(r => !RepositoryPaths.Same(r.Folder, folder ?? first))];
    }

    /// <summary>The same for the conversation of a workspace, or of a chat while <paramref name="workspaceId"/> is null.</summary>
    public static IReadOnlyList<MentionRepository> OfConversation(HubState state, string? workspaceId) =>
        Of(state, folder: state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal))?.Path);
}
