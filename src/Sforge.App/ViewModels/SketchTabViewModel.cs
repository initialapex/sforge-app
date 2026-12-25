using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Core.Sketches;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The drawing tools of the sketch editor (sketch-tools decision): SketchToolSelect, SketchToolBox, SketchToolPen, SketchToolArrow.</summary>
public enum SketchTool
{
    Select,
    Box,
    Pen,
    Arrow,
}

/// <summary>
/// The 草圖 tab of the detail page (placement, mockup-design; mockup sketch-tab-v2): the strip of mockup versions and
/// sketches (SketchStrip), the mockup review of the selected version, and the editor of the selected sketch.
/// At most one of <see cref="SelectedMockup"/> and <see cref="SelectedSketch"/> is set; a live workspace always shows
/// one of them.
/// </summary>
public sealed partial class SketchTabViewModel : ObservableObject
{
    private readonly ForgeHub _hub;
    private readonly IReviewStopStore? _stops;
    private readonly ISketchStore? _sketches;
    private readonly ISketchRenderer? _renderer;
    private readonly IConversations? _conversations;
    private readonly INotificationService? _notifications;
    private readonly IChatPanel? _chat;
    private readonly IFileOpener? _files;
    private readonly IMockupCapture? _capture;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    // The workspace (or finished task) shown and its worktree (or archive folder); null while nothing is shown.
    private RepositoryHome _home;
    private string? _workspaceId;
    private string? _worktree;
    private bool _hasSession;

    // Every sketch of the workspace by number, the new blank one not saved yet included.
    private readonly SortedDictionary<int, SketchEditorViewModel> _editors = [];

    // The highest number given out while this workspace is shown: a discarded number comes back with 復原, so it is never
    // given to another sketch.
    private int _lastNumber;

    // Whether the chat panel was expanded before 放大畫面 folded it.
    private bool _chatWasExpanded;

    public SketchTabViewModel(
        ForgeHub hub,
        IReviewStopStore? stops,
        ISketchStore? sketches,
        ISketchRenderer? renderer,
        IConversations? conversations,
        INotificationService? notifications,
        IChatPanel? chat,
        IFileOpener? files,
        Localizer localizer,
        TimeProvider time,
        IMockupCapture? capture = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _home = RepositoryHome.Of(hub);
        _stops = stops;
        _sketches = sketches;
        _renderer = renderer;
        _conversations = conversations;
        _notifications = notifications;
        _chat = chat;
        _files = files;
        _capture = capture;
        _localizer = localizer;
        _time = time;
        Texts = new SketchTexts(localizer);
        NewText = localizer.Get("sketch.new");
        MockupLabel = localizer.Get("sketch.strip.mockup");
        SketchLabel = localizer.Get("sketch.strip.sketch");
        _focusText = localizer.Get("sketch.focus");
    }

    /// <summary>The view moves the keyboard focus to the element of this AutomationId (看 mockup focuses MockupAccept).</summary>
    public event EventHandler<string>? FocusRequested;

    /// <summary>The developer answered a mockup stop (accepted, or sent a sketch on it): the page reads the answers again.</summary>
    internal event EventHandler? StopAnswered;

    /// <summary>The fixed labels of the tab.</summary>
    public SketchTexts Texts { get; }

    internal Localizer Localizer => _localizer;

    /// <summary>＋ 新草圖 (SketchNew).</summary>
    public string NewText { get; }

    /// <summary>The strip's label before the mockup chips.</summary>
    public string MockupLabel { get; }

    /// <summary>The strip's label before the sketch chips.</summary>
    public string SketchLabel { get; }

    /// <summary>The mockup versions of the workshop's mockup stops, oldest first (MockupChip-&lt;v&gt;).</summary>
    public ObservableCollection<MockupViewModel> Mockups { get; } = [];

    /// <summary>The workshop's sketches by number, drafts and sent ones (SketchChip-&lt;n&gt;).</summary>
    public ObservableCollection<SketchChipViewModel> Sketches { get; } = [];

    /// <summary>還沒有 mockup (MockupNoneText) while there is no mockup stop; null otherwise.</summary>
    [ObservableProperty]
    private string? _mockupNoneText;

    /// <summary>The mockup version shown with its review bar; null while a sketch is shown.</summary>
    [ObservableProperty]
    private MockupViewModel? _selectedMockup;

    /// <summary>The sketch shown in the editor; null while a mockup is shown.</summary>
    [ObservableProperty]
    private SketchEditorViewModel? _selectedSketch;

