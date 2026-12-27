using System.IO;
using System.Text.Json;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;

namespace Sforge.App.ViewModels;

/// <summary>A repository of the open group. <see cref="StateText"/>: why it cannot be read, or how much waits there; null when neither is.</summary>
public sealed record RepositoryStatus(string Key, string Path, bool IsUnreadable, int WaitingCount, string? StateText);

/// <summary>
/// What the window's title bar and its switches need of the open repository group. It follows the hub and the group, and
/// raises <see cref="Changed"/> after each of their changes.
/// </summary>
public sealed class GroupStatus
{
    private const string DefaultBase = "develop";

    private readonly ForgeHub _hub;
    private readonly IOpenGroup _groups;
    private readonly IFileSystem _files;
    private readonly Localizer _localizer;

    // The base branches the copies for the agents follow, by repository; read on request, not on every change.
    private readonly Dictionary<string, string> _baseBranches = new(RepositoryPaths.Comparer);

    public GroupStatus(ForgeHub hub, IOpenGroup groups, IFileSystem files, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(groups);
        _hub = hub;
        _groups = groups;
        _files = files;
        _localizer = localizer;
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Build(e.State);
            }
        };
        groups.Changed += (_, _) => ReadBaseBranches();
        ReadBaseBranches();
    }

    public event EventHandler? Changed;

    /// <summary>The repositories in the group's order; empty without a group.</summary>
    public IReadOnlyList<RepositoryStatus> Repositories { get; private set; } = [];

    /// <summary>Which repositories an agent started now can read; empty without a group.</summary>
    public string AgentsReadText { get; private set; } = string.Empty;

    /// <summary>True when the folder of a repository is there.</summary>
    public bool FolderExists(string repository) => _files.DirectoryExists(repository);

    /// <summary>Reads again which branch the agents' copy of each repository follows.</summary>
    public void ReadBaseBranches()
    {
        _baseBranches.Clear();
        foreach (var folder in _groups.Current?.Folders ?? [])
        {
            _baseBranches[folder] = BaseBranchOf(folder);
        }

        Build(_hub.State);
    }

    private string BaseBranchOf(string repository)
    {
        try
        {
            if (_files.ReadAllText(Path.Combine(repository, ".sforge.json")) is { Length: > 0 } text)
            {
                using var config = JsonDocument.Parse(text);
                if (config.RootElement.ValueKind == JsonValueKind.Object
                    && config.RootElement.TryGetProperty("baseBranch", out var value)
                    && value.ValueKind == JsonValueKind.String
                    && value.GetString() is { Length: > 0 } branch)
                {
                    return branch;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // The check page says what is wrong with the file; this line only names a branch.
        }

        return DefaultBase;
    }

    private void Build(HubState state)
    {
        var group = _groups.Current;
        var parts = group is null ? [] : GroupRepository.Of(state, group, _files);
        Repositories = [.. parts.Select(p => new RepositoryStatus(
            p.Key,
            p.Path,
            p.IsUnreadable,
            p.IsUnreadable ? 0 : p.WaitingCount,
            p.IsUnreadable ? p.UnreadableText(_localizer)
                : p.WaitingCount > 0 ? _localizer.Format("repo.waits", p.WaitingCount)
                : null))];
        AgentsReadText = group is null ? string.Empty : AgentsRead(group, parts);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private string AgentsRead(RepositoryGroup group, List<GroupRepository> parts)
    {
        var others = parts.Where(p => p is { IsCurrent: false, IsMissing: false }).ToList();
        var bases = others.Select(p => _baseBranches.GetValueOrDefault(p.Path, DefaultBase)).ToList();
        return !group.AgentsRead ? _localizer.Get("agentsRead.off")
            : others.Count == 0 ? _localizer.Get("agentsRead.none")
            : bases.Distinct(StringComparer.Ordinal).Count() == 1 ? _localizer.Format("agentsRead.same", Join(others.Select(p => p.Key)), bases[0])
            : _localizer.Format("agentsRead.mixed", Join(others.Select((p, i) => _localizer.Format("agentsRead.branch", p.Key, bases[i]))));
    }

    private string Join(IEnumerable<string> names) => string.Join(_localizer.Get("inbox.verify.separator"), names);
}
