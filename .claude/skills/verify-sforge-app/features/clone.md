# Clone from a remote

"從 remote clone…" (`StartClone`) on the start screen opens the clone page. It takes a repository address, a
parent folder and a folder name, clones with `git clone --progress`, and then opens the new folder like
"開啟資料夾…": the environment check runs, and its git-repo row reads "剛 clone · 目前分支 <branch>（remote 的預設分支）·
origin = <host>/<path>". The folder joins "最近開過的" as soon as the clone succeeds, and its parent becomes the
default for the next clone (`<data-dir>\clone.json`; before the first clone, `%USERPROFILE%\source\repos`).

The form:
- The address is parsed as it is typed: `user@host:path`, `ssh://[user@]host[:port]/path`, or
  `http(s)://host[:port]/path`. `CloneUrlInfo` shows a hint, "SSH · github.com · org/repo" in green, or
  "看不出是 git 位址。…" in warning red.
- The name follows the repository name until the developer edits it.
- `CloneDestination` reads "會 clone 到 <folder>", or in warning red why the clone cannot start: a character
  Windows refuses, a device name (CON, NUL, COM1, …), a trailing space or dot, or a folder that exists and is not
  empty. An empty existing folder is accepted.
- Enter in any field clones.

While git runs, the fields are disabled and only "取消 clone" (`CloneStop`) shows:
- "連線 <host>…" and "取出檔案…" have a spinner.
- "下載中 N%" has a bar and "Receiving objects a/b".
- Cancel kills git's process tree and removes the half-made folder; an existing empty folder is emptied instead.
  `CloneMessage` then reads "已取消，下載到一半的資料夾會刪掉".

git runs with no console:
- `GIT_TERMINAL_PROMPT=0` is set.
- `GCM_INTERACTIVE` is removed, so Git Credential Manager can still show its sign-in window for HTTPS.
- `GIT_SSH_COMMAND` is `core.sshCommand`, or `ssh` (Git for Windows' own ssh), plus `-o BatchMode=yes`.

SSH failures get their own panels:
- First connection to a host: an orange panel "第一次連 <host>" with the SHA256 fingerprint from ssh-keyscan.
  "指紋一樣，信任並繼續" appends exactly that line to the known_hosts file that ssh reads (`ssh -G`), then clones
  again. Cancel trusts nothing.
- Key changed (REMOTE HOST IDENTIFICATION HAS CHANGED): a warning-red panel with the new fingerprint,
  "改用 HTTPS 位址" and Cancel. There is no trust button; the app never replaces a known key.
- Login refused (Permission denied (publickey)): "SSH 驗證失敗" with the `ssh -T` command of the same ssh
  (`& "C:\Program Files\Git\usr\bin\ssh.exe" -T git@<host>`), "複製指令", "開終端機測試", "改用 HTTPS 位址"
  (`https://<host>/<path>.git`; the message names Git Credential Manager), and "重試".
- Any other failure: "clone 沒有成功：" with git's last lines and "重試". The form stays editable, and editing a
  field clears the error.

## Entry points
- `StartClone` on the start screen ([start.md](start.md)). `CloneBack` or `CloneCancel` returns to it; leaving
  also cancels a running clone.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `ClonePage`, `CloneTitle`, `CloneBack` | The page, its title, "‹ 返回" |
| `CloneUrl`, `CloneUrlInfo` | The address and its parse result. In `sforge ui tree` the TextBox's Text shows the placeholder; `sforge ui read CloneUrl` gives the value |
| `CloneParent`, `CloneBrowse` | Parent folder and the Windows folder dialog |
| `CloneName`, `CloneDestination` | Folder name, and the target path or why it cannot be used |
| `CloneGo`, `CloneCancel`, `CloneStop` | "Clone", "取消" (back), "取消 clone" (only while git runs) |
| `CloneProgressText`, `CloneProgressBar`, `CloneProgressDetail` | Running panel: status line, bar (receiving only), detail |
| `CloneHostKey`, `CloneHostKeyTitle`, `CloneHostKeyText`, `CloneFingerprint`, `CloneTrust`, `CloneHostKeyCancel` | First-host panel |
| `CloneHostChanged`, `CloneHostChangedTitle`, `CloneHostChangedText` (+ `CloneFingerprint`, `CloneUseHttps`, `CloneHostKeyCancel`) | Changed-key panel |
| `CloneAuth`, `CloneAuthTitle`, `CloneAuthText`, `CloneSshTestCommand`, `CloneCopyTest`, `CloneOpenTerminal`, `CloneUseHttps`, `CloneRetry` | Login-failure panel |
| `CloneError` (+ `CloneRetry`) | Other failure |
| `CloneMessage` | The line under the buttons (cancelled, copied, switched to HTTPS, folder left behind) |

Hidden panels are Collapsed, so an id shared by two panels (`CloneFingerprint`, `CloneUseHttps`,
`CloneHostKeyCancel`, `CloneRetry`) is only in the tree once.

## Cases

### clone.address-parse / clone.form / clone.progress-parse / clone.failure-kind / clone.run / clone.host-keys / clone.flow / clone.entry  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (GitRemoteAddressTests, CloneFormTests,
  CloneProgressParserTests, GitClonerTests with real git and a hanging `ext::` source for cancel, SshHostKeysTests,
  CloneViewModelTests, CloneEntryTests).

