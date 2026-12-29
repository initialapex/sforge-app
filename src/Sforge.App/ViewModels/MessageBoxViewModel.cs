using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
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

    /// <summary>The folder that the paths in a message are read from; a chat that opened a workspace still runs where it began.</summary>
    string? AgentFolder => Repositories is [var own, ..] ? own.Folder : null;

    /// <param name="key">The conversation that was shown when the developer sent.</param>
    Task<MessageSendResult> SendAsync(string key, string message, bool isConfirmed);

    /// <summary>A mode picked in the permission menu (chat-mode-menu); the owner shows the result in <see cref="MessageBoxViewModel.Mode"/>.</summary>
    void PickMode(PermissionMode mode);

    /// <summary>再試一次 (chat-mode-retry).</summary>
    void RetryMode();

    /// <summary>停止 beside the button that sends (chat-stop).</summary>
    void StopTurn()
    {
    }
}

/// <summary>What every message box of the app uses.</summary>
public sealed record MessageBoxServices(Localizer Localizer, IClipboardReader Clipboard, AttachmentStore Attachments, IMentionFiles Mentions, IFileSystem Files)
{
    /// <summary>For a box that takes text only: nothing is read from the clipboard or searched.</summary>
    internal static MessageBoxServices TextOnly(Localizer localizer) =>
        new(localizer, new TextOnlyClipboard(), new AttachmentStore(string.Empty), new NoMentionFiles(), new FileSystem());

    private sealed class TextOnlyClipboard : IClipboardReader
    {
        public ClipboardContent? Read() => new() { HasText = true };
    }

    private sealed class NoMentionFiles : IMentionFiles
    {
        public Task<IReadOnlyList<MentionEntry>?> ListAsync(MentionRepository repository, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MentionEntry>?>([]);
    }
}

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

    /// <summary>What the card shows on the pointer: the path, and the size for a pasted picture, whose path says nothing.</summary>
    public string? Tip { get; init; }

    /// <summary>What a screen reader says: 檔案 app.log，C:\logs\app.log, and that it was not found.</summary>
    public string SpokenName => IsMissing ? SpokenMissing : SpokenFound;

    internal string SpokenFound { get; init; } = string.Empty;

    internal string SpokenMissing { get; init; } = string.Empty;

    /// <summary>移除 app.log.</summary>
    public string RemoveText { get; init; } = string.Empty;

    /// <summary>True after a send that did not find it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpokenName))]
    private bool _isMissing;

    /// <summary>True while a message with it is on its way: it cannot be removed.</summary>
    [ObservableProperty]
    private bool _isSending;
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

/// <summary>
/// The one message box of the app (shared-composer): the text, pasted attachments, marked files, the unsent draft of each
/// conversation, and the question before a second agent. Its owner says what sending means.
/// </summary>
public sealed partial class MessageBoxViewModel : ObservableObject
{
    // From five on the cards take more than their two rows.
    private const int CountFrom = 5;

    private readonly MentionFinder _finder;
    private readonly Dictionary<string, Draft> _drafts = new(StringComparer.Ordinal);

    // What the box shows and writes to; it is not in _drafts before Show.
    private Draft _shown = new();
    private string? _key;

    // True while the box itself changes the text: what the developer types comes in through Type or the view's binding.
    private bool _isShowing;

    // True while a text comes in that the list of files follows instead of closing.
    private bool _isFollowed;

    public MessageBoxViewModel(MessageBoxServices services, IMessageBoxOwner owner)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(owner);
        Services = services;
        Owner = owner;
        _finder = new MentionFinder(services, owner, Mention);
    }

    private MessageBoxServices Services { get; }

    private IMessageBoxOwner Owner { get; }

    /// <summary>The developer changed the text or the attachments of the shown conversation.</summary>
    public event EventHandler? Edited;

    /// <summary>The box changed the text itself: the caret goes to <see cref="Caret"/>.</summary>
    public event EventHandler? CaretMoved;

    /// <summary>True while 停止 stands beside the button that sends (turn-stop-place decision).</summary>
    [ObservableProperty]
    private bool _canStop;

    public string StopText => Services.Localizer.Get("chat.stop");

    [RelayCommand]
    private void Stop() => Owner.StopTurn();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _text = string.Empty;

