# Environment check

Opening a folder runs `sforge doctor --repo <folder> --json` and shows its items in two groups, "這台電腦" (Claude
Code, sforge plugin, sforge CLI, git, the gh/glab login) and "這個 repo" (git repo, sforge settings, git hooks of
this clone, sforge.exe of this clone). Each row has a status mark (✓ ok, orange ! need, red ! block, · wait), the
app's title, a detail built from the doctor's facts (otherwise the CLI's English text), and the reason when the item
is not ok. When every item is ok the app opens at once on the start page ([home.md](home.md)); otherwise the check page stays, and "進入 <name>" is enabled
as long as no item is red. A repository of the open group that a row of the list opens shows no check page: its check runs in
the background and only the environment button tells ([groups.md](groups.md)). In the app the top bar shows the repository name and path and the environment button:
"環境正常", or "環境：N 項要修" in a white frame with a wrench (orange is only for what waits); it opens the last check again; 檢查中… while one runs in the background.

Fixes come from the doctor. An app fix runs its PowerShell commands (spinner on the row, then the check runs again;
rows with the same commands share one button, the others say "和「<title>」一起處理"). Setting up a repository
first explains what setup does; a fix with confirm text (replacing another `core.hooksPath`) asks first. A fix that
fails, or leaves its item not ok, shows its output under the row. A terminal fix shows its commands with "複製指令"
and "開終端機執行" (Windows Terminal in the folder, `;` escaped as `\;`); coming back to the app checks again.

The sforge.exe is the first that exists of `--sforge <exe>`, the repository's `git config sforge.exe`, and the
plugin's pinned CLI. Without one, or with one that has no `doctor` (older than 0.3.0), the page shows a warning-red
message instead of rows.

## Entry points
- Launch with `--repo <folder>`; a recent folder, the folder dialog, or a drop on the start screen.
- `TopBarEnvironment` in the app.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `CheckPage` | The page |
| `CheckBack` | "‹ 換資料夾": back to the start screen; "‹ 回工作區" for another repository of the open group |
| `CheckRepoName`, `CheckRepoPath` | Folder name and full path |
| `CheckProgress` | Indeterminate bar while doctor runs |
| `CheckCliError` | Warning-red text when the CLI gave no report |
| `CheckGroupMachine`, `CheckGroupRepo` | The two groups |
| `CheckStatus_<id>` | Status mark of one row; `<id>` is the doctor item id (claude, plugin, cli, git, host-login, git-repo, sforge-config, git-hooks, repo-cli); its Name is the status word: 正常 / 要處理 / 要先解決 / 等待中 (ok / need / block / wait). The row itself is not in the UIA tree (it shows as a CheckRowViewModel data item) |
| `CheckDetail_<id>`, `CheckWhy_<id>` | Detail and reason |
| `CheckFix_<id>` | App-fix button (only on the first row of a shared fix) |
| `CheckCommands_<id>`, `CheckCopy_<id>`, `CheckTerminal_<id>` | A terminal fix: commands, copy, run in a terminal |
| `CheckCopyMessage_<id>` | The result of the last copy, under the commands: 已複製指令, or the refused-write text ([clipboard.md](clipboard.md)) |
| `CheckOutput_<id>` | Output of a fix that did not work |
| `CheckConfirmText`, `CheckConfirmOk`, `CheckConfirmCancel` | The question before a fix runs |
| `CheckSummary`, `CheckRecheck`, `CheckEnter` | Footer |
| `TopBarRepoName`, `TopBarEnvironment` | Title bar in the app; the full path `TopBarRepoPath` is in the menu of `TopBarRepoButton` (titlebar.md) |

## Cases

### envcheck.items / envcheck.enter-rule / envcheck.app-fix / envcheck.terminal-fix / envcheck.cli-problem  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (EnvironmentCheckViewModelTests,
  AppWindowViewModelTests, PowerShellCommandRunnerTests, TerminalLauncherTests, SforgeServiceTests).

### cli.exe-locator / cli.json-client / startup.repo-option  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SforgeExeLocatorTests, SforgeCliTests,
  ProcessRunnerTests, AppOptionsRepoTests).

