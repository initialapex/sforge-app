# Quick notes

The app stays in the Windows tray. A floating round icon (always on top, draggable) or the global hotkey Ctrl+Alt+N
opens the note box, one text box: Enter saves the note at once to `<notes>\Unsorted.md` (pending) and closes the box;
Shift+Enter is a new line; Esc or a lost focus closes and keeps the text in memory. A headless claude (haiku, no
tools) then tidies the note into one sentence and moves it to a project file and a category; a failure leaves it in
Unsorted. The Notes page (rail item 筆記, or 筆記 on the start screen) shows the notes in four tabs with a search, and
changes a note's done state, category, project, or deletes it (each with 復原 in the snackbar).

The notes folder is `%USERPROFILE%\.sforge\notes`, or `<data-dir>\notes` with `--data-dir`. One Markdown file per
project: `# <project>`, `## To confirm|To do|Idea|Bug|Feature|Other|Unsorted`, items `- [ ] <text> <!-- note:<id>
created:<time>[ done:<time>][ pending] -->` with the original as `  > ` lines. `<data-dir>\quick-notes.json` keeps the
floating icon's place and visibility and the one-time notices.

Closing the main window only hides it (the first time a tray notice says so); the tray's 結束 ends the app, and asks
first while an agent works (停止並結束 / 取消).

## Entry points

- `FloatingNoteWindow` / `FloatingNoteButton` (click: toggle the box; right-click: `FloatingMenuNewNote`,
  `FloatingMenuOpen`, `FloatingMenuHide`).
- Ctrl+Alt+N anywhere (RegisterHotKey).
- Tray icon (not in the UI Automation tree): left click opens the main window; menu `TrayMenuOpen`,
  `TrayMenuNewNote`, `TrayMenuFloatingIcon`, `TrayMenuExit`.
- `NoteBoxWindow` with `NoteBoxText`, `NoteBoxError`.
- `NavNotes`, or `StartNotes` on the start screen (then `NotesBack`). The page: `NotesPageTitle`, `NotesCount`,
  `NotesSearch`, `NotesTabs` with `NotesTab-category|project|time|status`, `NoteGroup-<key>`, `NotesDoneGroup`
  (`NotesDoneToggle`, `NotesDoneCount`), rows `NoteRow-<id>` with `NoteDone-`, `NoteText-`, `NoteOriginal-`,
  `NotePending-`, `NoteTime-`, `NoteCategory-`, `NoteProject-`, `NoteProjectError-`, `NoteDelete-<id>`;
  `NotesEmpty`, `NotesAllDone`, `NotesNoResults`, `NotesNoResultsClear`, `NotesOpenFolder`.

## Driving notes

- Keys (Enter, Esc, Ctrl+Alt+N) need real input: [scripts/send-keys.ps1](../scripts/send-keys.ps1). Give
  `-ProcessId` for keys meant for the note box; the hotkey goes without it. It refuses to send while the desktop is
  locked: ask the developer to unlock it, never work around it.
- `sforge ui type NoteBoxText` sets the text without keys; only real Enter saves it.
- A pending note left in `Unsorted.md` is sorted at the next start (resume): a way to drive the sorter without keys.
- `sforge ui tree --id FloatingNoteWindow` does not find a top-level window by its own id; read the full tree.
- The tray menu is outside UI Automation: its case is manual. Notices about agents: [notices.md](notices.md).
- `sforge ui close` cannot close the app (the window only hides), so it force-ends the process: OnExit does not run
  and a stale tray icon may stay until the mouse passes over it.

## Cases

### notes.folder / notes.save-first / notes.sorted-move / notes.unsure / notes.sort-failed / notes.resume-pending / notes.one-at-a-time / notes.candidates / notes.markdown / notes.edit  [auto]
- The notes folder, save first then sort, one note at a time, the candidates (recent repository folder names and
  the projects with notes), failures left in Unsorted, the Markdown shape, and the store's edits.
  Evidence: `dotnet test -c Release --filter "AC=<id>"` (Sforge.App.Core.Tests/Notes, AppOptionsNotesTests).

### note-sorter.claude-run  [auto]
- One claude session per note in the notes folder with `--model haiku --tools "" --no-session-persistence
  --setting-sources project --json-schema <project, category, text>`; the turn's result is the answer. No
  `--plugin-dir`: with `--tools ""` the session cannot run a tool, so there is no command for the guard to judge.

### note-sorter.live  [agent]
- A live test sorts "sforge-app 的筆記頁要加搜尋" with candidates sforge-app and sforge-cli -> sforge-app, a defined
  category, a tidied text, under 0.05 USD. Run as SKILL.md "Live claude" says, filter `AC=note-sorter.live`.

### note-box.enter / note-box.draft / note-box.save-failed / tray.close-hides / tray.exit / floating.place / notes-page.tabs / notes-page.search / notes-page.done / notes-page.edit / notes-page.pending / start.notes  [auto]
- The note box ViewModel, the hide and exit flow, the icon and box placement, and the Notes page.
  Evidence: `dotnet test -c Release --filter "AC=<id>"` (Sforge.App.Tests/ViewModels).

### quick-notes.app-flow  [agent]
- Preconditions: launched as SKILL.md says; a logged-in claude; the desktop unlocked.
- Steps:
  1. `FloatingNoteButton` click -> `NoteBoxWindow` with the focus in `NoteBoxText`.
  2. send-keys `-ProcessId <pid> -Text <note> -Keys Enter` -> the box is gone; `<data-dir>\notes\Unsorted.md` holds
     the note within 1 s.
  3. Within 60 s the note has left Unsorted.md for a project file, with a tidied sentence and the original.
  4. `NavNotes` -> the note in its project and category; `sforge ui select NoteCategory-<id> 待辦` rewrites the file.
  5. `TitleBarClose` -> the main window hidden, the process running; send-keys `-Keys Ctrl+Alt+N` -> `NoteBoxWindow`;
     `-Keys Esc` closes it.
- Evidence: file contents and the folder's changes over time, window captures (scripts/window.ps1), the UI tree.

### quick-notes.tray  [manual]
- The developer: right-click the tray icon (開啟 sforge, 快速筆記 Ctrl+Alt+N, 顯示浮動圖示 checked, 暫停通知,
  通知只顯示工作區名稱, 結束); left
  click opens the main window; unchecking hides the floating icon and checking shows it at the same place; a drag
  does not open the box and the place is kept after a restart; 結束 ends the process and the tray icon goes.
- Observe: `Get-Process sforge-app`, `<data-dir>\quick-notes.json`.
