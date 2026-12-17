using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Review;

namespace Sforge.App.ViewModels;

/// <summary>
/// The line comments of the 規格 tab (feature F, mockup spec-review-v1 layout A): the commentable lines with their
/// threads and change marks, and the review bar (drafts, 只看變更, 送出 review). Kept in the worktree's review.json.
/// </summary>
public sealed partial class SpecReviewViewModel : ObservableObject
{
    /// <summary>Every line in spec order, removed (ghost) lines included; <see cref="SpecLineViewModel.IsShown"/> filters them.</summary>
    public ObservableCollection<SpecLineViewModel> Lines { get; } = [];

    /// <summary>Unresolved threads whose line is gone since an earlier submit (過時的留言 at the bottom).</summary>
    public ObservableCollection<CommentThreadViewModel> OutdatedThreads { get; } = [];

    /// <summary>Draft comments, follow-ups included.</summary>
    public int DraftCount => throw new NotImplementedException();

    /// <summary>Picked Open answers that differ from the ones last sent.</summary>
    public int AnswerCount => throw new NotImplementedException();

    /// <summary>True when the workspace has an agent session the review can go to.</summary>
    public bool HasSession => throw new NotImplementedException();

    /// <summary>只看變更: hides the lines without a change and without a new reply.</summary>
    public bool ChangesOnly
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <summary>Lines added, changed or removed since the last submit.</summary>
    public int ChangeCount => throw new NotImplementedException();

    /// <summary>Lines 只看變更 hides now; 0 when it is off.</summary>
    public int HiddenCount => throw new NotImplementedException();

    public bool IsSubmitPanelOpen => throw new NotImplementedException();

    /// <summary>The optional overall comment of the submit panel.</summary>
    public string OverallComment
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public bool IsSending => throw new NotImplementedException();

    /// <summary>Set when the last submit did not reach the agent; the drafts stay.</summary>
    public string? ErrorText => throw new NotImplementedException();

    /// <summary>Opens the submit panel; enabled with a session, something to send, and no send running.</summary>
    public IRelayCommand SubmitCommand => throw new NotImplementedException();

    public IAsyncRelayCommand ConfirmSubmitCommand => throw new NotImplementedException();

    public IRelayCommand CancelSubmitCommand => throw new NotImplementedException();

    public IAsyncRelayCommand RetryCommand => throw new NotImplementedException();

    /// <summary>The line of <paramref name="anchor"/>; throws when there is none.</summary>
    public SpecLineViewModel Line(string anchor) => Lines.Single(l => l.Anchor == anchor);
}

/// <summary>One commentable line: its text, change mark and word diff, its threads, and the new-comment box.</summary>
public sealed partial class SpecLineViewModel : ObservableObject
{
    public string Anchor => throw new NotImplementedException();

    public SpecLineKind Kind => throw new NotImplementedException();

    public string Text => throw new NotImplementedException();

    public string? Detail => throw new NotImplementedException();

    public ChangeKind Change => throw new NotImplementedException();

    public IReadOnlyList<DiffToken> TextDiff => throw new NotImplementedException();

    public IReadOnlyList<DiffToken> DetailDiff => throw new NotImplementedException();

    /// <summary>False when 只看變更 hides the line.</summary>
    public bool IsShown => throw new NotImplementedException();

    /// <summary>False on a removed (ghost) line.</summary>
    public bool CanComment => throw new NotImplementedException();

    public ObservableCollection<CommentThreadViewModel> Threads { get; } = [];

    public bool IsComposing => throw new NotImplementedException();

    public string NewText
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public IRelayCommand StartCommentCommand => throw new NotImplementedException();

    /// <summary>Adds <see cref="NewText"/> as a draft comment (Ctrl+Enter, 加入 review).</summary>
    public IRelayCommand AddCommentCommand => throw new NotImplementedException();

    public IRelayCommand CancelCommentCommand => throw new NotImplementedException();
}

/// <summary>A thread: the root comment, then its follow-ups, each with the agent's replies.</summary>
public sealed partial class CommentThreadViewModel : ObservableObject
{
    public string RootId => throw new NotImplementedException();

    public ObservableCollection<CommentViewModel> Comments { get; } = [];

    public bool IsResolved => throw new NotImplementedException();

    /// <summary>True when the agent removed the thread's line.</summary>
    public bool IsOutdated => throw new NotImplementedException();

    public IRelayCommand ResolveCommand => throw new NotImplementedException();

    public IRelayCommand ReopenCommand => throw new NotImplementedException();

    public bool IsReplying => throw new NotImplementedException();

    public string ReplyText
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public IRelayCommand StartReplyCommand => throw new NotImplementedException();

    /// <summary>Adds <see cref="ReplyText"/> as a draft follow-up; on a resolved thread it opens the thread again.</summary>
    public IRelayCommand AddReplyCommand => throw new NotImplementedException();

    public IRelayCommand CancelReplyCommand => throw new NotImplementedException();
}

/// <summary>One comment of a thread and the agent's replies to it.</summary>
public sealed partial class CommentViewModel : ObservableObject
{
    public string Id => throw new NotImplementedException();

    public string Text => throw new NotImplementedException();

    public CommentState State => throw new NotImplementedException();

    public bool IsDraft => throw new NotImplementedException();

    /// <summary>The agent's replies to this comment, from review-replies.md.</summary>
    public IReadOnlyList<string> Replies => throw new NotImplementedException();

    public bool IsEditing => throw new NotImplementedException();

    public string EditText
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public IRelayCommand EditCommand => throw new NotImplementedException();

    public IRelayCommand SaveEditCommand => throw new NotImplementedException();

    public IRelayCommand CancelEditCommand => throw new NotImplementedException();

    public IRelayCommand DeleteCommand => throw new NotImplementedException();
}
