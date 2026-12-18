using Sforge.App.Core.Cli;
using Sforge.App.Core.Review;
using Sforge.App.Core.Sketches;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The 草圖 tab (placement, canvas-tools, sketch-tools, box-features, handoff-format; mockup sketch-tab-v2): drawing
/// boxes and strokes, drafts that survive a restart, and sending a sketch to the workshop's agent.
/// </summary>
public sealed class SketchTabTests
{
    private const string Note = "工具列移到上面";

    private static readonly DateTimeOffset Plus8Day = new(2026, 12, 17, 13, 0, 0, TimeSpan.FromHours(8));

    private readonly StopHarness _s = new();

    private FakeSketchStore Store => _s.Sketches;

    private static SketchDocument Draft(int number, params SketchBox[] boxes) =>
        new(number, SketchBase.Blank, string.Empty, boxes, [], null);

    private static SketchDocument SentSketch(int number) =>
        new(number, SketchBase.Blank, "first", [new SketchBox("b1", "篩選列", 208, 64, 1056, 48, null)], [], Now.AddHours(-1));

    // The workspace's 草圖 tab, opened.
    private SketchTabViewModel Tab(WorkspaceDetailViewModel page)
    {
        page.SelectTabCommand.Execute(DetailTab.Sketch);
        return page.Sketch;
    }

    private static SketchEditorViewModel Editor(SketchTabViewModel tab) => Assert.IsType<SketchEditorViewModel>(tab.SelectedSketch);

    private static SketchBox Box(SketchEditorViewModel editor, string id) => Assert.Single(editor.Boxes, b => b.Id == id);

    // ---------- sketch.empty-tab ----------

    [Fact]
    [Trait("AC", "sketch.empty-tab")]
    public void WithoutStopsAndSketches_TheTabOpensABlankSketch_WithTheBoxTool()
    {
        _s.Workspace(Req());

        var tab = Tab(_s.Page());

        var editor = Editor(tab);
        Assert.Equal(SketchTool.Box, editor.Tool);
        Assert.Empty(editor.Boxes);
        Assert.Empty(editor.Strokes);
        Assert.Null(tab.SelectedMockup);
        Assert.Equal("還沒有 mockup", tab.MockupNoneText);
    }

    // ---------- sketch.nesting ----------

    [Fact]
    [Trait("AC", "sketch.nesting")]
    public void ABoxDrawnInsideAnother_IsItsChild_MovesWithIt_AndLeavesItWhenDraggedHalfOut()
    {
        _s.Workspace(Req());
        var editor = Editor(Tab(_s.Page()));
        editor.IsGridOn = false;
        var a = editor.AddBox(0, 0, 400, 300);

        var b = editor.AddBox(32, 32, 100, 50);
        Assert.Equal(a, Box(editor, b).Parent);

        editor.MoveBox(a, 64, 64);
        Assert.Equal((96d, 96d), (Box(editor, b).X, Box(editor, b).Y));
        Assert.Equal(a, Box(editor, b).Parent);

        editor.MoveBox(b, 300, 0);
        Assert.Null(Box(editor, b).Parent);
    }

    // ---------- sketch.pen-arrow-undo ----------

    [Fact]
    [Trait("AC", "sketch.pen-arrow-undo")]
    public void APenStrokeAndAnArrow_AreStrokes_ThePenWithItsPoints_TheArrowFromAndTo()
    {
        _s.Workspace(Req());
        var editor = Editor(Tab(_s.Page()));
        SketchPoint[] pen = [new(40, 40), new(60, 52), new(90, 48), new(120, 70)];

        editor.AddPen(pen);
        editor.AddArrow(new(10, 10), new(200, 10));

        Assert.Equal(2, editor.Strokes.Count);
        var drawn = Assert.Single(editor.Strokes, s => s.Kind == "pen");
        Assert.Equal(pen, drawn.Points);
        var arrow = Assert.Single(editor.Strokes, s => s.Kind == "arrow");
        Assert.Equal([new SketchPoint(10, 10), new SketchPoint(200, 10)], arrow.Points);
    }

    [Fact]
    [Trait("AC", "sketch.pen-arrow-undo")]
    public void UndoTwice_RemovesBothStrokes_RedoTwice_BringsThemBack()
    {
        _s.Workspace(Req());
        var editor = Editor(Tab(_s.Page()));
        editor.AddPen([new(40, 40), new(60, 52), new(90, 48)]);
        editor.AddArrow(new(10, 10), new(200, 10));

        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        Assert.Empty(editor.Strokes);

        editor.RedoCommand.Execute(null);
        editor.RedoCommand.Execute(null);
        Assert.Equal(["pen", "arrow"], editor.Strokes.Select(s => s.Kind));
    }

