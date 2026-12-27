using CommunityToolkit.Mvvm.ComponentModel;

namespace Sforge.App.ViewModels;

/// <summary>What a figure on the stage does and how it looks (figure-states decision); the accepted mockup draws each.</summary>
[Flags]
public enum FigureLook
{
    None = 0,

    /// <summary>It does its work, 8 frames a second.</summary>
    Work = 1,

    /// <summary>It sits beside a terminal until its background command ends.</summary>
    Wait = 1 << 1,

    /// <summary>Nothing new for long: faded, and it does not move at all.</summary>
    Stale = 1 << 2,

    /// <summary>It waves at the developer.</summary>
    Need = 1 << 3,

    Idle = 1 << 4,

    /// <summary>The lead ended its turn by itself.</summary>
    Stopped = 1 << 5,

    /// <summary>The lead ended with an error: only its place is left.</summary>
    Gone = 1 << 6,

    /// <summary>A background command: a terminal without a figure.</summary>
    Command = 1 << 7,

    Sit = 1 << 8,
    Sleep = 1 << 9,

    /// <summary>With a cup of tea.</summary>
    Tea = 1 << 10,

    /// <summary>The eyes are shut.</summary>
    Shut = 1 << 11,
}

/// <summary>
/// One figure of the stage: <see cref="Id"/> is its agent's, <see cref="SpokenName"/> what a screen reader says, with what a
/// press does. <see cref="Chip"/> is the label of its state; <see cref="Sub"/> stands there without one.
/// </summary>
public sealed record StageFigureViewModel(string Id, string Name, FigureLook Look, string SpokenName)
{
    /// <summary>會議室 or 終端機; null for the app's own.</summary>
    public string? Source { get; init; }

    public string? Chip { get; init; }

    public string? Sub { get; init; }

    /// <summary>The last thing it said, in the bubble above it; null for none.</summary>
    public string? Speech { get; init; }
}

/// <summary>
/// The block above 內容 and 對話 (shared-stage decision): the status sentence, the phases, what else runs, the stage with
/// the figures, the result of the last verification and the list of agents, of the workspace on the right.
/// </summary>
public sealed partial class StageViewModel : ObservableObject
{
    /// <summary>
    /// Every figure of the shown workspace, the lead first and then the agents in the order they started; the view leaves out
    /// those that have no room.
    /// </summary>
    public IReadOnlyList<StageFigureViewModel> Figures => throw new NotImplementedException();
}
