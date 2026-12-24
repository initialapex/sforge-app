# What waits for the developer

There is no inbox page. What waits is listed where the work is listed and handled where it belongs:

- With a repository group open, on 總覽 ([groups.md](groups.md)): one row per workspace, chat or new task, those that wait first.
- With a single repository, in 等你 of the workspace list ([workspaces.md](workspaces.md)); a chat without a workspace on
  the 對話 page ([chats.md](chats.md)).

A row says the most urgent matter as its reason ("2 題等你決定") and the rest as 另有 ….  Rows are ordered by that matter, and
opening a row (which first switches to its repository) lands where the matter is handled:

| Matter, most urgent first | Row opens | Handled with |
|---|---|---|
| Permission prompt or question of an app agent | 概要 | Its card there ([detail.md](detail.md), Agent cards; [ask.md](ask.md)), or in the conversation |
| The app's agent failed | 概要 | `DetailRestart`, `DetailDismiss` or 看記錄 of the banner; also on the row |
| A mockup or a spec review stop | 草圖 or 規格 | [sketch.md](sketch.md), [detail.md](detail.md) |
| A terminal's agent waits | 概要 | In that terminal; the app cannot answer it |
| Open questions that can be answered now | 規格 | Pick on the cards of 待決定, then 送出 review |
| Manual cases not judged at HEAD, from phase verify on | 驗收 | 通過 or 不通過… on the card ([manual-checks.md](manual-checks.md)) |
| All of them judged, the lead not told | 驗收 | The buttons of `ChecksHandoff` there |
| Merged into the base branch | 概要 | 收尾 of the banner or the row, with a confirmation |
| A chat without a workspace; a new task that opened none | 對話 | The conversation; 不用處理 for a failed chat |

Counts: `NavOverviewCount` (group only) is the number of waiting rows, equal to `OverviewWaitingCount` and to the sum of the
repository cards. `NavWorkspacesCount` (single repository only) counts workspaces and new tasks, `NavChatCount` the waiting
chats of the current repository. At 0 a number is absent. Nothing that waits ever changes the page.

Rules of the matters:

- While the workspace's app agent waits on an AskUserQuestion prompt, and after the answer until that turn ends, its Open
  questions are not counted: the question is the one place to answer. A permission prompt alone keeps them.
- An Open question whose `after` entry is still open is not counted; 規格 shows it locked.
- Open cards are answerable only when the app has a session of its own in the workspace; without one they are read-only with
  a hint and 開啟工作區資料夾. A pick is a draft in the hub: it survives a page change, not an app restart. The answers go with
  送出 review as lines `- <slug>（<question>）：<answer>`; a card then reads 已送出, a changed one 已選，待送出.
- An Open entry not written as `- question:` / `- options:` shows its slug and the hint 這題沒有照 req 格式寫….
- A failure survives an app restart and goes when the agent runs again, with 不用處理, or when the workspace ends.
- Merged: a workspace in phase pr whose branch has no commit outside the base branch, locally or on the remote after a
  fetch. 收尾 first reads the uncommitted files of its worktree and asks ([close.md](close.md)), then runs `sforge close <id>` in
  its repository; the Snackbar says 已收尾 <title>, or the row or banner shows
  無法收尾：<message>.

Behind it: the hub slices `Permissions`, `Sessions`, `Drafts`, `Merged`/`MergeError` (Sforge.App.Core/Hub, `InboxReducer`),
built into items by `InboxBuilder`; `WorkRows` makes the rows, their order, reasons and counts for every screen. (The hub
types and the `inbox.*` case ids keep their names.) `AgentSessions` registers app-started sessions with the permission
broker. `MergeSource` fetches the remote's base branch (`.sforge.json` remote/base, default origin/develop,
`GIT_TERMINAL_PROMPT=0`, 60 s) and checks every phase-pr workspace: when the repository opens or a workspace enters phase pr,
when the window is activated, and every 5 minutes while a pr workspace is listed; checks never overlap and queue one more.

## AutomationIds

