# Inbox (screen C)

What waits for the developer, most urgent first, in four sections; an empty section is left out:

1. **agent 停下來了** (`stops`): permission prompts of app-started agent sessions (risky ones in warning style,
   deny the default button), app sessions that ended with an error (detail with the exit code, 看記錄 opens its
   conversation at the end, 不用處理 takes the card away and leaves the agent idle, 重新啟動 agent resumes the session;
   the card survives an app restart and goes when the agent runs again or with 不用處理), and terminal waits (a
   terminal's agent waits, also beside a working agent of the app, with no card and no check item: the app cannot answer
   it, 開啟工作區資料夾).
2. **要你決定** (`decide`): one group per workspace with the Open questions of `sforge req show`; a card whose
   `after` entry is still open is hidden. Picking an option or 其他 with text keeps a draft in the hub (it survives
   a page change and drops answers whose question left Open); 複製回答（n） puts one message with every answer on the
   clipboard for the workspace's terminal, and the answers stay.
3. **要你驗收** (`verify`): a workspace in phase verify, integrate or pr with manual cases that `sforge verify list`
   reports not ok; it lists their ids. No button.
4. **可以收尾** (`close`): a workspace in phase pr whose branch has no commit outside the base branch, locally or on
   the remote after a fetch. 收尾 asks, then runs `sforge close <id>` in the repository; the list refreshes and a
   Snackbar says 已收尾 <title>, or the item shows 無法收尾：<message>.

The rail shows the number of items (each prompt, failure, terminal wait and card, one per workspace for 要你驗收
and 可以收尾) next to 收件匣; its name reads "收件匣，N 件待處理"; at 0 there is no number. The page reads 正在讀取…
until every listed workspace has its details, then 沒有要你處理的事。agent 有需要時會出現在這裡。 when nothing waits.

Landing: entering a repository shows the workspace list; when the first full read finds items the app switches to
the inbox, unless the developer already picked a page; later reads never change the page.

Behind the page: the hub slices `Permissions`, `Sessions`, `Drafts`, `Merged`/`MergeError` (Sforge.App.Core/Hub,
`InboxReducer`), built into sections by `InboxBuilder`. `AgentSessions` registers app-started sessions with the
permission broker and feeds prompts and session ends into the hub. `MergeSource` fetches the remote's base branch
(`.sforge.json` remote/base, default origin/develop, `GIT_TERMINAL_PROMPT=0`, 60 s) and checks every phase-pr
workspace: when the repository opens or a workspace enters phase pr, when the window is activated, and every 5
minutes while a pr workspace is listed; checks never overlap and queue one more. `WorkspaceCloser` runs
`sforge close`.

## Entry points
- `NavInbox` in the rail; the landing switch above.
- Changes in a terminal (req.md Open edits, `sforge state set`, `sforge verify record`, a merged PR) show without
  a click.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `InboxPageTitle`, `InboxLead`, `InboxLoading`, `InboxEmpty` | Header and page states |
| `InboxSection-<key>`, `InboxSectionTitle-<key>`, `InboxSectionCount-<key>` | A section, key `stops`, `decide`, `verify`, `close` |
| `InboxPermission-<requestId>` and `InboxPermission{Kind,Command,Reason,Allow,Deny,DenyReason,DenyConfirm,DenyCancel}-<requestId>` | A permission prompt and its parts |
| `InboxFailed-<sessionId>` and `InboxFailed{Detail,Log,Dismiss,Restart}-<sessionId>` | A failed app session |
| `InboxTerminal-<ws>`, `InboxTerminalOpenFolder-<ws>` | A terminal wait |
| `InboxDecisionGroup-<ws>`, `InboxDecisionGroupCount-<ws>`, `InboxCopyAnswers-<ws>` | A workspace's decisions and its copy button |
| `InboxCard-<ws>-<slug>` and `InboxCard{Question,Other,OtherText,Why}-<ws>-<slug>`, `InboxCardOption-<ws>-<slug>-<n>` (n from 0) | A card |
| `InboxVerify-<ws>`, `InboxVerifyCases-<ws>` | A check item |
| `InboxClose-<ws>` and `InboxClose{Button,Confirm,Cancel,Error}-<ws>` | A close item |
| `NavInboxCount` | The rail number (absent at 0) |

List items carry readable names (section title, kind line · workspace, question, option text).

## Fixture

