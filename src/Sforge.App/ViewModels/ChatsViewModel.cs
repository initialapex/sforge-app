using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// The 對話 page (chat-page-layout): one list of the repository's chats and workspace conversations, newest activity
/// first, with the new-chat draft, search, in-row delete, retry, and read-only chats; the conversation of the selected
/// row is drawn by the chat web page. Replaces <see cref="ChatViewModel"/>.
/// </summary>
public sealed partial class ChatsViewModel : ObservableObject
{
    public ChatsViewModel(
        ForgeHub hub,
        IConversations conversations,
        IAgentSessions sessions,
        IClaudeTranscripts transcripts,
        Localizer localizer,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(transcripts);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        throw new NotImplementedException();
    }

    /// <summary>The rows the search lets through; the draft row first when there is one.</summary>
    public ObservableCollection<ChatRowViewModel> Rows { get; } = [];

    /// <summary>The row whose conversation shows in the middle; a draft row shows the new-chat prompt, focused.</summary>
    [ObservableProperty]
    private ChatRowViewModel? _selected;

    /// <summary>The search box (Ctrl+F): matches the title and the last reply's first line, case-insensitive.</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>What the new-chat prompt box holds; a draft left while it is empty goes away.</summary>
    [ObservableProperty]
    private string _draftText = string.Empty;

    /// <summary>True when the repository has no chat and no workspace conversation (還沒有對話。…).</summary>
    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>True when the search lets no row through.</summary>
    [ObservableProperty]
    private bool _isNoMatch;

    /// <summary>沒有符合「…」的對話。</summary>
    [ObservableProperty]
    private string _noMatchText = string.Empty;

    /// <summary>
    /// Sends the prompt of the selected row: a draft starts a new chat in the repository's root, a chat gets the text as
    /// its next message. False when nothing was sent.
    /// </summary>
    public Task<bool> SendAsync(string text) => throw new NotImplementedException();

    /// <summary>新對話: a selected draft row on top and the new-chat prompt (Ctrl+N goes through the shell).</summary>
    [RelayCommand]
    private void NewChat() => throw new NotImplementedException();

    [RelayCommand]
    private void ClearSearch() => throw new NotImplementedException();

    /// <summary>The row turns into its delete question, focus on 刪除.</summary>
    [RelayCommand]
    private void Delete(ChatRowViewModel row) => throw new NotImplementedException();

    /// <summary>刪除 in the row's question: deletes the chat (a running one is stopped first).</summary>
    [RelayCommand]
    private Task ConfirmDeleteAsync(ChatRowViewModel row) => throw new NotImplementedException();

    /// <summary>取消 or Esc in the row's question: the row comes back.</summary>
    [RelayCommand]
    private void CancelDelete(ChatRowViewModel row) => throw new NotImplementedException();

    /// <summary>再試一次 on a failed chat: resumes the same session.</summary>
    [RelayCommand]
    private Task RetryAsync() => throw new NotImplementedException();
}

/// <summary>
/// One row of the 對話 page: a chat (<c>ChatRow-{sessionId}</c>), a workspace conversation (<c>ChatRow-ws-{workspaceId}</c>)
/// or the new-chat draft (<c>ChatRow-draft</c>). <see cref="StateKey"/> is working, waiting, idle, failed, readonly or draft.
/// </summary>
public sealed partial class ChatRowViewModel : ObservableObject
{
    /// <summary>What identifies the row across rebuilds: the same as <see cref="AutomationId"/>.</summary>
    public required string Key { get; init; }

    public required string AutomationId { get; init; }

    /// <summary>The chat's or workspace conversation's session; null for the draft.</summary>
    public Guid? SessionId { get; init; }

    /// <summary>The workspace the row's session belongs to (its chip and the 已開工作區 card); null when none.</summary>
    public string? WorkspaceId { get; init; }

    /// <summary>The first line of the first sent message; the workspace's title for a workspace conversation.</summary>
    public required string Title { get; init; }

    /// <summary>The first line of the last assistant text; null before one.</summary>
    public string? LastReply { get; init; }

    public required string StateKey { get; init; }

    public required string StateText { get; init; }

    public string TimeText { get; init; } = string.Empty;

    /// <summary>The chip naming the workspace a chat opened, or of a workspace conversation; null when none.</summary>
    public string? WorkspaceChip { get; init; }

    /// <summary>True (green) until the conversation of a newly linked chat is opened.</summary>
    [ObservableProperty]
    private bool _isChipNew;

    /// <summary>False for a workspace conversation and the draft.</summary>
    public bool CanDelete { get; init; }

    /// <summary>True while the row shows its delete question.</summary>
    [ObservableProperty]
    private bool _isConfirmingDelete;

    /// <summary>刪除「title」？</summary>
    public string DeleteQuestion { get; init; } = string.Empty;

    /// <summary>The lines under the question: it cannot be undone, and for a running chat that it is stopped first.</summary>
    public string DeleteNote { get; init; } = string.Empty;

    /// <summary>A permission waits: orange left line, bold title, 等你允許.</summary>
    public bool IsWaiting { get; init; }

    public bool IsDraft { get; init; }

    /// <summary>Claude Code removed the transcript: the conversation can be read, not continued.</summary>
    public bool IsReadOnly { get; init; }

    public bool IsFailed { get; init; }

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}
