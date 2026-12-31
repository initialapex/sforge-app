# Title bar

The main window has no Windows title bar: the dark bar at the top is the title bar (WPF `WindowChrome`). Left:
the sforge mark (`TitleBarLogo`, paper S with ember, 17.73 x 20 DIP, 16 DIP from the edge, the same in both themes
and at full opacity when the window is inactive), 12 DIP later "sforge" (16 Bold), 8 DIP later the version of the app (`TitleBarVersion`, 12 px, the whole
version of the build, on every screen; a click copies it), and in the app a divider and the repository button "<repo> ⌄", whose menu holds the full
path and what to do with it. Right: in the app the model button (agent-model.md), the language button (theme.md; on every screen), in the app the environment button (envcheck.md), then minimize,
maximize/restore and close (46 DIP wide, Segoe Fluent Icons glyphs, close turns red on hover). The bar is dark in
both themes. The window title is "sforge" on the start screen and the check, "<repo> - sforge" in the app.

When the left part has too little room, the version gives way first (it ends in "…", at least 64 DIP; a shorter one is
never cut), then the repository name, and when less than 40 DIP of the name would be left the version is hidden. It
comes back with the room (`VersionRoom`, `TitleBarPanel`).

Window behavior stays Windows': drag and double-click on the bar's caption area, Aero Snap, Snap Layouts on the
maximize button (it answers WM_NCHITTEST with HTMAXBUTTON), resize from the edges, the shadow, Alt+Space and the
right-click system menu. A maximized window gets a margin equal to how far it spills past the work area, so the
bar stays on the screen.

## Entry points
- `TitleBarMinimize`, `TitleBarMaximize`, `TitleBarClose`: Buttons named 最小化 / 最大化 (向下還原 while maximized) /
  關閉 (Minimize / Maximize / Restore Down / Close).
- `TopBarRepoButton` (in the app): opens the repository menu below it.
- `TitleBarVersion`: a click, or Tab to it and Enter, copies the version.
- Keyboard: Alt+Space (the window buttons are not tab stops).

## UI map

| AutomationId | What it is |
|---|---|
| `TitleBarLogo` | The sforge mark (Image, `Brand.Image.MarkOnDark`); caption area: drag and the system menu, no click of its own |
| `TitleBarAppName` | "sforge" |
| `TitleBarVersion` | Button; Name and tooltip "sforge-app <version>，按一下複製" (en "sforge-app <version> - click to copy"). The Text below it is the version alone, whole also when it is cut on the screen. Copies the version without the app name: Snackbar 已複製版本號 / Version copied (a refused write: [clipboard.md](clipboard.md)). Not caption: it does not drag the window. Absent from the tree while hidden |
| `TopBarRepoButton` | Repository button; contains `TopBarRepoName` (folder name); tooltip = full path |
| `RepoMenuGroupName`, `RepoMenuRepo-<r>`, `RepoMenuAgentReads`, `RepoMenuEditGroup` | With a repository group open, above the header: its repositories, each with 件等你 or why it cannot be read ([groups.md](groups.md)) |
| `RepoMenuHeader` | Menu header (not clickable): 完整路徑 and `TopBarRepoPath`, the full path in mono; a separator below it |
| `RepoMenuCopyPath` | 複製路徑: clipboard, then the Snackbar text 已複製路徑 (a refused write: [clipboard.md](clipboard.md)) |
| `RepoMenuOpenExplorer` | 在檔案總管開啟 |
| `RepoMenuOpenTerminal` | 在這裡開終端機: Windows Terminal `-d <folder>` with a plain PowerShell (no commands) |
| `RepoMenuChangeFolder` | 換資料夾…: back to the start screen |
| `TopBarEnvironment` | Environment button (envcheck.md) |
| `TopBarModel` | Model button (in the app; left of `TopBarLanguage`): [agent-model.md](agent-model.md) |
| `TopBarLanguage` | Language button (every screen; left of `TopBarEnvironment` in the app): translate icon and 中文 / EN; its menu and Snackbar in [theme.md](theme.md) |
| `TitleBarMinimize`, `TitleBarMaximize`, `TitleBarClose` | Window buttons |