    [Fact]
    [Trait("AC", "sketch.pen-arrow-undo")]
    public void Clear_RemovesEverything_TheSnackbarsUndoBringsItBack()
    {
        _s.Workspace(Req());
        var editor = Editor(Tab(_s.Page()));
        editor.AddPen([new(40, 40), new(60, 52), new(90, 48)]);
        editor.AddArrow(new(10, 10), new(200, 10));

        editor.ClearCommand.Execute(null);

        Assert.Empty(editor.Strokes);
        Assert.Empty(editor.Boxes);
        var undo = Assert.Single(_s.H.Notifications.WithAction);
        Assert.Equal("復原", undo.ActionLabel);

        undo.Action();

        Assert.Equal(["pen", "arrow"], editor.Strokes.Select(s => s.Kind));
    }

    // ---------- sketch.send ----------

    // Sketch 1: a toolbar with a search box inside it, and an arrow (sketch.send's given); its tab and editor.
    private (SketchTabViewModel Tab, SketchEditorViewModel Editor) SketchOneWithNote(bool session = true)
    {
        Store.SaveDraft(Worktree, new SketchDocument(
            1,
            SketchBase.Blank,
            string.Empty,
            [new SketchBox("b1", "工具列", 208, 64, 1056, 88, null), new SketchBox("b2", "搜尋", 224, 96, 288, 32, "b1")],
            [new SketchStroke("s1", SketchStroke.ArrowKind, [new(1040, 640), new(1160, 110)])],
            null));
        _s.Workspace(Req(), session);
        _s.TaipeiClock();
        var tab = Tab(_s.Page());
        var editor = Editor(tab);
        editor.Note = Note;
        return (tab, editor);
    }

    [Fact]
    [Trait("AC", "sketch.send")]
    public async Task Send_WritesTheSketchJsonAndPng_AndSendsTheNoteWithBothPaths()
    {
        var (_, editor) = SketchOneWithNote();

        await editor.SendCommand.ExecuteAsync(null);

        var sent = Store.Sent[Worktree][1];
        Assert.Equal(Note, sent.Note);
        Assert.Equal(Now, sent.SentAt);
        Assert.Equal([("b1", "工具列", (string?)null), ("b2", "搜尋", "b1")], sent.Boxes.Select(b => (b.Id, b.Label, b.Parent)));
        Assert.Equal(SketchStroke.ArrowKind, Assert.Single(sent.Strokes).Kind);
        Assert.Equal(_s.Renderer.Png, Store.Png[Worktree][1]);
        var (workspace, text) = Assert.Single(_s.Conversations.Sent);
        Assert.Equal(Id, workspace);
        Assert.StartsWith("[草圖 1] 工具列移到上面", text, StringComparison.Ordinal);
        Assert.Contains(".sforge/sketches/sketch-1.png", text, StringComparison.Ordinal);
        Assert.Contains(".sforge/sketches/sketch-1.json", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "sketch.send")]
    public async Task AfterSend_TheSketchIsReadOnly_WithItsTime_AndCanBeDuplicated()
    {
        var (tab, editor) = SketchOneWithNote();

        await editor.SendCommand.ExecuteAsync(null);

        Assert.True(editor.IsReadOnly);
        Assert.False(editor.ShowsSend);
        Assert.Contains("已送出", editor.StatusText, StringComparison.Ordinal);
        Assert.Contains("12:00", editor.StatusText, StringComparison.Ordinal);
        Assert.True(editor.DuplicateCommand.CanExecute(null));

        editor.DuplicateCommand.Execute(null);

        var copy = Editor(tab);
        Assert.Equal(2, copy.Number);
        Assert.False(copy.IsReadOnly);
        Assert.Equal(["b1", "b2"], copy.Boxes.Select(b => b.Id));
    }

    [Fact]
    [Trait("AC", "sketch.send")]
    public async Task AFailedSend_KeepsTheDraft_AndShowsTheErrorWithRetry()
    {
        var (_, editor) = SketchOneWithNote();
        _s.Conversations.Result = false;

        await editor.SendCommand.ExecuteAsync(null);

        Assert.False(editor.IsReadOnly);
        Assert.False(string.IsNullOrEmpty(editor.SendErrorText));
        Assert.True(editor.RetryCommand.CanExecute(null));
        Assert.Null(Assert.Single(Store.List(Worktree)).SentAt);

        _s.Conversations.Result = true;
        await editor.RetryCommand.ExecuteAsync(null);

        Assert.True(editor.IsReadOnly);
        Assert.Null(editor.SendErrorText);
    }

    // ---------- sketch.draft-persist ----------

