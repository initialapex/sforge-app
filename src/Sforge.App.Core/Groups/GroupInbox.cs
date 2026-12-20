using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Groups;

/// <summary>One inbox item and the repository it belongs to.</summary>
public sealed record GroupInboxItem(string Repository, InboxSectionKey Section, InboxItem Item);

/// <summary>What waits in every repository of the group; <see cref="Count"/> is the sum of the inbox counts.</summary>
public sealed record GroupInbox(IReadOnlyList<GroupInboxItem> Items, int Count)
{
    /// <summary>
    /// The inboxes of the current repository and of the others by the same rule as the inbox page: section by section in
    /// the order of <see cref="InboxSectionKey"/>, and in a section the repositories in <paramref name="order"/>.
    /// </summary>
    public static GroupInbox Build(HubState state, IReadOnlyList<string> order) => throw new NotImplementedException();
}