The frame is read with `scripts/window-frame.ps1` (SKILL.md, Helpers): hit codes 1 client, 2 caption, 9 maximize
button, 10 left, 12 top, 17 bottom-right.

## Cases

### titlebar.maximized-inset / titlebar.texts / titlebar.palette / titlebar.window-title / titlebar.repo-menu-commands / titlebar.bar-colors  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (TitleBarMathTests, TitleBarTextsTests,
  TitleBarPaletteTests, RepoMenuTests, TitleBarColorsTests).

### titlebar.start-layout  [agent]
- Preconditions: new `--data-dir`, `--locale zh-TW`.
- Steps:
  1. Launch without `--repo` (and without `--sforge`: the start screen may then show in red that the plugin's
     sforge CLI is too old; expected, not part of this case) -> start screen; tree: `TitleBarLogo`, `TitleBarAppName` "sforge", `TitleBarMinimize` "最小化",
     `TitleBarMaximize` "最大化", `TitleBarClose` "關閉"; no `TopBarRepoButton`, `TopBarRepoName`, `TopBarRepoPath`,
     `TopBarEnvironment`; `window-frame.ps1 title` -> "sforge".
  2. Screenshot -> no Windows title bar: the top row is the dark bar.
  3. Launch with `--repo` on a folder outside any git repository (under `%TEMP%`; `git -C <folder> rev-parse`
     exits 128) and `--sforge` 0.3.0 or later; `sforge ui wait CheckEnter --match "."` (`CheckPage` has no value to match) -> the
     check page; the bar is the same.
- Evidence: tree.txt and a screenshot of each screen.

### titlebar.app-layout  [agent]
- Preconditions: `--repo` this worktree, `--sforge` 0.3.0 or later, all doctor items ok.
- Steps:
  1. Launch -> the app; left edges in this order: `TitleBarLogo`, `TitleBarAppName`, `TitleBarVersion`, `TopBarRepoButton` (`TopBarRepoName` = folder
     name), `TopBarModel`, `TopBarLanguage`, `TopBarEnvironment`, `TitleBarMinimize`, `TitleBarMaximize`, `TitleBarClose`; no `TopBarRepoPath`.
  2. Click `TopBarEnvironment` -> `CheckPage`.
- Evidence: tree.txt, `window-frame.ps1 rect` output, screenshot.