### envcheck.app-cli-version  [auto]
- When the CLI the app runs is another file or version than the doctor's cli item (the plugin's pinned CLI), the
  sforge CLI row adds 「· app 用 <its --version>」. Evidence: `dotnet test -c Release --filter "AC=envcheck.app-cli-version"`
  (EnvironmentCheckViewModelTests, SforgeServiceTests).

### envcheck.app-cli-version-app  [agent]
- Steps: launch with `--sforge <an alpha CLI>`, `TopBarEnvironment` -> `CheckDetail_cli`
  「0.3.0（plugin 指定 0.3.0）· app 用 <alpha version>」; launch with the pinned CLI -> 「0.3.0（plugin 指定 0.3.0）」.
- Evidence: trees in `.sforge/evidence/envcheck.app-cli-version-app/`.

### envcheck.ready-repo  [agent]
- Preconditions: this worktree (set up); `--repo <worktree> --sforge <0.3.0 or later> --locale zh-TW`, new
  `--data-dir`.
- Steps:
  1. Launch -> the app directly: `TopBarRepoName` = folder name, `TopBarRepoPath` = full path (click `TopBarRepoButton` to open its menu), `TopBarEnvironment`
     "環境正常", `HomePage`; no `CheckPage`.
  2. Click `TopBarEnvironment` -> `CheckPage`, every `CheckStatus_<id>` "正常" (9 rows with the gh login),
     `CheckEnter` enabled.
  3. Click `CheckEnter` -> the app again.
- Evidence: tree.txt and screenshots of the app and of the check.

### envcheck.fresh-repo  [agent]
- Preconditions: a scratch repository under `.sforge/scratch/` (one commit on main, a develop branch, no remote,
  not set up); `--repo` it, `--sforge <0.3.0 or later>`.
- Steps:
  1. Launch -> `CheckPage`: sforge-config "要先解決", git-hooks and repo-cli "要處理"; `CheckFix_sforge-config`
     "啟用 sforge…", the other two say "和「這個 repo 的 sforge 設定」一起處理"; `CheckEnter` disabled;
     `CheckSummary` "有 1 項要先解決（紅色），app 才能啟動 agent。".
  2. Click `CheckFix_sforge-config` -> `CheckConfirmText` starts "啟用 sforge 會做這些事"; click `CheckConfirmOk`.
  3. When it ends -> sforge-config "要處理" with `CheckCommands_sforge-config` = `git switch develop` /
     `git merge --no-ff chore/sforge-setup`; git-hooks and repo-cli "正常"; `CheckEnter` enabled; the scratch
     repository has branch chore/sforge-setup.
  4. Click `CheckCopy_sforge-config` -> the clipboard holds the two commands; `CheckCopyMessage_sforge-config` reads
     已複製指令.
  5. Click `CheckEnter` -> the app; `TopBarEnvironment` "環境：1 項要修".
- Evidence: tree.txt per step, screenshots, `git -C <scratch> branch`, the clipboard text.

### envcheck.not-a-repo  [agent]
- Preconditions: a folder outside any git repository (for example under `%TEMP%`); `--repo` it.
- Steps:
  1. Launch -> git-repo "要先解決" with "這個資料夾不在 git repo 裡"; the other repo items "等待中" with
     "等「git repo」"; `CheckEnter` disabled.
  2. Click `CheckBack` -> `StartPage`.
- Evidence: tree.txt, screenshot.

### envcheck.cli-too-old  [agent]
- Preconditions: `--sforge` the plugin's 0.2.0 exe (no `doctor`), `--repo` this worktree.
- Steps:
  1. Launch -> `CheckCliError` "這個 sforge CLI（<path>）太舊，app 需要 0.3.0 以上。"; `CheckEnter` disabled;
     `CheckRecheck` present.
- Evidence: tree.txt, screenshot.

## States
default: rows / loading: `CheckProgress` and "檢查中…" / error: `CheckCliError` / empty: n/a / disabled:
`CheckEnter` while an item is red

## Gotchas
- A scratch repository inside this worktree is a nested repository: `doctor` checks it, not the worktree. A folder
  that is not a repository must be outside every repository (a subfolder of the worktree is inside one).
- Setup records the plugin's sforge.exe in the scratch repository's git config; with the plugin at 0.2.0 that exe
  has no `doctor`, so always pass `--sforge`.
- "開終端機執行" opens a real Windows Terminal window; close it yourself after a run.
