# The content of a workspace (screen D)

A row of the workspace list, or its 「開啟」 (`WorkspaceOpen-<id>`), shows the workspace's content right of the list
([workspaces.md](workspaces.md)); this map also calls it the detail page. 「對話」 in its header (`DetailShowChat`) puts the
conversation in its place ([conversation.md](conversation.md)). Every opening picks the first tab: 概要 when a card waits ([wait-card.md](wait-card.md)), else by
phase: spec opens 規格, verify opens 驗收, every other phase opens 概要; a hub change keeps the tab the developer chose. Opening asks the hub's details source
for a fresh read (`IWorkspaceDetailSource.RefreshDetailAsync`); everything on the page comes from the hub: the
workspace's row of `sforge list` and its details (`sforge req show --json`, `sforge verify list --json`).

Header (the same above 內容 and 對話): the title, 內容 / 對話, 「開啟資料夾」 (File Explorer on the
worktree), 「開終端機」 (Windows Terminal, or PowerShell when wt is missing, in the worktree, no command) and the red-outlined
「放棄」 (below; only in 內容), the repository (group), the id, the type and the branch. Under it stands the block with the state sentence, the
phases and the agents ([stage.md](stage.md)), then what there is to do here (below), then the tabs. Tab badges:
規格 "N 待決定" (Open entries that can be answered now) and "定稿" / "確認 N" (a spec stop that waits, `DetailBadge-SpecReview`), 驗收
"3/8" (`DetailChecksCountText`: passed at HEAD / all, absent without cases), "N 等你檢查" (manual cases that the developer has not
judged at HEAD, from phase verify on) and "N 不通過" (cases whose latest result at HEAD is FAIL).

What the workspace is in, and what there is to do, follows the first rule that applies. The words are in [stage.md](stage.md),
whose `status-go` leads to the place; above the tabs stands, only when there is something:

1. A prompt of the app's agent -> the card ([wait-card.md](wait-card.md)).
2. The app's agent failed -> what it left (`DetailFailure`, below), 不用處理 (`DetailDismiss`), 重新啟動 agent (`DetailRestart`).
3. A mockup stop -> nothing; `status-go` shows the newest waiting version.
4. A spec stop (spec-final, spec-mid) -> nothing; `status-go` goes to the first item to check.
5. A visiting chat of the app waits ([workspaces.md](workspaces.md)) -> nothing; `status-go` shows that chat.
6. A terminal's agent waits -> nothing.
7. Open entries not locked by `after:`, even while an agent works -> the card; without an app session that can take answers,
   or when the agent did not take what was sent (below), `status-go` goes to 規格.
8. From phase verify on, manual cases not judged at HEAD, once no lead or agent of the workspace works (a background command alone does
   not count); or all judged but the lead not told -> nothing; `status-go` goes to 驗收 ([manual-checks.md](manual-checks.md)).
9. An agent or a background command works -> nothing but the last sentence.
10. The workspace is merged ([waiting.md](waiting.md)) -> 收尾 (`DetailClose`, asks first: [close.md](close.md)).
11. The PR that the app's agent opened is not merged -> its buttons ([wait-card.md](wait-card.md)).
12. The app's agent ended its turn by itself -> the stopped strip (below), 不用處理.
13. Else nothing but the last sentence.

While the app's agent waits on a question, and after the answer until that turn ends, no Open entries are counted.

Last sentence (`DetailLastLineButton`, "lead：<sentence> · 剛剛 ›" or "· N 分鐘前 ›"): the last finished sentence line of the lead's text
without code and markdown marks (`LastLine`, Sforge.App.Core/Hub). A subagent's text never counts, and it changes at most every 2 s.
A click shows the conversation at its end. The tooltip of a working agent's row has it too. A screen reader is not told of a new one.
It shows while the app's agent works or is idle.

The stopped strip: the last text folded to its last 3 lines at this width behind "… " (`DetailPausedToggle` 顯示全部 / 只看最後幾行,
only when something is left out; open it is at most 240 high, scrolls, and has tables, bold headings and code blocks as the 背景 of a
question; folded, a table row is a line "a · b" without the rule), and a reply box that never takes the focus by itself
(`DetailPausedSend` or Ctrl+Enter; what could not be sent stays, with `DetailPausedError`). After a usage limit claude's own text is left out: the
state sentence names the reset time.

Sent answers: while the turn that got them runs they do not count (`DetailSentCount` "另 N 個答案已送出"
when others still wait). Questions still in Open after it count again, with `DetailNotTaken` "agent 還沒收下你的答案", the answers, and
`DetailResend` 再送一次. It leaves out an answer whose option the agent has changed since.

