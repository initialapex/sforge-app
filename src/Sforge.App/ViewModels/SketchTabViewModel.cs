using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
/// Exactly one of <see cref="SelectedMockup"/> and <see cref="SelectedSketch"/> is set while a workspace is shown.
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
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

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
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _stops = stops;
        _sketches = sketches;
        _renderer = renderer;
        _conversations = conversations;
        _notifications = notifications;
        _chat = chat;
        _files = files;
        _localizer = localizer;
        _time = time;
        NewText = localizer.Get("sketch.new");
        MockupLabel = localizer.Get("sketch.strip.mockup");
        SketchLabel = localizer.Get("sketch.strip.sketch");
    }

    /// <summary>The view moves the keyboard focus to the element of this AutomationId (看 mockup focuses MockupAccept).</summary>
    public event EventHandler<string>? FocusRequested;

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

    /// <summary>Shows the mockup version with its review bar (MockupChip-&lt;v&gt;).</summary>
    [RelayCommand]
    private void SelectMockup(MockupViewModel mockup) => throw new NotImplementedException();

    /// <summary>Shows the sketch in the editor (SketchChip-&lt;n&gt;).</summary>
    [RelayCommand]
    private void SelectSketch(SketchChipViewModel sketch) => throw new NotImplementedException();

    /// <summary>＋ 新草圖: a new blank draft (on the waiting mockup version when one waits).</summary>
    [RelayCommand(CanExecute = nameof(CanNewSketch))]
    private void NewSketch() => throw new NotImplementedException();

    private bool CanNewSketch() => throw new NotImplementedException();

    [RelayCommand]
    private void ToggleFocus() => throw new NotImplementedException();

    private void RequestFocus(string automationId) => FocusRequested?.Invoke(this, automationId);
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

    /// <summary>The id of the mockup stop in review-stop.json.</summary>
    public string StopId { get; }

    public int Version { get; }

    /// <summary>The mockup file, relative to the worktree.</summary>
    public string Ref { get; }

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

    /// <summary>MockupAccept: records accepted in review-stop-answers.json and tells the agent (accept-note: one click).</summary>
    [RelayCommand(CanExecute = nameof(CanAccept))]
    private Task AcceptAsync() => throw new NotImplementedException();

    private bool CanAccept() => throw new NotImplementedException();

    /// <summary>MockupFeedback: a new sketch on this version's current screen (mockup-host, capture-scale).</summary>
    [RelayCommand(CanExecute = nameof(CanFeedback))]
    private void Feedback() => throw new NotImplementedException();

    private bool CanFeedback() => throw new NotImplementedException();

    /// <summary>MockupOpenBrowser: the same file in the default browser.</summary>
    [RelayCommand]
    private void OpenBrowser() => throw new NotImplementedException();

    /// <summary>MockupStartSession: the chat panel of the workspace, where a session starts.</summary>
    [RelayCommand]
    private void StartSession() => throw new NotImplementedException();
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
}

/// <summary>
/// The editor of one sketch (SketchToolbar, SketchCanvas, the send row). Boxes and strokes are in sketch units
/// (capture-scale); the view turns mouse drags into <see cref="AddBox"/>, <see cref="MoveBox"/>, <see cref="AddPen"/>
/// and <see cref="AddArrow"/>. Every change is saved as a draft at once; a sent sketch is read-only.
/// </summary>
public sealed partial class SketchEditorViewModel : ObservableObject
{
    public SketchEditorViewModel(int number) => Number = number;

    public int Number { get; }

    /// <summary>The tool in use; a new box returns to <see cref="SketchTool.Select"/>.</summary>
    [ObservableProperty]
    private SketchTool _tool = SketchTool.Select;

    /// <summary>格線 (SketchGridToggle): boxes snap to the 16 px grid while on.</summary>
    [ObservableProperty]
    private bool _isGridOn = true;

    /// <summary>The boxes (SketchBox-&lt;id&gt;), each with its parent inferred from position.</summary>
    [ObservableProperty]
    private IReadOnlyList<SketchBox> _boxes = [];

    /// <summary>The pen strokes and arrows (SketchStroke-&lt;id&gt;).</summary>
    [ObservableProperty]
    private IReadOnlyList<SketchStroke> _strokes = [];

    /// <summary>The selected box or stroke; null for none.</summary>
    [ObservableProperty]
    private string? _selectedId;

    /// <summary>SketchSelectionText: 「label」 w×h · 在「parent」裡 · n 個子方塊, or the tool's hint.</summary>
    [ObservableProperty]
    private string? _selectionText;

    /// <summary>The box whose label box (SketchLabelTextBox) is open; null when none is.</summary>
    [ObservableProperty]
    private string? _labelEditId;

