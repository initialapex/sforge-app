# Start screen

Without `--repo` the app opens on the start screen. Its top is one card (Surface, 1 DIP line, corner 10, 32 DIP
below the bar) holding the sforge logo (`StartLogo`, 192 x 43.25 DIP, the light or dark version of the app theme),
24 DIP below it the title ("開啟一個 repo"), the lead text and the actions: "開啟資料夾…" opens the Windows folder dialog,
"從 remote clone…" (`StartClone`) opens the clone page ([clone.md](clone.md)), a
folder (or a file, whose folder counts) can be dropped anywhere on the page, "專案組" lists the repository groups ([groups.md](groups.md)), and "最近開過的" lists up to 10 folders
opened before (newest first, from `<data-dir>\recent.json`; folders that no longer exist are left out). Each recent
entry shows the folder name, the full path and a badge: "N 個工作區" / "沒有工作區" from `sforge list --json`, or
"還沒啟用 sforge" when the folder has no `.sforge.json`. The bottom line tells how this computer looks, from
`sforge doctor` run on the user profile folder: "這台電腦：Claude Code <v> · sforge <plugin v> · git <v>", or in warning
red "這台電腦有 N 項要處理，開啟資料夾後會列出來。" (or the CLI problem). Choosing a folder runs the environment check
([envcheck.md](envcheck.md)). The rail and the chat panel are hidden until a folder is entered.

## Entry points
- Launch without `--repo`.
- `CheckBack` ("‹ 換資料夾") on the environment check.

## Cases

### start.recent-list  [auto]
- Steps: open A, B, A -> A, B; 11 folders -> 10 kept; a deleted folder is not shown; badges from `sforge list`
  or "還沒啟用 sforge".
- Evidence: `dotnet test -c Release --filter "AC=start.recent-list"` (RecentFoldersTests, SforgeServiceTests,
  StartViewModelTests).

### start.machine-line  [auto]
- Steps: machine items all ok -> the versions line; some not ok -> the warning line with their number.
- Evidence: `dotnet test -c Release --filter "AC=start.machine-line"` (StartViewModelTests).

### start.drop-folder  [auto]
- Steps: drop a folder -> it opens; a file -> its folder; several -> the first folder; the folder dialog's
  answer opens, cancel does nothing.
- Evidence: `dotnet test -c Release --filter "AC=start.drop-folder"` (StartViewModelTests).

### start.screen  [agent]
- Preconditions: a data folder in which this worktree was opened once (for example by envcheck.ready-repo);
  launched without `--repo`, with `--sforge <0.3.0 or later>`.
- Steps:
  1. Launch -> `StartPage` with `StartOpenFolder`, `StartDropZone`, `StartRecent0` (Name = folder name, HelpText
     = "1 個工作區" or the count), `StartMachineStatus` with the three versions. No `Navigation`, no `ChatPanel`.
  2. Click `StartOpenFolder` -> a Windows folder dialog opens; close it -> still `StartPage`.
  3. Click `StartRecent0` -> the app for that folder (`TopBarRepoName`).
- Evidence: tree.txt, screenshots.

### start.logo-card  [agent]
- Preconditions: 10 recent folders in the data folder, window 1280 x 800.
- Steps:
  1. `StartLogo` (Name "sforge") is 192 x 43.25 DIP at the top of the card that holds `StartTitle`, the lead text,
     `StartOpenFolder`, `StartClone` and `StartDropZone`; `StartTitle` is 24 DIP below the logo; the card starts
     32 DIP below the bar.
  2. The logo is the version of the Windows theme (`AppsUseLightTheme` 1: ink S on the white card; 0: paper S on
     #171717); a zoomed crop shows no seam or fringe.
  3. `StartOpenFolder`, `StartClone`, `StartDropZone` and `StartRecent0` are on screen without scrolling.
- Evidence: tree.txt with rectangles, screenshot, crop.

### start.drag-drop  [manual]
- Steps: the developer drags a repository folder from File Explorer onto the page -> its check runs, then the app
  (or the check page when something is not ok).
- Evidence: the developer's confirmation; `sforge ui tree` before and after.

## States
default: recent list / empty: "還沒有開過的資料夾" (`StartRecentEmpty`) / loading: "正在檢查這台電腦…" in the machine
line, badges empty until `sforge list` answers / error: the machine line in warning red / disabled: n/a

## Gotchas
- `sforge ui` cannot drag; the drop is covered by the auto test and the manual case.
- The folder dialog is a Windows common dialog: close it with its Cancel button (`sforge ui click 2`) or Esc. On the
  lock screen its Cancel has no Invoke pattern; a WM_CLOSE to the dialog window (same as Esc) closes it.