- 概要: on top, only when there are some, what must not be missed (`DetailExceptions`): "N 個驗收沒有通過" with 看驗收, and every step that is
  n/a with its reason. Then 目標 (Goal, 16 px) and 進度: one line, "第 11 步，共 17 步" of the top-level steps, with 看完整步驟
  (`DetailStepsToggle`, folded until pressed, and again when another workspace opens). The steps (`ProgressList`) are as written:
  ☑ done, — n/a, ☐ todo, ▶ current (the first step marked doing, else the req's next step) with its note in orange. The current
  one has a 4 px bar and a tint in the state's color and a small state word on the right (進行中, 等你, 暫停, 失敗, …); while an
  agent works and Windows animation effects are on (`SystemParameters.ClientAreaAnimation`), its background pulses (2.4 s,
  opacity 0 -> 12 % -> 0).
- 規格 (native WPF, line comments of feature F, [Line comments](#line-comments-規格)): a review bar under the tab
  strip, then Goal, 待決定 (the Open cards of `Views/DecisionCards.xaml` with the hub's draft, [waiting.md](waiting.md); answerable with an app session in the
  workspace, read-only with the hint otherwise; the group has no
  send button of its own: its answers go with 送出 review. It also shows an entry whose `after:` names
  an entry still in Open, locked: muted, 等「<after>」回答後才能決定, options as text, no answer), Decisions (name,
  decision, why, by), Acceptance (id, level, evidence; the given and numbered steps are commentable lines). Req
  section names stay English in both languages (APP-14), except the Open heading, which reads 待決定 like its chip.
- 驗收: 手動 (cards to judge: [manual-checks.md](manual-checks.md)) above 自動 (auto and agent cases), in req order. Results: 通過 (PASS or PASS+NOTES
  at HEAD), 不通過 with its note, 無法判定, "舊結果 · <short commit>" for a result of another commit, 還沒執行; a
  manual case reads 驗證階段才檢查 before phase verify and 等你檢查 from then on when the developer has not judged it
  at HEAD. A shown result carries "<by> · <relative time>". Before phase verify a hint line says
  manual cases are checked in phase verify. A
  case's note is muted, red only when the result is 不通過.

Markdown (bold, italic, inline code, lists, http/https links that open in the browser; other links, tables, code
blocks and headings as plain text) renders in Goal, Progress step text and note, Decisions (decision, why), the
decision cards (question, options, why) and Acceptance (given, steps), through `md:MarkdownText.Text` on a TextBlock
(`Views/Markdown`, Markdig); UI Automation reads the words without the markdown symbols. Bold also works between punctuation and
a Chinese character (`**重點：**說明`), in the conversation too. The 背景 of a question has tables ([ask.md](ask.md)).

Page states: "正在讀取工作區內容…" before the first read; "無法讀取工作區內容：<message>" above the last content after
a failed read.

When the shown workspace ends, whoever ended it (a terminal, an agent, the app), the right side goes back to nothing
selected with one Snackbar "<title> 已結束"; an abandon confirmed on the page says only 已放棄 <title>. While another page shows,
nothing is said.

Failed agent (`DetailFailure`): the exit code, and 最後的輸出 with the last line of stderr that is not blank, at
most three lines high; it is not called the cause. 顯示更多輸出 opens the kept end (4096 characters) with 複製錯誤輸出. Without
output it reads 沒有留下任何輸出。 A claude that could not start has no strip. A restart that fails too adds its own message.

## 放棄 (abandon)

「放棄」 (`DetailAbandon`) opens a dialog over the content (a DialogHost) and reads what
would be lost: `sforge abandon <id> --json` without --yes in the main checkout (exit 3 with `lostCommits`) and
`git status --porcelain` in the worktree, both through `WorkspaceAbandoner` (Sforge.App.Core/Hub). The dialog shows
放棄「<title>」？, what is deleted, 正在檢查會遺失哪些 commit… while reading, then "會遺失 N 個 commit" with one line
per commit (short sha + subject; scrolls after 6) or "沒有會遺失的 commit：分支上的 commit 都已經在 <base> 裡。",
"另有 N 個檔案的修改還沒 commit，也會遺失。" when git status lists files (the CLI removes the worktree with --force), a
note when the app has a running agent session there (stopped before the delete), an amber warning when a terminal's
agent, or a visiting chat of the app, works or waits there (abandon stays allowed and stops neither), and 原因（選填）. A failed read shows the message with 重試 and keeps
放棄工作區 disabled. Focus starts on 取消; Esc cancels; there is no default button.

放棄工作區 ends the app's claude of the workspace (`IAgentSessions.EndWorkspaceSessionAsync`: Windows refuses to delete
a folder a process runs in), then runs `sforge abandon <id> --yes [--reason <trimmed>] --json` in the main checkout;
a reason makes the CLI archive the task first, an empty one keeps nothing. Meanwhile everything is disabled and Esc
does nothing. A failure keeps the dialog and the reason and shows 無法放棄：<message>。…; success takes the workspace
out of every screen at once (the hub input `WorkspaceEnded`, also after 收尾), reads its repository again,
shows nothing selected and the Snackbar 已放棄 <title>. The app must be on the main checkout: from inside a workshop
folder the CLI refuses abandon, which shows as a read failure.

## Finished workshops (read-only)

「開啟」 of a 已結束 row (`FinishedOpen-<id>`) runs `sforge archive show <id> --json` in the main checkout and shows the
same page read-only: no 內容 / 對話, 開啟資料夾, 開終端機 or 放棄 (the worktree and branch are gone). Instead of the block of [stage.md](stage.md) it has the result banner (`DetailResultBanner`): ok green with ✓ for 已合併 and
已發佈, muted gray with ✕ for 已放棄; line 1 the result (`DetailResult`), the closing time "MM/dd（週）HH:mm"
(`DetailClosed`) and, when abandoned, "原因：…" (`DetailReason`); line 2 "停在 <phase name>" when abandoned
(`DetailStopped`), "開始 MM/dd HH:mm · 歷時 …" (`DetailDuration`) and "已結束，唯讀"; 「開啟 PR #n ↗」 (GitLab: 「開啟 MR !n ↗」, a link without a number: 「開啟 PR/MR ↗」)
(`DetailOpenPr`) only with a PR. The phase bar (`DetailPhaseBar`) is all done when merged or released and stops at the archived req's
phase when abandoned. 概要 has the same parts as a live one: a merged or released one reads "17 步都已完成" or "還有 N 步沒有完成，共 M 步"
(a real archive always keeps at least 17 close, and 16.7 under 16) with no step current; an abandoned one "停在第 N 步，共 M 步", the step
marked 停在這裡 in the unfolded list, and its failed cases on top. 規格 is the archived spec read-only, without the
line comments, the review bar and 送出 review of a live workspace: Open entries left at abandon are read-only
cards (`OpenCard-<name>`, `OpenCardLocked-<name>` "已結束，不能再回答", no options to pick, no submit); a decision with a
source has 「會議紀錄」 (`DecisionSource-<name>`), which opens `<repo>\.sforge\archive\<id>\meetings\<thread>.md` in
its default program. 驗收: results as the archive recorded them (no HEAD comparison: PASS is 通過), by
"<by> · <short commit> · MM/dd HH:mm", and 「開啟證據」 (`CheckEvidenceOpen-<case>`) opening the archived evidence
(resolved against the archive folder) in its default program; an archive without results shows `ChecksArchiveNote`
once ("這個工作區的封存裡沒有驗收結果紀錄：…") and "沒有結果紀錄" per case with only its evidence field; an
abandoned one with results shows `ChecksArchiveNote` "放棄前最後一次驗收的結果；放棄的工作區沒有通過全部驗收。".
Opening a live workspace leaves the read-only mode.

## Line comments (規格)

Feature F (mockup spec-review-v1, layout A). Every Goal, Decision, case Given and case step is a line; hovering or
focusing it shows a + in the gutter; the box adds a draft on Ctrl+Enter (Esc cancels). Comments live in the worktree's
`.sforge/review.json` (not in git): drafts survive a restart and are written without a session (送出 review is then
disabled and `ReviewNoSession` offers 啟動 lead). 送出 review opens a small panel (counts, optional overall comment;
Ctrl+Enter sends); one message goes to the workspace's session: a header with the round, one "[c<n>] <anchor>「<line>」:
<text>" per draft (follow-ups name the comment they answer), the picked Open answers ([waiting.md](waiting.md)), the
overall comment, and the instruction to reply under "## c<n>" in `.sforge/review-replies.md`. After a sent review the
drafts read 已送出 · 等 agent 回覆, the round and the spec at that moment (the snapshot) are saved, the Open answers count
as sent, and a Snackbar offers 看對話; a failed send keeps every draft and shows `ReviewError`.
The watcher treats `review-replies.md` like req.md, so a write by the agent refreshes the tab: each "## c<n>" text is a
reply block under that comment; a reply over 6 lines shows its first 4 with 展開（共 N 行） / 收合 (screen only). 解決 (developer only, sends nothing by itself) folds a thread to one dashed line; replying to it
opens it again as a draft follow-up for the next review. Since the last submit, lines are marked against the snapshot:
新 (green bar), 改 (orange bar, word diff: inserted green, deleted red struck through; Chinese per character), 已刪
(a ghost line, its threads marked 過時, no new comment; after the next submit unresolved outdated threads move to
過時的留言 at the bottom). 只看變更 (n) hides lines without a change or a new reply, with HiddenCount lines; the next
submit clears the marks. Section chips show unresolved threads and changes per section.

All resolved: no draft, no unsent answer, every thread resolved, and at least one the agent was not told about
(`resolvedTold` in review.json; a file without it reads as not told). Without a waiting stop 送出 review is enabled and
`ReviewStatus` reads "留言都已解決，可以送出 review 讓 agent 繼續"; the panel says "N 則留言已解決，沒有新留言" and the message
lists the comment ids and asks the agent to go on, without a reply per comment. At a waiting stop 送出 review stays
disabled, and `ReviewStatus` and its tooltip point to the approve ("留言都已解決，沒問題就按「規格 OK，開始」") or name what
blocks it ("留言都已解決，還有 1 項待決定"). A successful send or approve marks the threads as told, also across a restart;
opening a thread again clears it. A review with drafts or answers does not mention resolved threads.

## Review stops and line questions (規格)

The lead stops for the developer by writing `.sforge/review-stop.json` (`stops`: id, kind `mockup` | `spec-final` |
`spec-mid`, version, ref, round, requestedAt); the app only reads it and appends the developer's answers to
`.sforge/review-stop-answers.json` (`answers`: stopId, state `accepted` | `feedback` | `reviewed` | `approved`,
sketch, round, at). Only the newest stop waits, while no answer names it: the highest mockup
version, and of the spec stops (`spec-final` and `spec-mid` together) the latest requestedAt, at the same time the later
one in the file; an older unanswered stop is superseded. A spec stop only takes answers of its round, and the newest one
stays in the stop row once it is answered. The watcher
treats both files like req.md, and every page that says what waits follows ([workspaces.md](workspaces.md)). The app never edits req.md. An answer the app cannot read (an unknown state, no
stopId) is skipped and the others still count; when an answer is appended and the rewrite would drop anything (a file
that is not JSON, or a skipped answer), the old file is first copied byte for byte to
`review-stop-answers.json.bad-<yyyyMMddHHmmss>` (`-2`, `-3`… within the same second) and a Snackbar says
"回覆檔有讀不懂的內容，原檔已備份成 <name>". Every path that answers a stop does this (接受, 畫圖回饋, 規格 OK, 送出 review
at a stop).

A spec stop shows the stop row (`SpecReviewStop`) above the review bar: orange while it waits, the prompt
(`SpecReviewPrompt`: "規格討論完了，等你定稿（第 N 輪）" or "agent 對 N 項沒把握，先請你看這幾項"), 下一個要確認 (`LowConfidenceNext`) and the
primary button (`SpecApprove`): 「規格 OK，開始」 at spec-final, 「這幾項 OK，繼續」 at spec-mid. It is blocked by one
reason at a time (`SpecApproveBlocked`): drafts or answers not sent ("有 N 則草稿，先送出 review"; 送出 review is then
the primary button), at spec-final an unanswered Open entry ("還有 N 項待決定 ›", `SpecApproveBlockedLink` goes to
it), or answers sent but not yet in Decisions ("等 agent 把回答寫進 Decisions"), then no session. Approve sends
"規格 OK，開始" (or "這幾項 OK，繼續（<names>）") to the session first and records `approved` only after the send;
a send that fails says why beside the button (`SpecApproveError`) until the next try, or in the Snackbar when another workspace is shown by then. The
row turns green (`SpecApproveState` "你已核可規格 · HH:mm"), the state sentence and the badge drop the stop. 送出 review at a
waiting stop records `reviewed` for its round: the row turns gray ("已送出 review（第 N 輪）· 等 agent 回覆") until the
lead writes the next round. The row's second line then says what comes next: "agent 接著跑 spec gate，然後寫測試（target）。"
after the approve of a spec-final stop (none after a spec-mid one), "agent 改完會再停下來，改過的行會標「改」。" after a
review.

Narrow windows: where a text and its buttons do not fit side by side (`TextAndActionsPanel`: the title row, the
stop row), the buttons go below the text and wrap. The content below the tabs (`Scroller`, or the 草圖 tab) keeps at
least 80 px: what stands between the block and the tab strip (the card, or what there is to do) scrolls when it does not
fit, and so does the review bar of 規格 under the tabs, each with a thin bar on its right.
The tab strip (`DetailTabs`) scrolls sideways under the wheel or the Tab key when the four tabs do not fit (zh-TW at 800,
English at 985 and 800 with the badges of two stops), with a thin bar under it only then. The selected tab comes whole into
view when it is selected (by `status-go` too) and when the window gets narrower.

Low confidence: a Decision with `review: needed` (its `review-why` under it) and a case with `review: needed` (its
first line) are marked 要確認 (`LowConfidenceMark-<anchor>`, `LowConfidenceWhy-<anchor>` "為什麼：…") on an orange
tint; ✓ 已確認 after approve. The review bar's chip "要確認 N" (`SectionNav-LowConfidence`) and 下一個要確認 step
through them; 只看要確認（N） (`LowConfidenceOnlyToggle`, on by default at a spec-mid stop) shows only those lines
(a case with all its lines).

Review bar layout: always two rows, 64 px together, whatever the counts and texts are. Row 1: 要確認 N and the section
chips (`SpecSectionChips`), all whole at the default window size; in a narrower window the chips
scroll sideways under the mouse wheel, with a thin scroll bar under them only then. Row 2: the toggles, the status (cut
with … when there is no room), "N 則留言 · N 個回答" and 送出 review. Every jump of the tab (到規格, 下一個要確認,
要確認 N, `OpenCardSource-<slug>`, `ThreadDecisionOpenLink-<slug>`, `SpecApproveBlockedLink`, `ThreadDecisionDoneLink`) puts its target's top 24 px below the top of the scrolled area, even when it was already in
view; the page keeps 80 px of room at the bottom so the last item can rise above the Snackbar.

Line questions: an Open entry with `comment: c<n>` also shows as a decision card in that thread
(`ThreadDecision-<slug>`, chip 待決定 / 已選，待送出 / 已送出, "也在 待決定 ›"); a pick there is the pick of its card
in 待決定 (one hub draft) and goes with 送出 review. Its card in 待決定 names the source ("來自留言 c<n> ·
<line> ›", `OpenCardSource-<slug>`, to the thread). While a card of the thread is unanswered, 解決 is disabled with
"還有待決定沒有回答，先回答再解決". Once the agent writes a Decision with `comment: c<n>` the thread shows the receipt
"✓ 已決定：<answer>，寫進 Decisions <name> ›" (`ThreadDecisionDone-<name>`, link to the Decision line).

## Entry points
- `WorkspaceOpen-<id>` on a row of the workspace list.
- `FinishedOpen-<id>` on a row of 已結束 (read-only).

## AutomationIds

| AutomationId | What it is |
|---|---|
| `DetailHeader` | The header at the top of the page |
| `DetailTopArea` | What stands between the block and the tab strip; it scrolls only in a window too small for it |
| `DetailTitle`, `DetailRepo`, `DetailId`, `DetailType`, `DetailBranch` | Header texts; the repository in a group only |
| `DetailShowContent`, `DetailShowChat` | 內容, 對話: the one that shows is filled |
| `DetailOpenFolder`, `DetailOpenTerminal`, `DetailAbandon` | The header buttons |
| `DetailAbandonDialog`, `DetailAbandonTitle` | The abandon dialog (Name = its title) and its title |
| `DetailAbandonReading`, `DetailAbandonNoCommits`, `DetailAbandonCommitCount`, `DetailAbandonCommits`, `DetailAbandonCommit-<n>` | What would be lost (`<n>` from 1, Name = sha + subject) |
| `DetailAbandonUncommitted`, `DetailAbandonAgentNote`, `DetailAbandonTerminalWarning` | The uncommitted line, the app-agent note, the terminal-agent warning |
| `DetailAbandonReason`, `DetailAbandonReasonHelp`, `DetailAbandonReadError`, `DetailAbandonError`, `DetailAbandonBusy` | Reason box and help, read failure, abandon failure, progress line |
| `DetailAbandonCancel`, `DetailAbandonRetry`, `DetailAbandonConfirm` | 取消, 重試 (after a failed read only), 放棄工作區 |
| `DetailPhaseBar`, `DetailPhase-<phase>` | Finished only: the bar (Name = the phase in the interface language; control type Custom) and each segment's label; `<phase>` is spec, target, … as in the req |
| `DetailTabs` | The tab strip; a tab outside its rectangle is scrolled out (its IsOffscreen stays false) |
| `DetailTab-Summary`, `DetailTab-Spec`, `DetailTab-Checks`, `DetailTab-Sketch` | Tab RadioButtons; the selected one: UIA SelectionItemPattern.IsSelected (only the selected tab's content ids are in the tree) |
| `DetailBadge-Spec`, `DetailBadge-SpecReview`, `DetailBadge-ChecksWaiting`, `DetailBadge-ChecksFailed`, `DetailBadge-Sketch` | Tab badges (only when shown); the 草圖 tab and its ids are in [sketch.md](sketch.md) |
| `DetailChecksCountText` | "3/8" beside 驗收 |
| `DetailLoading`, `DetailError`, `DetailGone` | Page state lines |
| `status-…`, `agent-…` | The state, the phases and the agents: [stage.md](stage.md) |
| `DetailLastLineButton`, `DetailBannerDetailText` | The last sentence; what the app knows of the PR |
| `DetailDismiss`, `DetailRestart`, `DetailClose` | 不用處理, 重新啟動 agent, 收尾 |
| `DetailPausedText`, `DetailPausedToggle`, `DetailPausedReply`, `DetailPausedSend`, `DetailPausedError` | The stopped strip |
| `DetailSentCount`, `DetailNotTaken`, `DetailResend`, `DetailResendError` | Sent answers |
| `DetailWaitCard…`, `DetailWaitLine…`, `DetailQuestion…`, `DetailPermission…`, `DetailOpenCard…` | What waits: [wait-card.md](wait-card.md) |
| `DetailFailure`, `DetailFailureExitCode`, `DetailFailureLastLine`, `DetailFailureNoOutput`, `DetailFailureOutputToggle`, `DetailFailureOutput`, `DetailFailureOutputCopy` | What a failed agent left |
| `DetailExceptions`, `DetailException-Checks`, `DetailExceptionChecksButton`, `DetailException-Step-<id>` | What must not be missed: the failed cases with 看驗收, a step that is n/a |
| `SummaryGoal`, `DetailProgressText`, `DetailStepsToggle` | Goal; the line of progress; 看完整步驟 / 收起步驟 |
| `ProgressList` | The steps, only while unfolded |
| `ProgressLine-<id>`, `ProgressMark-<id>`, `ProgressNote-<id>` | A Progress line (Name = step text), its mark and note |
| `SpecGoal`, `SpecOpenGroup` | 規格: goal, and the Open group; its cards' ids (`InboxCard-<ws>-<slug>`, `InboxCardQuestion-…`, `InboxCardOption-…-<n>` from 0, `InboxCardHint-…`, `InboxCardLocked-…`, …: [waiting.md](waiting.md)) |
| `Decision-<name>`, `Case-<id>`, `CaseGiven-<id>`, `CaseStep-<id>-<n>` | 規格: the commentable lines (Goal is `Goal`); `LineText-<anchor>`, `LineWhy-<anchor>` their texts |
| `SpecReviewBar`, `SpecSectionChips`, `SectionNav-<Goal\|Open\|Decisions\|Acceptance>`, `SpecSection_Open` | 規格: the two-row review bar, the chip strip of its first row, its section chips, the 待決定 heading |
| `ChangesOnlyToggle`, `ReviewStatus`, `ReviewDraftCount`, `ReviewSubmit`, `SpecTabDraftCount` | 只看變更 (n), status text, "N 則留言 · N 個回答", 送出 review, the "N 草稿" tab badge (its Name: "N 草稿：N 則留言 · N 個回答") |
| `ReviewSubmitPanel`, `ReviewOverallComment`, `ReviewSubmitConfirm`, `ReviewSubmitCancel` | The submit panel |
| `ReviewConfirm`, `ReviewConfirmSend`, `ReviewConfirmCancel` | The confirmation beside a terminal's agent or a visiting chat |
| `ReviewError`, `ReviewRetry`, `ReviewNoSession`, `ReviewStartSession` | Send failed + 重試; no session + 啟動 lead (shows its conversation) |
| `CommentAdd-<anchor>`, `CommentBox-<anchor>`, `CommentBoxAdd-<anchor>`, `CommentBoxCancel-<anchor>` | The + of a line and its comment box |
| `Thread-<c>`, `CommentText-<c>`, `CommentState-<c>`, `CommentEdit-<c>`, `CommentDelete-<c>`, `CommentEditBox-<c>`, `CommentEditSave-<c>`, `CommentEditCancel-<c>` | A thread and its root comment (`<c>` = c1, c2, … of review.json) |
| `ThreadReplyText-<c>`, `ThreadReplyText-<c>-<n>` | The agent's replies to a comment, one block each (n from 2) |
| `ThreadReplyToggle-<c>`, `ThreadReplyToggle-<c>-<n>` | 展開（共 N 行） / 收合 under a reply over 6 lines |
| `ThreadReply-<c>`, `ThreadResolve-<c>`, `ThreadReopen-<c>`, `ThreadExpand-<c>`, `ThreadReplyBox-<c>`, `ThreadReplyAdd-<c>`, `ThreadReplyCancel-<c>` | Thread actions; a resolved thread is one `ThreadExpand-<c>` line |
| `FollowupText-<c>-<n>`, `FollowupDelete-<c>-<n>`, `CommentOutdated-<c>` | A follow-up draft of root `<c>`; the 過時 mark |
| `ChangeMark-<anchor>`, `ChangeDiff-<anchor>`, `HiddenCount-<Goal\|Decisions\|Acceptance>` | 新／改／已刪 (right end of the row), the word diff, what 只看變更 hides |
| `SpecReviewStop`, `SpecReviewPrompt`, `SpecApprove`, `SpecApproveBlocked`, `SpecApproveBlockedLink`, `SpecApproveState`, `SpecApproveError` | The stop row of a spec stop: prompt, approve, its blocked reason (text or the 還有 N 項待決定 › link), the state after an answer, why an approve was not sent |
| `LowConfidenceMark-<anchor>`, `LowConfidenceWhy-<anchor>`, `LowConfidenceNext`, `SectionNav-LowConfidence`, `LowConfidenceOnlyToggle` | 要確認 / ✓ 已確認, 為什麼：…, 下一個要確認, the "要確認 N" chip, 只看要確認（N） |
| `ThreadDecision-<slug>`, `ThreadDecisionState-<slug>`, `ThreadDecisionOption-<slug>-<n>`, `ThreadDecisionOpenLink-<slug>` | An Open entry's card inside its thread (n from 0) and its 也在 待決定 › link |
| `ThreadDecisionDone-<name>`, `ThreadDecisionDoneLink-<name>`, `OpenCardSource-<slug>` | The receipt in the thread and its link to the Decision; the source link on the card in 待決定 |
| `ChecksManualTitle`, `ChecksAutoTitle`, `ChecksHint` | 驗收 section titles (hidden when the group has no case) and hint |
| `Check-<id>`, `CheckResult-<id>`, `CheckBy-<id>`, `CheckNote-<id>`, `CheckEvidence-<id>` | 驗收: a case; the rest of a manual one: [manual-checks.md](manual-checks.md) |
| `DetailResultBanner`, `DetailResult`, `DetailClosed`, `DetailReason`, `DetailStopped`, `DetailDuration`, `DetailOpenPr` | Finished only: the result banner and its parts |
| `OpenCard-<name>`, `OpenCardLocked-<name>` | Finished only: a read-only Open card in `SpecOpenGroup` and its "已結束，不能再回答" |
| `DecisionSource-<name>`, `CheckEvidenceOpen-<case>`, `ChecksArchiveNote` | Finished only: open the archived meeting record or evidence; the note of an archive without results |

## Fixture repository

Build it as [workspaces.md](workspaces.md) says, with three workspaces S, I, V. `sforge start` leaves Progress empty
outside a plugin: run `& $cli progress init --plugin <the sforge plugin folder>` inside each workspace. Write the
Goal, Decisions, Open and Acceptance sections of I's and V's `.sforge/req.md` as test data (the req format of the
forge skill), then inside I: `progress set 1.1`..`1.5 done`, `progress set 2 doing --note "<reason>"`,
`phase set implement`, `state set waiting`; inside V: `phase set verify`, and
`verify record <auto case> PASS --by developer --evidence x` (the manual case stays without a result).

## Cases

### detail.entry / detail.default-tab / detail.header / detail.header-actions / detail.gone / detail.read-states / detail.tab-badges / detail.locale / detail.one-header-id  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspaceDetailViewModelTests, WorkspaceGoneTests, StagePlaceTests).

### summary.now-card / summary.goal-numbers / summary.progress / spec-tab.content / verify-tab.content  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SummaryTests, SpecTabTests, VerifyTabTests).
  summary.now-card tests the order of the rules, summary.goal-numbers the goal and the count beside 驗收.

### banner.states / progress.short / progress.pulse / theme.running-color  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (BannerTests, SummaryTests, RunningColorTests).

### last-line.extract / last-line.banner / last-line.open-chat / detail.last-line-opens  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (LastLineTests, BannerTests, DetailAgentCardsTests, VisitingChatDetailTests).

### detail-progress.one-line / detail-progress.exceptions / detail-progress.stall / detail-progress.checks-count  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (DetailProgressTests).

### verify-tab.passed-note-muted / spec-tab.open-answerable / spec-tab.open-read-only / spec-tab.open-locked / spec-tab.open-unformatted / markdown.subset / markdown.link-opens  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (VerifyTabViewTests, SpecTabOpenTests, MarkdownTests).

### markdown.sections  [agent]
- Preconditions: a fixture workspace whose req Goal, Decisions, Open (question, option, why), Acceptance (given,
  steps), a Progress note (`progress set <id> doing --note`) and a step text hold **bold**, `code`, a list and a link;
  the app entered.
- Steps:
  1. 概要 (`DetailStepsToggle` pressed) and 規格 -> each text renders bold, code, list and link; `sforge ui tree` of `SpecGoal`, an
     `InboxCardQuestion-*`, `ProgressNote-<id>` and `ProgressLine-*` holds the words without ** or backticks.
- Evidence: screenshots and trees per step.

### detail.app-agent / now-card.failed  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AppAgentStateTests). Live: agent-state.live-working and
  agent-state.live-failure in [workspaces.md](workspaces.md).

### detail.banner-actions  [auto]
- 收尾 of a merged workspace; 看原因 (`status-go`), 重新啟動 agent (`DetailRestart`) and 不用處理 (`DetailDismiss`) of a failed agent:
  `dotnet test -c Release --filter "AC=detail.banner-actions"` (OneListActionsTests). 收尾 live:
  overview-one-list.live-single ([waiting.md](waiting.md)).

### now-card.app-session  [auto]
- With a session the app started: a waiting permission comes before every other rule and shows as the card; a working agent
  waits for nothing, a terminal's too. Evidence:
  `dotnet test -c Release --filter "AC=now-card.app-session"` (NowCardAppSessionTests).

### detail.open  [agent]
- Preconditions: the fixture; the app launched with `--repo <fixture> --sforge <0.3.0 or later> --locale zh-TW`
  and a new `--data-dir`; `CheckEnter` clicked; the list shows S, I, V.
- Steps:
  1. Click `WorkspaceOpen-<I>` -> `DetailTitle`, `status-text` 需要你, `DetailId`, `DetailBranch`, `DetailType` feat;
     實作 is the current one of `status-phase`; 概要 selected (`SummaryGoal` exists).
  2. `status-sentence` is the terminal waiting text; `DetailProgressText`,
     `DetailChecksCountText` and, after `DetailStepsToggle`, the `ProgressLine-*` marks and note match `sforge req show --json` and
     `sforge verify list --json` run in I; screenshot.
  3. Click `DetailTab-Spec` -> 規格: `SpecGoal`, the `InboxCard-<I>-*` in `SpecOpenGroup`, the `Decision-*`, the `Case-*`; screenshot.
  4. `WorkspaceOpen-<V>` -> 驗收 selected; the manual `CheckResult-*` 等你檢查 is above the auto one 通過; screenshot.
  5. `WorkspaceOpen-<S>` -> 規格 selected.
- Evidence: tree.txt per step, the JSON of both commands, screenshots.

### banner.question-no-open-count  [auto]
- Evidence: `dotnet test -c Release --filter "AC=banner.question-no-open-count"` (BannerQuestionTests).

### detail.banner-ui  [agent]
- Preconditions: a fixture workshop with 2 Open entries (phase implement, a doing step) and no app session; the app launched as in
  detail.open. The app follows the Windows theme: capture the theme Windows has; the light colors are covered by
  theme.running-color.
- Steps:
  1. Open the workshop -> `status-text` 需要你 with "有 2 項等你決定", `status-go` 前往回答; no `DetailWaitCard`.
  2. Select 規格, then 驗收 -> `status-text` stays.
  3. 概要, click `status-go` -> 規格 is selected (`SpecGoal`).
  4. Delete the Open entries from the req -> within 3 s `status-text` 閒置.
  5. Screenshot waiting and idle.
- Evidence: tree.txt per step, screenshots.

### detail.running-row  [agent]
- Preconditions: a fixture workshop with a doing step and a terminal agent at work (`$env:CLAUDE_CODE_SESSION_ID`
  set to a fixture name, `state set running` inside it); Windows animation effects on.
- Steps:
  1. Open it -> `status-text` 進行中.
  2. 概要, `DetailStepsToggle`: the current `ProgressLine-<id>` has a 4 px blue bar, a tint and 進行中; two screenshots 1.2 s apart differ
     in that row's background (the pulse).
  3. `WorkspaceState-<id>` in the list reads 執行中.
- Evidence: tree.txt, the screenshots, the sampled pixel series.

### detail.live  [agent]
- Preconditions: the app of detail.open on I's 概要 with the steps unfolded (`DetailStepsToggle`); keep `$env:CLAUDE_CODE_SESSION_ID` set to a fixture name; do not
  click in the app during steps 1-3.
- Steps:
  1. `progress set 2 done`, `progress set 3 doing --note "測試卡住"` inside I -> within 3 s `ProgressMark-3` ▶ with
     `ProgressNote-3` "測試卡住", `ProgressMark-2` ☑ (`sforge ui wait ... --timeout 3`).
  2. `state set idle` inside I -> within 3 s `status-text` 需要你 and `status-sentence` "有 1 項等你決定" (open questions win over the agent state).
  3. `abandon <I> --yes --reason verify` in the fixture -> within 3 s `WorkspacesNoneSelected` shows, the list has no
     `WorkspaceRow-<I>`, and the Snackbar says "<title> 已結束" once.
- Evidence: tree.txt and a screenshot per step.

### subagent.stream-events / subagent.transcript / subagent.app-banner / subagent.several / subagent.terminal-banner / subagent.other-screens  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ClaudeSessionSubagentTests, ClaudeSubagentsTests,
  SubagentBannerTests, SubagentScreensTests).
- Where the subagents come from: an app session's stream-json `system/background_tasks_changed` (the whole list;
  `task_started` / `task_notification` keep it; task_type local_agent only, owned_by_subagent ignored; waits: below); a session the
  app did not start: its transcript under `<claude config dir>\projects\*\<id>.jsonl`, an async_launched Agent result
  until a task-notification with its tool-use id, read every 5 s and after each list (TerminalSubagentSource); one
  whose `<id>\subagents\agent-<agentId>.jsonl` has not changed for 15 minutes no longer counts. Every screen counts
  them as 執行中 (list row, the close-app count); the message box stays as when idle (no 停止).

### subagent.first-read-memory  [auto] / subagent.first-read-real  [agent]
- Evidence: `dotnet test -c Release --filter "AC=subagent.first-read-memory"` (ClaudeSubagentsTests).
- first-read-real: a throwaway console project that references Sforge.App.Core calls `ClaudeSubagents.Running(<session id>)`
  once per process, between two `GC.GetTotalAllocatedBytes(true)` -> at most 25 MB for a transcript of 43 MB. The buffer
  grows to the longest line, so that line sets the number.

### background-wait.subagent-waits / .subagent-stopped / .old-claude / .lead-waits / .lead-command-row / .resumed-agent / .all-screens / .no-stop-notice  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (BackgroundWaitTests, BackgroundWaitScreensTests;
  ClaudeSessionWaitTests has more orders of the lines).
- A subagent that starts a command with run_in_background ends its turn (claude sends its task_notification "completed") and
  is woken when the command ends. Meanwhile `background_tasks_changed` names it in `waiting_task_ids`, also in the few ms in
  which `tasks` is already empty; for a claude without that field a listed command's `parent_task_id` tells. It stays a
  running subagent, without an end in its Agent row, until it is in neither. One stopped while it waits gets no second
  notification: 失敗.
- The lead's own background commands (task_type local_bash without a parent, also the Monitor tool's) count as 執行中 for as
  long as they run, a server that never ends too. One that ended counts until claude's next init or result line.