    /// <summary>Where the caret belongs after the box changed the text itself.</summary>
    [ObservableProperty]
    private int _caret;

    /// <summary>False while there is nothing to write to.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isEnabled = true;

    /// <summary>False while the owner takes no message although one can be written, as for a repository that cannot be read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isReady = true;

    /// <summary>True while the shown conversation's last message is on its way.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isSending;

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

    /// <summary>附件，2 個: the name of the list for a screen reader.</summary>
    [ObservableProperty]
    private string? _listName;

    /// <summary>已加入 …, for a screen reader: the focus stays in the text.</summary>
    [ObservableProperty]
    private string? _announcement;

    /// <summary>Why something was not pasted, or which attachments are gone (AttachmentError).</summary>
    [ObservableProperty]
    private string? _attachmentError;

    /// <summary>True when <see cref="AttachmentError"/> is about attachments that are gone: 移除並送出 shows.</summary>
    [ObservableProperty]
    private bool _hasMissing;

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

    public string LabelText => Services.Localizer.Get("chat.composer.label");

    public string RemoveAllText => Services.Localizer.Get("box.removeAll");

    public string RemoveTip => Services.Localizer.Get("box.removeTip");

    public string MissingText => Services.Localizer.Get("box.missing");

    public string RemoveMissingText => Services.Localizer.Get("box.send.removeMissing");

    public string SendAnywayText => Services.Localizer.Get("box.send.anyway");

    public string ConfirmText => Services.Localizer.Get("chat.confirm.yes");

    public string CancelText => Services.Localizer.Get("chat.confirm.no");

    public string MentionListName => Services.Localizer.Get("mention.name");

    /// <summary>True when the conversation of the key holds text or attachments that were not sent.</summary>
    public bool HasDraft(string key) => _drafts.GetValueOrDefault(key) is { } draft && (draft.Cards.Count > 0 || (draft.IsEdited && !string.IsNullOrWhiteSpace(draft.Text)));

    /// <summary>
    /// Shows the box of a conversation: its draft, else <paramref name="prefill"/>. The draft of the one shown before is kept.
    /// The same conversation again takes another prefill only while the developer changed nothing.
    /// </summary>
    public void Show(string key, string prefill = "")
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(prefill);
        if (key != _key)
        {
            // A question is asked again when the developer sends again; an emptied box starts as a new one.
            _shown.Question = null;
            if (_shown.Text.Length == 0)
            {
                _shown.IsEdited = false;
            }

            _finder.Close();
            _key = key;
            if (!_drafts.TryGetValue(key, out var draft))
            {
                draft = new Draft();
                _drafts[key] = draft;
            }

            _shown = draft;
        }

        if (!_shown.IsEdited)
        {
            _shown.Text = prefill;
        }

