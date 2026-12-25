# 草圖 tab: sketches and mockup review

The fourth tab of the workspace detail ([detail.md](detail.md)), `DetailTab-Sketch`. It holds the lead's mockup
versions (the `mockup` stops of `.sforge/review-stop.json`) and the developer's sketches (`.sforge/sketches/`), and
fills the area under the tab strip itself (no page scroll; the canvas scales to fit).

Strip (`SketchStrip`): Mockup v1 v2 … | 草圖 1 2 … ＋ 新草圖 … 放大畫面. Always one row, 37 px: pills that do not fit
(`SketchPills`) scroll sideways under the wheel with a thin bar in the 6 px kept free under them, and the selected pill
comes whole into view. A mockup chip's tag: 等你審查 (orange, only the
newest version while no answer names its stop: an older one never waits), ✓ 已接受 (green) or 已回饋; a sketch chip's: 草稿 or 已送出. Entering
the tab shows the version that waits, else the last draft, else the newest mockup, else a new blank sketch with the
box tool (a finished workshop: the last sent sketch). The tab badge (`DetailBadge-Sketch`) is 審查 v<N> (orange) while
a mockup stop waits, else "N 草稿" (gray) for the drafts with something drawn. The banner's 看 mockup selects the tab
and the waiting version and focuses 接受.