- An answer that the lead did not take before its turn ended waits again, also while its own command runs.

### background-wait.live-app  [agent]
- Preconditions: as subagent.live-app, with `--allowedTools Bash,Agent` in the claude-args and a DevTools port.
- Steps:
  1. Ask for one background Agent that runs `sleep 15` with run_in_background, ends its turn at once, and on the notification
     runs `sleep 4` and replies; the lead ends its turn -> until the subagent's real end the list row is 執行中 and
     `status-text` 進行中, the Agent row says no end, the typing line names the subagent and the command, and `status-sentence` reads
     "<name> 在等背景指令".
  2. Ask the lead to run `sleep 15` with run_in_background and to end its turn -> 進行中 with "背景指令 <description> 執行中",
     the typing line "agent 在等背景指令：<description>"; after the lead's follow-up turn 停下來了.
- A MutationObserver on the page sees states that samples miss. Known: 閒置 for some 10 ms between a subagent's real end and
  the lead's next turn.
- Evidence: the page's changes, the native values and window captures during both waits.

### subagent.live-app  [agent]
- Preconditions: a fixture workshop in the probe repository, the app on it with haiku claude-args.
- Steps:
  1. In its chat ask for one background Agent (description "Wait a minute") that waits about 75 s, and to end the turn
     -> after the turn ends: `status-text` 進行中, `status-sentence` "<name> 正在做 Wait a minute", `DetailLastLineButton` the
     lead's sentence; the list row under `WorkspaceGroup-running`; in 對話 the message box enabled and no `chat-stop`.
  2. Wait for the subagent and claude's follow-up turn -> 停下來了 everywhere.
