# What waits for the developer

What waits stands in 等你 on top of the workspace list ([workspaces.md](workspaces.md)), one row per workspace, chat or new task,
of every repository of an open group. It is handled on the right, beside the list; a chat also on the 對話 page
([chats.md](chats.md)).

A row says the most urgent matter as its reason ("2 題等你決定") and how long it waits; the rest is in its tooltip (另有 …). Rows are
ordered by urgency (an agent that is held up, to decide, to check, ready to close), within one urgency the longest wait first,
across repositories; a wait whose start is unknown shows no time and comes last there. 開啟, or a press on the row, makes its
repository the current one and lands where the matter is handled:

| Matter, most urgent first | The content opens on | Handled with |
|---|---|---|
| Permission prompt or question of an app agent | 概要 | Its card there ([wait-card.md](wait-card.md), [ask.md](ask.md)), or in the conversation |
| The app's agent failed | 概要 | `DetailRestart`, `DetailDismiss`, or `status-go` 看原因 |
| A mockup or a spec review stop | 草圖 or 規格 | [sketch.md](sketch.md), [detail.md](detail.md) |
| A terminal's agent waits | 概要 | In that terminal; the app cannot answer it |
| The PR that the app's agent opened is not merged, no agent at work | 概要 | `DetailOpenPr`, `DetailMergedButton` ([wait-card.md](wait-card.md)) |
| Open questions that can be answered now | 概要; 規格 without an app session | The card there ([wait-card.md](wait-card.md)), or the cards of 待決定 with 送出 review |
| Manual cases not judged at HEAD, from phase verify on, no lead or agent at work | 驗收 | 通過 or 不通過… on the card ([manual-checks.md](manual-checks.md)) |
| All of them judged, the lead not told | 驗收 | The buttons of `ChecksHandoff` there |
| Merged into the base branch | 概要 | `DetailClose`, with a confirmation ([close.md](close.md)) |
| A chat without a workspace; a new task that failed or asks | Its conversation | The conversation; 不用處理 for a failed chat |

`WorkspacesNextWaiting` (下一件), or F8 on any page and from a web page, opens the next one of the list after what shows on the
right, round from the last to the first, without agents that only stopped. The focus lands on the title of what waits, where
Enter sends nothing. When nothing waits, F8 does nothing. An answer alone never opens another row.

Counts: `NavWorkspacesCount` is the number of waiting rows, equal to `WorkspaceGroupCount-waiting` and to the sum of the numbers in
the repository menu ([titlebar.md](titlebar.md)). `NavChatCount` counts the waiting chats of the current repository, which are
in `NavWorkspacesCount` too. At 0 a number is absent. Nothing that waits ever changes the page. The number of questions is
the same everywhere (card or state sentence, `DetailBadge-Spec`, the rows): those that can be answered now.

agent 停下來了 (neutral, never counted): the app's agent ended its turn and none of the matters above applies. Nothing guesses
whether its text asks something. The row's tooltip has the end of what it said, the content all of it with a reply box
([detail.md](detail.md)); 不用處理 makes this one stop idle, also after a restart. After a usage limit it says which limit and when
it resets (`rate_limit_event`), later that it has reset. Not after 停止 by the developer, not while a background subagent or command runs,
not when merged, and not when a terminal's agent was active later. A new task that only got a text is stopped too.

Rules of the matters:

- While the workspace's app agent waits on an AskUserQuestion prompt, and after the answer until that turn ends, its Open
  questions are not counted: the question is the one place to answer. A permission prompt alone keeps them.
- An Open question whose `after` entry is still open is not counted; 規格 shows it locked.
- A sent answer is not counted while the turn that got it runs. Still in Open after the turn, its question counts again, with
  agent 還沒收下你的答案 and 再送一次, which sends the same answers of the questions still in Open.
- The wait of a question or a manual case is counted from when the app saw it appear (`<data-dir>\wait-starts.json`); one that was there at the
  first read has no known start. A merged workspace shows no time.
- While the pointer is on the list or the developer uses it with the keys, its rows keep their places, also one that begins
  to wait: a new one goes last. 順序有更新 (`WorkspacesApplyOrder`) or F5 applies the new order, and so does leaving the list or its page.
- Open cards are answerable only when the app has a session of its own in the workspace; without one they are read-only with
  a hint and 開啟工作區資料夾. A pick is a draft in the hub: it survives a page change, not an app restart. The answers go with
  送出 review, or alone with 送出回答 of the wait card, as lines `- <slug>（<question>）：<answer>`; a card then reads 已送出，等 agent 收下, after a turn that
  did not take it agent 還沒收下你的答案：… (可以改選), a changed one 已選，待送出.