### titlebar.hit-areas  [agent]
- Preconditions: the app of titlebar.app-layout, not maximized.
- Steps (`window-frame.ps1 hit`):
  1. `-Id TitleBarLogo`, `-Id TitleBarAppName`, `-Edge barempty` -> 2.
  2. `-Id TopBarRepoButton`, `TopBarEnvironment`, `TitleBarMinimize`, `TitleBarClose` -> 1.
  3. `-Id TitleBarMaximize` -> 9.
  4. The page (`-Id Navigation`: the tab control's center lies in the page) -> 1.
  5. `-Edge top` -> 12, `left` -> 10, `bottomright` -> 17.
  6. `maximize`; `-Id TitleBarMaximize` and `-Id TitleBarMaximize -Above` -> 9; `restore`.
- Evidence: the helper output.

### titlebar.maximize-restore  [agent]
- Steps:
  1. Click `TitleBarMaximize` -> `state` Maximized; its name "向下還原".
  2. `rect -Id TitleBarClose` -> top = work area top, right = work area right (within 1 px).
  3. Click `TitleBarMaximize` -> `state` Normal; name "最大化".
- Evidence: helper output, screenshots.

### titlebar.minimize  [agent]
- Steps: click `TitleBarMinimize` -> `state` Minimized; `restore` -> Normal, the bar as before.
- Evidence: helper output, screenshot after restore.

### titlebar.close  [agent]
- Steps: click `TitleBarClose` -> the main window hides to the tray and the process keeps running (tray.close-hides,
  [tray.md](tray.md)); the first time, a tray notice says so. The app ends only from the tray menu's 結束.
- Evidence: `sforge ui doctor` (no main window), `Get-Process -Id <pid>`, `<data-dir>\quick-notes.json`
  with `stillRunningShown: true`.

### titlebar.logo  [agent]
- Preconditions: the start screen, then the app of titlebar.app-layout.
- Steps:
  1. `TitleBarLogo` is left of `TitleBarAppName`: 17.73 x 20 DIP (whole px: 17.5 at 200 %), 16 DIP from the
     window's left edge, 12 DIP before `TitleBarAppName`, centered in the 46 DIP bar (within 1 physical px).
  2. `window-frame.ps1 hit -Id TitleBarLogo` -> 2.
  3. In the app the order is `TitleBarLogo`, `TitleBarAppName`, `TitleBarVersion`, `TopBarRepoButton`, `TopBarModel`, `TopBarLanguage`,
     `TopBarEnvironment`, the window
     buttons.
  4. A zoomed crop (8x or more, nearest neighbour) of the mark on a live screenshot: no background line inside the
     S, no fringe; with the window inactive the mark's pixels are unchanged while the text dims.
- Evidence: tree.txt, helper output, screenshots and crops.

### titlebar.repo-menu  [agent]
- Preconditions: the app of titlebar.app-layout.
- Steps:
  1. Click `TopBarRepoButton` -> the menu: `TopBarRepoPath` = the full path; `RepoMenuCopyPath`,
     `RepoMenuOpenExplorer`, `RepoMenuOpenTerminal`, `RepoMenuChangeFolder` in that order.
  2. Click `RepoMenuCopyPath` -> `Get-Clipboard` = the path; the tree shows the Text "已複製路徑".
  3. Open the menu, click `RepoMenuOpenExplorer` -> a File Explorer window on that folder (Shell.Application
     `Windows()`); close that window only.
  4. Open the menu, click `RepoMenuOpenTerminal` -> a new terminal with a plain PowerShell prompt in that folder,
     no error. Close that terminal only: list the WindowsTerminal processes before the click; if none ran,
     close the new process (CloseMainWindow by its id); if one already ran, `wt -w new` may open the window in
     it, so close only the new window by its handle, never the developer's process.
  5. Open the menu, click `RepoMenuChangeFolder` -> start screen, `title` "sforge", no `TopBarRepoButton`.
- Evidence: tree.txt, clipboard text, helper output, screenshots of the menu and the terminal. The menu is a
  popup window, so `scripts/window.ps1 -Action capture` (PrintWindow of the main window) leaves it out: bring
  the app to the front with `-Action front`, open the menu, then `sforge ui screenshot`. Before step 2 save the developer's
  clipboard in every format it holds (it may be an image, not text) and put it back after; compare it read back.
- Header spacing (decision repo-button-menu: the header text on the icons' left edge, 24 DIP left and right, 12
  top and bottom): right after opening the menu run
  `powershell -NoProfile -File .claude\skills\verify-sforge-app\scripts\menu-rects.ps1 -ProcessId <pid>`. It
  dumps the menu's UI Automation raw view in physical pixels, including the inner area `SubMenuScrollViewer`
  that `sforge ui tree` does not show. Gaps: header TextBlocks against that area and the first Separator. The
  icons are not in the tree; compare their left edge on the screenshot.

### titlebar.window-title-app  [agent]
- Steps: in the app `window-frame.ps1 title` -> "<the worktree's folder name> - sforge";
  on the start screen -> "sforge".
- Evidence: helper output.

### titlebar.mouse-window / titlebar.snap-layouts / titlebar.look-and-menu  [manual]
- The developer drags, double-clicks, snaps and resizes the window; hovers the maximize button for the Snap
  Layouts flyout; checks the hover, pressed and inactive looks, the bar's typography, and Alt+Space and the
  right-click system menu. The agent watches `window-frame.ps1 state` meanwhile.

### titlebar.version-text / titlebar.version-copy / titlebar.version-room  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (VersionViewModelTests, VersionRoomTests).

### titlebar.version-shown  [agent]
- Preconditions: new `--data-dir`, `--locale zh-TW`.
- Steps:
  1. Launch without `--repo` -> the Text under `TitleBarVersion` (`sforge ui tree --id TitleBarVersion`) = the
     ProductVersion of `sforge-app.exe`; its left edge is 8 DIP right of `TitleBarAppName`.
  2. Launch with `--repo`, 1280 wide -> whole, between `TitleBarAppName` and `TopBarRepoButton`.
  3. Activate another window -> it dims with the other texts of the bar.
  4. Light and dark theme -> white text on the bar (#232323 in light, #000000 in dark).
- Evidence: tree.txt, rectangles, screenshots, the ProductVersion.

### titlebar.version-narrow  [agent]
- Preconditions: a development build (long version); `--repo` a repository with a long folder name.
- Steps:
  1. 800 wide -> the version ends in "…", 64 DIP; the repository name can still be read; nothing overlaps.
  2. `read-tooltip.ps1 -Id TitleBarVersion` -> the whole version.
  3. Launch with `--claude-args --model=<a full model name>` while the environment has items to fix, 800 wide -> no
     `TitleBarVersion` in the tree; the repository name can still be read.
  4. Back to 1280 -> the whole version again.
- Evidence: rectangles, screenshots.

### titlebar.version-copy-live  [agent]
- Preconditions: an unlocked screen; the developer's clipboard saved, and restored after.
- Steps:
  1. 800 wide with a cut version, a real mouse click on `TitleBarVersion` -> the clipboard holds the whole version alone;
     the Text 已複製版本號. The same on the start screen, and with Tab and Enter.
  2. `hold-clipboard.ps1`, then a click -> the failure text only; the clipboard sequence number is unchanged.
  3. `window-frame.ps1 hit -Id TitleBarVersion` -> 1; `-Id TitleBarAppName` and `-Edge barempty` -> 2.
- Evidence: clipboard text, tree.txt, helper output.

## States
inactive also: the mark stays at full opacity /
default: normal window / maximized: restore glyph and name, inset / inactive: bar text, repo button, ok-state
environment button and glyphs at half opacity; the need state (white frame, wrench) stays / start and check pages: only "sforge",
its version, the language button and the three window buttons / menu open: a popup below the repository button.

## Gotchas
- `sforge ui click` invokes the window buttons through UI Automation, so it works for the maximize button too,
  although the mouse reaches that button only through WM_NCHITTEST. What the mouse would do at a point is read
  with `window-frame.ps1 hit`, not with clicks.
- The repository menu is a popup window: `sforge ui tree`, `read` and `click` reach it, but it closes when the
  app loses focus. Bring the app to the front (`scripts/window.ps1 -Action front`) before opening it, and read it
  right after.
- A screenshot can show a hover look where the developer's mouse cursor rests (for example the repository
  button's grey fill); check the cursor position before calling it a defect.
- The Snackbar has no automation peer: `sforge ui read MainSnackbar` fails; find the message as a Text in the tree.
- Right after Alt+Space and Esc, the first right-click on `TitleBarLogo` opens no system menu; a second one does,
  and a right-click on the name or the empty bar always does (seen 4 of 4 at e49285c, not fixed). Right-click
  the empty bar when a case needs the menu.
- The Snap Layouts flyout cannot be observed by the agent (not in screenshots or the top-level window list with
  injected mouse moves, not even for a native title bar), so titlebar.snap-layouts is manual.