    /// <summary>True for a finished workshop: only the mockups and the sent sketches show (sketch.finished-readonly).</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>True when ＋ 新草圖 (SketchNew) shows: never for a finished workshop.</summary>
    [ObservableProperty]
    private bool _showsNew;

    /// <summary>放大畫面 (SketchFocusToggle): the header and the chat panel fold away.</summary>
    [ObservableProperty]
    private bool _isFocusMode;

    /// <summary>⤢ 放大畫面, or 還原 while the screen is enlarged.</summary>
    [ObservableProperty]
    private string _focusText;

    /// <summary>The drafts with something drawn on them: "N 草稿" on the tab while no mockup waits (DetailBadge-Sketch).</summary>
    [ObservableProperty]
    private int _draftCount;

    /// <summary>Shows the mockup version with its review bar (MockupChip-&lt;v&gt;).</summary>
    [RelayCommand]
    private void SelectMockup(MockupViewModel mockup) => Show(mockup);

    /// <summary>Shows the sketch in the editor (SketchChip-&lt;n&gt;).</summary>
    [RelayCommand]
    private void SelectSketch(SketchChipViewModel sketch)
    {
        if (sketch is not null && _editors.TryGetValue(sketch.Number, out var editor))
        {
            Show(editor);
        }
    }

    /// <summary>＋ 新草圖 (Ctrl+N): a new blank sketch with the box tool; 畫圖回饋 starts one on a mockup's screen.</summary>
    [RelayCommand(CanExecute = nameof(CanNewSketch))]
    private void NewSketch() => Show(NewEditor(SketchBase.Blank, null));

    private bool CanNewSketch() => _workspaceId is not null && !IsReadOnly;

    /// <summary>放大畫面 (F): folds the header and the chat panel, or brings them back.</summary>
    [RelayCommand]
    private void ToggleFocus()
    {
        IsFocusMode = !IsFocusMode;
        FocusText = _localizer.Get(IsFocusMode ? "sketch.unfocus" : "sketch.focus");
        if (_chat is null)
        {
            return;
        }

        if (IsFocusMode)
        {
            _chatWasExpanded = _chat.IsExpanded;
            _chat.IsExpanded = false;
        }
        else if (_chatWasExpanded)
        {
            _chat.IsExpanded = true;
        }
    }

    private void RequestFocus(string automationId) => FocusRequested?.Invoke(this, automationId);

    // ---------- what the page shows ----------

    /// <summary>The live workspace's mockup stops, answers and session; reads its sketches when another workspace opens.</summary>
    internal void Update(HubState state, WorkspaceInfo workspace, IReadOnlyList<ReviewStop> stops, IReadOnlyList<ReviewStopAnswer> answers)
    {
        var isNew = IsReadOnly
            || !string.Equals(_workspaceId, workspace.Id, StringComparison.Ordinal)
            || !string.Equals(_worktree, workspace.Path, StringComparison.OrdinalIgnoreCase);
        _home = new RepositoryHome(_hub, state.RepositoryPath);
        _hasSession = WorkspaceSessions.Find(state, workspace.Id) is not null;
        if (isNew)
        {
            Load(workspace.Id, workspace.Path, readOnly: false);
        }

        Refresh(stops, answers);
        if (isNew || (SelectedMockup is null && SelectedSketch is null))
        {
            SelectDefault();
        }
    }

    /// <summary>A finished workshop from its archive folder: its mockups and sent sketches, read-only.</summary>
    internal void ShowFinished(string taskId, string? folder, IReadOnlyList<ReviewStop> stops, IReadOnlyList<ReviewStopAnswer> answers)
    {
        _hasSession = false;
        Load(taskId, folder, readOnly: true);
        Refresh(stops, answers);
        SelectDefault();
    }

    /// <summary>Nothing is shown: the details are not read yet, or another page opens.</summary>
    internal void Clear()
    {
        _workspaceId = _worktree = null;
        _editors.Clear();
        _lastNumber = 0;
        SelectedMockup = null;
        SelectedSketch = null;
        Mockups.Clear();
        Sketches.Clear();
        MockupNoneText = null;
        DraftCount = 0;
        IsReadOnly = ShowsNew = false;
        NewSketchCommand.NotifyCanExecuteChanged();
    }

    /// <summary>看 mockup of the banner: the waiting version, with the focus on 接受.</summary>
    internal void ShowWaiting()
    {
        if (Mockups.LastOrDefault(m => m.IsWaiting) is { } waiting)
        {
            Show(waiting);
            RequestFocus("MockupAccept");
        }
    }

