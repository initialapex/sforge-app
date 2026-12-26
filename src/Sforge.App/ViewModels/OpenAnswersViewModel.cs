using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The Open entries of the spec on the card (card-scope), with a send of their own (open-send). The answers are the drafts
/// of the hub, so the 規格 tab shows them too, and its line comments stay where they are.
/// </summary>
public sealed partial class OpenAnswersViewModel : ObservableObject, IWaitItem
{
    /// <summary>What stands for the request id in the receipt of these answers, which were no prompt.</summary>
    internal const string ReceiptId = "open";

    private readonly Localizer _localizer;
    private readonly Func<string, Task<string?>> _send;
    private readonly Func<string?> _question;
    private readonly Action<IReadOnlyDictionary<string, CardAnswer>, IReadOnlyDictionary<string, string>> _sent;

    // True once the question before a send beside another agent shows: the next press sends anyway.
    private bool _isConfirming;

    /// <param name="send">Sends a message to the agent; says why it did not get there, or null.</param>
    /// <param name="question">The question before a message starts a second agent; null when none works there.</param>
    /// <param name="sent">Hears the answers that were sent, and the same in words.</param>
    internal OpenAnswersViewModel(
        DecisionGroupViewModel group,
        Localizer localizer,
        TimeProvider time,
        Func<string, Task<string?>> send,
        Func<string?> question,
        Action<IReadOnlyDictionary<string, CardAnswer>, IReadOnlyDictionary<string, string>> sent)
    {
        Group = group;
        _localizer = localizer;
        _send = send;
        _question = question;
        _sent = sent;
        Arrival = new ArrivalClock(time);
        _sendLabel = localizer.Get("ask.send");
    }

    public DecisionGroupViewModel Group { get; }

    public ArrivalClock Arrival { get; }

    [ObservableProperty]
    private string _titleText = string.Empty;

    /// <summary>The first entry: the title has no notice of its own.</summary>
    public string Matter => Group.Cards.Count > 0 ? Group.Cards[0].Matter : string.Empty;

    public string? TimeText => null;

    public bool IsWarning => false;

    /// <summary>還有 N 題沒回答; null when every entry has an answer.</summary>
    [ObservableProperty]
    private string? _missingText;

    /// <summary>規格分頁有 N 則留言還沒送出，這次只送答案。 (DetailWaitCardHintText); null without such comments.</summary>
    [ObservableProperty]
    private string? _commentsText;

    /// <summary>沒有送出：… (DetailWaitCardErrorText), or the question before a send beside another agent; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>送出回答, 再送一次 after a failure, or 仍要送出 beside another agent (DetailWaitCardSendButton).</summary>
    [ObservableProperty]
    private string _sendLabel;

    /// <summary>這張卡剛出現… after a press that did not count; null otherwise.</summary>
    [ObservableProperty]
    private string? _earlyText;

    public void OnEarlyPress() => EarlyText = _localizer.Get("inbox.permission.early");

    /// <summary>The entries to answer, in Open order, and the comments of the 規格 tab that were not sent.</summary>
    internal void Update(HubState state, WorkspaceInfo workspace, IReadOnlyList<OpenView> open, WorkspaceAttention attention, int comments)
    {
        Group.Update(state, workspace, open, attention);
        TitleText = _localizer.Format(
            "wsSummary.now.answerLine",
            _localizer.Format("wsSummary.now.open", open.Count),
            string.Join(_localizer.Get("ask.headerSep"), open.Select(o => o.Name)));
        var missing = Group.Cards.Count(c => !c.IsAnswered);
        MissingText = missing > 0 ? _localizer.Format("ask.missing", missing) : null;
        ShowComments(comments);
        SendCommand.NotifyCanExecuteChanged();
    }

    internal void ShowComments(int count) => CommentsText = count > 0 ? _localizer.Format("waitCard.comments", count) : null;

    private bool CanSend() => Group.Cards.Count > 0 && Group.Cards.All(c => c.IsAnswered);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        EarlyText = null;
        if (!_isConfirming && _question() is { } question)
        {
            (_isConfirming, ErrorText, SendLabel) = (true, question, _localizer.Get("inbox.confirm.send"));
            return;
        }

        _isConfirming = false;
        ErrorText = null;
        var answers = Group.Answered();
        var texts = Group.TextsOf(answers);
        var reason = await _send(string.Join('\n', [_localizer.Get("review.send.answers"), .. Group.LinesOf(answers)])).ConfigureAwait(true);
        ErrorText = reason is null ? null : _localizer.Format("waitCard.sendError", reason);
        SendLabel = _localizer.Get(reason is null ? "ask.send" : "wsSummary.now.resend");
        if (reason is null)
        {
            _sent(answers, texts);
        }
    }
}
