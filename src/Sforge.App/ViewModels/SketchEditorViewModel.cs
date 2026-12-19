using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Sketches;

namespace Sforge.App.ViewModels;

/// <summary>A box as the canvas draws it (SketchBox-&lt;id&gt;): its label or 沒有標籤, and how it is marked.</summary>
public sealed record SketchBoxItem(
    string Id, string Label, double X, double Y, double W, double H, bool HasLabel, bool IsSelected, bool IsParentOfSelected, bool ShowsHandles);

/// <summary>A pen stroke or an arrow as the canvas draws it (SketchStroke-&lt;id&gt;).</summary>
public sealed record SketchStrokeItem(string Id, string Kind, IReadOnlyList<SketchPoint> Points, bool IsSelected);

/// <summary>
/// The editor of one sketch (SketchToolbar, SketchCanvas, the send row). Boxes and strokes are in sketch units
/// (capture-scale); the view passes the pointer in those units to <see cref="PointerDown"/>, <see cref="PointerMove"/>
/// and <see cref="PointerUp"/>, which draw with the tool in use and end in <see cref="AddBox"/>, <see cref="MoveBox"/>,
/// <see cref="ResizeBox"/>, <see cref="AddPen"/> or <see cref="AddArrow"/>. Every change is saved as a draft at once
/// and is one undo step; a sent sketch is read-only.
/// </summary>
public sealed partial class SketchEditorViewModel : ObservableObject
{
    private const int UndoDepth = 100;

    private readonly SketchTabViewModel? _tab;
    private readonly List<Content> _undo = [];
    private readonly List<Content> _redo = [];
    private Gesture? _gesture;

    /// <summary>A blank sketch of its own, which saves and sends nothing.</summary>
    public SketchEditorViewModel(int number)
        : this(null, new SketchDocument(number, SketchBase.Blank, string.Empty, [], [], null))
    {
    }

    internal SketchEditorViewModel(SketchTabViewModel? tab, SketchDocument sketch)
    {
        _tab = tab;
        Number = sketch.Number;
        _base = sketch.Base;
        _note = sketch.Note;
        _boxes = SketchLayout.WithParents(sketch.Boxes);
        _strokes = sketch.Strokes;
        SentAt = sketch.SentAt;
    }

    public int Number { get; }

    /// <summary>When the sketch was sent; null for a draft.</summary>
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>The tab's labels.</summary>
    public SketchTexts? Texts => _tab?.Texts;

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

    /// <summary>The boxes as drawn, larger first so a child lies above its parent.</summary>
    [ObservableProperty]
    private IReadOnlyList<SketchBoxItem> _boxItems = [];

    /// <summary>The strokes as drawn.</summary>
    [ObservableProperty]
    private IReadOnlyList<SketchStrokeItem> _strokeItems = [];

    /// <summary>The box being dragged out with the box tool; null otherwise.</summary>
    [ObservableProperty]
    private SketchBox? _previewBox;

    /// <summary>The pen stroke or arrow being drawn; null otherwise.</summary>
    [ObservableProperty]
    private SketchStroke? _previewStroke;

    /// <summary>The selected box or stroke; null for none.</summary>
    [ObservableProperty]
    private string? _selectedId;

    /// <summary>SketchSelectionText: 「label」 w×h · 在「parent」裡 · n 個子方塊, or the tool's hint.</summary>
    public string? SelectionText => SelectionDetail is null ? null : SelectionLabel + SelectionDetail;

    /// <summary>The 「label」 of SelectionText with the space after it, empty when no box is selected: the part the toolbar cuts first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    private string _selectionLabel = string.Empty;

    /// <summary>The rest of SelectionText, from the size on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    private string? _selectionDetail;

    /// <summary>The box whose label box (SketchLabelTextBox) is open; null when none is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LabelBox))]
    private string? _labelEditId;

    /// <summary>The text in SketchLabelTextBox.</summary>
    [ObservableProperty]
    private string _labelText = string.Empty;

    /// <summary>The one-line note (SketchNote).</summary>
    [ObservableProperty]
    private string _note = string.Empty;

    /// <summary>SketchCountText: n 個方塊 · m 筆 (· k 個沒有標籤).</summary>
    [ObservableProperty]
    private string _countText = string.Empty;