    private void Load(string id, string? folder, bool readOnly)
    {
        _workspaceId = id;
        _worktree = folder;
        IsReadOnly = readOnly;
        ShowsNew = !readOnly;
        _editors.Clear();
        _lastNumber = 0;
        SelectedMockup = null;
        SelectedSketch = null;
        Mockups.Clear();
        foreach (var sketch in folder is null || _sketches is null ? [] : _sketches.List(folder))
        {
            _lastNumber = Math.Max(_lastNumber, sketch.Number);

            // A finished workshop shows only what reached the agent.
            if (!readOnly || sketch.SentAt is not null)
            {
                _editors[sketch.Number] = new SketchEditorViewModel(this, sketch);
            }
        }

        NewSketchCommand.NotifyCanExecuteChanged();
    }

    private void Refresh(IReadOnlyList<ReviewStop> stops, IReadOnlyList<ReviewStopAnswer> answers)
    {
        UpdateMockups(stops, answers);
        foreach (var editor in _editors.Values)
        {
            RefreshEditor(editor);
        }

        RefreshChips();
    }

    // The newest stop of each mockup version, oldest version first; an unchanged stop keeps its chip.
    private void UpdateMockups(IReadOnlyList<ReviewStop> stops, IReadOnlyList<ReviewStopAnswer> answers)
    {
        var mockupStops = stops
            .Where(s => s.Kind == ReviewStopKind.Mockup && s.Version is not null && !string.IsNullOrWhiteSpace(s.Ref))
            .GroupBy(s => s.Version!.Value)
            .Select(g => g.Last())
            .OrderBy(s => s.Version)
            .ToList();
        if (!Mockups.Select(m => m.StopId).SequenceEqual(mockupStops.Select(s => s.Id), StringComparer.Ordinal)
            || Mockups.Zip(mockupStops).Any(p => p.First.Version != p.Second.Version || p.First.Ref != p.Second.Ref))
        {
            var kept = Mockups.ToDictionary(m => m.StopId, StringComparer.Ordinal);
            Mockups.Clear();
            foreach (var stop in mockupStops)
            {
                Mockups.Add(kept.TryGetValue(stop.Id, out var old) && old.Version == stop.Version && old.Ref == stop.Ref
                    ? old
                    : new MockupViewModel(stop.Id, stop.Version!.Value, stop.Ref!) { Tab = this });
            }

            if (SelectedMockup is { } shown && !Mockups.Contains(shown))
            {
                SelectedMockup = null;
            }
        }

        var latest = mockupStops.LastOrDefault()?.Version ?? 0;
        foreach (var (mockup, stop) in Mockups.Zip(mockupStops))
        {
            // The lead may add or change the summary of a stop it keeps (mockup-summary).
            mockup.Summary = stop.Summary;
            RefreshMockup(mockup, ReviewStops.AnswerOf(stop, answers), latest);
        }

        MockupNoneText = Mockups.Count == 0 ? _localizer.Get("sketch.mockupNone") : null;
    }

    // review-stop: only the newest version waits and can be accepted; any version can be drawn on in a live workshop.
    private void RefreshMockup(MockupViewModel mockup, ReviewStopAnswer? answer, int latest)
    {
        var v = mockup.Version;
        mockup.Tab = this;
        mockup.IsLatest = v == latest;
        mockup.IsWaiting = answer is null && mockup.IsLatest && !IsReadOnly;
        mockup.IsAccepted = answer?.State == ReviewStopAnswerState.Accepted;
        mockup.ChipText = _localizer.Format("mockup.chip", v);
        mockup.TagText = mockup.IsWaiting ? _localizer.Get("mockup.tag.waiting")
            : answer?.State switch
            {
                ReviewStopAnswerState.Accepted => _localizer.Get("mockup.tag.accepted"),
                ReviewStopAnswerState.Feedback => _localizer.Get("mockup.tag.feedback"),
                _ => null,
            };
        var newer = mockup.IsLatest ? null : _localizer.Format("mockup.state.newer", latest);
        mockup.StateText = mockup.IsWaiting ? _localizer.Get("mockup.state.waiting")
            : answer?.State == ReviewStopAnswerState.Accepted ? _localizer.Format("mockup.state.accepted", Clock(answer.At))
            : answer?.State == ReviewStopAnswerState.Feedback ? Joined(_localizer.Format("mockup.state.feedback", answer.Sketch ?? 0), newer)
            : newer ?? string.Empty;
        mockup.ShowsAccept = mockup.IsWaiting;
        if (!mockup.IsWaiting)
        {
            mockup.AcceptErrorText = null;
        }

        mockup.ShowsFeedback = !IsReadOnly;
        mockup.AcceptText = _localizer.Format("mockup.accept", v);
        mockup.FeedbackText = _localizer.Get(mockup.IsWaiting ? "mockup.feedback" : "mockup.drawOn");
        var exists = _worktree is not null && _stops is not null && _stops.RefExists(_worktree, mockup.Ref);
        mockup.MissingText = exists ? null : _localizer.Format("mockup.missing", mockup.Ref);
        mockup.Path = exists ? System.IO.Path.GetFullPath(System.IO.Path.Combine(_worktree!, mockup.Ref.Replace('/', System.IO.Path.DirectorySeparatorChar))) : null;
        mockup.HasSession = _hasSession;
        mockup.ShowsNoSession = mockup.IsWaiting && !_hasSession;
        mockup.NotifyCommands();
    }