- Evidence: tree dumps and window captures at both moments.

### subagent.live-terminal  [agent]
- Preconditions: the app of subagent.live-app; `scripts/terminal-claude.ps1` (haiku) in the workshop's worktree.
- Steps:
  1. Ask the terminal claude for one background Agent that waits about 80 s, ending its turn -> while `sforge list`
     says idle, within ~5 s `status-text` 進行中 with the subagent's name in `status-sentence`; the row's tooltip says 終端機.
  2. After it ends -> no longer 執行中 for it within ~10 s.
- Evidence: tree dumps, window captures, `sforge list --json` while running.

### detail.buttons  [agent]
- Preconditions: the app of detail.open on V's detail.
- Steps:
  1. Click `DetailOpenFolder` -> within 5 s a new Shell window (`(New-Object -ComObject Shell.Application).Windows()`)
     has V's worktree as its LocationURL; close only that window (its `Quit()`).
  2. Click `DetailOpenTerminal` -> within 5 s a new WindowsTerminal (or powershell) process whose folder is V's
     worktree; stop only the processes the click created, by id (compare the process list before and after).
- Evidence: the before/after lists, screenshots.

### spec-review.lines / spec-review.diff / spec-review.store / spec-review.replies / spec-review.draft / spec-review.submit / spec-review.thread / spec-review.changes  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SpecLinesTests, SpecDiffTests, ReviewStoreTests, ReviewRepliesTests, RepliesWatchTests, SpecReviewTests).