- An Open card shows `cause`, `tradeoffs`, `recommend`, `why` and `if-wrong` in the layout of a question card ([ask.md](ask.md)); it has no
  countdown. 建議 goes to the option with that name, else to the one with that number.
- An Open entry not written as `- question:` / `- options:` shows its slug and the hint 這題沒有照 req 格式寫….
- A failure survives an app restart and goes when the agent runs again, with 不用處理, or when the workspace ends.
- Merged: a workspace in phase pr whose branch has no commit outside the base branch, locally or on the remote after a
  fetch. 收尾 first reads the uncommitted files of its worktree and asks ([close.md](close.md)), then runs `sforge close <id>` in
  its repository; the Snackbar says 已收尾 <title>, or the content shows
  無法收尾：<message>.

Behind it: the hub slices `Permissions`, `Sessions`, `Drafts`, `Merged`/`MergeError` (Sforge.App.Core/Hub, `InboxReducer`),
built into items by `InboxBuilder`; `WorkRows` makes the rows, their order, reasons and counts for every screen. (The hub
types and the `inbox.*` case ids keep their names.) `AgentSessions` registers app-started sessions with the permission
broker. `MergeSource` fetches the remote's base branch (`.sforge.json` remote/base, default origin/develop,
`GIT_TERMINAL_PROMPT=0`, 60 s) and checks every phase-pr workspace: when the repository opens or a workspace enters phase pr,
when the window is activated, and every 5 minutes while a pr workspace is listed; checks never overlap and queue one more.

## AutomationIds

The rows' ids are in [workspaces.md](workspaces.md), the prompt cards'
in [wait-card.md](wait-card.md), those of the state sentence in [stage.md](stage.md). The Open cards on 規格:

| AutomationId | What it is |
|---|---|
| `InboxCard-<ws>-<slug>` and `InboxCard{Question,Other,OtherText,Why,State,Hint,Locked}-<ws>-<slug>`, `InboxCardOption-<ws>-<slug>-<n>` (n from 0; a text on a read-only card) | A card; State is its chip. Its other parts (原因, 優點, 依據, …) are named as those of a question card ([ask.md](ask.md)) |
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

"Not driven yet" marks steps that no run has proven.

### waiting.counts / waiting.no-inbox  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (OneListCountsTests, GroupStatusTests, WorkRowsTests).

### waiting-truth.text-question / waiting-truth.not-paused / waiting-truth.dismiss / waiting-truth.usage-limit / waiting-truth.sent / waiting-truth.partial-sent / waiting-truth.new-task / waiting-truth.manual-cases / waiting-truth.first-seen / waiting-truth.one-count / waiting-truth.order / waiting-truth.no-reorder / waiting-truth.quiet-texts  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"`

### next-waiting.lists / next-waiting.detail  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (NextWaitingTests).

### answer-in-place.which-rows / answer-in-place.right-target / answer-in-place.no-blind-allow / answer-in-place.paused / answer-in-place.send-failed / answer-in-place.decision-only / answer-in-place.draft-kept  [auto]
- From a row to the card beside the list: which repository and agent an answer goes to, and what stays when it does not
  arrive. Evidence: `dotnet test -c Release --filter "AC=<case id>"` (RowAndPageTests).

### waiting-truth.live  [agent]
- Preconditions: the group fixture of [groups.md](groups.md) with one repository of the four kinds and one workspace more whose
  app chat ended with a text question. It needs no claude: write its `session.json` and `events.jsonl` as delete-sync.live
  says, the last event a completed turn. The issues of both repositories cannot be read.
- Steps:
  1. `NavWorkspaces` -> `NavWorkspacesCount` 4; the row of the text question reads agent 停下來了 first in its repository's
     section, with the end of the text in its tooltip.
  2. Open that row -> `DetailPausedText`, `DetailPausedReply` (without the focus) and `DetailDismiss`; `DetailPausedToggle` when
     the text is longer than 3 lines at this width.
  3. Open A -> `status-sentence` and `DetailBadge-Spec` both say 2.
  4. The pointer on the list, then change the order (`sforge state set`) -> the rows stay and `WorkspacesApplyOrder` shows;
     another page and back, with the pointer elsewhere -> the new order, and later changes apply at once.
  5. `DetailDismiss`, restart the app with the same data folder -> 閒置.