    private static string Joined(string text, string? more) => more is null ? text : text + " · " + more;

    private string Clock(DateTimeOffset at) => WorkspacesViewModel.Local(_time, at).ToString("HH:mm", CultureInfo.InvariantCulture);

    private void RefreshEditor(SketchEditorViewModel editor)
    {
        editor.IsReadOnly = IsReadOnly || editor.SentAt is not null;
        editor.ShowsSend = !editor.IsReadOnly;
        editor.HasSession = _hasSession;
        editor.ShowsNoSession = !editor.IsReadOnly && !_hasSession;
        editor.SendText = _localizer.Get(WaitingMockupOf(editor) is not null ? "sketch.sendFeedback" : "sketch.send");
        editor.BaseText = editor.Base.Kind == SketchBase.MockupKind
            ? _localizer.Format("sketch.base.mockup", editor.Base.Version ?? 0)
            : _localizer.Get("sketch.base.blank");
        editor.StatusText = editor.SentAt is { } at ? _localizer.Format("sketch.sent", Clock(at)) : null;
        editor.Refresh();
    }

    // The waiting mockup stop the sketch is drawn on; null when it is drawn on nothing that waits.
    private MockupViewModel? WaitingMockupOf(SketchEditorViewModel editor) =>
        editor.Base.Kind == SketchBase.MockupKind ? Mockups.FirstOrDefault(m => m.IsWaiting && m.Version == editor.Base.Version) : null;

    // The chips follow the editors; an unchanged chip stays, so the strip does not flicker.
    private void RefreshChips()
    {
        if (!Sketches.Select(c => c.Number).SequenceEqual(_editors.Keys))
        {
            var kept = Sketches.ToDictionary(c => c.Number);
            Sketches.Clear();
            foreach (var number in _editors.Keys)
            {
                Sketches.Add(kept.GetValueOrDefault(number) ?? new SketchChipViewModel(number));
            }
        }

        foreach (var chip in Sketches)
        {
            var editor = _editors[chip.Number];
            chip.Text = _localizer.Format("sketch.chip", chip.Number);
            chip.IsDraft = editor.SentAt is null;
            chip.TagText = _localizer.Get(chip.IsDraft ? "sketch.chip.draft" : "sketch.chip.sent");
            chip.IsSelected = ReferenceEquals(editor, SelectedSketch);
        }

        foreach (var mockup in Mockups)
        {
            mockup.IsSelected = ReferenceEquals(mockup, SelectedMockup);
        }

        DraftCount = _editors.Values.Count(e => e.SentAt is null && e.HasContent);
    }

    // On entering the tab: the version that waits; else the last draft; else the newest mockup; else a new blank sketch
    // (0 steps to draw), or in a finished workshop the last sent sketch.
    private void SelectDefault()
    {
        var lastDraft = _editors.Values.LastOrDefault(e => e.SentAt is null && (e.HasContent || e.Base.Kind == SketchBase.MockupKind));
        if (Mockups.LastOrDefault(m => m.IsWaiting) is { } waiting)
        {
            Show(waiting);
        }
        else if (lastDraft is not null)
        {
            Show(lastDraft);
        }
        else if (Mockups.LastOrDefault() is { } newest)
        {
            Show(newest);
        }
        else if (!IsReadOnly && _workspaceId is not null)
        {
            Show(NewEditor(SketchBase.Blank, null));
        }
        else if (_editors.Values.LastOrDefault() is { } last)
        {
            Show(last);
        }
    }

    private void Show(MockupViewModel? mockup)
    {
        if (mockup is null)
        {
            return;
        }

        SelectedSketch = null;
        SelectedMockup = mockup;
        RefreshChips();
    }

