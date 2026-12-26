using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>The agent that stopped, below the banner's message: what it said last, and a reply (screens decision).</summary>
public sealed partial class PausedAgentViewModel : ObservableObject
{
    private readonly Localizer _localizer;
    private readonly Func<string?> _question;
    private readonly Func<string, Task<string?>> _send;
    private AgentPause? _pause;

    /// <param name="question">What to ask before a send beside another agent; null when none works there.</param>
    /// <param name="send">Sends the reply and returns why the agent did not get it; null when it did.</param>
    internal PausedAgentViewModel(Localizer localizer, Func<string?> question, Func<string, Task<string?>> send)
    {
        _localizer = localizer;
        _question = question;
        _send = send;
        ReplyLabel = localizer.Get("wsSummary.now.reply");
        ReplyHint = localizer.Get("wsSummary.now.replyHint");
    }

    /// <summary>回覆 agent: the accessible name of the reply box.</summary>
    public string ReplyLabel { get; }

    public string ReplyHint { get; }

    /// <summary>All of the last text; null when there is none to show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownText), nameof(IsCut))]
    private string? _text;

    /// <summary>The end of the text, at most 3 lines; what shows while it is folded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownText))]
    private string? _tailText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownText), nameof(ToggleText))]
    private bool _isExpanded;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _replyText = string.Empty;

    /// <summary>無法送出：…, or the question before a send beside another agent; the reply stays in the box. Null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>True while another agent works there and the next press sends anyway.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SendLabel))]
    private bool _isConfirming;

    /// <summary>What DetailPausedText shows now; folded, the view leaves out what is more than 3 lines at its width.</summary>
    public string? ShownText => IsExpanded ? Text : TailText;

    /// <summary>True when <see cref="TailText"/> leaves something out; the view may have to leave out more.</summary>
    public bool IsCut => Text is { } text && AgentPauseTexts.IsCut(text);

    /// <summary>顯示全部 or 只看最後幾行 (DetailPausedToggle).</summary>
    public string ToggleText => _localizer.Get(IsExpanded ? "wsSummary.now.showEnd" : "wsSummary.now.showAll");

    /// <summary>送出, or 仍要送出 beside another agent (DetailPausedSend).</summary>
    public string SendLabel => _localizer.Get(IsConfirming ? "inbox.confirm.send" : "chat.send");

    /// <summary>True while a reply is on its way or did not get there: it must stay in sight, also when the agent fails over it.</summary>
    internal bool HoldsReply => SendCommand.IsRunning || (ErrorText is not null && CanSend);

    /// <summary>Shows <paramref name="pause"/>; the reply being typed stays, also over the next stop.</summary>
    /// <param name="isExpanded">True where the developer asked for the text: all of it shows.</param>
    internal void Show(AgentPause pause, bool isExpanded = false)
    {
        if (_pause == pause)
        {
            return;
        }

        _pause = pause;
        IsExpanded = isExpanded;

        // Claude's own English text says the same as the limit does (screens decision).
        var text = pause.Limit is null && !string.IsNullOrWhiteSpace(pause.Text) ? pause.Text.Trim() : null;
        Text = text;
        TailText = text is null ? null : AgentPauseTexts.Tail(text);
    }

    /// <summary>The agent went on: that an earlier reply did not reach it does not matter any more.</summary>
    internal void ForgetError()
    {
        if (!SendCommand.IsRunning)
        {
            ErrorText = null;
            IsConfirming = false;
        }
    }

    /// <summary>The reply that was sent last; empty before that.</summary>
    internal string SentText { get; private set; } = string.Empty;

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    private bool CanSend => !string.IsNullOrWhiteSpace(ReplyText);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        if (!IsConfirming && _question() is { } question)
        {
            ErrorText = question;
            IsConfirming = true;
            return;
        }

        IsConfirming = false;
        ErrorText = null;
        var reply = SentText = ReplyText;
        var error = await _send(reply.Trim()).ConfigureAwait(true);
        if (error is not null)
        {
            ErrorText = error;
        }
        else if (ReplyText == reply)
        {
            // What was typed while it was on its way is the next reply.
            ReplyText = string.Empty;
        }
    }

    // Another reply is asked about, and fails, on its own.
    partial void OnReplyTextChanged(string value)
    {
        ErrorText = null;
        IsConfirming = false;
    }
}
