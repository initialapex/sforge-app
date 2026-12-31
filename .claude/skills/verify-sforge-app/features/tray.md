# Tray icon

The app stays in the Windows tray. Closing the main window only hides it; the first time in a data folder a tray notice says
so, and `<data-dir>\quick-notes.json` (the name is of older versions) remembers it. A left click on the icon opens the main
window. The menu: 開啟 sforge, 暫停通知, 通知只顯示工作區名稱, 結束. 結束 ends the app, and asks first while an agent works
(停止並結束 / 取消). The number on the icon and the notices: [waiting.md](waiting.md), [notices.md](notices.md).

## Entry points
- `TrayMenuOpen`, `TrayMenuPauseNotices`, `TrayMenuNamesOnly`, `TrayMenuExit`: [scripts/tray-menu.ps1](../scripts/tray-menu.ps1)
  opens the menu and presses an item.

## Cases

### tray.close-hides / tray.exit / tray.still-running-once / tray.menu-without-notes  [auto]
- Hiding, the notice once per data folder (also with the file of an older version), 結束 with and without agents, and the items
  of the menu. Evidence: `dotnet test -c Release --filter "AC=<id>"` (TrayExitTests, StillRunningNoticeTests,
  RemovedNotesAndIssuesTests).

### tray.menu-live  [agent]
- Steps: `TitleBarClose` -> the main window hidden, the process running; `TrayMenuOpen` -> the window is back; `TrayMenuExit` ->
  the process ends and its icon goes.
- Evidence: UI trees, `Get-Process -Id <pid>`, `<data-dir>\quick-notes.json`.
