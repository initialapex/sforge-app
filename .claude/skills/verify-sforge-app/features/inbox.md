# Inbox (screen C)

What waits for the developer, most urgent first, in four sections; an empty section is left out:

1. **agent 停下來了** (`stops`): permission prompts of app-started agent sessions (risky ones in warning style,
   deny the default button; an AskUserQuestion call is a question item instead, [ask.md](ask.md)), app sessions that ended with an error (detail with the exit code, 看記錄 opens its
   conversation at the end, 不用處理 takes the card away and leaves the agent idle, 重新啟動 agent resumes the session;
   the card survives an app restart and goes when the agent runs again, with 不用處理, or when its workspace ends; the
   prompts of an agent that still runs stay then), review stops that wait
   ([detail.md](detail.md): each of a mockup and a spec stop is an item with the banner's text and the time since it was
   requested; 開啟 shows the 草圖 or the 規格 tab; it goes with the answer), and terminal waits (a
   terminal's agent waits, also beside a working agent of the app, with no stop, no card and no check item: the app cannot answer
   it, 開啟工作區資料夾).
2. **要你決定** (`decide`): one group per workspace with the Open questions of `sforge req show`; a card whose
   `after` entry is still open is hidden. While the workspace's app agent waits on an AskUserQuestion prompt, and after
   the answer until that turn ends, the whole group is away and not counted (rail, row badge, group overview): the
   question under agent 停下來了 is the one place to answer. A permission prompt alone keeps the cards. The cards can be answered only when the app has a session of its own in the
   workspace (any state); without one (its agent runs in a terminal or Claude Code Desktop, which the app cannot
   write to) they are read-only: question, options as text with 建議 and 理由, no 其他, and a hint row 這個工作區的
   agent 在終端機或 Claude Code Desktop 執行，請到那裡回答。 with 開啟工作區資料夾, no button. Picking an option or 其他
   with text keeps a draft in the hub (it survives a page change, not an app restart, and drops answers whose
   question left Open). 送出回答（n） sends one message to the workspace's app agent (`IConversations.SendAsync`,
   which resumes an ended session): the header 我對 <id> 的 Open 問題的回答（請寫進 Decisions，by: developer）： and a
   line `- <slug>（<question>）：<answer>` per answered card. While a terminal's agent or a visiting chat is active there it first shows
   the chat composer's warning in place of the button, with 仍要送出 and 取消 (the default; Esc cancels). A sent group
   keeps its picks, reads ✓ 已送出 HH:mm (M/d HH:mm on another day; kept with the draft), its cards' chips read
   已送出, and the button waits for a changed pick (a changed card reads 已選，待送出; the next send sends every
   answer). The Snackbar says 已送出給 agent with 看對話 (`MainSnackbarAction`, about 8 s), which shows the
   conversation at its end; the page stays. A failed send shows 無法送出：<the last stderr line of the failed app
   session, or agent 沒有收到訊息> in the group until the next send and in a Snackbar; the picks stay.
   The card is shared with the 規格 tab ([detail.md](detail.md)). An option's text wraps and shows in full (a long
   answerable pill grows to several lines within the card). An entry that `sforge req show --json` returns without
   question and options (not written as `- question:` / `- options:` lines) shows its slug and the hint
   這題沒有照 req 格式寫…; with an app session 其他 answers it and the message line reads `- <slug>：<answer>`.
   Question, options and why render markdown (detail.md).
3. **要你驗收** (`verify`): a workspace in phase verify, integrate or pr with manual cases that `sforge verify list`
   reports not ok; it lists their ids. No button.
4. **可以收尾** (`close`): a workspace in phase pr whose branch has no commit outside the base branch, locally or on
   the remote after a fetch. 收尾 asks, then runs `sforge close <id>` in the repository; the list refreshes and a
   Snackbar says 已收尾 <title>, or the item shows 無法收尾：<message>.