The rows' ids are in [groups.md](groups.md) (`Overview…`) and [workspaces.md](workspaces.md) (`Workspace…`), the prompt cards'
and the banner's in [detail.md](detail.md). The Open cards on 規格:

| AutomationId | What it is |
|---|---|
| `InboxCard-<ws>-<slug>` and `InboxCard{Question,Other,OtherText,Why,State,Hint,Locked}-<ws>-<slug>`, `InboxCardOption-<ws>-<slug>-<n>` (n from 0; a text on a read-only card) | A card; State is its chip |
| `InboxDecisionReadOnlyHint-<ws>`, `InboxDecisionOpenFolder-<ws>` | The read-only hint and its folder button |
| `MainSnackbarAction` | The action button of a Snackbar message (看對話) |

## Fixture

`scripts/waiting-fixture.ps1 -Cli <sforge 0.3.0 or later> [-Root <folder>] [-Empty]` builds a repository with a bare
remote under `.sforge/scratch/` and prints the repo path and each workspace's id and path as JSON:
A (`*-cards`: Open a, b, c with c after b), B (`*-manual`: phase verify, manual case `settings.theme-switch`
without a result), C (`*-waiting`: state waiting), D (`*-merged`: phase pr, merged into develop on the remote).
`-Empty` builds one idle workspace. Launch the app with `--repo <repo> --sforge <exe>`; the doctor of the fixture
has orange items, so enter with `sforge ui click CheckEnter` once `CheckSummary` names the number of items. In a shell that runs
`sforge state set`, first set `$env:CLAUDE_CODE_SESSION_ID = 'waiting-fixture-verify'` (the script's own value), so it never
writes your session's state file. Delete the fixture folder afterwards. A group of two: [groups.md](groups.md), Fixture.

## Cases

"Not driven yet" marks steps rewritten for the removal of the inbox that no run has proven since.

### waiting.counts / waiting.no-inbox  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (OneListCountsTests, OverviewViewModelTests, WorkRowsTests).

### overview-one-list.live-single  [agent]
- Preconditions: the default fixture, the app entered with `--repo`.
- Steps:
  1. `sforge ui wait WorkspacesCount --match "^4$"` -> the page is 工作區 and stays it; the rail has no `NavOverview` and
     no `NavInbox`; `NavWorkspacesCount` 4 and `NavWorkspaces` is named "工作區，4 個工作區等你".
  2. `sforge ui tree --id WorkspaceGroup-waiting` -> C, A, B, D in this order; `WorkspaceReason-<id>` agent 在終端機等你,
     2 題等你決定, 還有 1 個 case 要你手動檢查, 分支已合併進 develop，可以收尾.
  3. `WorkspaceClose-<D>` -> `WorkspaceCloseConfirm-<D>` and `WorkspaceCloseCancel-<D>`; cancel -> nothing ran.
  4. `WorkspaceOpen-<D>` -> `DetailState` 可以收尾; `DetailClose`, `DetailCloseConfirm` -> within 5 s `NavWorkspacesCount`
     3, D's worktree folder and branch are gone.
- Evidence: UI trees, screenshots at 1280 and 800 wide, `git branch --list`.

### inbox.hub-permissions / inbox.hub-sessions / inbox.hub-drafts / inbox.hub-merges / inbox.hub-sent / inbox.agent-sessions / inbox.permission-live / inbox.merge-rule / inbox.merge-triggers  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (HubInboxTests, AgentSessionsTests,
  PermissionInboxTests with the real broker over MCP, MergeRuleTests with real git and a bare remote,
  MergeSourceTests). Run agent-sessions, permission-live, merge-rule and merge-triggers more than once: they wait
  on background work.

### inbox.sections / inbox.page-states / inbox.verify-item / inbox.close-item / inbox.review-stop  [auto]
- What waits, from the hub: `dotnet test -c Release --filter "AC=<case id>"` (InboxBuilderTests, WorkspaceCloserTests,
  AppWindowInboxTests, InboxReviewStopTests, ReviewStopPlacesTests).

