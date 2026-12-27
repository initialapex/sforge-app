using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>What became of a message: sent, a question to answer first (a second agent), or why it was not sent.</summary>
public sealed record MessageSendResult(bool IsSent, string? Question = null, string? Error = null);

/// <summary>The place a message box stands in: a conversation, the new chat, or the start page.</summary>
public interface IMessageBoxOwner
{
    /// <summary>What @ searches; the repository the agent works in is first.</summary>
    IReadOnlyList<MentionRepository> Repositories { get; }

    /// <summary>True where attachments alone cannot be sent (send-without-text).</summary>
    bool NeedsText { get; }

    /// <summary>True where every mention names its repository: the start page in a group.</summary>
    bool NamesRepositories { get; }

    /// <param name="key">The conversation that was shown when the developer sent.</param>
    Task<MessageSendResult> SendAsync(string key, string message, bool isConfirmed);

    /// <summary>A mode picked in the permission menu (chat-mode-menu); the owner shows the result in <see cref="MessageBoxViewModel.Mode"/>.</summary>
    void PickMode(PermissionMode mode);

    /// <summary>再試一次 (chat-mode-retry).</summary>
    void RetryMode();
}

/// <summary>What every message box of the app uses.</summary>
public sealed record MessageBoxServices(Localizer Localizer, IClipboardReader Clipboard, AttachmentStore Attachments, IMentionFiles Mentions, IFileSystem Files);

/// <summary>One attachment above the text (AttachmentCard-n).</summary>
public sealed partial class AttachmentCardViewModel : ObservableObject
{
    public AttachmentCardViewModel(Attachment attachment, string name, string detail)
    {
        Attachment = attachment;
        Name = name;
        Detail = detail;
    }

    public Attachment Attachment { get; }

    public string Name { get; }

    /// <summary>The size of a picture, the folder of a file.</summary>
    public string Detail { get; }

    /// <summary>True after a send that did not find it.</summary>
    [ObservableProperty]
    private bool _isMissing;
}

/// <summary>The keys the list of files takes while it is open.</summary>
public enum MentionKey
{
    Up,
    Down,
    PageUp,
    PageDown,
    Enter,
    Tab,
    Escape,
}

/// <summary>The list of files under the text (MentionPopup).</summary>
public sealed partial class MentionListViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    private IReadOnlyList<MentionEntry> _entries = [];

    [ObservableProperty]
    private MentionEntry? _selected;

    /// <summary>沒有符合「…」的檔案; null while something matches.</summary>
    [ObservableProperty]
    private string? _emptyText;

    /// <summary>沒有搜尋 …：讀不到這個 repo。; null when every repository was read.</summary>
    [ObservableProperty]
    private string? _repositoryErrorText;
}

/// <summary>
/// The one message box of the app (shared-composer): the text, pasted attachments, marked files, the unsent draft of each
/// conversation, and the question before a second agent. Its owner says what sending means.
/// </summary>
public sealed partial class MessageBoxViewModel : ObservableObject
{
    public MessageBoxViewModel(MessageBoxServices services, IMessageBoxOwner owner)
    {
        Services = services;
        Owner = owner;
    }

    private MessageBoxServices Services { get; }

    private IMessageBoxOwner Owner { get; }

    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>Where the caret belongs after the box changed the text itself.</summary>
    [ObservableProperty]
    private int _caret;

    /// <summary>False while there is nothing to write to.</summary>
    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private string _placeholder = string.Empty;

    [ObservableProperty]
    private string _buttonText = string.Empty;

    [ObservableProperty]
    private string _hint = string.Empty;

    /// <summary>The line above the box while another agent works in the workspace (chat-warning).</summary>
    [ObservableProperty]
    private string? _warning;

    /// <summary>The permission button and its menu; null where there is none.</summary>
    [ObservableProperty]
    private PermissionModeView? _mode;

    public ObservableCollection<AttachmentCardViewModel> Attachments { get; } = [];

    /// <summary>5 個附件 with 全部移除, from five on; null below.</summary>
    [ObservableProperty]
    private string? _countText;

    /// <summary>Why something was not pasted, or which attachments are gone (AttachmentError).</summary>
    [ObservableProperty]
    private string? _attachmentError;

    /// <summary>Which marked file is gone (MentionError).</summary>
    [ObservableProperty]
    private string? _mentionError;

    /// <summary>仍要再啟動一個？ (chat-confirm); null when nothing is asked.</summary>
    [ObservableProperty]
    private string? _question;

    /// <summary>Why the last message was not sent, where the owner has no other place for it.</summary>
    [ObservableProperty]
    private string? _sendError;

    public MentionListViewModel Mention { get; } = new();

    /// <summary>True when the conversation of the key holds text or attachments that were not sent.</summary>
    public bool HasDraft(string key) => Services is null && Owner is null ? key.Length > 0 : throw new NotImplementedException();

    /// <summary>Shows the box of a conversation: its draft, else <paramref name="prefill"/>. The draft of the one shown before is kept.</summary>
    public void Show(string key, string prefill = "") => throw new NotImplementedException();

    /// <summary>Drops the draft of a conversation, with its pasted pictures.</summary>
    public void Drop(string key) => throw new NotImplementedException();

    /// <summary>The developer typed: the list of files opens, follows or closes. Text set in any other way never opens it.</summary>
    public void Type(string text, int caret) => throw new NotImplementedException();

    /// <summary>Ctrl+V: takes files or a picture; false when the text box pastes text itself.</summary>
    public bool Paste() => throw new NotImplementedException();

    /// <summary>Removes the card and returns the one that gets the focus; null: the text box.</summary>
    public AttachmentCardViewModel? Remove(AttachmentCardViewModel card) => throw new NotImplementedException();

    /// <summary>A key while the list may be open; false when the text box handles it.</summary>
    public bool Press(MentionKey key) => throw new NotImplementedException();

    [RelayCommand]
    private void PickMode(PermissionMode mode) => throw new NotImplementedException();

    [RelayCommand]
    private void RetryMode() => throw new NotImplementedException();

    [RelayCommand]
    private void RemoveAll() => throw new NotImplementedException();

    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsync() => throw new NotImplementedException();

    private bool CanSend() => throw new NotImplementedException();

    /// <summary>移除並送出.</summary>
    [RelayCommand]
    private Task RemoveMissingAndSendAsync() => throw new NotImplementedException();

    /// <summary>仍要送出, with a marked file that is gone.</summary>
    [RelayCommand]
    private Task SendAnywayAsync() => throw new NotImplementedException();

    /// <summary>仍要啟動.</summary>
    [RelayCommand]
    private Task ConfirmAsync() => throw new NotImplementedException();

    [RelayCommand]
    private void CancelQuestion() => throw new NotImplementedException();
}