    private void Show(SketchEditorViewModel editor)
    {
        // A mockup base is read the first time the sketch shows.
        if (editor.BaseImage is null && editor.Base.Kind == SketchBase.MockupKind && _worktree is not null)
        {
            editor.BaseImage = _sketches?.ReadBaseImage(_worktree, editor.Number);
        }

        SelectedMockup = null;
        SelectedSketch = editor;
        RefreshChips();
    }

    private SketchEditorViewModel NewEditor(SketchBase sketchBase, byte[]? baseImage)
    {
        var number = Math.Max(_lastNumber, _editors.Keys.LastOrDefault()) + 1;
        _lastNumber = number;
        var editor = new SketchEditorViewModel(this, new SketchDocument(number, sketchBase, string.Empty, [], [], null))
        {
            BaseImage = baseImage,
            Tool = SketchTool.Box,
        };
        _editors[number] = editor;
        RefreshEditor(editor);
        return editor;
    }

    // ---------- what the editors and the mockups ask for ----------

    /// <summary>The draft as it is now, kept at once (sketch.draft-persist).</summary>
    internal void Save(SketchEditorViewModel editor)
    {
        if (_worktree is not { } worktree || IsReadOnly || editor.SentAt is not null || !_editors.ContainsKey(editor.Number))
        {
            return;
        }

        try
        {
            _sketches?.SaveDraft(worktree, editor.ToDocument());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notifications?.Show(_localizer.Format("sketch.saveFailed", ex.Message));
        }

        DraftCount = _editors.Values.Count(e => e.SentAt is null && e.HasContent);
    }

    /// <summary>A Snackbar message, with 復原 when <paramref name="undo"/> is given.</summary>
    internal void Notify(string message, Action? undo)
    {
        if (undo is null)
        {
            _notifications?.Show(message);
        }
        else
        {
            _notifications?.Show(message, _localizer.Get("sketch.restore"), undo);
        }
    }

    /// <summary>
    /// SketchSend: tells the agent "[草圖 n] note" with the paths, then writes the JSON and the PNG; a sketch on the
    /// waiting mockup version answers its stop as feedback.
    /// </summary>
    internal async Task SendAsync(SketchEditorViewModel editor)
    {
        if (_workspaceId is not { } id || _worktree is not { } worktree || !editor.CanSendNow)
        {
            return;
        }

        var home = _home;
        var now = _time.GetUtcNow();
        var note = editor.Note.Trim();
        var sketch = editor.ToDocument() with { Note = note, Boxes = SketchLayout.WithParents(editor.Boxes), SentAt = now };
        var n = sketch.Number;
        var waiting = WaitingMockupOf(editor);
        editor.IsSending = true;
        editor.SendErrorText = null;
        byte[] png;
        bool isSent;
        try
        {
            // Drawn first: a sketch that cannot be drawn is not announced.
            png = _renderer?.Render(sketch, editor.BaseImage) ?? [];
            var text = _localizer.Format(
                "sketch.message", n, note.Length > 0 ? note : _localizer.Get("sketch.noNote"), SketchPaths.PngRelative(n), SketchPaths.JsonRelative(n));
            isSent = _conversations is not null && await _conversations.SendAsync(home.Repository, id, text).ConfigureAwait(true);
        }
        finally
        {
            editor.IsSending = false;
        }

        // The files are written once the agent has the message, so a sketch on disk is always one the agent was sent; the
        // agent reads them seconds later, while this write takes milliseconds.
        if (!isSent)
        {
            editor.SendErrorText = _localizer.Format("sketch.sendError", DecisionGroupViewModel.FailureReason(home, id, _localizer));
            return;
        }

        try
        {
            _sketches?.WriteSent(worktree, sketch, png);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notifications?.Show(_localizer.Format("sketch.saveFailed", ex.Message));
        }

        editor.MarkSent(now);
        RefreshEditor(editor);
        RefreshChips();
        if (waiting is not null && _stops is not null)
        {
            _stops.AppendAnswer(worktree, new ReviewStopAnswer(waiting.StopId, ReviewStopAnswerState.Feedback, n, null, now), _notifications, _localizer);
            StopAnswered?.Invoke(this, EventArgs.Empty);
        }

        DecisionGroupViewModel.ShowSent(_notifications, _localizer, _localizer.Format("sketch.sentToast", n), home, () => _chat?.Show(id, ChatFocus.End));
    }