Mockup (`MockupReviewBar`, `MockupView`): the HTML file of the stop's `ref` in an embedded WebView2 (composition
control), live and clickable; its folder is served as `https://sforge-mockup.invalid/`, other navigation is blocked.
在瀏覽器開啟 opens the file in the default program. On the waiting version: 畫圖回饋 and 接受 v<N> (one click: the
message "[mockup vN] 開發者接受 mockup vN（ref）" goes to the session, then `accepted` is appended to
review-stop-answers.json; a send that fails says why under the buttons, `MockupAcceptError`, up to 100 px, scrolls; without a session 接受 is disabled with 沒有 session，不能接受 and 啟動 lead). On any other
version: 在這版上畫. Both capture what MockupView shows now (CapturePreviewAsync, physical pixels) as the faded base of
a new sketch, kept at once as `sketch-<n>.base.png` and a draft. A missing file shows 找不到 mockup 檔案… with 接受 and
畫圖回饋 disabled. A stop with a `summary` (the lead's note of that version) adds 看說明 › to the review bar; it
opens the note in a strip under the bar (up to 120 px, scrolls) and reads 收起說明 while open; without a summary there
is no 看說明.

Review bar layout: the text and the buttons on one line when all of it fits, else the buttons below the text, both wrapping,
so nothing is cut. zh-TW fits at 1280 in every state; at 1280 English folds without a session and once accepted. At 800 px
(English, waiting, no session) the bar is 170 px. An open note leaves the mockup at least 64 px and scrolls in the rest.

Editor: tools 選取 V, 方塊 R, 筆 P, 箭頭 A; 格線 G (16-unit grid, on by default); ↶ Ctrl+Z, ↷ Ctrl+Y; 刪除 Delete; 清除
(復原 in the Snackbar); F2 or a double click edits the selected box's label; the arrows move it by a grid step
(Shift: four); Esc selects nothing; Ctrl+N new sketch; Ctrl+Enter sends; F 放大畫面 (folds the header above the tab
strip and the chat panel; leaving the tab restores them). A drag with 方塊 draws a snapped box, opens its label box
(Enter keeps, Esc leaves it) and returns to 選取; a corner of the selected box resizes it; a box inside another
moves with it, and its parent is the smallest box that holds it. Every change is saved at once as
`sketch-<n>.draft.json`. Units are base pixels ÷ scale: 1280×720 for a blank base.

Toolbar: always 41 px high, one line. The selection text keeps at least 88 px on the right; on screen its label is cut first
(…), then what follows the size, never the size; the tooltip and the UIA Name have the whole text. The tools fit at the
default window size (zh-TW and en); in a narrower window they scroll sideways under the wheel or the Tab key, with a thin
scroll bar under them.

Look: the canvas draws what the PNG has (`SketchInk`, shared with `WpfSketchRenderer`) in both themes: white paper, blue
boxes, blue labels on a white backing above every box, red strokes. Only on the canvas: the grid (a dark line with a light
one beside it, so it shows on light, dark and mid-tone mockups), 沒有標籤 in a box without a label, an orange frame with a
handle at each corner around the selected box, orange dashes on its parent, an orange halo behind the selected stroke.

Send (`SketchSend`, 送出給 agent / on the waiting version 送出回饋給 agent): the PNG is drawn, "[草圖 n] <note>\n圖：
.sforge/sketches/sketch-n.png\n資料：.sforge/sketches/sketch-n.json" goes to the app session, and only then
`sketch-n.json` and `.png` are written and the draft removed; a sketch on the waiting version appends `feedback`
with the sketch number. A sent sketch is read-only (已送出 · HH:mm · 等 agent 回覆, 複製成新草圖). A failed send keeps
the draft with the reason and 重試. 捨棄草稿 deletes the draft (復原 in the Snackbar).

Send row layout: one line while the note keeps 160 px (1280), else two: the note with 捨棄草稿, and the counts (cut with …, whole
in the tooltip) with 送出. The bar of a sent sketch folds the same way: the state, and below it the note (at most two lines,
whole in the tooltip) with 複製成新草圖. At 800 x 800 in English without a session the canvas is only about 70 px high:
放大畫面 gives it the window.

## Entry points
- `DetailTab-Sketch`; `DetailBannerAction` 看 mockup while a mockup stop waits.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `DetailTab-Sketch`, `DetailBadge-Sketch` | The tab and its badge (審查 vN / N 草稿) |
| `SketchStrip`, `SketchPills` (its scrolling part), `MockupChip-<v>`, `SketchChip-<n>`, `SketchNew`, `SketchFocusToggle`, `MockupNoneText` | The strip; a chip's Name is "<v> <tag>" or "草圖 n <tag>" |
| `MockupReviewBar`, `MockupReviewState`, `MockupOpenBrowser`, `MockupFeedback`, `MockupAccept`, `MockupAcceptError`, `MockupNoSession`, `MockupStartSession` | The review bar of the shown version |
| `MockupProposalToggle`, `MockupProposalText` | 看說明 › / 收起說明 (only when the stop has a `summary`), the note under the review bar (shown while open) |
| `MockupView`, `MockupMissingText` | The live mockup (its page's elements appear under the main window in the UIA tree, by their HTML ids), the missing-file text |
| `SketchToolbar`, `SketchToolSelect`, `SketchToolBox`, `SketchToolPen`, `SketchToolArrow` | Tools: radio buttons (SelectionItem; a UIA select picks the tool) |
| `SketchGridToggle`, `SketchUndo`, `SketchRedo`, `SketchDelete`, `SketchClear` | Grid (TogglePattern), undo, redo, delete, clear |
| `SketchTools` | The scrolling part of the toolbar: the tools up to `SketchBase` |
| `SketchBase`, `SketchSelectionText` | 底圖 空白 / mockup vN; the selection ("「label」 w×h · 在「parent」裡 · n 個子方塊") or the tool's hint. The Name of `SketchSelectionText` (a group) is the whole text; on screen it may be cut |
| `SketchCanvas`, `SketchBox-<id>`, `SketchStroke-<id>`, `SketchLabelTextBox` | The canvas (scaled); a box (Name = label or 沒有標籤), a stroke (Name = pen / arrow), the label box. Ids count up per sketch from 1, boxes and strokes together |
| `SketchNote`, `SketchCountText`, `SketchDiscard`, `SketchSend` | The send row of a draft |
| `SketchStatusText`, `SketchSentNote`, `SketchDuplicate` | A sent sketch |
| `SketchNoSession`, `SketchStartSession`, `SketchSendError`, `SketchRetry` | No session; a failed send |
| `MainSnackbar`, `MainSnackbarAction` | The Snackbar (復原 of 清除 and 捨棄草稿; the backup name when 接受 or 畫圖回饋 had to back up an unreadable review-stop-answers.json, see [detail.md](detail.md)) |

## Fixture

A workspace in the probe repository (the send needs an app session; see "Live cases" in
[chat-panel.md](chat-panel.md) for the launch with haiku claude-args and a DevTools port):

```powershell
$env:CLAUDE_CODE_SESSION_ID = 'fixture-sketch-verify'
Push-Location "$env:USERPROFILE\.sforge\probe\repo"
& $cli start --type feat --name sketch-verify --title "Probe sketch"
Pop-Location
$ws = "$env:USERPROFILE\.sforge\probe\repo\.claude\worktrees\<id>"
Push-Location $ws; & $cli phase set spec; Pop-Location
# Two mockup files with a button that counts clicks: .sforge\scratch\programs-v1.html and -v2.html, then
# .sforge\review-stop.json:
#   { "stops": [ { "id": "mockup-v1", "kind": "mockup", "version": 1, "ref": ".sforge/scratch/programs-v1.html" },
#                { "id": "mockup-v2", "kind": "mockup", "version": 2, "ref": ".sforge/scratch/programs-v2.html",
#                  "summary": "篩選列移到清單上方" } ] }
# and .sforge\review-stop-answers.json: { "answers": [ { "stopId": "mockup-v1", "state": "feedback", "sketch": 1 } ] }
```

An app session: `SketchStartSession`, then set the chat composer to a harmless prompt ("Reply with the single word OK
and do nothing else.") and send it with `scripts/chat-page.ps1` (chat-panel.md shows the expression); confirm
`chat-confirm-yes` if the fixture's terminal session triggers the warning. Remove the workspace at the end with
`sforge abandon <id> --yes --reason verify`.

## Cases

### sketch.empty-tab / sketch.nesting / sketch.pen-arrow-undo / sketch.send / sketch.draft-persist / sketch.no-session / sketch.finished-readonly  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (SketchTabTests; SketchLayoutTests, SketchStoreTests).

### mockup-review.waiting / mockup-review.accept / mockup-review.missing / mockup-review.banner-order / mockup-review.summary / mockup-review.superseded  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (MockupReviewTests, MockupSummaryTests, ReviewStop*Tests,
  SupersededStopsTests, SupersededStopTests, NewestStopTests).
- To see the summary in the app: on the fixture select `MockupChip-2`, click `MockupProposalToggle` -> its Name is
  收起說明 and `MockupProposalText` reads the summary; click again -> it is gone. `MockupChip-1` has no toggle.

### mockup-review.show  [agent]
- Preconditions: the fixture; the app on it (no session needed).
- Steps:
  1. Open the workspace -> `NowText` "等你審查 mockup v2", `DetailBadge-Sketch` 審查 v2; `DetailBannerAction` ->
     `DetailTab-Sketch` selected, `MockupChip-2` "v2 等你審查", `MockupReviewState` 等你審查, `MockupAccept`.
  2. `MockupView` shows the page: `sforge ui tree` has its Document "Programs v2"; `sforge ui click flash` twice ->
     its text reads "2 clicks" (the page is live).
  3. `MockupOpenBrowser` -> the file opens in the default browser.
- Evidence: trees, a window capture.

### mockup-review.feedback  [agent]
- Preconditions: mockup-review.show done; an app session (Fixture).
- Steps:
  1. `MockupFeedback` on v2 -> a new `SketchChip-<n>` 草稿, `SketchBase` "底圖 mockup v2", the captured page faded
     on the canvas; `sketch-<n>.base.png` and `.draft.json` with `base` kind mockup, version 2, ref, pixelWidth /
     pixelHeight of the view in physical pixels and the display scale.
  2. Draw a box, type a note in `SketchNote` (click it with the mouse: a UIA click does not focus it), Ctrl+Enter ->
     `SketchStatusText` 已送出 · HH:mm, `MockupChip-2` "v2 已回饋", review-stop-answers.json gains
     `{ stopId: mockup-v2, state: feedback, sketch: <n> }`, the banner drops the stop, the chat shows "[草圖 n] …".
- Evidence: the JSON files, trees, the chat page text.

### sketch.draw-box  [agent]
- Preconditions: the app on the fixture; a blank sketch (`SketchNew`).
- Steps:
  1. `scripts/mouse-drag.ps1 -ProcessId <pid> -Id SketchCanvas -Path '100,100;300,180'` -> `SketchBox-1` appears with
     `SketchLabelTextBox`; type a label and Enter (`scripts/send-keys.ps1 -Text <label> -Keys Enter`) -> the box's Name
     is the label, `SketchToolSelect` selected, `SketchSelectionText` "「label」 w×h" with multiples of 16.
  2. Drag from the box's bottom-right corner outward (element DIPs = sketch units × the canvas's on-screen width ÷
     its unit width) -> the size in `SketchSelectionText` and the draft JSON grows; `SketchUndo` brings it back.
- Evidence: trees, the draft JSON, a window capture.

### sketch.png-content  [agent]
- Preconditions: an app session; a sent blank sketch and a sent sketch on a mockup.
- Steps: read the PNG's size (`[Windows.Media.Imaging.BitmapDecoder]`) and look at it -> blank 1280×720; on a
  mockup, the base's pixel size; boxes with labels, pen strokes and arrows drawn; the JSON beside it.
- Evidence: the PNGs and JSONs.

### sketch.canvas-matches-png  [agent]
- Preconditions: an app session; a blank sketch, and a sketch on a mockup with light, dark and mid-tone areas whose box
  label lies on the mockup's text.
- Steps:
  1. Send both, then select each sent chip (read-only, nothing selected) and capture the window -> next to the PNG scaled
     to the canvas, the same blue (#1565C0) frames and labels, the same white backing; the label reads over the text.
  2. The grid is visible and fainter than the boxes. Measured in the light theme at 200 % scaling, contrast of the lines:
     1.2-1.6:1 on white, 1.3-1.4:1 on a dark area, about 1.15:1 on a mid blue. Repeat in the dark theme (the Windows
     setting): the canvas looks the same.
  3. Select a box with a long label on the mockup sketch at 1280, 985 and 800 px window width -> the rectangles of
     `SketchToolbar` and `SketchCanvas` are the same as with nothing selected; the size is readable. At 800 the wheel over
     `SketchTools` brings `SketchClear` into view and a click works.
- Evidence: the PNGs, the captures, a side-by-side crop.

### sketch.narrow-window  [agent]
- Preconditions: the fixture with a waiting mockup v3 (give it a `summary`), a spec-final stop and an open question (the
  badges make the tab strip widest), and a draft; the chat panel expanded. Window 1280, 985 and 800 px wide (800 high), zh-TW and en.
- Steps:
  1. `DetailBannerAction` -> `DetailTab-Sketch` lies whole inside `DetailTabs`. The wheel over the strip brings
     `DetailTab-Summary` into view and a click selects it; Tab three times, then Space -> `DetailTab-Sketch` is in view and
     selected.
  2. Mockup v3 -> every part of `MockupReviewBar` lies whole inside it, 看說明 closed and open, without a session (with
     `MockupStartSession`) and with one; at 800 a mouse click on `MockupAccept` -> 已接受 and the answer in
     review-stop-answers.json.
  3. The draft -> `SketchNote` is at least 150 px wide and takes text, `SketchDiscard` and `SketchSend` lie inside the
     window; `SketchStrip` is 37 px high for every pill, the selected one whole inside `SketchPills`.
- Layout tests of every width, language and state: NarrowSketchLayoutTests.
- Evidence: rectangles (UI Automation bounding rectangles), window captures.

## Gotchas
- A selection does not move the canvas, but a new window size, the no-session row and a failed send do: read the rectangle of
  `SketchCanvas` again after one of them. In a narrow window a tool outside `SketchTools` is in the UIA tree with a
  rectangle beyond the toolbar (IsOffscreen stays false), and so has a pill outside `SketchPills`: scroll before a mouse click. Rectangles are in screen pixels, a
  window capture starts at the window's corner.
- Run `window.ps1 -Action front` and `mouse-drag.ps1` / `send-keys.ps1` in one `powershell -Command`: a separate
  process lets another program take the foreground between them, and the scripts then send nothing.
- Points of `mouse-drag.ps1` are element DIPs of `SketchCanvas` (the scaled canvas), not sketch units; a point
  outside it lands on other controls (the send row's 捨棄草稿 sits right under it).
- With a running session the app's exe also runs as the permission tool (`--mcp-permission` in its command line): pick your
  instance by the process that has a main window.
- Every version gets a web view of its own: after a switch `MockupView` is empty until the new page paints (about 0.3 s; as long
  as a blocking script in the mockup's head takes), and never shows the old version. 畫圖回饋 before the page has loaded
  makes no sketch (沒能擷取 mockup…). Back from a sketch to the same version keeps the page's state, unless its file was
  written meanwhile; leaving the tab reloads it. To check a switch, give every version its own background colour, sample
  pixels of a PrintWindow capture, and read the title from `http://127.0.0.1:<DevTools port>/json/list`, which lists one
  `sforge-mockup.invalid` page.
- The page inside `MockupView` is under the main window in the UIA tree, not under `MockupView` (the composition
  control draws an image).
