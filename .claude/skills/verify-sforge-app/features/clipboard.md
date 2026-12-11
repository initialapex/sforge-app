# Copying to the clipboard

Every copy button writes through `IClipboardService.TrySetText` and shows its own "copied" text only after a write
that worked. When Windows refuses the write (another program holds the clipboard, or the screen is locked) all of
them show 沒有複製成功：剪貼簿目前無法使用，請再按一次 (en: Not copied: the clipboard is not available. Try again.)
after about 1.1 s, in which the window does not respond: WPF retries for that long inside one call.

| Button | Where the text shows | After a copy |
|---|---|---|
| `InboxCopyAnswers-<ws>` ([inbox.md](inbox.md)) | Snackbar; the picked answers stay | 已複製，貼到這個工作區的終端機 |
| `RepoMenuCopyPath` ([titlebar.md](titlebar.md)) | Snackbar | 已複製路徑 |
| `CloneCopyTest` ([clone.md](clone.md)) | `CloneMessage` | 已複製指令 |
| `CheckCopy_<id>` ([envcheck.md](envcheck.md)) | `CheckCopyMessage_<id>` under the commands (the Snackbar is hidden on that page) | 已複製指令 |

## Refuse a write on purpose

`scripts/hold-clipboard.ps1 -Seconds <n>` keeps the clipboard open in its own process, so every other program's
write fails; it changes nothing on it. Start it in the background, wait for the line `HELD`, click, read the text,
and wait for `RELEASED` before the next step. `NOT HELD` means that something else has the clipboard: a locked
screen (`Get-Process LogonUI` finds a process) refuses everyone, so the steps that must copy need an unlocked one.
The clipboard sequence number (`GetClipboardSequenceNumber` in user32.dll) tells whether a click wrote anything.

Before a step that copies, save the developer's clipboard in every format it holds and put it back after.

## Cases

### clipboard.write-refused / clipboard.inbox-failure / clipboard.repo-menu-failure / clipboard.clone-failure / clipboard.envcheck-feedback  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ClipboardServiceTests with the real clipboard held by
  another thread, InboxViewModelTests, RepoMenuTests, CloneViewModelTests, EnvironmentCheckViewModelTests).

### clipboard.live  [agent]
- Preconditions: an unlocked screen; the default fixture of inbox.md, entered, one picked answer
  (`InboxCardOption-<A>-a-0`). For step 4 the repository of envcheck.fresh-repo after its step 3.
- Steps:
  1. Hold the clipboard, click `InboxCopyAnswers-<A>` -> the failure text in the tree, never 已複製; the sequence
     number is unchanged; the answer is still picked.
  2. After `RELEASED` click again -> 已複製，貼到這個工作區的終端機; `Get-Clipboard` gives the copy message.
  3. The same two clicks on `RepoMenuCopyPath` -> the failure text, then 已複製路徑 and the path on the clipboard.
  4. The same two clicks on `CheckCopy_sforge-config` -> `CheckCopyMessage_sforge-config` reads the failure text,
     then 已複製指令 and the two commands on the clipboard.