    /// <summary>What the sketch is drawn on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanvasWidth), nameof(CanvasHeight))]
    private SketchBase _base = SketchBase.Blank;

    /// <summary>The captured mockup screen the sketch is drawn on (PNG); null for a blank base.</summary>
    [ObservableProperty]
    private byte[]? _baseImage;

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

    /// <summary>True while the sketch goes to the agent.</summary>
    [ObservableProperty]
    private bool _isSending;

    /// <summary>The canvas width in sketch units: the base's pixels ÷ its scale (1280 for a blank base).</summary>
    public double CanvasWidth => Base.PixelWidth / Base.Scale;

    /// <summary>The canvas height in sketch units (720 for a blank base).</summary>
    public double CanvasHeight => Base.PixelHeight / Base.Scale;

    /// <summary>True once something is drawn.</summary>
    public bool HasContent => Boxes.Count > 0 || Strokes.Count > 0;

    /// <summary>The box whose label is being edited, where SketchLabelTextBox shows; null otherwise.</summary>
    public SketchBox? LabelBox => LabelEditId is { } id ? Boxes.FirstOrDefault(b => b.Id == id) : null;

    /// <summary>True while the workspace has an app session the sketch can go to.</summary>
    internal bool HasSession { get; set; }

    internal bool CanSendNow => CanSend();

    /// <summary>The sketch as it is now.</summary>
    internal SketchDocument ToDocument() => new(Number, Base, Note, Boxes, Strokes, SentAt);

    // ---------- drawing ----------

    /// <summary>Adds the box dragged from (x, y) with size (w, h), snapped while the grid is on; returns its id and opens its label box.</summary>
    public string AddBox(double x, double y, double w, double h)
    {
        var (left, top, width, height) = Fit(x, y, w, h);
        var id = NextId();
        Change([.. Boxes, new SketchBox(id, string.Empty, left, top, width, height, null)], Strokes);
        Tool = SketchTool.Select;
        SelectedId = id;
        LabelText = string.Empty;
        LabelEditId = id;
        Refresh();
        return id;
    }

    /// <summary>Moves the box and the boxes inside it by (dx, dy), by whole grid steps while the grid is on; one undo step.</summary>
    public void MoveBox(string id, double dx, double dy)
    {
        if (IsGridOn)
        {
            (dx, dy) = (SketchLayout.Snap(dx), SketchLayout.Snap(dy));
        }

        if (Boxes.All(b => b.Id != id) || (dx == 0 && dy == 0))
        {
            return;
        }

        Change(SketchLayout.Move(Boxes, id, dx, dy), Strokes);
    }

    /// <summary>Sets the box's position and size (a corner drag), snapped while the grid is on.</summary>
    public void ResizeBox(string id, double x, double y, double w, double h)
    {
        var (left, top, width, height) = Fit(x, y, w, h);
        if (Boxes.FirstOrDefault(b => b.Id == id) is not { } box || (box.X, box.Y, box.W, box.H) == (left, top, width, height))
        {
            return;
        }

        Change([.. Boxes.Select(b => b.Id == id ? b with { X = left, Y = top, W = width, H = height } : b)], Strokes);
    }

    /// <summary>Sets the box's label (Enter in SketchLabelTextBox) and returns to the select tool.</summary>
    public void SetLabel(string id, string label)
    {
        LabelEditId = null;
        Tool = SketchTool.Select;
        var text = (label ?? string.Empty).Trim();
        if (Boxes.FirstOrDefault(b => b.Id == id) is { } box && box.Label != text)
        {
            Change([.. Boxes.Select(b => b.Id == id ? b with { Label = text } : b)], Strokes);
        }

        Refresh();
    }