### inbox.permission-card / inbox.cards / inbox.card-answerable / inbox.card-send / inbox.card-sent / inbox.card-send-failed / inbox.card-send-confirm / inbox.line-source  [auto]
- The same on the detail page: `dotnet test -c Release --filter "AC=<case id>"` (DetailPermissionCardTests,
  SpecTabAnswersTests, LineDecisionTests).

### inbox.question-one-block / inbox.question-after-answer / inbox.question-terminal-wait  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (InboxQuestionBlockTests).

### inbox.failure-restored / inbox.failure-dismissed  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (RestoredFailureTests). Live: agent-state.live-failure in
  [workspaces.md](workspaces.md).

### inbox.live-question-one-block  [agent]  (not driven yet)
- Preconditions: the probe repository and launch of [chat-panel.md](chat-panel.md) (haiku, a DevTools port), a workspace
  A whose Open holds two questions.
- Steps:
  1. Ask A's agent to call AskUserQuestion once with the same two questions, change no file, and after the answer run
     `sleep 20` before it replies -> `WorkspaceReason-<A>` names the question, no `WorkspaceOther-<A>`, `NavWorkspacesCount`
     1; its detail has no `DetailBannerOpenCount`.
  2. Answer it -> while the agent works A is 執行中 and there is no `NavWorkspacesCount`.
  3. After the turn ends -> `WorkspaceReason-<A>` 2 題等你決定.
- Evidence: UI trees and screenshots of each step.

### inbox.live-answer  [agent]  (not driven yet)
- Preconditions: the default fixture; the app launched as [chat-panel.md](chat-panel.md) says (haiku, an isolated
  `--data-dir`, `--plugin-dir` of the sforge plugin), entered; no app session in A yet.
- Steps:
  1. `WorkspaceOpen-<A>` -> 規格; `InboxDecisionReadOnlyHint-<A>` and `InboxDecisionOpenFolder-<A>` exist,
     `InboxCardOption-<A>-a-0` is a Text, `InboxCardLocked-<A>-c` names b. (This step was driven.)
  2. Send A a short message from the chat panel and wait for the reply -> `InboxCardOther-<A>-a` exists.
  3. Click `InboxCardOption-<A>-a-0` and `InboxCardOther-<A>-b`, type `my text` into `InboxCardOtherText-<A>-b` ->
     `ReviewDraftCount` counts 2 answers.
  4. `ReviewSubmit`, `ReviewSubmitConfirm` -> the cards' chips read 已送出; A's conversation holds `- a（` and the option.
  5. Move `### b` from Open to Decisions in A's `.sforge/req.md` -> within 3 s c is no longer locked.
- Evidence: the trees after each step, the conversation text, screenshots.
- Gotcha: the agent then edits A's req.md and waits for that permission; answer or deny it before closing the app,
  or `sforge ui close` reports that the app did not exit.

### decision-card.long-option-wraps  [agent]  (not driven yet)
- Preconditions: inbox.live-answer's app, with A's Open entry holding an option of about 200 characters and a short one.
- Steps:
  1. 規格, the card read-only (before A has an app session) and answerable (after) -> the long option's UIA rectangle lies
     inside its card's and is taller than the short one's (several lines).
- Evidence: trees with rectangles, screenshots.

### delete-sync.failed-item / delete-sync.failed-item-kept / delete-sync.permission-kept / delete-sync.ended-event  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (EndedWorkspaceInboxTests, WorkspaceEndedTests).

### delete-sync.live  [agent]  (not driven yet)
- Preconditions: the group fixture of [groups.md](groups.md), whose repositories have the same workspace ids; A's agent
  failed in both. A failed agent needs no claude: before the launch write
  `<data-dir>\sessions\<guid>\session.json` and `events.jsonl` (opened, message, ended with exit code 1) in the format of
  `SessionHistory`; `isChat` with `workspaceId` makes a linked chat.
- Steps:
  1. Abandon A from its page -> within 3 s it is neither in the workspace list nor on 總覽; the other repository's A stays.
  2. Close D from its row on 總覽 -> the same within 3 s.
  3. `sforge abandon <A> --yes` in the other repository from a terminal -> within 5 s 總覽 has no row of it.
- Evidence: UI trees and screenshots with the measured times.
