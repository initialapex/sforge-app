using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Sforge.App.ViewModels;

/// <summary>What a failed agent left behind (failure-last-line): its exit code, the last line it wrote, and the kept output.</summary>
public sealed partial class FailureOutputViewModel : ObservableObject
{
    public string ExitCodeText => throw new NotImplementedException();

    /// <summary>最後的輸出. It never says that the line is the cause.</summary>
    public string LastOutputLabel => throw new NotImplementedException();

    public string? LastLine => throw new NotImplementedException();

    /// <summary>沒有留下任何輸出。 when stderr is empty; null otherwise.</summary>
    public string? NoOutputText => throw new NotImplementedException();

    public string? Output => throw new NotImplementedException();

    /// <summary>顯示更多輸出 or 收合.</summary>
    public string ToggleText => throw new NotImplementedException();

    [ObservableProperty]
    private bool _isExpanded;

    [RelayCommand]
    private void Toggle() => throw new NotImplementedException(ToggleText);

    [RelayCommand]
    private void Copy() => throw new NotImplementedException(Output);
}