    /// <summary>SketchDiscard: deletes the draft; 復原 of the Snackbar brings it back as it was.</summary>
    internal void Discard(SketchEditorViewModel editor)
    {
        if (_worktree is not { } worktree || IsReadOnly || editor.SentAt is not null || !_editors.Remove(editor.Number))
        {
            return;
        }

        try
        {
            _sketches?.DeleteDraft(worktree, editor.Number);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notifications?.Show(_localizer.Format("sketch.saveFailed", ex.Message));
        }

        // As the mockup: the version that waits; else the last sketch; else the newest mockup; else a new blank one.
        if (Mockups.LastOrDefault(m => m.IsWaiting) is { } waiting)
        {
            Show(waiting);
        }
        else if (_editors.Values.LastOrDefault() is { } last)
        {
            Show(last);
        }
        else if (Mockups.LastOrDefault() is { } newest)
        {
            Show(newest);
        }
        else
        {
            Show(NewEditor(SketchBase.Blank, null));
        }

        Notify(_localizer.Format("sketch.discarded", editor.Number), () => Restore(worktree, editor));
    }

    // 復原 of a discard: the draft goes back to disk, and to the strip while its workspace is still shown.
    private void Restore(string worktree, SketchEditorViewModel editor)
    {
        try
        {
            if (editor.BaseImage is { } image)
            {
                _sketches?.SaveBaseImage(worktree, editor.Number, image);
            }

            _sketches?.SaveDraft(worktree, editor.ToDocument());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notifications?.Show(_localizer.Format("sketch.saveFailed", ex.Message));
            return;
        }

        if (string.Equals(_worktree, worktree, StringComparison.OrdinalIgnoreCase) && !IsReadOnly)
        {
            _editors[editor.Number] = editor;
            Show(editor);
        }
    }

    /// <summary>SketchDuplicate: a new draft with the same base, boxes and strokes.</summary>
    internal void Duplicate(SketchEditorViewModel editor)
    {
        if (_worktree is not { } worktree || IsReadOnly)
        {
            return;
        }

        var copy = NewEditor(editor.Base, editor.BaseImage);
        copy.Tool = SketchTool.Select;
        copy.Fill(editor.Boxes, editor.Strokes);
        if (editor.BaseImage is { } image)
        {
            _sketches?.SaveBaseImage(worktree, copy.Number, image);
        }

        Save(copy);
        Show(copy);
        Notify(_localizer.Format("sketch.duplicated", copy.Number), null);
    }

    /// <summary>SketchStartSession, MockupStartSession: the chat panel of the workspace, where a session starts.</summary>
    internal void StartSession()
    {
        if (_workspaceId is { } id)
        {
            _chat?.ShowToStart(id);
        }
    }

    /// <summary>MockupOpenBrowser: the mockup file in its default program, the browser.</summary>
    internal void OpenInBrowser(MockupViewModel mockup)
    {
        if (mockup.Path is { } path)
        {
            _files?.Open(path);
        }
    }

    /// <summary>MockupAccept: tells the agent, then records accepted (accept-note: one click, no text).</summary>
    internal async Task AcceptAsync(MockupViewModel mockup)
    {
        if (_workspaceId is not { } id || _worktree is not { } worktree || !mockup.CanAcceptNow)
        {
            return;
        }

        var text = _localizer.Format("mockup.accept.message", mockup.Version, mockup.Ref);
        var home = _home;
        mockup.AcceptErrorText = null;
        mockup.IsBusy = true;
        bool isSent;
        try
        {
            isSent = _conversations is not null && await _conversations.SendAsync(home.Repository, id, text).ConfigureAwait(true);
        }
        finally
        {
            mockup.IsBusy = false;
        }

        // Recorded only once the agent has the message, so the two never disagree.
        if (!isSent)
        {
            var error = _localizer.Format("mockup.accept.error", DecisionGroupViewModel.FailureReason(home, id, _localizer), mockup.Version, mockup.AcceptText);
            if (Mockups.Contains(mockup))
            {
                mockup.AcceptErrorText = error;
            }
            else
            {
                // Another workspace is shown by now.
                _notifications?.Show(error);
            }

            return;
        }

        _stops?.AppendAnswer(worktree, new ReviewStopAnswer(mockup.StopId, ReviewStopAnswerState.Accepted, null, null, _time.GetUtcNow()), _notifications, _localizer);
        DecisionGroupViewModel.ShowSent(_notifications, _localizer, _localizer.Format("mockup.accept.toast", mockup.Version), home, () => _chat?.Show(id, ChatFocus.End));
        StopAnswered?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>MockupFeedback: a new sketch on what MockupView shows now, faded (mockup-host, capture-scale).</summary>
    internal async Task FeedbackAsync(MockupViewModel mockup)
    {
        if (_worktree is not { } worktree || IsReadOnly || !mockup.CanFeedbackNow)
        {
            return;
        }

        MockupShot? shot;
        mockup.IsBusy = true;
        try
        {
            shot = _capture is null ? null : await _capture.CaptureAsync().ConfigureAwait(true);
        }
        finally
        {
            mockup.IsBusy = false;
        }

        if (shot is null || !string.Equals(_worktree, worktree, StringComparison.OrdinalIgnoreCase))
        {
            _notifications?.Show(_localizer.Get("mockup.captureFailed"));
            return;
        }

        var editor = NewEditor(new SketchBase(SketchBase.MockupKind, mockup.Version, mockup.Ref, shot.PixelWidth, shot.PixelHeight, shot.Scale), shot.Png);
        try
        {
            _sketches?.SaveBaseImage(worktree, editor.Number, shot.Png);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notifications?.Show(_localizer.Format("sketch.saveFailed", ex.Message));
        }

        // Kept at once: the captured screen is the start of the feedback, even before anything is drawn.
        Save(editor);
        Show(editor);
        _notifications?.Show(_localizer.Format("mockup.feedback.toast", mockup.Version));
    }
}

/// <summary>
/// One mockup version (MockupChip-&lt;v&gt;) and, while selected, its review bar (MockupReviewBar) and view (MockupView).
/// Only the latest version that waits can be accepted; an older one only offers 在這版上畫.
/// </summary>
public sealed partial class MockupViewModel : ObservableObject
{
    public MockupViewModel(string stopId, int version, string reference)
    {
        StopId = stopId;
        Version = version;
        Ref = reference;
    }

