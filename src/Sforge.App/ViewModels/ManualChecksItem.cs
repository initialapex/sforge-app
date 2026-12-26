using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// The manual cases of a workspace as one thing that waits, on the card of an expanded row: the cards of the 驗收 tab, and
/// the line about the lead below them.
/// </summary>
public sealed partial class ManualChecksItem : ObservableObject, IWaitItem
{
    private readonly Localizer _localizer;
    private readonly int _acts;

    internal ManualChecksItem(ManualChecksViewModel checks, Localizer localizer, TimeProvider time)
    {
        Checks = checks;
        _localizer = localizer;
        _acts = checks.Acts;
        Arrival = new ArrivalClock(time);
    }

    public ManualChecksViewModel Checks { get; }

    [ObservableProperty]
    private string _titleText = string.Empty;

    public string Matter => "manual:" + Checks.WorkspaceId;

    public string? TimeText => null;

    public bool IsWarning => false;

    public ArrivalClock Arrival { get; }

    /// <summary>這張卡剛出現… after a press that did not count; null otherwise.</summary>
    [ObservableProperty]
    private string? _earlyText;

    /// <summary>True once the developer judged a case since the item began to wait.</summary>
    internal bool IsJudgedHere => Checks.Acts != _acts;

    public void OnEarlyPress() => EarlyText = _localizer.Get("inbox.permission.early");

    /// <param name="waiting">How many cases wait; 0 when only the lead has to hear of them.</param>
    internal void Update(int waiting) =>
        TitleText = waiting > 0 ? _localizer.Format("wsSummary.now.manual", waiting) : _localizer.Get("wsSummary.now.undelivered");
}