    [Fact]
    [Trait("AC", "sketch.draft-persist")]
    public void ADraftSavedBeforeARestart_IsStillADraft_WithTheSameContent_AndTheBadgeCountsIt()
    {
        Store.WriteSent(Worktree, SentSketch(1), [1]);
        Store.SaveDraft(Worktree, Draft(2, new SketchBox("b1", "工具列", 208, 64, 1056, 88, null)));
        _s.Workspace(Req());

        var page = _s.Page();

        Assert.Equal("1 草稿", page.SketchBadge);
        var tab = Tab(page);
        var chip = Assert.Single(tab.Sketches, c => c.Number == 2);
        Assert.True(chip.IsDraft);
        tab.SelectSketchCommand.Execute(chip);
        var box = Assert.Single(Editor(tab).Boxes);
        Assert.Equal(("工具列", 208d, 64d, 1056d, 88d), (box.Label, box.X, box.Y, box.W, box.H));
    }

    [Fact]
    [Trait("AC", "sketch.draft-persist")]
    public void ABoxDrawn_IsSavedAsADraft_AndANewPageAfterARestartShowsIt()
    {
        _s.Workspace(Req());
        var editor = Editor(Tab(_s.Page()));
        editor.IsGridOn = false;

        editor.AddBox(32, 32, 160, 64);

        var saved = Assert.IsType<SketchDocument>(Store.Draft(Worktree, editor.Number));
        Assert.Null(saved.SentAt);
        var again = Editor(Tab(_s.Page()));
        Assert.Equal(editor.Number, again.Number);
        Assert.Equal((32d, 32d, 160d, 64d), (Assert.Single(again.Boxes).X, again.Boxes[0].Y, again.Boxes[0].W, again.Boxes[0].H));
    }

    [Fact]
    [Trait("AC", "sketch.draft-persist")]
    public void Discard_DeletesTheDraft_TheSnackbarsUndoBringsItBack()
    {
        Store.WriteSent(Worktree, SentSketch(1), [1]);
        Store.SaveDraft(Worktree, Draft(2, new SketchBox("b1", "工具列", 208, 64, 1056, 88, null)));
        _s.Workspace(Req());
        var tab = Tab(_s.Page());
        tab.SelectSketchCommand.Execute(Assert.Single(tab.Sketches, c => c.Number == 2));

        Editor(tab).DiscardCommand.Execute(null);

        Assert.Null(Store.Draft(Worktree, 2));
        Assert.DoesNotContain(tab.Sketches, c => c.Number == 2);
        var undo = Assert.Single(_s.H.Notifications.WithAction);
        Assert.Equal("復原", undo.ActionLabel);

        undo.Action();

        Assert.Equal("工具列", Assert.Single(Assert.IsType<SketchDocument>(Store.Draft(Worktree, 2)).Boxes).Label);
        Assert.Contains(tab.Sketches, c => c.Number == 2 && c.IsDraft);
    }

    // ---------- sketch.no-session ----------

    [Fact]
    [Trait("AC", "sketch.no-session")]
    public void WithoutASession_ABoxIsDrawnAndSaved_SendIsDisabled_AndStartSessionShowsTheChat()
    {
        _s.Workspace(Req(), session: false);
        var editor = Editor(Tab(_s.Page()));

        editor.AddBox(32, 32, 160, 64);

        Assert.NotNull(Store.Draft(Worktree, editor.Number));
        Assert.False(editor.SendCommand.CanExecute(null));
        Assert.True(editor.ShowsNoSession);

        editor.StartSessionCommand.Execute(null);

        Assert.Contains(_s.Chat.Shown, s => s.WorkspaceId == Id);
    }

    // ---------- sketch.finished-readonly ----------

    [Fact]
    [Trait("AC", "sketch.finished-readonly")]
    public async Task AFinishedWorkshop_ShowsItsMockupAndSentSketch_ReadOnly()
    {
        var task = new ArchivedTask("20261217-done", "Done", "feat", "merged", Plus8Day, Plus8Day.AddHours(1), null, null, "feat/20261217-done");
        _s.Archive.Details[task.Id] = new ArchivedTaskDetail(task, Req("Archived goal"), null);
        var folder = _s.Archive.FolderOf(task.Id)!;
        _s.Stops.Write(folder, MockupStop(1, ".sforge/scratch/x-v1.html"));
        _s.Stops.Append(folder, new ReviewStopAnswer("mockup-v1", ReviewStopAnswerState.Accepted, null, null, Plus8Day.AddMinutes(20)));
        Store.WriteSent(folder, SentSketch(1), [1]);
        var page = _s.Create();

        await page.OpenFinishedAsync(task.Id);
        var tab = Tab(page);

        Assert.True(tab.IsReadOnly);
        Assert.False(tab.ShowsNew);
        var mockup = Assert.Single(tab.Mockups);
        Assert.Equal(1, mockup.Version);
        tab.SelectMockupCommand.Execute(mockup);
        Assert.False(mockup.ShowsAccept);
        Assert.False(mockup.ShowsFeedback);
        var sketch = Assert.Single(tab.Sketches);
        Assert.False(sketch.IsDraft);
        tab.SelectSketchCommand.Execute(sketch);
        var editor = Editor(tab);
        Assert.True(editor.IsReadOnly);
        Assert.False(editor.ShowsSend);
    }
}