    /// <summary>The tab that sends, records and captures for this version.</summary>
    internal SketchTabViewModel? Tab { get; set; }

    /// <summary>The id of the mockup stop in review-stop.json.</summary>
    public string StopId { get; }

    public int Version { get; }

    /// <summary>The mockup file, relative to the worktree.</summary>
    public string Ref { get; }

    /// <summary>Why the accept did not reach the agent (MockupAcceptError); null otherwise (send-error-places).</summary>
    [ObservableProperty]
    private string? _acceptErrorText;

    /// <summary>"v&lt;n&gt;" on the chip.</summary>
    [ObservableProperty]
    private string _chipText = string.Empty;

    /// <summary>The chip's tag: 等你審查 (with the orange ●), ✓ 已接受, or 已回饋; null for none.</summary>
    [ObservableProperty]
    private string? _tagText;

    /// <summary>True while the stop of this version waits for the developer (orange).</summary>
    [ObservableProperty]
    private bool _isWaiting;

    /// <summary>True once the developer accepted this version (green).</summary>
    [ObservableProperty]
    private bool _isAccepted;

    /// <summary>True for the newest version.</summary>
    [ObservableProperty]
    private bool _isLatest;

    /// <summary>True while this chip is the one shown.</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>The review bar's state (MockupReviewState): 等你審查, ✓ 你已接受 · …, or 已回饋（草圖 n）….</summary>
    [ObservableProperty]
    private string _stateText = string.Empty;

    /// <summary>True when 接受 vN (MockupAccept) shows: the latest version while it waits.</summary>
    [ObservableProperty]
    private bool _showsAccept;

    /// <summary>True when 畫圖回饋 / 在這版上畫 (MockupFeedback) shows: never for a finished workshop.</summary>
    [ObservableProperty]
    private bool _showsFeedback;

    /// <summary>接受 vN.</summary>
    [ObservableProperty]
    private string _acceptText = string.Empty;

    /// <summary>畫圖回饋 on the waiting version, 在這版上畫 on any other.</summary>
    [ObservableProperty]
    private string _feedbackText = string.Empty;

    /// <summary>找不到 mockup 檔案… (MockupMissingText) when the file of <see cref="Ref"/> is gone; null otherwise.</summary>
    [ObservableProperty]
    private string? _missingText;

    /// <summary>沒有 session，不能接受 (MockupNoSession) with 啟動 lead (MockupStartSession).</summary>
    [ObservableProperty]
    private bool _showsNoSession;

    /// <summary>The full path of the mockup file, which MockupView (WebView2) shows; null when it is missing.</summary>
    [ObservableProperty]
    private string? _path;

    /// <summary>The lead's note of this version from review-stop.json (MockupProposalText); null when it has none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSummary))]
    private string? _summary;

    /// <summary>True when 看說明 (MockupProposalToggle) shows: the stop has a summary.</summary>
    public bool HasSummary => Summary is not null;

