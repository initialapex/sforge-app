using Sforge.App.Core.Groups;

namespace Sforge.App.ViewModels;

/// <summary>What the main window needs for repository groups.</summary>
public sealed record GroupServices(
    IGroupStore Store,
    IOpenGroup Open,
    Func<RepositoryGroup?, GroupEditorViewModel> CreateEditor,
    OverviewViewModel Overview,
    IOpenTargets Targets,
    WorkspacesViewModel? Workspaces = null,
    WorkspaceDetailViewModel? Detail = null);