    /// <summary>The one-line note (SketchNote).</summary>
    [ObservableProperty]
    private string _note = string.Empty;

    /// <summary>SketchCountText: n 個方塊 · m 筆 (· k 個沒有標籤).</summary>
    [ObservableProperty]
    private string _countText = string.Empty;

    /// <summary>What the sketch is drawn on.</summary>
    [ObservableProperty]
    private SketchBase _base = SketchBase.Blank;

    /// <summary>SketchBase: 空白 or mockup vN.</summary>
    [ObservableProperty]
    private string _baseText = string.Empty;

    /// <summary>True for a sent sketch or in a finished workshop.</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>True when the send row (SketchNote, SketchDiscard, SketchSend) shows.</summary>
    [ObservableProperty]
    private bool _showsSend;

    /// <summary>送出給 agent, or 送出回饋給 agent on the waiting mockup version.</summary>
    [ObservableProperty]
    private string _sendText = string.Empty;

    /// <summary>SketchStatusText of a sent sketch: 已送出 · HH:mm · 等 agent 回覆; null for a draft.</summary>
    [ObservableProperty]
    private string? _statusText;

    /// <summary>SketchSendError after a failed send; null otherwise. The draft stays.</summary>
    [ObservableProperty]
    private string? _sendErrorText;

    /// <summary>SketchNoSession with SketchStartSession, while the workspace has no app session.</summary>
    [ObservableProperty]
    private bool _showsNoSession;

    /// <summary>Adds the box dragged from (x, y) with size (w, h), snapped while the grid is on; returns its id and opens its label box.</summary>
    public string AddBox(double x, double y, double w, double h) => throw new NotImplementedException();

    /// <summary>Moves the box and the boxes inside it by (dx, dy); one undo step.</summary>
    public void MoveBox(string id, double dx, double dy) => throw new NotImplementedException();

    /// <summary>Sets the box's position and size (a corner drag), snapped while the grid is on.</summary>
    public void ResizeBox(string id, double x, double y, double w, double h) => throw new NotImplementedException();

    /// <summary>Sets the box's label (Enter in SketchLabelTextBox) and returns to the select tool.</summary>
    public void SetLabel(string id, string label) => throw new NotImplementedException();

    /// <summary>Adds a free-hand stroke through <paramref name="points"/>.</summary>
    public void AddPen(IReadOnlyList<SketchPoint> points) => throw new NotImplementedException();

    /// <summary>Adds a straight arrow from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public void AddArrow(SketchPoint from, SketchPoint to) => throw new NotImplementedException();

    /// <summary>Selects the box or stroke <paramref name="id"/>; null selects nothing.</summary>
    public void Select(string? id) => throw new NotImplementedException();

    [RelayCommand]
    private void SelectTool(SketchTool tool) => throw new NotImplementedException();

    [RelayCommand]
    private void ToggleGrid() => throw new NotImplementedException();

    /// <summary>SketchUndo (Ctrl+Z).</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => throw new NotImplementedException();

    private bool CanUndo() => throw new NotImplementedException();

    /// <summary>SketchRedo (Ctrl+Y).</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => throw new NotImplementedException();

    private bool CanRedo() => throw new NotImplementedException();

    /// <summary>SketchDelete: removes the selected box or stroke.</summary>
    [RelayCommand]
    private void Delete() => throw new NotImplementedException();

    /// <summary>SketchClear: removes everything; the Snackbar's 復原 brings it back.</summary>
    [RelayCommand]
    private void Clear() => throw new NotImplementedException();

    /// <summary>
    /// SketchSend: writes sketch-&lt;n&gt;.json and .png and sends "[草圖 n] note" with both paths to the workspace's
    /// session; afterwards the sketch is read-only.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsync() => throw new NotImplementedException();

    private bool CanSend() => throw new NotImplementedException();

    /// <summary>SketchRetry after a failed send.</summary>
    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync() => throw new NotImplementedException();

    private bool CanRetry() => throw new NotImplementedException();

    /// <summary>SketchDiscard: deletes the draft; the Snackbar's 復原 brings it back.</summary>
    [RelayCommand]
    private void Discard() => throw new NotImplementedException();

    /// <summary>SketchDuplicate: a new draft with the same base, boxes and strokes.</summary>
    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    private void Duplicate() => throw new NotImplementedException();

    private bool CanDuplicate() => throw new NotImplementedException();

    /// <summary>SketchStartSession: the chat panel of the workspace, where a session starts.</summary>
    [RelayCommand]
    private void StartSession() => throw new NotImplementedException();
}