### clone.https  [agent]
- Preconditions: fresh `--data-dir`, `--locale zh-TW`, `--sforge <0.3.0 or later>`, no `--repo`; a scratch parent
  `.sforge/scratch/<run>/repos` that does not exist.
- Steps:
  1. Click `StartClone` -> `ClonePage`. `CloneParent` is `%USERPROFILE%\source\repos` and `CloneGo` is disabled.
  2. Type `https://github.com/initialapex/sforge-app.git` into `CloneUrl` -> `CloneUrlInfo` reads
     "HTTPS · github.com · initialapex/sforge-app" and `CloneName` reads "sforge-app". Type the scratch parent
     into `CloneParent` -> `CloneDestination` reads "會 clone 到 …\repos\sforge-app".
  3. Click `CloneBrowse`, then close the dialog -> `CloneParent` is unchanged.
  4. Click `CloneGo` -> `CheckPage`, whose `CheckDetail_git-repo` reads "剛 clone · 目前分支 develop（remote 的預設分支）·
     origin = github.com/initialapex/sforge-app".
  5. `git branch --show-current` gives develop. recent.json lists the folder first, and clone.json holds the parent.
  6. Click `CheckBack`, then `StartClone` -> the parent is kept. With the same address, `CloneDestination` says
     the folder exists and is not empty, and `CloneGo` is disabled.
- Evidence: tree.txt per step, screenshots, git output, recent.json and clone.json.

### clone.cancel  [agent]
- Steps: clone `https://github.com/dotnet/runtime.git`. When `CloneProgressText` shows "下載中", click `CloneStop`
  -> `CloneMessage` reads "已取消，下載到一半的資料夾會刪掉", the form is enabled, `…\repos\runtime` is gone, and
  no git process under the app's PID is left.
- Evidence: the app's child processes before and after Stop (`Get-CimInstance Win32_Process` by ParentProcessId),
  `Test-Path`, screenshots.

### clone.ssh-first-host  [agent]
- Preconditions: `HOME` set to an empty scratch folder in the shell that runs `sforge ui launch`; the developer's
  own `%USERPROFILE%\.ssh` is never used. Hash it before and after.
- Steps:
  1. Clone `git@github.com:initialapex/sforge-app.git` -> `CloneHostKey` with
     `SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU`（ED25519）.
  2. `CloneHostKeyCancel` -> `<HOME>\.ssh` does not exist.
  3. Clone again and click `CloneTrust` -> `<HOME>\.ssh\known_hosts` holds the github.com ed25519 line. Then
     `CloneAuth` appears, with `CloneSshTestCommand` naming Git's ssh.exe.
  4. `CloneCopyTest` -> the clipboard holds the command.
  5. `CloneUseHttps`, then `CloneGo` -> `CheckPage`.
- Do not click `CloneOpenTerminal`: it opens a real terminal window. The auto test covers it.

### clone.ssh-host-changed  [agent]
- Preconditions: as clone.ssh-first-host, with a different ed25519 key for github.com in `<HOME>\.ssh\known_hosts`
  (made with ssh-keygen in scratch).
- Steps: clone the SSH address -> `CloneHostChanged` with the current fingerprint, `CloneUseHttps` and
  `CloneHostKeyCancel`, and no `CloneTrust`. known_hosts is unchanged (compare hashes).

## States
default: form / loading: running panel (spinner, or bar while receiving) / error: host-key, changed-key,
login-failure, other-failure panels, red `CloneUrlInfo` and `CloneDestination` / disabled: the fields while git
runs or a panel shows; `CloneGo` until the form is valid

## Gotchas
- A clone of sforge-app takes about 2 s, so the running panel can be missed. `sforge ui wait CloneProgressText`
  catches "下載完成"; clone.cancel (dotnet/runtime) is where the running panel stays long enough to see.
- The folder dialog's Cancel has no working Invoke through UIA; send WM_CLOSE to the dialog window of the app's PID
  (same as Esc), as in [start.md](start.md).
- A failed or cancelled clone leaves the parent folder it created; only the destination is removed.