### spec-review.final-stop / spec-review.low-confidence / spec-review.approve-blocked / spec-review.approve / spec-review.mid-stop / spec-review.submit-round / line-decision.card / line-decision.sync-send / line-decision.resolve-blocked / line-decision.done / mockup-review.banner-order  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SpecReviewStopTests, LineDecisionTests,
  MockupReviewTests, ReviewStopsTests, ReviewStopStoreTests, ReviewStopWatchTests).

### spec-review.answered-hint  [auto]
- Evidence: `dotnet test -c Release --filter "AC=spec-review.answered-hint"` (SupersededStopTests, StopDetailTests).

### spec-review.all-resolved-send / spec-review.all-resolved-approve / spec-review.all-resolved-limits / spec-review.normal-submit-kept / spec-review.resolved-told-file  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SpecReviewAllResolvedTests, ReviewStoreTests).

### spec-review.all-resolved-app  [agent]
- Preconditions: as spec-review.app, with c1 sent and answered in review-replies.md, and no review-stop.json.
- Steps:
  1. `ThreadResolve-c1` -> `ReviewSubmit` enabled, nothing sent; `ReviewSubmit`, `ReviewSubmitConfirm` -> the chat shows
     the message with c1, `ReviewSubmit` disabled, also after a restart with a session.
  2. A new comment, sent and answered; write a spec-final stop; resolve it -> `ReviewSubmit` disabled, `ReviewStatus`
     points to 規格 OK，開始, `SpecApprove` enabled.