The rail shows the number of items (each prompt, failure, review stop, terminal wait and card, one per workspace for 要你驗收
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
| `InboxPermission-<requestId>` and `InboxPermission{Kind,Command,Reason,Allow,AllowSession,Deny,DenyReason,DenyConfirm,DenyCancel}-<requestId>` | A permission prompt and its parts |
| `InboxQuestion-<requestId>` and the other `InboxQuestion*` ids of [ask.md](ask.md) | An AskUserQuestion prompt |
| `InboxFailed-<sessionId>` and `InboxFailed{Detail,Log,Dismiss,Restart}-<sessionId>` | A failed app session |
| `InboxTerminal-<ws>`, `InboxTerminalOpenFolder-<ws>` | A terminal wait |
| `InboxReviewStop-<ws>`, `InboxReviewStopOpen-<ws>` | A review stop and its 開啟; the second one of a workspace ends in `-2` |
| `InboxDecisionGroup-<ws>`, `InboxDecisionGroupCount-<ws>`, `InboxSendAnswers-<ws>` | A workspace's decisions and its send button |
| `InboxDecision{Sent,SendError,Confirm,ConfirmSend,ConfirmCancel,ReadOnlyHint,OpenFolder}-<ws>` | 已送出, the send error, the confirmation beside a terminal's agent, the read-only hint and its folder button |
| `InboxCard-<ws>-<slug>` and `InboxCard{Question,Other,OtherText,Why,State,Hint,Locked}-<ws>-<slug>`, `InboxCardOption-<ws>-<slug>-<n>` (n from 0; a text on a read-only card) | A card; State is its chip |
| `InboxCardSource-<ws>-<slug>` | An entry from a line comment (`comment: c<n>`): "來自規格留言 c<n> · <line> ›" opens the workspace's 規格 tab at the thread |
| `MainSnackbarAction` | The action button of a Snackbar message (看對話) |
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

### inbox.review-stop  [auto]
- Evidence: `dotnet test -c Release --filter "AC=inbox.review-stop"` (InboxReviewStopTests, ReviewStopPlacesTests).

### inbox.hub-permissions / inbox.hub-sessions / inbox.hub-drafts / inbox.hub-merges / inbox.agent-sessions / inbox.permission-live / inbox.merge-rule / inbox.merge-triggers  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (HubInboxTests, AgentSessionsTests,
  PermissionInboxTests with the real broker over MCP, MergeRuleTests with real git and a bare remote,
  MergeSourceTests). Run agent-sessions, permission-live, merge-rule and merge-triggers more than once: they wait
  on background work.

### inbox.sections / inbox.permission-card / inbox.failed-card / inbox.terminal-wait / inbox.cards / inbox.verify-item / inbox.close-item / inbox.page-states / inbox.rail-count / inbox.landing  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (InboxBuilderTests, WorkspaceCloserTests,
  InboxViewModelTests, ShellInboxTests).

### inbox.question-one-block / inbox.question-after-answer / inbox.question-terminal-wait  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (InboxQuestionBlockTests).

### inbox.live-question-one-block  [agent]
- Preconditions: the probe repository and launch of [chat-panel.md](chat-panel.md) (haiku, a DevTools port), a workspace
  A whose Open holds two questions. The app lands on the inbox: select `NavWorkspaces` before `WorkspaceChat-<A>`.
- Steps:
  1. Ask A's agent to call AskUserQuestion once with the same two questions, change no file, and after the answer run
     `sleep 20` before it replies -> `InboxSection-stops` has the question, no `InboxSection-decide`, `NavInboxCount` 1;
     A's row has no `WorkspaceBadge-decide-<A>`; its detail has no `DetailBannerOpenCount`.
  2. Answer it -> while the agent works there is still no `InboxSection-decide` and no `NavInboxCount`.
  3. After the turn ends -> `InboxCard-<A>-<slug>` of both, `NavInboxCount` 2.
- Evidence: UI trees and screenshots of each step.

