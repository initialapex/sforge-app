# 收尾: closing a merged workspace

`sforge close` deletes the worktree and the branch. The row on 總覽, the row on 工作區 and the banner of the detail page ask
the same question first; its text says only what was checked.

- 收尾 reads `git status` in the workspace's own folder, whichever repository is open (正在檢查還沒提交的檔案…).
- Clean: the worktree and branch go, ignored files with them; 取消, 確定收尾.
- Dirty: 有 N 個檔案還沒提交，收尾會刪除它們, every file by its path (about 6 lines show, more scroll); 取消, 仍要刪除並收尾 (red
  outline), 開啟資料夾 (filled), which keeps the question.
- Unreadable (git fails, times out or warns, or the folder's .git link is broken): the reason, 取消 and 重試; no way to close.
- Confirming reads again. A file that was not listed, or a failed read, shows the question anew and closes nothing.
- The question scrolls into view with the focus on 取消; Esc cancels. Mouse presses on it and its row do nothing until it has
  stood still for 500 ms, so the second click of a double click never confirms.

Behind it: `CloseFlow` and `CloseStrip` (ViewModels), `WorkspaceCloser.ReadUncommittedAsync` (Core), `CloseQuestion` (Views).

## AutomationIds

`Overview…-<r>-<id>`, `Workspace…-<id>` (`Workspace…-<r>-<id>` in a group), `Detail…`:

| Part | What it is |
|---|---|
| `Close`, `CloseError` | 收尾; 無法收尾：<message> |
| `CloseText`, `CloseFiles` | The question; the list of files |
| `CloseCancel`, `CloseConfirm`, `CloseDiscard`, `CloseOpenFolder`, `CloseRetry` | 取消, 確定收尾, 仍要刪除並收尾, 開啟資料夾, 重試 |

## Cases

### close.dirty-list / close.clean-once / close.discard-confirmed / close.read-failed / close.changed-while-asking / close.git-status-real / close.other-repo  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (CloseUncommittedTests; UncommittedFilesTests with real git).

### close.live-dirty  [agent]
- Preconditions: the group fixture ([groups.md](groups.md)). In D of both repositories change `feature.txt` and add
  `newdir/a.txt`, `newdir/b.txt` and `筆記 1.md`.
- Steps, on 總覽, 工作區 and the detail page:
  1. `…Close` -> `…CloseText` names 4 files, `…CloseFiles` lists them, the three buttons show; `…CloseCancel` -> all files are
     still on disk.
  2. At 1280 and 800 wide, also for the last row of the page: text, files and buttons are inside the window.
  3. `…CloseDiscard` of a repository that is not the current one (on the detail page it is always the current one) -> only its
     worktree and branch of D are gone, the other repository keeps its D.
  4. Clean the other D (`git reset --hard`, `git clean -fd`) -> `…Close`, `…CloseConfirm` closes it; 已收尾 Fixture D.
  5. Double clicks with the real mouse on `…Close`, 100 to 400 ms apart -> the question stays, nothing is deleted.
- Gotcha: `sforge ui click` presses without the mouse, so it skips the 500 ms; step 5 needs real mouse input.
- Evidence: UI trees, screenshots per place and width, `git worktree list`.
