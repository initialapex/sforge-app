using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>What a failed agent left behind (failure-last-line): its exit code, the last line it wrote, and the kept output.</summary>
public sealed partial class FailureOutputViewModel : ObservableObject
{
    private readonly Localizer _localizer;
    private readonly IClipboardService? _clipboard;

    public FailureOutputViewModel(int exitCode, string? output, Localizer localizer, IClipboardService? clipboard)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        _clipboard = clipboard;
        LastLine = LastLineOf(output);
        Output = OutputOf(output);
        ExitCodeText = localizer.Format("failure.exitCode", exitCode.ToString(CultureInfo.InvariantCulture));
        LastOutputLabel = localizer.Get("failure.last");
        NoOutputText = LastLine is null ? localizer.Get("failure.none") : null;
        KeptText = localizer.Get("failure.kept");
        CopyLabel = localizer.Get("chat.copy.error");
    }

    public string ExitCodeText { get; }

    /// <summary>最後的輸出. It never says that the line is the cause.</summary>
    public string LastOutputLabel { get; }

    public string? LastLine { get; }

    /// <summary>沒有留下任何輸出。 when stderr is empty; null otherwise.</summary>
    public string? NoOutputText { get; }

    public string? Output { get; }

    /// <summary>最多保留最後 4096 字: the output may have been longer.</summary>
    public string KeptText { get; }

    /// <summary>複製錯誤輸出.</summary>
    public string CopyLabel { get; }

    /// <summary>顯示更多輸出 or 收合.</summary>
    public string ToggleText => _localizer.Get(IsExpanded ? "chat.me.collapse" : "failure.more");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    private bool _isExpanded;

    /// <summary>已複製錯誤輸出, or that Windows refused it; null before a copy.</summary>
    [ObservableProperty]
    private string? _copyText;

    /// <summary>The last line of an output that is not blank; null when there is none.</summary>
    internal static string? LastLineOf(string? output) => output?.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0);

    /// <summary>The kept output up to its last line that is not blank; null when there is none.</summary>
    internal static string? OutputOf(string? output) => output?.TrimEnd() is { Length: > 0 } kept ? kept : null;

    [RelayCommand]
    private void Toggle()
    {
        IsExpanded = !IsExpanded;
        CopyText = null;
    }

    [RelayCommand]
    private void Copy()
    {
        if (Output is not null)
        {
            CopyText = _localizer.Get(_clipboard?.TrySetText(Output) == true ? "chat.copied.error" : "clipboard.failed");
        }
    }
}
