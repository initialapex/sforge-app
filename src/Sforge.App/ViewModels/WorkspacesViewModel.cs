using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>One segment of the six-segment phase bar.</summary>
public enum PhaseSegment
{
    Todo,
    Done,
    Current,
}

/// <summary>
/// The workspace list (screen B, APP-15): the hub's workspaces grouped 等你 / 執行中 / 閒置, with the refresh status
/// and button in the page header. A singleton that subscribes to the hub once (threading-and-lifetime decision).
/// </summary>
public partial class WorkspacesViewModel : ObservableObject
{
    public WorkspacesViewModel(ForgeHub hub, IWorkspaceSource source, Localizer localizer, TimeProvider time)
    {
        Title = localizer.Get("nav.workspaces");
        throw new NotImplementedException();
    }

    public string Title { get; }

    public string Lead => throw new NotImplementedException();

    public string RefreshLabel => throw new NotImplementedException();

    public string LoadingText => throw new NotImplementedException();

    public string EmptyText => throw new NotImplementedException();

    /// <summary>The groups that have workspaces, in the order 等你, 執行中, 閒置.</summary>
    public ObservableCollection<WorkspaceGroupViewModel> Groups { get; } = [];

    /// <summary>The number of workspaces, shown next to the title.</summary>
    [ObservableProperty]
    private int _count;

    /// <summary>"剛剛更新", "3 分鐘前更新", or "正在更新…"; empty before the first list.</summary>
    [ObservableProperty]
    private string _refreshText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>"無法讀取工作區：…" after a failed list; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    [RelayCommand]
    private Task RefreshAsync() => throw new NotImplementedException();
}

/// <summary>A state group of the list: its key (waiting, running, idle), title, count, and rows.</summary>
public sealed record WorkspaceGroupViewModel(string Key, string Title, int Count, IReadOnlyList<WorkspaceRowViewModel> Rows)
{
    public string AutomationId => $"WorkspaceGroup-{Key}";
}

/// <summary>
/// One row of the list. <see cref="TimeText"/> is "最後更新 …" when the workspace has a session, null otherwise;
/// <see cref="ShowTerminal"/> marks a workspace whose sessions were started in a terminal.
/// </summary>
public sealed record WorkspaceRowViewModel(
    string Id,
    string Title,
    string Type,
    bool ShowTerminal,
    string TerminalText,
    string PhaseText,
    IReadOnlyList<PhaseSegment> Segments,
    string StateKey,
    string StateText,
    string? TimeText);