- Evidence: trees, screenshots, review.json copies.
- Gotcha: tell the agent to use no tools, or it writes its own replies and stops. `sforge ui close` during a turn can
  leave that session's claude running in the worktree: stop it by its process id.

### spec-review.answers-backup  [auto]
- Evidence: `dotnet test -c Release --filter "AC=spec-review.answers-backup"` (ReviewStopAnswersBackupTests); the
  Snackbar text in ReviewStopNoticeTests.

### spec-review.layout  [agent]
- Preconditions: the default window size; a workspace (in the probe repository) whose req
  has a spec-final stop in `.sforge/review-stop.json`, an Open entry with `comment: c1`, a Decision and a case with
  `review: needed`, and `.sforge/review.json` with a sent c1 answered in `review-replies.md` (the files under the
  task's `.sforge/scratch/verifier-notes/probe-workspace-files/` work, with the req's front matter of the new workspace).
- Steps:
  1. 規格 -> `SpecReviewBar` has two rows, the first with all four `SectionNav-*` chips whole (the right edge of
     `SectionNav-Acceptance` inside `SpecSectionChips`) and no scroll bar; pick an answer -> `ReviewDraftCount` appears,
     the bar keeps its height (read bounding rectangles with UI Automation; `sforge ui` has none), `SpecSection_Goal`
     does not move; the chips stay whole with a draft comment too.
     Window about 940 px wide: the chips scroll under the wheel, the thin scroll bar shows, the height is the same.
  2. `LowConfidenceNext` (twice), `OpenCardSource-bulk-flash`, `ThreadDecisionOpenLink-bulk-flash` -> each target's top
     is 24 px below the top of `Scroller`; a thread's first message is whole.
  3. Window 985 and 800 px wide (800 high), zh-TW and en -> `SpecReviewPrompt`, `LowConfidenceNext`, the
     blocked reason and `SpecApprove` lie whole inside `SpecReviewStop`; `Scroller` is at least 80 px high with the first
     lines of the spec in it; the wheel over the review bar scrolls to 送出 review. Other states: rewrite review-stop.json,
     review-stop-answers.json and the req while the app runs; review.json (a draft) only before the launch. Layout tests
     of every state: NarrowDetailLayoutTests.
  4. Light and dark theme (the Windows setting) -> chips and marks are readable.