`scripts/inbox-fixture.ps1 -Cli <sforge 0.3.0 or later> [-Root <folder>] [-Empty]` builds a repository with a bare
remote under `.sforge/scratch/` and prints the repo path and each workspace's id and path as JSON:
A (`*-cards`: Open a, b, c with c after b), B (`*-manual`: phase verify, manual case `settings.theme-switch`
without a result), C (`*-waiting`: state waiting), D (`*-merged`: phase pr, merged into develop on the remote).
`-Empty` builds one idle workspace. Launch the app with `--repo <repo> --sforge <exe>`; the doctor of the fixture
has orange items, so enter with `sforge ui click CheckEnter`. In a shell that runs `sforge state set`, first set
`$env:CLAUDE_CODE_SESSION_ID = 'inbox-fixture-verify'` (the script's own value), so it never writes your session's
state file. Delete the fixture folder afterwards.

## Cases

### inbox.hub-permissions / inbox.hub-sessions / inbox.hub-drafts / inbox.hub-merges / inbox.agent-sessions / inbox.permission-live / inbox.merge-rule / inbox.merge-triggers  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (HubInboxTests, AgentSessionsTests,
  PermissionInboxTests with the real broker over MCP, MergeRuleTests with real git and a bare remote,
  MergeSourceTests). Run agent-sessions, permission-live, merge-rule and merge-triggers more than once: they wait
  on background work.

### inbox.sections / inbox.permission-card / inbox.failed-card / inbox.terminal-wait / inbox.cards / inbox.card-copy / inbox.verify-item / inbox.close-item / inbox.page-states / inbox.rail-count / inbox.landing  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (InboxBuilderTests, WorkspaceCloserTests,
  InboxViewModelTests, ShellInboxTests).

### inbox.failure-restored / inbox.failure-dismissed  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (RestoredFailureTests, FailedCardDismissTests). Live:
  agent-state.live-failure in [workspaces.md](workspaces.md).

### inbox.open-conversation  [auto]
- 看記錄 of a failed session shows its conversation in the chat panel, scrolled to the end; the inbox stays. An item's
  workspace title (`InboxItemChat-<workspace id>`) shows its conversation too (chat.focus). Evidence:
  `dotnet test -c Release --filter "AC=inbox.open-conversation"` (InboxOpenConversationTests).

### inbox.live  [agent]
- Preconditions: the default fixture, the app entered.
- Steps:
  1. `sforge ui wait NavInboxCount --match "^5$"` -> the inbox is the page shown (`sforge ui tree` holds
     `InboxPageTitle` and no other page title: the tree does not tell which rail item is selected), and
     `NavInbox` is named "收件匣，5 件待處理".
  2. `sforge ui tree --id InboxSection-stops` (and `-decide`, `-verify`, `-close`) -> C's `InboxTerminal-<C>`;
     `InboxDecisionGroup-<A>` with `InboxCard-<A>-a` and `-b`, no `-c`; `InboxVerifyCases-<B>` reads
     settings.theme-switch; `InboxClose-<D>`.
  3. `sforge ui click NavWorkspaces` -> `WorkspaceBadge-decide-<A>` "2 待決定", `WorkspaceBadge-verify-<B>` "1 要驗收",
     `WorkspaceBadge-merged-<D>` "已合併".
  4. Compare with `sforge req show --json` / `verify list --json` in each worktree and
     `git log --format=%h <D's branch> --not develop origin/develop` (empty after `git fetch`). Screenshot.

### inbox.live-answer  [agent]
- Preconditions: inbox.live's app on the inbox.
- Steps:
  1. Click `InboxCardOption-<A>-a-0` (recommended), `InboxCardOther-<A>-b`, type `my text` into
     `InboxCardOtherText-<A>-b`, click `InboxCopyAnswers-<A>` ("複製回答（2）") -> the clipboard holds the copy
     message with `- a: no heartbeat for a while` and `- b: my text`. Read it with `Get-Clipboard` a moment after the
     click (the write is asynchronous); the Snackbar alone is not proof.
  2. Move `### a` from Open to Decisions in A's `.sforge/req.md` -> within 3 s card a is gone, b keeps `my text`,
     c stays hidden, `NavInboxCount` reads 4.
  3. Move `### b` -> within 3 s `InboxCard-<A>-c` appears; the count stays 4.

### inbox.live-close  [agent]
- Preconditions: inbox.live's app.
- Steps:
  1. `InboxCloseButton-<D>`, then `InboxCloseConfirm-<D>` -> within 5 s the item and D's row are gone, D's worktree
     folder and branch no longer exist, `sforge list` no longer lists D; the Snackbar text 已收尾 Fixture D is in
     `sforge ui tree` for a few seconds.
  2. `sforge state set running` in C -> within 3 s `InboxTerminal-<C>` is gone.

### inbox.live-landing-empty  [agent]
- Preconditions: the `-Empty` fixture.
- Steps:
  1. Enter -> after the first read (several seconds) the workspace list stays shown and there is no
     `NavInboxCount`; `NavInbox` then shows `InboxEmpty`.