    /// <summary>Adds a free-hand stroke through <paramref name="points"/>.</summary>
    public void AddPen(IReadOnlyList<SketchPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count >= 2)
        {
            Change(Boxes, [.. Strokes, new SketchStroke(NextId(), SketchStroke.PenKind, [.. points])]);
        }
    }

    /// <summary>Adds a straight arrow from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public void AddArrow(SketchPoint from, SketchPoint to) =>
        Change(Boxes, [.. Strokes, new SketchStroke(NextId(), SketchStroke.ArrowKind, [from, to])]);

    /// <summary>Selects the box or stroke <paramref name="id"/>; null selects nothing.</summary>
    public void Select(string? id)
    {
        SelectedId = id;
        Refresh();
    }

    /// <summary>The arrow keys: moves the selected box one grid step (one unit without the grid), four with Shift.</summary>
    public void Nudge(int dx, int dy, bool large)
    {
        if (IsReadOnly || Boxes.All(b => b.Id != SelectedId))
        {
            return;
        }

        var step = (IsGridOn ? SketchLayout.GridSize : 1) * (large ? 4 : 1);
        MoveBox(SelectedId!, dx * step, dy * step);
    }

    // ---------- the pointer, in sketch units ----------

    /// <summary>
    /// The left button went down at <paramref name="point"/>: starts a box, a stroke or an arrow with those tools; with
    /// the select tool grabs a corner of the selected box, a stroke or a box, or selects nothing.
    /// <paramref name="tolerance"/> is how far from a corner or a stroke still hits it.
    /// </summary>
    public void PointerDown(SketchPoint point, double tolerance)
    {
        if (IsReadOnly)
        {
            return;
        }

        if (LabelEditId is not null)
        {
            CommitLabel();
        }

        var p = Clamp(point);
        switch (Tool)
        {
            case SketchTool.Box:
                var start = IsGridOn ? Snapped(p) : p;
                _gesture = new Gesture(GestureKind.Box, start, null, null, Boxes, Strokes);
                PreviewBox = new SketchBox(string.Empty, string.Empty, start.X, start.Y, 0, 0, null);
                break;
            case SketchTool.Pen:
                _gesture = new Gesture(GestureKind.Pen, Rounded(p), null, null, Boxes, Strokes);
                _gesture.Points.Add(Rounded(p));
                PreviewStroke = new SketchStroke(string.Empty, SketchStroke.PenKind, [.. _gesture.Points]);
                break;
            case SketchTool.Arrow:
                _gesture = new Gesture(GestureKind.Arrow, Rounded(p), null, null, Boxes, Strokes);
                break;
            default:
                Grab(p, tolerance);
                break;
        }
    }

    /// <summary>The pointer moved with the button down: the preview follows; a move or a resize shows live.</summary>
    public void PointerMove(SketchPoint point)
    {
        if (_gesture is not { } g)
        {
            return;
        }

        var p = Clamp(point);
        switch (g.Kind)
        {
            case GestureKind.Box:
                PreviewBox = Span(g.Start, IsGridOn ? Snapped(p) : p);
                break;
            case GestureKind.Pen:
                var last = g.Points[^1];
                if (Math.Abs(p.X - last.X) + Math.Abs(p.Y - last.Y) > 2)
                {
                    g.Points.Add(Rounded(p));
                    PreviewStroke = new SketchStroke(string.Empty, SketchStroke.PenKind, [.. g.Points]);
                }

                break;
            case GestureKind.Arrow:
                PreviewStroke = new SketchStroke(string.Empty, SketchStroke.ArrowKind, [g.Start, Rounded(p)]);
                break;
            case GestureKind.MoveBox:
                var (dx, dy) = Delta(g.Start, p);
                Boxes = SketchLayout.Move(g.Boxes, g.Id!, dx, dy);
                Refresh();
                break;
            case GestureKind.MoveStroke:
                Strokes = Translated(g.Strokes, g.Id!, Delta(g.Start, p));
                Refresh();
                break;
            case GestureKind.Resize:
                var box = g.Boxes.First(b => b.Id == g.Id);
                var r = Resized(box, g.Corner!, p);
                Boxes = SketchLayout.WithParents([.. g.Boxes.Select(b => b.Id == g.Id ? b with { X = r.X, Y = r.Y, W = r.W, H = r.H } : b)]);
                Refresh();
                break;
        }
    }

    /// <summary>The button went up at <paramref name="point"/>: the drawing is added, the move or resize kept as one undo step.</summary>
    public void PointerUp(SketchPoint point)
    {
        if (_gesture is not { } g)
        {
            return;
        }

        PointerMove(point);
        _gesture = null;
        var p = Clamp(point);
        var least = IsGridOn ? SketchLayout.GridSize : 8;
        switch (g.Kind)
        {
            case GestureKind.Box:
                var drawn = PreviewBox;
                PreviewBox = null;
                if (drawn is { } box && box.W >= least && box.H >= least)
                {
                    AddBox(box.X, box.Y, box.W, box.H);
                }

                break;
            case GestureKind.Pen:
                PreviewStroke = null;
                AddPen(g.Points);
                break;
            case GestureKind.Arrow:
                PreviewStroke = null;
                var to = Rounded(p);
                if (Math.Abs(to.X - g.Start.X) + Math.Abs(to.Y - g.Start.Y) > 8)
                {
                    AddArrow(g.Start, to);
                }

                break;
            case GestureKind.MoveBox:
                Boxes = g.Boxes;
                var (dx, dy) = Delta(g.Start, p);
                MoveBox(g.Id!, dx, dy);
                Refresh();
                break;
            case GestureKind.MoveStroke:
                var moved = Strokes;
                Strokes = g.Strokes;
                if (Delta(g.Start, p) != (0, 0))
                {
                    Change(Boxes, moved);
                }

                Refresh();
                break;
            case GestureKind.Resize:
                var resized = Boxes.First(b => b.Id == g.Id);
                Boxes = g.Boxes;
                ResizeBox(g.Id!, resized.X, resized.Y, resized.W, resized.H);
                Refresh();
                break;
        }
    }

    /// <summary>The drag ended elsewhere (the mouse capture was lost): the content goes back to before it.</summary>
    public void PointerCancel()
    {
        if (_gesture is not { } g)
        {
            return;
        }

        _gesture = null;
        PreviewBox = null;
        PreviewStroke = null;
        Boxes = g.Boxes;
        Strokes = g.Strokes;
        Refresh();
    }

    // With the select tool: a corner of the selected box resizes it; a stroke or a box is selected and moves; elsewhere
    // nothing is selected. Strokes lie above the boxes, so they are hit first.
    private void Grab(SketchPoint p, double tolerance)
    {
        var reach = Math.Max(tolerance, 6);
        if (Boxes.FirstOrDefault(b => b.Id == SelectedId) is { } selected && CornerAt(selected, p, Math.Max(reach, 8)) is { } corner)
        {
            _gesture = new Gesture(GestureKind.Resize, p, selected.Id, corner, Boxes, Strokes);
        }
        else if (SketchLayout.StrokeAt(Strokes, p, reach) is { } stroke)
        {
            Select(stroke);
            _gesture = new Gesture(GestureKind.MoveStroke, p, stroke, null, Boxes, Strokes);
        }
        else if (SketchLayout.BoxAt(Boxes, p) is { } box)
        {
            Select(box);
            _gesture = new Gesture(GestureKind.MoveBox, p, box, null, Boxes, Strokes);
        }
        else
        {
            Select(null);
        }
    }

    private static string? CornerAt(SketchBox box, SketchPoint p, double reach)
    {
        (string Name, double X, double Y)[] corners =
            [("nw", box.X, box.Y), ("ne", box.X + box.W, box.Y), ("sw", box.X, box.Y + box.H), ("se", box.X + box.W, box.Y + box.H)];
        return corners.FirstOrDefault(c => Math.Abs(c.X - p.X) <= reach && Math.Abs(c.Y - p.Y) <= reach).Name;
    }

    // The box after dragging its corner to p: the opposite corner stays, and it keeps at least one grid step.
    private SketchBox Resized(SketchBox box, string corner, SketchPoint p)
    {
        var q = IsGridOn ? Snapped(p) : p;
        var least = IsGridOn ? SketchLayout.GridSize : 8;
        double left = box.X, top = box.Y, right = box.X + box.W, bottom = box.Y + box.H;
        if (corner.Contains('w', StringComparison.Ordinal))
        {
            left = Math.Min(q.X, right - least);
        }
        else
        {
            right = Math.Max(q.X, left + least);
        }

        if (corner.Contains('n', StringComparison.Ordinal))
        {
            top = Math.Min(q.Y, bottom - least);
        }
        else
        {
            bottom = Math.Max(q.Y, top + least);
        }

        return box with { X = left, Y = top, W = right - left, H = bottom - top };
    }

    private (double Dx, double Dy) Delta(SketchPoint from, SketchPoint to) =>
        IsGridOn ? (SketchLayout.Snap(to.X - from.X), SketchLayout.Snap(to.Y - from.Y)) : (Math.Round(to.X - from.X), Math.Round(to.Y - from.Y));

    private static IReadOnlyList<SketchStroke> Translated(IReadOnlyList<SketchStroke> strokes, string id, (double Dx, double Dy) by) =>
        [.. strokes.Select(s => s.Id == id ? s with { Points = [.. s.Points.Select(q => new SketchPoint(q.X + by.Dx, q.Y + by.Dy))] } : s)];

    private static SketchBox Span(SketchPoint a, SketchPoint b) =>
        new(string.Empty, string.Empty, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y), null);

    private SketchPoint Clamp(SketchPoint p) => new(Math.Clamp(p.X, 0, CanvasWidth), Math.Clamp(p.Y, 0, CanvasHeight));

    private SketchPoint Snapped(SketchPoint p) =>
        new(Math.Min(SketchLayout.Snap(p.X), CanvasWidth), Math.Min(SketchLayout.Snap(p.Y), CanvasHeight));

    private static SketchPoint Rounded(SketchPoint p) => new(Math.Round(p.X), Math.Round(p.Y));

    // The box (x, y, w, h) on the grid while it is on, at least one grid step (8 units without the grid) each way.
    private (double X, double Y, double W, double H) Fit(double x, double y, double w, double h)
    {
        double left = Math.Min(x, x + w), top = Math.Min(y, y + h), right = Math.Max(x, x + w), bottom = Math.Max(y, y + h);
        if (IsGridOn)
        {
            (left, top, right, bottom) = (SketchLayout.Snap(left), SketchLayout.Snap(top), SketchLayout.Snap(right), SketchLayout.Snap(bottom));
        }

        // A grid point past the canvas edge is the edge (a canvas size need not be a whole number of grid steps).
        (left, right) = (Math.Clamp(left, 0, CanvasWidth), Math.Clamp(right, 0, CanvasWidth));
        (top, bottom) = (Math.Clamp(top, 0, CanvasHeight), Math.Clamp(bottom, 0, CanvasHeight));
        var least = IsGridOn ? SketchLayout.GridSize : 8;
        return (left, top, Math.Max(right - left, least), Math.Max(bottom - top, least));
    }

    // The next free id: one more than the highest number in the ids, so the first box of a blank sketch is 1
    // (SketchBox-1) and copied ids such as b2 are never taken.
    private string NextId()
    {
        static int NumberIn(string id)
        {
            var digits = id.Length - id.Reverse().TakeWhile(char.IsAsciiDigit).Count();
            return int.TryParse(id.AsSpan(digits), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        }

        var highest = Boxes.Select(b => NumberIn(b.Id)).Concat(Strokes.Select(s => NumberIn(s.Id))).DefaultIfEmpty(0).Max();
        return (highest + 1).ToString(CultureInfo.InvariantCulture);
    }

    // ---------- commands ----------

    [RelayCommand]
    private void SelectTool(SketchTool tool)
    {
        if (IsReadOnly)
        {
            return;
        }

        if (LabelEditId is not null)
        {
            CommitLabel();
        }

        Tool = tool;
    }

    [RelayCommand]
    private void ToggleGrid() => IsGridOn = !IsGridOn;

    /// <summary>F2 or a double click: opens the label box of the selected box.</summary>
    [RelayCommand]
    private void EditLabel()
    {
        if (!IsReadOnly && Boxes.FirstOrDefault(b => b.Id == SelectedId) is { } box)
        {
            LabelText = box.Label;
            LabelEditId = box.Id;
        }
    }

    /// <summary>Enter in SketchLabelTextBox, or the focus leaving it: keeps the label.</summary>
    [RelayCommand]
    private void CommitLabel()
    {
        if (LabelEditId is { } id)
        {
            SetLabel(id, LabelText);
        }
    }

    /// <summary>Esc in SketchLabelTextBox: the label stays as it was.</summary>
    [RelayCommand]
    private void CancelLabel()
    {
        LabelEditId = null;
        Tool = SketchTool.Select;
    }

    /// <summary>Esc on the canvas: nothing selected, the select tool.</summary>
    [RelayCommand]
    private void Escape()
    {
        Tool = SketchTool.Select;
        Select(null);
    }

    /// <summary>SketchUndo (Ctrl+Z).</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => Step(_undo, _redo);

    private bool CanUndo() => !IsReadOnly && _undo.Count > 0;

    /// <summary>SketchRedo (Ctrl+Y).</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => Step(_redo, _undo);

    private bool CanRedo() => !IsReadOnly && _redo.Count > 0;

    /// <summary>SketchDelete: removes the selected box or stroke.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        if (!CanDelete())
        {
            return;
        }

        var id = SelectedId;
        SelectedId = null;
        Change([.. Boxes.Where(b => b.Id != id)], [.. Strokes.Where(s => s.Id != id)]);
    }

    private bool CanDelete() => !IsReadOnly && SelectedId is { } id && (Boxes.Any(b => b.Id == id) || Strokes.Any(s => s.Id == id));

    /// <summary>SketchClear: removes everything; the Snackbar's 復原 brings it back.</summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        if (!CanClear())
        {
            return;
        }

        var before = new Content(Boxes, Strokes);
        SelectedId = null;
        Change([], []);
        _tab?.Notify(_tab.Localizer.Get("sketch.cleared"), () =>
        {
            if (!IsReadOnly)
            {
                Change(before.Boxes, before.Strokes);
            }
        });
    }

    private bool CanClear() => !IsReadOnly && HasContent;

    /// <summary>
    /// SketchSend: writes sketch-&lt;n&gt;.json and .png and sends "[草圖 n] note" with both paths to the workspace's
    /// session; afterwards the sketch is read-only.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsync() => _tab?.SendAsync(this) ?? Task.CompletedTask;

    private bool CanSend() => _tab is not null && !IsReadOnly && HasSession && HasContent && !IsSending;

    /// <summary>SketchRetry after a failed send.</summary>
    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync() => _tab?.SendAsync(this) ?? Task.CompletedTask;

    private bool CanRetry() => SendErrorText is not null && CanSend();

    /// <summary>SketchDiscard: deletes the draft; the Snackbar's 復原 brings it back.</summary>
    [RelayCommand]
    private void Discard() => _tab?.Discard(this);

    /// <summary>SketchDuplicate: a new draft with the same base, boxes and strokes.</summary>
    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    private void Duplicate() => _tab?.Duplicate(this);

    private bool CanDuplicate() => _tab is not null && SentAt is not null && !_tab.IsReadOnly;

    /// <summary>SketchStartSession: the chat panel of the workspace, where a session starts.</summary>
    [RelayCommand]
    private void StartSession() => _tab?.StartSession();

    // ---------- state ----------

    /// <summary>The content of a copy, before anything is drawn on it (SketchDuplicate).</summary>
    internal void Fill(IReadOnlyList<SketchBox> boxes, IReadOnlyList<SketchStroke> strokes)
    {
        Boxes = SketchLayout.WithParents(boxes);
        Strokes = strokes;
        Refresh();
    }

    internal void MarkSent(DateTimeOffset at)
    {
        SentAt = at;
        Boxes = SketchLayout.WithParents(Boxes);
        Note = Note.Trim();
        SelectedId = LabelEditId = null;
        SendErrorText = null;
    }

    // One undo step: the content before it is kept, the redo steps are dropped, and the draft is saved.
    private void Change(IReadOnlyList<SketchBox> boxes, IReadOnlyList<SketchStroke> strokes)
    {
        _undo.Add(new Content(Boxes, Strokes));
        if (_undo.Count > UndoDepth)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        Apply(new Content(boxes, strokes));
    }

    private void Step(List<Content> from, List<Content> to)
    {
        if (IsReadOnly || from.Count == 0)
        {
            return;
        }

        to.Add(new Content(Boxes, Strokes));
        var content = from[^1];
        from.RemoveAt(from.Count - 1);
        Apply(content);
    }

    private void Apply(Content content)
    {
        Boxes = SketchLayout.WithParents(content.Boxes);
        Strokes = content.Strokes;
        if (SelectedId is { } id && Boxes.All(b => b.Id != id) && Strokes.All(s => s.Id != id))
        {
            SelectedId = null;
        }

        Refresh();
        _tab?.Save(this);
    }

    partial void OnNoteChanged(string value)
    {
        if (!IsReadOnly)
        {
            _tab?.Save(this);
        }
    }

    partial void OnToolChanged(SketchTool value)
    {
        if (value != SketchTool.Select)
        {
            SelectedId = null;
        }

        Refresh();
    }

    partial void OnIsReadOnlyChanged(bool value) => Refresh();

    partial void OnIsSendingChanged(bool value) => NotifyCommands();

    partial void OnSendErrorTextChanged(string? value) => NotifyCommands();

    /// <summary>The drawn items, the counts, the selection text and the commands, from the content.</summary>
    internal void Refresh()
    {
        var selected = Boxes.FirstOrDefault(b => b.Id == SelectedId);
        var none = _tab?.Localizer.Get("sketch.label.none") ?? string.Empty;
        BoxItems = [.. Boxes.OrderByDescending(b => b.W * b.H).Select(b => new SketchBoxItem(
            b.Id, b.Label.Length > 0 ? b.Label : none, b.X, b.Y, b.W, b.H, b.Label.Length > 0,
            b.Id == SelectedId, b.Id == selected?.Parent, b.Id == SelectedId && !IsReadOnly))];
        StrokeItems = [.. Strokes.Select(s => new SketchStrokeItem(s.Id, s.Kind, s.Points, s.Id == SelectedId))];
        if (_tab is { } tab)
        {
            var l = tab.Localizer;
            var unlabeled = Boxes.Count(b => b.Label.Length == 0);
            CountText = l.Format("sketch.count", Boxes.Count, Strokes.Count) + (unlabeled > 0 ? l.Format("sketch.count.unlabeled", unlabeled) : string.Empty);
            (SelectionLabel, SelectionDetail) = Selection(l, selected, none);
        }

        OnPropertyChanged(nameof(HasContent));
        OnPropertyChanged(nameof(LabelBox));
        NotifyCommands();
    }

    private (string Label, string? Detail) Selection(Localizer l, SketchBox? box, string none)
    {
        if (box is not null)
        {
            var parent = Boxes.FirstOrDefault(b => b.Id == box.Parent);
            var children = Boxes.Count(b => b.Parent == box.Id);
            return (l.Format("sketch.selection.label", box.Label.Length > 0 ? box.Label : none) + " ",
                $"{Math.Round(box.W)}×{Math.Round(box.H)}"
                + (parent is null ? string.Empty : l.Format("sketch.selection.parent", parent.Label.Length > 0 ? parent.Label : none))
                + (children > 0 ? l.Format("sketch.selection.children", children) : string.Empty));
        }

        if (Strokes.Any(s => s.Id == SelectedId))
        {
            return (string.Empty, l.Get("sketch.selection.stroke"));
        }

        return (string.Empty, IsReadOnly ? null : l.Get(Tool switch
        {
            SketchTool.Box => "sketch.hint.box",
            SketchTool.Pen => "sketch.hint.pen",
            SketchTool.Arrow => "sketch.hint.arrow",
            _ => "sketch.hint.select",
        }));
    }

    private void NotifyCommands()
    {
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        SendCommand.NotifyCanExecuteChanged();
        RetryCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
    }

    private sealed record Content(IReadOnlyList<SketchBox> Boxes, IReadOnlyList<SketchStroke> Strokes);

    private enum GestureKind
    {
        Box,
        Pen,
        Arrow,
        MoveBox,
        MoveStroke,
        Resize,
    }

    // The drag in progress: what it does, where it started, the box or stroke it holds, and the content before it (a
    // move or a resize changes the content live and keeps one undo step at the end).
    private sealed record Gesture(GestureKind Kind, SketchPoint Start, string? Id, string? Corner, IReadOnlyList<SketchBox> Boxes, IReadOnlyList<SketchStroke> Strokes)
    {
        public List<SketchPoint> Points { get; } = [];
    }
}
