using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Sforge.App.ViewModels;

/// <summary>The agent that stopped, below the banner's message: what it said last, and a reply (screens decision).</summary>
public sealed partial class PausedAgentViewModel : ObservableObject
{
    /// <summary>All of the last text; null when there is none to show.</summary>
    [ObservableProperty]
    private string? _text;

    /// <summary>The end of the text, at most 3 lines; what shows while it is folded.</summary>
    [ObservableProperty]
    private string? _tailText;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _replyText = string.Empty;

    /// <summary>無法送出：…; the reply stays in the box. Null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    private bool CanSend => false;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsync() => Task.CompletedTask;
}
