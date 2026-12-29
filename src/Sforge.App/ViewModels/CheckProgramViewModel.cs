using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Sforge.App.ViewModels;

/// <summary>What the line of the program above the manual cards says (mockup decision).</summary>
public enum CheckProgramState
{
    /// <summary>程式還沒開啟.</summary>
    Ready,

    /// <summary>The command runs and no window has shown yet.</summary>
    Opening,

    Running,

    /// <summary>The command ended well and left no window.</summary>
    Done,

    /// <summary>The program runs, of an older version than HEAD.</summary>
    Outdated,

    /// <summary>The program was asked to close and is still there after 5 s.</summary>
    NotClosing,

    /// <summary>The command failed before a window showed.</summary>
    Failed,

    /// <summary>The program ended with an error after its window had shown.</summary>
    Crashed,
}

/// <summary>The program that the developer checks: opens it with the project's run command and follows it.</summary>
public sealed partial class CheckProgramViewModel : ObservableObject
{
    /// <summary>How long a program has to close before the line says that it did not (close-method decision).</summary>
    public static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(5);

    public CheckProgramState State => throw new NotImplementedException();

    /// <summary>False without a run command, without manual cases and before phase verify.</summary>
    public bool IsShown => throw new NotImplementedException();

    /// <summary>ChecksProgramText.</summary>
    public string Text => throw new NotImplementedException();

    /// <summary>ChecksProgramDetail; null when the state has none.</summary>
    public string? Detail => throw new NotImplementedException();

    /// <summary>ChecksProgramTime while it opens; null otherwise.</summary>
    public string? TimeText => throw new NotImplementedException();

    /// <summary>ChecksProgramVersion; null when nothing was opened.</summary>
    public string? VersionText => throw new NotImplementedException();

    /// <summary>ChecksProgramLastLine; null when the state shows none.</summary>
    public string? LastLine => throw new NotImplementedException();

    /// <summary>開啟程式, and what 開始驗收 does: runs the command unless it runs already (start-again decision).</summary>
    [RelayCommand]
    private void Open() => throw new NotImplementedException();

    [RelayCommand]
    private void Cancel() => throw new NotImplementedException();

    [RelayCommand]
    private void Switch() => throw new NotImplementedException();

    [RelayCommand]
    private void Reopen() => throw new NotImplementedException();

    [RelayCommand]
    private void Retry() => throw new NotImplementedException();

    [RelayCommand]
    private void Copy() => throw new NotImplementedException();
}