- Evidence: rectangles before and after, screenshots.

### spec-review.reply-fold / spec-review.tab-count-name  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SpecReviewDisplayTests).

### spec-review.reply-fold-app / spec-review.tab-count-name-app  [agent]
- Preconditions: a workspace worktree (this one works) whose `.sforge/review.json` has a sent c1 and whose
  `.sforge/review-replies.md` has a 30-line "## c1"; for the badge, one draft comment instead.
- Steps:
  1. 規格 -> `ThreadReplyText-c1` holds 4 lines, `ThreadReplyToggle-c1` 展開（共 30 行）; click -> 30 lines, 收合;
     click -> 4 lines.
  2. With one draft -> `SpecTabDraftCount` Name 「1 草稿：1 則留言」, the badge on screen 「1 草稿」.
- Evidence: trees and window captures in `.sforge/evidence/<case id>/`.

### spec-review.app  [agent]
- Preconditions: a throwaway repository (not a worktree of this repo) with a workspace in phase spec whose req has
  Decisions, a case and an Open entry; the app entered; an app session started from its conversation (a cheap model).
- Steps:
  1. 規格: hover a Decision line, `CommentAdd-Decision-<slug>`, type, Ctrl+Enter -> draft c1 under the line,
     `ReviewDraftCount` and `SpecTabDraftCount` count it; review.json holds it.
  2. Pick an Open option, `ReviewSubmit`, `ReviewOverallComment`, `ReviewSubmitConfirm` -> `DetailShowChat` shows the
     message; `CommentState-c1` reads 已送出 · 等 agent 回覆.
  3. Write review-replies.md ("## c1", twice) and change that Decision in req.md -> `ThreadReplyText-c1` and
     `-c1-2`, `ChangeMark-Decision-<slug>` 改 with `ChangeDiff`; `ChangesOnlyToggle` hides unchanged lines.
  4. `ThreadResolve-c1` -> one `ThreadExpand-c1` line, nothing sent; expand, `ThreadReply-c1`, Ctrl+Enter -> reopened,
     draft c2 with replyTo c1.
  5. The Open cards on 規格 have no send button of their own.
