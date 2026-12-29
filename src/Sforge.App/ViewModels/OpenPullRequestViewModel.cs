using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The PR or MR of the shown workspace that is not merged yet: its button in the banner, and the one that tells the lead that
/// it is merged, which the app cannot always see (merged-button decision).
/// </summary>
public sealed partial class OpenPullRequestViewModel : ObservableObject
{
    private readonly Localizer _localizer;
    private readonly ILinkOpener? _links;
    private readonly Func<string?> _question;
    private readonly Func<string, Task<string?>> _send;
    private PrCard? _card;

    /// <param name="question">What to ask before a send beside another agent; null when none works there.</param>
    /// <param name="send">Sends the message and returns why the lead did not get it; null when it did.</param>
    internal OpenPullRequestViewModel(Localizer localizer, ILinkOpener? links, Func<string?> question, Func<string, Task<string?>> send)
    {
        _localizer = localizer;
        _links = links;
        _question = question;
        _send = send;
    }

    /// <summary>開啟 PR #62 ↗ (DetailOpenPr).</summary>
    [ObservableProperty]
    private string? _openText;

    /// <summary>True while the workspace waits for the merge, not while its agent works.</summary>
    [ObservableProperty]
    private bool _isWaiting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MergedText))]
    private bool _isLeadRunning;

    /// <summary>無法送出：…, or the question before a send beside another agent; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>True while another agent works there and the next press sends anyway.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MergedText))]
    private bool _isConfirming;

    /// <summary>已合併，請 lead 收尾, 已合併，啟動 lead 收尾, or 仍要送出 beside another agent (DetailMergedButton).</summary>
    public string MergedText => _localizer.Get(IsConfirming ? "inbox.confirm.send" : IsLeadRunning ? "prWait.tellLead" : "prWait.startLead");

    internal void Show(PrCard card, bool isWaiting, bool isLeadRunning)
    {
        _card = card;
        OpenText = QuestionItemViewModel.OpenPrTextOf(card, _localizer);
        IsWaiting = isWaiting;
        IsLeadRunning = isLeadRunning;
        if (!isWaiting)
        {
            ErrorText = null;
            IsConfirming = false;
        }
    }

    [RelayCommand]
    private void Open()
    {
        if (_card?.Url is { } url)
        {
            _links?.Open(url);
        }
    }

    /// <summary>One message to the lead, which looks for itself whether it is merged; the app closes nothing.</summary>
    [RelayCommand]
    private async Task TellMergedAsync()
    {
        if (_card is not { } card)
        {
            return;
        }

        if (!IsConfirming && _question() is { } question)
        {
            ErrorText = question;
            IsConfirming = true;
            return;
        }

        IsConfirming = false;
        ErrorText = null;
        ErrorText = await _send(_localizer.Format("prWait.message", card.Name ?? string.Empty, card.Url ?? string.Empty)).ConfigureAwait(true);
    }
}
