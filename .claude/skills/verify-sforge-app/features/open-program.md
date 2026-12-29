# The program to check

With `runCommand` in `.sforge.json` (the worktree's own file, else the main checkout's), `status-go` reads 開始驗收 while a
manual case is to be judged: it runs the command in the worktree and leads to the first open card. The line `ChecksProgram`
above the cards of 驗收 follows the program (`CheckProgramViewModel`, `ProgramLauncher`). Without the setting nothing of
this shows and `status-go` reads 前往驗收. The line shows in the phases in which cards are judged
([manual-checks.md](manual-checks.md)).

| `ChecksProgramText` | When | Buttons |
|---|---|---|
| 程式還沒開啟 | not opened, closed, or cancelled | `ChecksProgramOpen` |
| 正在開啟程式… | the command runs without a window yet; no time limit | `ChecksProgramCancel` stops it and what it started |
| 程式已開啟 | a window was seen | `ChecksProgramReopen`, `ChecksProgramSwitch` |
| 啟動指令已執行完 | exit code 0, no window | `ChecksProgramOpen` |
| 開著的程式是舊版 | HEAD moved since (seen within about a minute) | `ChecksProgramSwitch`, `ChecksProgramReopen` |
| 程式還沒關閉 | 5 s after 關閉並重開, the window is still there | `ChecksProgramCancel` 不重開了, `ChecksProgramSwitch` |
| 程式沒有視窗了 | the same, but it went to the tray | `ChecksProgramCancel`, `ChecksProgramEnd` 結束並重開 ends it by force |
| 程式沒有開起來, 程式意外結束 | a nonzero exit code before or after the window | `ChecksProgramCopy`, `ChecksProgramRetry` |

- `ChecksProgramSwitch` is there only while there is a window. 關閉並重開 asks the windows to close, and the command runs again
  once the program has ended.
- `status-go` while the program opens or runs starts nothing. The end of the app leaves the program running; the next run
  of the app does not know it.
- `ChecksProgramCommand`, `ChecksProgramTime`, `ChecksProgramVersion`, `ChecksProgramDetail`, `ChecksProgramLastLine`, and
  `ChecksProgramOutputToggle` for `ChecksProgramOutput` (the last 64 KB). The log is in the worktree's `.sforge/run`.
- A program that the command opened with `start` and that crashes looks like a closed one: only the command's exit code is known.

## How to drive

Use the fixture of [detail.md](detail.md) with manual cases, and a `runCommand` that opens a small window, for example a
PowerShell script with a WinForms form; an exit code, a `Start-Sleep` before the form, or a cancelled `FormClosing` brings
about the other states. For 程式沒有視窗了 the form hides itself in `FormClosing`. A program that comes to the front takes the focus
from the app. End only processes that this run started.

## Cases

### open-program.real-app  [agent]
- Preconditions: a run command that opens a window, two manual cases to judge.
- Steps:
  1. `status-go` -> the window opens; `ChecksProgramText` 程式已開啟, `ChecksProgramVersion` names HEAD's short commit.
  2. The app in front, `ChecksProgramSwitch` -> the program's window is the foreground window, also from minimized.
  3. `ChecksProgramReopen` -> the old window closes, a new one opens.
  4. Judge a card -> the result is written as before.
- Evidence: UI tree, `GetForegroundWindow`, `verify.json`.

### open-program.look  [agent]
- Steps:
  1. Every state at width 800 and at a normal one, light and dark -> no text is cut, the contrast is good, and after `status-go`
     the line stands whole above the first card.
  2. From 正在開啟程式… to 程式已開啟 -> the first card stays where it is.
  3. Tab and Shift+Tab -> the order of the screen; a change of the state leaves the focus on a card alone.
- Evidence: screenshots, the bounds of the first card.

### open-program.start-opens / open-program.start-again / open-program.setting / open-program.tracking / open-program.failure / open-program.cancel / open-program.outdated / open-program.reopen / open-program.window-gone / open-program.app-exit / open-program.phases  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (CheckProgramTests, CheckProgramWindowGoneTests, OpenProgramTests,
  ProgramLauncherTests, RunCommandTests). ProgramLauncherTests opens small minimized windows.