### delete-sync.failed-item / delete-sync.failed-item-kept / delete-sync.permission-kept / delete-sync.ended-event  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (EndedWorkspaceInboxTests, WorkspaceEndedTests).

### delete-sync.live  [agent]
- Preconditions: a repository group of two default fixtures (`groups.json`, see [groups.md](groups.md)), so both have the
  same workspace ids; A's agent failed in both. A failed agent needs no claude: before the launch write
  `<data-dir>\sessions\<guid>\session.json` and `events.jsonl` (opened, message, ended with exit code 1) in the format of
  `SessionHistory`; `isChat` with `workspaceId` makes a linked chat.
- Steps:
  1. Abandon A from its page -> within 3 s it is in none of the workspace list, the inbox and 總覽; the other
     repository's A stays.
  2. Close D from the inbox -> the same within 3 s.
  3. `sforge abandon <A> --yes` in the other repository from a terminal -> within 5 s 總覽 has neither its row nor its
     failure.
- Evidence: UI trees and screenshots with the measured times.

### inbox.line-source  [auto]
- Evidence: `dotnet test -c Release --filter "AC=inbox.line-source"` (LineDecisionTests, OpenThreadViewTests).

### inbox.hub-sent / inbox.card-answerable / inbox.card-send / inbox.card-sent / inbox.card-send-failed / inbox.card-send-confirm  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (HubInboxTests, InboxViewModelTests).

### decision-card.long-option-wraps  [agent]
- Preconditions: inbox.live-send's app, with A's Open entry holding an option of about 200 characters and a short one.
- Steps:
  1. Inbox, answerable card (after one message from the chat panel) and read-only card (before), and the 規格 tab ->
     the long option's UIA rectangle lies inside its card's and is taller than the short one's (several lines).
- Evidence: trees with rectangles, screenshots.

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
- Preconditions: inbox.live's app on the inbox, launched with a real claude as inbox.live-send says, and one message
  sent to A from the chat panel (the cards of a workspace without an app session are read-only).
- Steps:
  1. Click `InboxCardOption-<A>-a-0` (recommended), `InboxCardOther-<A>-b`, type `my text` into
     `InboxCardOtherText-<A>-b` -> `InboxSendAnswers-<A>` reads 送出回答（2）.
  2. Move `### a` from Open to Decisions in A's `.sforge/req.md` -> within 3 s card a is gone, b keeps `my text`,
     c stays hidden, `NavInboxCount` reads 4.
  3. Move `### b` -> within 3 s `InboxCard-<A>-c` appears; the count stays 4.

### inbox.live-send  [agent]
- Preconditions: inbox.live's fixture; the app launched as [chat-panel.md](chat-panel.md) says (haiku, an isolated
  `--data-dir`, `--plugin-dir` of the sforge plugin), entered, on the inbox; no app session in A yet.
- Steps:
  1. Read A's group -> `InboxDecisionReadOnlyHint-<A>` reads the hint, `InboxDecisionOpenFolder-<A>` exists,
     `InboxCardOption-<A>-a-0` is a Text, `InboxSendAnswers-<A>` and `InboxCardOther-<A>-a` read "No control".
  2. Send A a short message from `WorkspaceChat-<A>` and wait for the reply -> `InboxSendAnswers-<A>` reads
     送出回答（0） and `InboxCardOther-<A>-a` exists.
  3. Pick `InboxCardOption-<A>-a-0`, click `InboxSendAnswers-<A>` -> `InboxDecisionSent-<A>` reads 已送出 HH:mm, the
     card's chip 已送出, and A's conversation holds the message with `- a（` and the option text. The Snackbar's
     `MainSnackbarAction` lives about 8 s: start `sforge ui wait MainSnackbarAction` in a background job before the
     click, as workspaces.live-update step 5 does.
- Evidence: the group's tree after each step, the conversation text, screenshots.
- Gotcha: the agent then edits A's req.md and waits for that permission; answer or deny it before closing the app,
  or `sforge ui close` reports that the app did not exit.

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