        Refresh();
    }

    /// <summary>Drops the draft of a conversation, with its pasted pictures.</summary>
    public void Drop(string key)
    {
        if (!_drafts.TryGetValue(key, out var draft))
        {
            return;
        }

        foreach (var card in draft.Cards.Where(c => !c.IsSending).ToList())
        {
            Discard(draft, card);
        }

        (draft.Text, draft.IsEdited, draft.Error, draft.MentionError, draft.Question) = (string.Empty, false, null, null, null);
        draft.Picked.Clear();
        if (draft == _shown)
        {
            _finder.Close();
            Refresh();
        }
        else
        {
            _drafts.Remove(key);
        }
    }

    /// <summary>The developer typed: the list of files opens, follows or closes. Text set in any other way never opens it.</summary>
    /// <param name="isAt">True when an @ was typed for certain: the text alone cannot tell one over a selected @ from a deletion behind it.</param>
    public void Type(string text, int caret, bool isAt = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var before = Text;
        _isFollowed = true;
        Text = text;
        _isFollowed = false;
        _finder.Typed(before, text, Math.Clamp(caret, 0, text.Length), isAt);
    }

    /// <summary>The caret moved without typing; away from the mark that is being typed the list closes.</summary>
    public void MoveCaret(int caret)
    {
        if (_finder.Token is { } token && token.End != caret)
        {
            _finder.Close();
        }
    }

    /// <summary>The focus left the text.</summary>
    public void CloseMentions() => _finder.Close();

    /// <summary>The box got the focus: the lists of files are read ahead of the first @.</summary>
    public void ReadFiles() => _finder.Read();

    /// <summary>Ctrl+V: takes files or a picture; false when the text box pastes text itself.</summary>
    public bool Paste()
    {
        if (!IsEnabled)
        {
            return false;
        }

        var content = Services.Clipboard.Read();
        if (content is null)
        {
            return Refuse(Services.Localizer.Get("box.paste.refused"));
        }

        if (content.Paths.Count > 0)
        {
            AddFiles(content.Paths);
            return true;
        }

        if (content.HasText)
        {
            return false;
        }

        if (content.HasFilesWithoutPath)
        {
            return Refuse(Services.Localizer.Get("box.paste.noPath"));
        }

        return content.Image is { } image && AddPicture(image);
    }

    /// <summary>Removes the card and returns the one that gets the focus; null: the text box.</summary>
    public AttachmentCardViewModel? Remove(AttachmentCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var at = _shown.Cards.IndexOf(card);
        if (at < 0 || card.IsSending)
        {
            return at < 0 ? null : card;
        }

        Discard(_shown, card);
        OnCardsChanged();
        return _shown.Cards.Count == 0 ? null : _shown.Cards[Math.Min(at, _shown.Cards.Count - 1)];
    }

    /// <summary>A key while the list may be open; false when the text box handles it.</summary>
    public bool Press(MentionKey key)
    {
        if (!Mention.IsOpen)
        {
            return false;
        }

        switch (key)
        {
            case MentionKey.Escape:
                _finder.Close();
                return true;
            case MentionKey.Enter or MentionKey.Tab when Mention.Selected is { } entry:
                Mark(entry, goesIn: key == MentionKey.Tab && entry.IsFolder);
                return true;
            case MentionKey.Up or MentionKey.Down or MentionKey.PageUp or MentionKey.PageDown:
                var isMoved = Mention.Move(key);
                _finder.ShowSelection();
                return isMoved;
            default:
                return false;
        }
    }

    /// <summary>Marks an entry of the list, as Enter does with the selected one.</summary>
    public void Mark(MentionEntry entry) => Mark(entry, goesIn: false);

    [RelayCommand]
    private void PickMode(PermissionMode mode) => Owner.PickMode(mode);

    [RelayCommand]
    private void RetryMode() => Owner.RetryMode();

    [RelayCommand]
    private void RemoveAll()
    {
        foreach (var card in _shown.Cards.Where(c => !c.IsSending).ToList())
        {
            Discard(_shown, card);
        }

        OnCardsChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSend), AllowConcurrentExecutions = true)]
    private Task SendAsync() => SendAsync(isConfirmed: false, isAnyway: false);

    // Attachments that are on their way already belong to the message before.
    private bool CanSend() =>
        IsEnabled && IsReady && !IsSending && (!string.IsNullOrWhiteSpace(Text) || (!Owner.NeedsText && _shown.Cards.Count > 0));

    /// <summary>移除並送出.</summary>
    [RelayCommand]
    private Task RemoveMissingAndSendAsync()
    {
        foreach (var card in _shown.Cards.Where(c => c.IsMissing && !c.IsSending).ToList())
        {
            Discard(_shown, card);
        }

        OnCardsChanged();
        return SendAsync(isConfirmed: false, isAnyway: false);
    }

    /// <summary>仍要送出, with a marked file that is gone.</summary>
    [RelayCommand]
    private Task SendAnywayAsync() => SendAsync(isConfirmed: false, isAnyway: true);

    /// <summary>仍要啟動.</summary>
    [RelayCommand]
    private Task ConfirmAsync() => SendAsync(isConfirmed: true, _shown.IsAskedAnyway);

    [RelayCommand]
    private void CancelQuestion()
    {
        _shown.Question = null;
        Refresh();
    }

    partial void OnTextChanged(string value)
    {
        if (_isShowing)
        {
            return;
        }

        if (!_isFollowed)
        {
            _finder.Close();
        }

        // The question and the reasons were about the text as it was.
        (_shown.Text, _shown.IsEdited, _shown.Question, _shown.MentionError) = (value, true, null, null);
        if (!_shown.HasMissing)
        {
            _shown.Error = null;
        }

        Refresh();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    // The question was about the text as it was, so a new text hides it, like the page's box did.
    partial void OnIsEnabledChanged(bool value)
    {
        if (!value)
        {
            _shown.Question = null;
            Refresh();
        }
    }

    // ---------- attachments ----------

    private bool Refuse(string reason)
    {
        _shown.Error = reason;
        Refresh();
        return true;
    }

    private void AddFiles(IReadOnlyList<string> paths)
    {
        var added = new List<AttachmentCardViewModel>();
        foreach (var path in paths.Select(Path.TrimEndingDirectorySeparator))
        {
            if (_shown.Cards.Exists(c => !c.IsSending && string.Equals(c.Attachment.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var kind = Services.Files.DirectoryExists(path) ? AttachmentKind.Folder : SentMessage.IsPicture(path) ? AttachmentKind.Image : AttachmentKind.File;
            var name = Path.GetFileName(path) is { Length: > 0 } own ? own : path;
            var spoken = kind switch { AttachmentKind.Image => "box.card.picture", AttachmentKind.Folder => "box.card.folder", _ => "box.card.file" };
            var card = CardOf(new Attachment(path, kind), name, FolderOf(path, name), path, Services.Localizer.Format(spoken, name, path));
            _shown.Cards.Add(card);
            added.Add(card);
        }

        _shown.Error = null;
        OnAdded(added);
    }

    private bool AddPicture(ClipboardImage image)
    {
        string path;
        try
        {
            path = Services.Attachments.SaveDraft(image.Png);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refuse(Services.Localizer.Format("box.paste.notSaved", ex.Message.TrimEnd('.', '。')));
        }

        var name = Services.Localizer.Format("box.picture", ++_shown.Pictures);
        var size = Services.Localizer.Format("box.pictureSize", image.Width, image.Height);
        var card = CardOf(new Attachment(path, AttachmentKind.Image), name, size, name + " · " + size, Services.Localizer.Format("box.card.picture", name, size));
        _shown.Cards.Add(card);
        _shown.Error = null;
        OnAdded([card]);
        return true;
    }

    private AttachmentCardViewModel CardOf(Attachment attachment, string name, string detail, string tip, string spoken) => new(attachment, name, detail)
    {
        Tip = tip,
        SpokenFound = spoken,
        SpokenMissing = Services.Localizer.Format("box.card.missing", spoken),
        RemoveText = Services.Localizer.Format("box.remove", name),
    };

    private void OnAdded(List<AttachmentCardViewModel> added)
    {
        OnCardsChanged();
        if (added.Count > 0)
        {
            Announcement = null;
            Announcement = Services.Localizer.Format("box.added", string.Join(Services.Localizer.Get("list.separator"), added.Select(c => c.Name)));
        }
    }

    // …\data, and …\probe-b\data when another card of the same name says …\data already.
    private string FolderOf(string path, string name)
    {
        var folder = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder))
        {
            return path;
        }

        var parts = folder.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (var count = 1; count < parts.Length; count++)
        {
            var shown = "…" + Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, parts[^count..]);
            if (!_shown.Cards.Exists(c => c.Detail == shown && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return shown;
            }
        }

        return folder;
    }

    private void Discard(Draft draft, AttachmentCardViewModel card)
    {
        draft.Cards.Remove(card);
        if (draft.Cards.Count == 0)
        {
            draft.Pictures = 0;
        }

        try
        {
            Services.Attachments.Discard(card.Attachment.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another program reads the picture; the next start of the app deletes it.
        }
    }

    private void OnCardsChanged()
    {
        _shown.Question = null;
        if (_shown.HasMissing && !_shown.Cards.Exists(c => c.IsMissing))
        {
            (_shown.HasMissing, _shown.Error) = (false, null);
        }

        Refresh();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    // ---------- marked files ----------

    private void Mark(MentionEntry entry, bool goesIn)
    {
        if (_finder.Token is not { } token)
        {
            return;
        }

        var current = Owner.Repositories is [var first, ..] ? first : entry.Repository;
        var written = MentionText.Write(entry, Owner.NamesRepositories || !RepositoryPaths.Same(entry.Repository.Folder, current.Folder));
        var before = Text[..token.At];
        var after = Text[token.End..];
        // claude reads a mark only behind a blank (mention-format).
        var gap = before.Length > 0 && !char.IsWhiteSpace(before[^1]) ? " " : string.Empty;
        if (goesIn)
        {
            var inside = before + gap + written.TrimEnd('"');
            _isFollowed = true;
            Write(inside + after, inside.Length);
            _isFollowed = false;
            _finder.Follow(before.Length + gap.Length, Text, Caret);
            return;
        }

        var marked = before + gap + written;
        _shown.Picked.RemoveAll(p => p.Written == written);
        _shown.Picked.Add((entry, written));
        if (after.Length > 0 && char.IsWhiteSpace(after[0]))
        {
            Write(marked + after, marked.Length);
        }
        else
        {
            Write(marked + " " + after, marked.Length + 1);
        }
    }

    private void Write(string text, int caret)
    {
        Text = text;
        Caret = caret;
        CaretMoved?.Invoke(this, EventArgs.Empty);
    }

    // ---------- sending ----------

    // Everything is taken from the box before the first await: the developer may go on, also in another conversation.
    private async Task SendAsync(bool isConfirmed, bool isAnyway)
    {
        if (_key is not { } key || !CanSend())
        {
            return;
        }

        _finder.Close();
        var draft = _shown;
        var text = draft.Text.Trim();
        var cards = draft.Cards.Where(c => !c.IsSending).ToList();
        var picked = draft.Picked.Where(p => IsIn(text, p.Written)).ToList();
        IReadOnlyList<MentionRepository> repositories = picked.Count > 0 ? Owner.Repositories : [];
        var folder = picked.Count > 0 ? Owner.AgentFolder : null;

        // From here the text is the developer's: a new prefill must not replace it when the send fails.
        (draft.IsEdited, draft.Question, draft.MentionError, draft.SendError, draft.Error, draft.HasMissing) = (true, null, null, null, null, false);
        SetSending(draft, cards, true);
        var result = new MessageSendResult(false);
        try
        {
            if (await IsComplete(draft, cards, isAnyway ? [] : picked.ConvertAll(p => p.Entry), repositories).ConfigureAwait(true))
            {
                result = await Owner.SendAsync(key, Compose(text, cards, picked.ConvertAll(p => p.Entry), folder), isConfirmed).ConfigureAwait(true);
            }
        }
        finally
        {
            SetSending(draft, cards, false);
        }

        if (result.IsSent)
        {
            Empty(draft, text, cards);
        }
        else
        {
            draft.SendError = result.Error;
            (draft.Question, draft.IsAskedAnyway) = (draft == _shown ? result.Question : null, isAnyway);
        }

        // One that is shown nowhere any more, such as a new chat that started, is not kept.
        if (draft != _shown && !HasDraft(key) && _drafts.GetValueOrDefault(key) == draft)
        {
            _drafts.Remove(key);
        }

        Refresh();
    }

    private static string Compose(string text, List<AttachmentCardViewModel> cards, List<MentionEntry> picked, string? folder)
    {
        var message = picked.Count > 0 && folder is not null ? MentionText.ToMessage(text, picked, folder) : text;
        return cards.Count > 0 ? MessageFormat.Compose(message, cards.ConvertAll(c => c.Attachment)) : message;
    }

    // A written mark counts only as a whole: @src/a.cs is not in @src/a.csproj.
    private static bool IsIn(string text, string written)
    {
        for (var at = text.IndexOf(written, StringComparison.Ordinal); at >= 0; at = text.IndexOf(written, at + 1, StringComparison.Ordinal))
        {
            var end = at + written.Length;
            if (written.EndsWith('"') || end == text.Length || !(char.IsAsciiLetterOrDigit(text[end]) || text[end] is '/' or '-' or '_'))
            {
                return true;
            }
        }

        return false;
    }

    // Off this thread: a file may be on a share that answers slowly.
    private async Task<bool> IsComplete(Draft draft, List<AttachmentCardViewModel> cards, List<MentionEntry> marks, IReadOnlyList<MentionRepository> repositories)
    {
        if (cards.Count == 0 && marks.Count == 0)
        {
            return true;
        }

        var files = Services.Files;
        var (goneCards, goneMarks) = await Task.Run(() => (
            cards.Where(c => !Exists(c.Attachment.Path)).ToList(),
            marks.Where(m => !Exists(Path.Combine(m.Repository.Folder, m.Path.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar)))).ToList())).ConfigureAwait(true);
        foreach (var card in cards)
        {
            card.IsMissing = goneCards.Contains(card);
        }

        if (goneCards.Count > 0)
        {
            (draft.HasMissing, draft.Error) = (true, Services.Localizer.Format("box.send.missing", goneCards.Count));
            return false;
        }

        if (goneMarks.Count > 0)
        {
            draft.MentionError = Services.Localizer.Format("box.send.mentionMissing", string.Join(Services.Localizer.Get("list.separator"), goneMarks.Select(NameOf)));
            return false;
        }

        return true;

        bool Exists(string path) => files.FileExists(path) || files.DirectoryExists(path);

        string NameOf(MentionEntry mark) =>
            Owner.NamesRepositories || !RepositoryPaths.Same(mark.Repository.Folder, repositories[0].Folder) ? mark.Repository.Name + ":" + mark.Path : mark.Path;
    }

    private void SetSending(Draft draft, List<AttachmentCardViewModel> cards, bool isSending)
    {
        draft.IsSending = isSending;
        foreach (var card in cards)
        {
            card.IsSending = isSending;
        }

        Refresh();
    }

    // What was typed behind it meanwhile stays, and so does what was pasted.
    private void Empty(Draft draft, string sent, List<AttachmentCardViewModel> cards)
    {
        foreach (var card in cards)
        {
            Discard(draft, card);
        }

        var text = draft.Text.TrimStart();
        if (text.StartsWith(sent, StringComparison.Ordinal))
        {
            draft.Text = text[sent.Length..].TrimStart();
            draft.IsEdited = draft.Text.Length > 0;
            draft.Picked.RemoveAll(p => !IsIn(draft.Text, p.Written));
        }

        if (draft == _shown)
        {
            Refresh();
            Edited?.Invoke(this, EventArgs.Empty);
        }
    }

    // Shows what the draft on screen holds; a draft that is not shown changes without a sign.
    private void Refresh()
    {
        _isShowing = true;
        if (Text != _shown.Text)
        {
            Text = _shown.Text;
            Caret = Text.Length;
            CaretMoved?.Invoke(this, EventArgs.Empty);
        }

        _isShowing = false;
        Collections.Sync(Attachments, _shown.Cards);
        CountText = _shown.Cards.Count >= CountFrom ? Services.Localizer.Format("box.count", _shown.Cards.Count) : null;
        ListName = _shown.Cards.Count > 0 ? Services.Localizer.Format("box.list.name", _shown.Cards.Count) : null;
        HasMissing = _shown.HasMissing;
        AttachmentError = _shown.Error;
        MentionError = _shown.MentionError;
        SendError = _shown.SendError;
        Question = _shown.Question;
        IsSending = _shown.IsSending;
        SendCommand.NotifyCanExecuteChanged();
    }

    /// <summary>What the box of one conversation holds; it lives only while the app runs.</summary>
    private sealed class Draft
    {
        public string Text { get; set; } = string.Empty;

        /// <summary>False while the text is only what the app put there.</summary>
        public bool IsEdited { get; set; }

        public List<AttachmentCardViewModel> Cards { get; } = [];

        /// <summary>The number of the last pasted picture.</summary>
        public int Pictures { get; set; }

        /// <summary>The entries picked in the list, and how each was written; the text may have lost some since.</summary>
        public List<(MentionEntry Entry, string Written)> Picked { get; } = [];

        public bool IsSending { get; set; }

        public string? Error { get; set; }

        /// <summary>True when <see cref="Error"/> is about attachments that are gone.</summary>
        public bool HasMissing { get; set; }

        public string? MentionError { get; set; }

        public string? SendError { get; set; }

        public string? Question { get; set; }

        /// <summary>The question came after 仍要送出: its yes does not ask about the marked files again.</summary>
        public bool IsAskedAnyway { get; set; }
    }
}