- Evidence: UI trees, screenshots.

### waiting-truth.live-reply  [agent]
- Preconditions: the Live preconditions of [conversation.md](conversation.md) (haiku), a workspace with two Open questions for step 3.
- Steps:
  1. Ask the agent to ask one question as plain text and end its turn -> agent 停下來了 with that text.
  2. Type into `DetailPausedReply`, `DetailPausedSend` (or Ctrl+Enter) -> 執行中; the conversation holds the reply.
  3. Send a review that tells the agent not to change the req -> not counted while the turn runs (`DetailSentCount` for a part);
     after it `DetailNotTaken` and `DetailResend`.
- Evidence: UI trees, the conversation, screenshots.

### overview-one-list.live-single  [agent]
- Preconditions: the default fixture, the app entered with `--repo`.
- Steps:
  1. The start page shows and stays; `NavWorkspacesCount` 4 and `NavWorkspaces` is named "工作區，4 件等你".
  2. `NavWorkspaces`, `sforge ui tree --id WorkspacesListBox` -> C, A, B, D in this order under `WorkspaceGroup-waiting`;
     `WorkspaceReason-<id>` agent 在終端機等你, 2 題等你決定, 還有 1 個 case 要你手動檢查, 分支已合併進 develop，可以收尾.
  3. F8 four times -> `DetailTitle` C, A, B, D; once more -> C.
  4. `WorkspaceOpen-<D>` -> `status-text` 已結案; `DetailClose`, `DetailCloseCancel` -> nothing ran; `DetailClose`,
     `DetailCloseConfirm` -> within 5 s `NavWorkspacesCount` 3, D's worktree folder and branch are gone.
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
- In the content: `dotnet test -c Release --filter "AC=<case id>"` (DetailPermissionCardTests,
  SpecTabAnswersTests, LineDecisionTests).

### inbox.question-one-block / inbox.question-after-answer / inbox.question-terminal-wait  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (InboxQuestionBlockTests).

### inbox.failure-restored / inbox.failure-dismissed  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (RestoredFailureTests). Live: agent-state.live-failure in
  [workspaces.md](workspaces.md).

### inbox.live-question-one-block  [agent]  (not driven yet)
- Preconditions: the probe repository and launch of [conversation.md](conversation.md) (haiku, a DevTools port), a workspace
  A whose Open holds two questions.
- Steps:
  1. Ask A's agent to call AskUserQuestion once with the same two questions, change no file, and after the answer run
     `sleep 20` before it replies -> `WorkspaceReason-<A>` names the question, `NavWorkspacesCount` 1; its content shows the question
     and no `DetailWaitCardMoreText`.
  2. Answer it -> while the agent works A is 執行中 and there is no `NavWorkspacesCount`.
  3. After the turn ends -> `WorkspaceReason-<A>` 2 題等你決定.
- Evidence: UI trees and screenshots of each step.

### inbox.live-answer  [agent]  (not driven yet)
- Preconditions: the default fixture; the app launched as [conversation.md](conversation.md) says (haiku, an isolated
  `--data-dir`, `--plugin-dir` of the sforge plugin), entered; no app session in A yet.
- Steps:
  1. `WorkspaceOpen-<A>` -> 規格; `InboxDecisionReadOnlyHint-<A>` and `InboxDecisionOpenFolder-<A>` exist,
     `InboxCardOption-<A>-a-0` is a Text, `InboxCardLocked-<A>-c` names b. (This step was driven.)
  2. `DetailShowChat`, send A a short message and wait for the reply; `DetailShowContent` -> `InboxCardOther-<A>-a` exists.
  3. Click `InboxCardOption-<A>-a-0` and `InboxCardOther-<A>-b`, type `my text` into `InboxCardOtherText-<A>-b` ->
     `ReviewDraftCount` counts 2 answers.
  4. `ReviewSubmit`, `ReviewSubmitConfirm` -> the cards' chips read 已送出，等 agent 收下; A's conversation holds `- a（` and the option.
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
  1. Open A, `DetailAbandon` and its dialog -> within 3 s the list has no row of it and the right side shows
     `WorkspacesNoneSelected`; the other repository's A stays.
  2. Open D, `DetailClose`, `DetailCloseConfirm` -> the same within 3 s.
  3. `sforge abandon <A> --yes` in the other repository from a terminal -> its row is gone within 5 s.
- Evidence: UI trees and screenshots with the measured times.