- Evidence: screenshots and trees per step; review.json copies.
- Gotcha: a real agent in 自動 mode may write its own replies and change the req before you do; keep its file as
  evidence and write yours after it.

### delete-sync.page-leaves / delete-sync.panel-kept / delete-sync.chat-ended-label  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (EndedWorkspaceScreensTests).

### delete-sync.page-leaves-live  [agent]
- Preconditions: a fixture repository; the page of C open, and a chat linked to C (it can be seeded, see delete-sync.live in [waiting.md](waiting.md)).
- Steps:
  1. `sforge abandon <C> --yes` in a terminal -> within 3 s `WorkspacesNoneSelected` and the Snackbar "<title> 已結束".
  2. `NavChat` -> the chat is there; its chip reads 已結束 and is disabled; in the page `chat-workspace` is disabled and
     `chat-workspace-go` is not visible. A chat of a listed workspace has both enabled again.
- Evidence: UI trees, the page's DOM, screenshots.

### cli.abandon / abandon.preview / abandon.run / agent-sessions.end-workspace / detail.abandon-button / detail.abandon-dialog / detail.abandon-confirm  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SforgeCliAbandonTests, WorkspaceAbandonerTests,
  AgentSessionsEndWorkspaceTests, WorkspaceAbandonDialogTests).

### stopped-card.expanded-blocks / stopped-card.folded-table  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (StoppedCardTableTests).

### stopped-card.live  [agent]
- Preconditions: a fixture repository (`scripts/waiting-fixture.ps1 -Empty`) and, before the launch, `scripts/stopped-agent.ps1` with a
  text that has a heading, a table, a code block and a table at its end. It needs no claude.
- Steps:
  1. Open the workspace -> `DetailPausedText` has the last 3 lines, without `|` and without the rule.
  2. `DetailPausedToggle` -> tables with borders, bold headings, code on its background; nothing cut off, and it scrolls.
  3. `DetailPausedToggle` again -> the same 3 lines; open once more -> it starts at the top; Shift+Tab from the toggle stops at the text, and PageDown scrolls it.
- Evidence: UI trees, screenshots.

### summary-marks.last-line / summary-marks.first-line / summary-marks.folded-code  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SummaryMarksTests, LastLineTableTests). A table row in any one-line
  summary is its cells, "a · b"; a folded card that starts inside a code block shows the code as written and the text below it formatted.

### summary-marks.live  [agent]
- Preconditions: as stopped-card.live, with two workspaces (`sforge start` in the fixture repository makes the second) and
  `scripts/stopped-agent.ps1` run for each: one text ends in a table with the last row `| CLI 入口 | 1 |` right below its introduction,
  the other in a code block, a line with bold and a link, and a last line.
- Steps:
  1. The list -> `WorkspaceReason-<table>` ends in "CLI 入口 · 1".
  2. Open it -> `status-text` and the name of `agent-lead` have no `|` and no rule.
  3. Open the other -> `DetailPausedText` has bold and a link, no `**`, no `](` and no backticks; `DetailPausedToggle` twice -> the same text.
- Evidence: UI trees, screenshots.

### detail.abandon-live  [agent]
- Preconditions: a fixture repository (workspaces.md) with workspace A that has one commit and one uncommitted file,
  and workspace B in which `sforge state set running` was run; the app launched with `--repo` on the fixture's main
  checkout and a new data folder.
- Steps:
  1. Open A, `DetailAbandon` -> `DetailAbandonCommitCount` "會遺失 1 個 commit", `DetailAbandonCommit-1` the commit,
     `DetailAbandonUncommitted`, no `DetailAbandonTerminalWarning`; the focused element is `DetailAbandonCancel`; Esc
     closes the dialog and A stays.
  2. `DetailAbandon` again, a reason in `DetailAbandonReason`, `DetailAbandonConfirm` -> within 10 s the list without A, `WorkspacesNoneSelected`
     and the Snackbar 已放棄 <title>; A's worktree folder and branch are gone and `.sforge/archive/<A>` exists.
  3. Open B, `DetailAbandon` -> `DetailAbandonTerminalWarning` with the working text, `DetailAbandonConfirm` enabled;
     `DetailAbandonCancel` closes it and B stays.
- Evidence: UI trees, the focused element, screenshots, `git branch` and the folder listing before and after.

### detail.abandon-live-app-agent  [agent]
- Preconditions: the probe repository with a throwaway workspace whose app session answered a message, launched as
  agent-state.live-working says ([workspaces.md](workspaces.md)).
- Steps:
  1. `DetailAbandon` -> `DetailAbandonAgentNote` shows.
  2. `DetailAbandonConfirm` with no reason -> no `DetailAbandonError`, the Snackbar, the worktree folder and branch
     gone, no archive, and no process left whose command line holds the worktree or the session id.
- Evidence: UI trees, screenshots, the process lists before and after.

### finished.detail / finished.checks  [auto]
`FinishedDetailTests`: `dotnet test -c Release --filter "AC=finished.detail|AC=finished.checks"`. Driven live by
finished.live ([workspaces.md](workspaces.md)).

### detail.finished-mr-link  [auto]
- Evidence: `dotnet test -c Release --filter "AC=detail.finished-mr-link"` (DetailFinishedTests, WorkspacesFinishedTests).

### detail-finished.same-parts  [auto]
- Evidence: `dotnet test -c Release --filter "AC=detail-finished.same-parts"` (DetailFinishedTests).

## States
default: header, tabs, content / loading: "正在讀取工作區內容…" / error: the error line above the last content /
gone: the gone line, buttons disabled / disabled: the header buttons when gone; 放棄工作區 while reading, after a
failed read and while abandoning

## Gotchas
- A page shown in place of another under the same rail item needs the shell to reset the rail item's automation
  children (MainWindow does it after each page change); a stale tree there is a regression, not a tool problem.
- The lists of the page are `VisualItemsControl`s so UIA sees the current elements after each hub change; a plain
  ItemsControl here loses ids after a refresh.
- In two first launches the verifier and the implementer saw the tab or page change with no click of theirs and
  could not reproduce it; a background watcher of the selected tab (`watch-page-log.txt` in the evidence of
  9faa296) showed every later change matched an action. Note it if it shows again.
- The Snackbar's text has no AutomationId of its own (`sforge ui wait MainSnackbar` reads an empty string): find it by
  its text in the UIA tree, polling right after the click (it shows about 2 s after 放棄工作區 and leaves after about
  8 s).
- `window.ps1 -Action capture` (PrintWindow) leaves the DialogHost dialog out of the image: bring the window to the
  front and use `sforge ui screenshot`.
