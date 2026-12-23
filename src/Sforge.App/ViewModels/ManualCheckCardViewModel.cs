using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Sforge.App.ViewModels;

/// <summary>What the card of a manual case shows (card-design decision, mockup manual-check-card-v1).</summary>
public enum ManualCheckState
{
    /// <summary>The phase is before verify: nothing to check yet.</summary>
    LaterPhase,

    /// <summary>等你檢查: 不通過… and 通過 are offered.</summary>
    Waiting,

    /// <summary>不通過… is open: 你看到什麼 must be filled in.</summary>
    WritingFailure,

    /// <summary>已記為通過 · 復原: written after 5 s, or as soon as the card is out of sight.</summary>
    PassPending,

    Recording,

    Passed,

    Failed,

    /// <summary>An agent recorded FAIL: it waits for the agent, not for the developer.</summary>
    FailedByAgent,

    /// <summary>改判…: the recorded result stays until another one is written.</summary>
    Rejudging,

    /// <summary>程式已更新，請重新檢查: HEAD is not the version of the card.</summary>
    Stale,

    /// <summary>The verdict was not written; the message stays until a retry works or the developer closes it.</summary>
    RecordFailed,

    /// <summary>The sforge CLI cannot bind a result to a commit.</summary>
    CliTooOld,
}

/// <summary>A step: what to do and what to see. <see cref="See"/> is null for a step without <c>-&gt;</c>.</summary>
public sealed record ManualStepViewModel(int Number, string Do, string? See);

/// <summary>A file of <c>.sforge/evidence/&lt;case&gt;/</c>.</summary>
public sealed record EvidenceFileViewModel(string Name, string Path);

/// <summary>
/// The card of one manual case. It knows no page, so 驗收 and the lists show the same card (reusable-card decision).
/// </summary>
public sealed class ManualCheckCardViewModel : ObservableObject
{
    internal ManualCheckCardViewModel(string id) => Id = id;

    public string Id { get; }

    public ManualCheckState State => throw new NotImplementedException();

    public string ResultText => throw new NotImplementedException();

    /// <summary>The short commit the card is about (CheckCommit); it changes only through <see cref="RepinCommand"/>.</summary>
    public string CommitText => throw new NotImplementedException();

    public string? Given => throw new NotImplementedException();

    public IReadOnlyList<ManualStepViewModel> Steps => throw new NotImplementedException();

    /// <summary>What the agent saw: the note of its result at HEAD; null without one.</summary>
    public string? Observation => throw new NotImplementedException();

    public IReadOnlyList<EvidenceFileViewModel> EvidenceFiles => throw new NotImplementedException();

    /// <summary>The developer's or the agent's note of a failed case.</summary>
    public string? Note => throw new NotImplementedException();

    /// <summary>你看到什麼: kept while the card is closed, stale or could not be written.</summary>
    public string Seen
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <summary>程式已更新 with both short commits; null unless <see cref="ManualCheckState.Stale"/>.</summary>
    public string? StaleText => throw new NotImplementedException();

    /// <summary>What was not written and why; null without a failure.</summary>
    public string? ErrorText => throw new NotImplementedException();

    public IAsyncRelayCommand PassCommand => throw new NotImplementedException();

    public IRelayCommand UndoCommand => throw new NotImplementedException();

    public IRelayCommand FailCommand => throw new NotImplementedException();

    public IRelayCommand CancelFailCommand => throw new NotImplementedException();

    public IAsyncRelayCommand SendFailCommand => throw new NotImplementedException();

    public IRelayCommand RejudgeCommand => throw new NotImplementedException();

    public IRelayCommand CancelRejudgeCommand => throw new NotImplementedException();

    public IRelayCommand RepinCommand => throw new NotImplementedException();

    public IAsyncRelayCommand RetryCommand => throw new NotImplementedException();

    public IRelayCommand CloseErrorCommand => throw new NotImplementedException();
}