    /// <summary>True while MockupProposalText is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryToggleText))]
    private bool _isSummaryOpen;

    /// <summary>看說明 › while closed, 收起說明 while open.</summary>
    public string SummaryToggleText => Tab?.Localizer.Get(IsSummaryOpen ? "mockup.proposalHide" : "mockup.proposalShow") ?? string.Empty;

    /// <summary>MockupProposalToggle: opens or closes MockupProposalText.</summary>
    [RelayCommand]
    private void ToggleSummary() => IsSummaryOpen = !IsSummaryOpen;

    // A stop rewritten without a summary leaves nothing to show.
    partial void OnSummaryChanged(string? value)
    {
        if (value is null)
        {
            IsSummaryOpen = false;
        }
    }

    /// <summary>True while an accept or a capture runs.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand), nameof(FeedbackCommand))]
    private bool _isBusy;

    /// <summary>True while the workspace has an app session the accept can go to.</summary>
    internal bool HasSession { get; set; }

    internal bool CanAcceptNow => CanAccept();

    internal bool CanFeedbackNow => CanFeedback();

    /// <summary>MockupAccept: records accepted in review-stop-answers.json and tells the agent (accept-note: one click).</summary>
    [RelayCommand(CanExecute = nameof(CanAccept))]
    private Task AcceptAsync() => Tab?.AcceptAsync(this) ?? Task.CompletedTask;

    private bool CanAccept() => Tab is not null && ShowsAccept && Path is not null && HasSession && !IsBusy;

    /// <summary>MockupFeedback: a new sketch on this version's current screen (mockup-host, capture-scale).</summary>
    [RelayCommand(CanExecute = nameof(CanFeedback))]
    private Task FeedbackAsync() => Tab?.FeedbackAsync(this) ?? Task.CompletedTask;

    private bool CanFeedback() => Tab is not null && ShowsFeedback && Path is not null && !IsBusy;

    /// <summary>MockupOpenBrowser: the same file in the default browser.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenBrowser))]
    private void OpenBrowser() => Tab?.OpenInBrowser(this);

    private bool CanOpenBrowser() => Path is not null;

    /// <summary>MockupStartSession: the chat panel of the workspace, where a session starts.</summary>
    [RelayCommand]
    private void StartSession() => Tab?.StartSession();

    internal void NotifyCommands()
    {
        AcceptCommand.NotifyCanExecuteChanged();
        FeedbackCommand.NotifyCanExecuteChanged();
        OpenBrowserCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>One sketch of the strip (SketchChip-&lt;n&gt;): 草圖 n with 草稿 or 已送出.</summary>
public sealed partial class SketchChipViewModel(int number) : ObservableObject
{
    public int Number { get; } = number;

    /// <summary>草圖 n.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>草稿 or 已送出.</summary>
    [ObservableProperty]
    private string _tagText = string.Empty;

    /// <summary>True while the sketch is a draft.</summary>
    [ObservableProperty]
    private bool _isDraft;

    /// <summary>True while this sketch is the one shown.</summary>
    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>The fixed labels of the 草圖 tab.</summary>
public sealed class SketchTexts(Localizer localizer)
{
    public string Select { get; } = localizer.Get("sketch.tool.select");

    public string Box { get; } = localizer.Get("sketch.tool.box");

    public string Pen { get; } = localizer.Get("sketch.tool.pen");

    public string Arrow { get; } = localizer.Get("sketch.tool.arrow");

    public string Grid { get; } = localizer.Get("sketch.grid");

    public string Undo { get; } = localizer.Get("sketch.undo");

    public string Redo { get; } = localizer.Get("sketch.redo");

    public string Delete { get; } = localizer.Get("sketch.delete");

    public string Clear { get; } = localizer.Get("sketch.clear");

    public string Base { get; } = localizer.Get("sketch.base");

    public string LabelPlaceholder { get; } = localizer.Get("sketch.labelPlaceholder");

    public string NotePlaceholder { get; } = localizer.Get("sketch.notePlaceholder");

    public string Discard { get; } = localizer.Get("sketch.discard");

    public string Duplicate { get; } = localizer.Get("sketch.duplicate");

    public string NoSession { get; } = localizer.Get("sketch.noSession");

    public string StartSession { get; } = localizer.Get("sketch.startSession");

    public string Retry { get; } = localizer.Get("sketch.retry");

    public string OpenBrowser { get; } = localizer.Get("mockup.openBrowser");

    public string MockupNoSession { get; } = localizer.Get("mockup.noSession");

    public string Canvas { get; } = localizer.Get("sketch.canvas");
}
