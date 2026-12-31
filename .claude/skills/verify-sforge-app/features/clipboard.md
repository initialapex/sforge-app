# Copying to the clipboard

Every copy button writes through `IClipboardService.TrySetText` and shows its own "copied" text only after a write
that worked. When Windows refuses the write (another program holds the clipboard, or the screen is locked) all of
them show 沒有複製成功：剪貼簿目前無法使用，請再按一次 (en: Not copied: the clipboard is not available. Try again.)
after about 1.1 s, in which the window does not respond: WPF retries for that long inside one call.

| Button | Where the text shows | After a copy |
|---|---|---|
| `RepoMenuCopyPath` ([titlebar.md](titlebar.md)) | Snackbar | 已複製路徑 |
| `TitleBarVersion` ([titlebar.md](titlebar.md)) | Snackbar | 已複製版本號 |
| `CloneCopyTest` ([clone.md](clone.md)) | `CloneMessage` | 已複製指令 |
| `CheckCopy_<id>` ([envcheck.md](envcheck.md)) | `CheckCopyMessage_<id>` under the commands (the Snackbar is hidden on that page) | 已複製指令 |
| The chat page's buttons ([chat-copy.md](chat-copy.md)) | `copy-status` beside the button, a refusal in `copy-error` under the block | 已複製… |

## Refuse a write on purpose

`scripts/hold-clipboard.ps1 -Seconds <n>` keeps the clipboard open in its own process, so every other program's
write fails; it changes nothing on it. Start it in the background, wait for the line `HELD`, click, read the text,
and wait for `RELEASED` before the next step. `NOT HELD` means that something else has the clipboard: a locked
screen (`Get-Process LogonUI` finds a process) refuses everyone, so the steps that must copy need an unlocked one.
The clipboard sequence number (`GetClipboardSequenceNumber` in user32.dll) tells whether a click wrote anything.

Before a step that copies, save the developer's clipboard in every format it holds and put it back after.

## Cases

### clipboard.write-refused / clipboard.repo-menu-failure / clipboard.clone-failure / clipboard.envcheck-feedback  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ClipboardServiceTests with the real clipboard held by
  another thread, RepoMenuTests, CloneViewModelTests, EnvironmentCheckViewModelTests).

### clipboard.live  [agent]
- Preconditions: an unlocked screen; the default fixture of waiting.md, entered. For step 2 the repository of
  envcheck.fresh-repo after its step 3.
- Steps:
  1. Hold the clipboard, click `RepoMenuCopyPath` -> the failure text in the tree, never 已複製; the sequence number
     is unchanged. After `RELEASED` click again -> 已複製路徑 and the path on the clipboard.
  2. The same two clicks on `CheckCopy_sforge-config` -> `CheckCopyMessage_sforge-config` reads the failure text,
     then 已複製指令 and the two commands on the clipboard.
