# Workspace detail (screen D)

The 開啟 button of a workspace row (`WorkspaceOpen-<id>`) shows that workspace's detail page in the main area; the
工作區 rail item stays selected. 「‹ 工作區」 (`DetailBack`) goes back to the list, and so does a mouse click on the
already selected 工作區 rail item. Every opening picks the first tab by phase: spec opens 規格, verify opens 驗收,
every other phase opens 概要; a hub change keeps the tab the developer chose. Opening asks the hub's details source
for a fresh read (`IWorkspaceDetailSource.RefreshDetailAsync`); everything on the page comes from the hub: the
workspace's row of `sforge list` and its details (`sforge req show --json`, `sforge verify list --json`).

Header (fixed, above every tab): the title, 「開啟資料夾」 (File Explorer on the
worktree), 「開終端機」 (Windows Terminal, or PowerShell when wt is missing, in the worktree, no command) and the red-outlined
「放棄」 (below), the id, the branch, a type chip, the status banner (below), and the six labelled segments spec..pr
(a phase outside the six fills none; the current one in the banner's state color). Tab badges:
規格 "N 待決定" (Open entries that can be answered now) and "定稿" / "確認 N" (a spec stop that waits, `DetailBadge-SpecReview`), 驗收 "N 等你檢查" (manual cases that the developer has not judged at HEAD, from phase verify on) and
"N 不通過" (cases whose latest result at HEAD is FAIL).

Status banner (`DetailBanner`, once the details are read; replaces the old state dot and 現在 card): a 5 px bar, a
tint and a glyph in the state's color: 執行中 blue ▶, 等你 orange !, 停下來了 gray … on white, 閒置 gray ‖, 已完成 green ✓, 失敗 red ✕. Line 1:
the state word and the message; line 2: phase · "<id> <text>" of the current step (trimmed, absent when every step is
done) · the update time (failed, terminal waiting or working, finished, idle). At most one of these buttons on the right
(`DetailBannerAction`), beside it those of a failed or a merged workspace; a mouse click anywhere on the banner but the output of a failed agent runs it, the keyboard uses the button. The first rule
that applies: a prompt of the app's agent -> 等你 "agent 等你允許：<tool>" (a question: "agent 等你回答 N 個問題：<headers>")
「到卡片」 (its card on 概要, see Agent cards); the app's agent failed -> 失敗 "agent 意外結束了，等你處理" 「看記錄」 (the conversation at its end), 「不用處理」 (`DetailDismiss`) and 「重新啟動 agent」 (`DetailRestart`); a
mockup stop waits -> 等你 "等你審查 mockup v<N>" 「看 mockup」 (the newest waiting version); a spec stop waits -> 等你
"等你審查規格，準備定稿" (spec-final) or "等你確認 N 個低信心項目" (spec-mid) 「到規格」 (規格 at the first item to
check); a terminal's agent waits -> 等你 "agent 在終端機等你回覆，請回到終端機", no button; a visiting chat of the
app waits ([workspaces.md](workspaces.md)) -> 等你 "app 的另一個對話在這個工作區等你回覆" 「看對話」 (that chat); Open entries not locked by `after:`
-> 等你 "等你決定 N 項" 「到規格」, even while an agent works; from phase verify on, manual cases not judged at HEAD
-> 等你 "等你手動檢查 N 個 case" 「開始驗收」 (the first card to judge); all judged but the lead not told -> 等你
"驗收都記下來了，但 lead 還沒收到" 「到驗收」 ([manual-checks.md](manual-checks.md)); the app's agent, or a visiting chat, works -> 執行中 "agent 正在工作" 「看對話」 (outlined); a
terminal's works -> 執行中 "agent 正在工作（終端機）", no button; neither agent runs a turn but a background subagent of
the app's session, else of a terminal's session, still runs -> 執行中 "subagent 正在工作" (the app's: 「看對話」; a
terminal's: no button, timed) and line 2 reads phase · "subagent: <name after the last ':'> - <the Agent call's
description>", plus " (另 N 個)" when more run, the oldest named; the workspace is merged ([waiting.md](waiting.md)) ->
可以收尾 "PR 已合併進 <base>" 「收尾」 (`DetailClose`, asks first: [close.md](close.md)); the app's agent ended its turn by itself ->
停下來了 "agent 停下來了，最後說：" 「不用處理」 (`DetailDismiss`), with the stopped strip below; else 閒置 "agent 閒置中，沒有等你的事" with 「看對話」 only when the app has a session
of the workspace or a chat visits it. When a rule before the Open rule (a stop included) wins while Open entries wait, the chip "另有 N 項待決定 ›"
(`DetailBannerOpenCount`) opens 規格. While the app's agent waits on a question, and after the answer until that turn
ends, the banner counts no Open entries: neither the chip nor "等你決定 N 項".

The stopped strip: the last text folded to its last 3 lines at this width behind "… " (`DetailPausedToggle` 顯示全部 / 只看最後幾行,
only when something is left out; open it is at most 240 high and scrolls), and a reply box that never takes the focus by itself
(`DetailPausedSend` or Ctrl+Enter; what could not be sent stays, with `DetailPausedError`). After a usage limit the message is that
limit and its reset time, without claude's own text. Clicks in the strip do not run the banner.

Sent answers: while the turn that got them runs they do not count ("已送出 N 個答案，agent 正在工作"; `DetailSentCount` "另 N 個答案已送出"
when others still wait). Questions still in Open after it count again, with `DetailNotTaken` "agent 還沒收下你的答案", the answers, and
`DetailResend` 再送一次. It leaves out an answer whose option the agent has changed since.

- 概要: 目標 (Goal, 16 px), three numbers (Decisions, 待決定 — what can be answered now, orange while > 0 —, 驗收 case 通過
  "passed at HEAD / all"; Decisions and 待決定 open 規格, the last opens 驗收), and Progress in a bordered list
  (`ProgressList`): the top-level steps, the current step's top-level step expanded; current = the first step marked
  doing, else the req's next step; ☑ done, — n/a, ☐ todo, ▶ current with the step's note in orange. Short Progress:
  with a current step, its top-level step (heading) always shows, the 3 lines before the current one, the current
  one and the next 2; earlier lines fold behind "› 前面 N 步已完成" (`ProgressFoldToggle`, expanded: 收起較早的步驟),
  later ones behind "› 後面還有 N 步" (`ProgressTodoToggle`, expanded: 收起後面的步驟). Without a current step the
  last 3 lines show and only the fold toggle exists. The folds reset when another workspace opens and stay across
  refreshes. The current line has a 4 px bar and a tint in the banner's state color and a small state word on the
  right (進行中, 等你, 暫停, 失敗); while the banner is 執行中 and Windows animation effects are on
  (`SystemParameters.ClientAreaAnimation`), its background pulses (2.4 s, opacity 0 -> 12 % -> 0).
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
(`Views/Markdown`, Markdig); UI Automation reads the words without the markdown symbols.

Page states: "正在讀取工作區內容…" before the first read; "無法讀取工作區內容：<message>" above the last content after
a failed read.

When the shown page's workspace ends, whoever ended it (a terminal, an agent, the app), the app goes to the workspace
list with one Snackbar "<title> 已結束"; an abandon confirmed on the page says only 已放棄 <title>. The chat panel keeps the
conversation with its ended note and a disabled composer until another workspace opens. While another page shows,
nothing moves and nothing is said.

## Agent cards (概要)

The prompts the workspace's app session waits on show on 概要 between the tab strip and 目標, oldest first
(`AgentCardList`, max 820 px wide); only the app's session of this workspace, never a finished workshop. Their
templates are in `Views/AgentCards.xaml`; they are kept in place across hub changes, and an answer here or in the chat settles both.

- Question card ([ask.md](ask.md)): a call with one single-select question sends on the pick (no 送出回答);
  several questions, multiSelect or 其他 keep 送出回答. A PR / MR card (one question, header exactly `PR` / `MR`, its
  link in the question; `PrCard.Read`) has the link clickable in the question (`DetailQuestionLink-<r>`), 「開啟 PR #n ↗」
  (MR: 「開啟 MR !n ↗」) that only opens it, and the line "在 GitHub 合併後不用回來點：app 看到合併，會替你選「<option 1>」。".
  A `Merge` card's option 1 carries "class A · 兩步": picking it sends nothing and opens the red confirm panel ("會在本機以
  `git merge --no-ff <branch>` …" in mono, "Esc 返回", 返回, 確定合併到 <base>); 返回 or Esc closes it and puts the focus
  back on option 1; option 2 sends at once.
- Permission card, the same in the chat panel, in this order: the kind; why to be careful; what the call does; 「agent 的說明」 (the
  `description` of a Bash or PowerShell call, no heading without one); 拒絕…, 這段 session 都允許 and 允許一次.
  - Risky (guard findings): deny is the default, allow once only. The reason is in the interface language by guard's rule code
    (`GuardReasonText`), guard's own sentence small below; an unknown code shows that sentence only. A guard that could not
    check says so, with its error below.
  - 未檢查 (every tool but Bash and PowerShell): a chip and a reminder, no default button, and Enter does nothing.
  - Edit, Write and NotebookEdit show the action, the file (relative inside the worktree, else the full path), a summary and
    the lines (Edit with − and +); other tools list their fields; an unknown shape shows the JSON as it is. More than twelve
    lines fold: 還沒顯示完 and 顯示全部. The text, its copy and what a screen reader reads are whole also while folded.
  - A card that appears by itself, or moves because another one left, takes no click, Enter or Space on its buttons for 0.5 s
    (`ArrivalGuard`, `chat/arrival.js`); such a press shows 這張卡剛出現… and the buttons stay in place. It never takes the
    focus. Cards that are there when the page opens answer at once.
  - An answer to a prompt that claude withdrew keeps the card as 請求已取消, with 關閉 only; nothing waits for it, and 關閉 in
    either place removes both cards. A card withdrawn before any press just leaves.
- 「到卡片」 selects 概要, scrolls the oldest card's top into view, focuses its first option (a permission: 拒絕…, or the content when 未檢查) and
  flashes its border once (a still 3 px border when Windows animations are off).
- Receipt: after a question is answered the card's place shows a green receipt until the session's next prompt:
  你回答了 with "header → answer" lines, or "app 已替你回答 <header> 卡" plus "HH:mm 看到 PR #n 已合併進 <base>。agent 會自己再確認一次，然後收尾。".
  A withdrawn question or an answered permission leaves none. The conversation's summary says the same (app 已替你回答 …).
- Auto-answer (`MergeAnswerer`): when the merge check ([waiting.md](waiting.md): window activation and every 5 min) lists
  the workspace merged while its session waits on a PR / MR card, the app answers option 1 once (`PermissionAnswer.ByApp`).
  A squash merge is not seen as merged (the merge check's rule), so its card waits for a click.

Failed agent (`DetailFailure`, below the banner's lines): the exit code, and 最後的輸出 with the last line of stderr that is not blank, at
most three lines high; it is not called the cause. 顯示更多輸出 opens the kept end (4096 characters) with 複製錯誤輸出. Without
output it reads 沒有留下任何輸出。 A claude that could not start has no strip. A restart that fails too adds its own message.

## 放棄 (abandon)

「放棄」 (`DetailAbandon`) opens a dialog over the main area (a DialogHost, not over the chat panel) and reads what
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
shows the workspace list and the Snackbar 已放棄 <title>. The app must be on the main checkout: from inside a workshop
folder the CLI refuses abandon, which shows as a read failure.

## Finished workshops (read-only)

「開啟」 of a 已結束 row (`FinishedOpen-<id>`) runs `sforge archive show <id> --json` in the main checkout and shows the
same page read-only: no 開啟資料夾 / 開終端機 / 放棄 (the worktree and branch are gone), and the chat panel
(`ChatPanel`) is hidden while it shows (it shows again when a live workspace opens). The status banner is replaced by the result banner (`DetailResultBanner`): ok green with ✓ for 已合併 and
已發佈, muted gray with ✕ for 已放棄; line 1 the result (`DetailResult`), the closing time "MM/dd（週）HH:mm"
(`DetailClosed`) and, when abandoned, "原因：…" (`DetailReason`); line 2 "停在 <phase>" when abandoned
(`DetailStopped`), "開始 MM/dd HH:mm · 歷時 …" (`DetailDuration`) and "已結束，唯讀"; 「開啟 PR #n ↗」
(`DetailOpenPr`) only with a PR. The phase bar is all done when merged or released and stops at the archived req's
phase when abandoned. Progress of a merged or released one folds its done and n/a steps into one line
"N 步已完成" (`ProgressFoldToggle`; "N 步都已完成" when every step is done) with the steps not done (a real archive
always keeps at least 17 close, and 16.7 under 16) listed below it as plain todo lines, a sub-step under its step as
heading, no step current (no ▶, no running look); the line shows every top-level step and the sub-steps left on
click; of an abandoned one it marks the step it stopped at ("停在這裡") with
the usual folds before and after it. 規格 is the archived spec read-only, without the
line comments, the review bar and 送出 review of a live workspace: Open entries left at abandon are read-only
cards (`OpenCard-<name>`, `OpenCardLocked-<name>` "已結束，不能再回答", no options to pick, no submit); a decision with a
source has 「會議紀錄」 (`DecisionSource-<name>`), which opens `<repo>\.sforge\archive\<id>\meetings\<thread>.md` in
its default program. 驗收: results as the archive recorded them (no HEAD comparison: PASS is 通過), by
"<by> · <short commit> · MM/dd HH:mm", and 「開啟證據」 (`CheckEvidenceOpen-<case>`) opening the archived evidence
(resolved against the archive folder) in its default program; an archive without results shows `ChecksArchiveNote`
once ("這個工作區的封存裡沒有驗收結果紀錄：…") and "沒有結果紀錄" per case with only its evidence field; an
abandoned one with results shows `ChecksArchiveNote` "放棄前最後一次驗收的結果；放棄的工作區沒有通過全部驗收。".
「‹ 工作區」 returns to the list with 已結束 still selected and at the scroll position it had. Opening a live workspace leaves the read-only mode.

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
row turns green (`SpecApproveState` "你已核可規格 · HH:mm"), the banner and the badge drop the stop. 送出 review at a
waiting stop records `reviewed` for its round: the row turns gray ("已送出 review（第 N 輪）· 等 agent 回覆") until the
lead writes the next round. The row's second line then says what comes next: "agent 接著跑 spec gate，然後寫測試（target）。"
after the approve of a spec-final stop (none after a spec-mid one), "agent 改完會再停下來，改過的行會標「改」。" after a
review.

Narrow windows: where a text and its buttons do not fit side by side (`TextAndActionsPanel`: the title row, the status
banner, the stop row), the buttons go below the text and wrap. With the chat panel open the stop row is side by side at
the default window size and stacked at 985 px; zh-TW / English heights: 51-82 / 51-114 px at 1280, 51-106 / 51-162 at 985,
66-218 / 82-250 at 800 (the window's least width). The content below the header (`Scroller`, or the 草圖 tab) keeps at
least 80 px: a header that does not fit above it scrolls (`DetailHeader`, a thin bar on its right), as at 800 x 800.
The tab strip (`DetailTabs`) scrolls sideways under the wheel or the Tab key when the four tabs do not fit (zh-TW at 800,
English at 985 and 800 with the badges of two stops), with a thin bar under it only then. The selected tab comes whole into
view when it is selected (the banner's button too) and when the window gets narrower.

Low confidence: a Decision with `review: needed` (its `review-why` under it) and a case with `review: needed` (its
first line) are marked 要確認 (`LowConfidenceMark-<anchor>`, `LowConfidenceWhy-<anchor>` "為什麼：…") on an orange
tint; ✓ 已確認 after approve. The review bar's chip "要確認 N" (`SectionNav-LowConfidence`) and 下一個要確認 step
through them; 只看要確認（N） (`LowConfidenceOnlyToggle`, on by default at a spec-mid stop) shows only those lines
(a case with all its lines).

Review bar layout: always two rows, 64 px together, whatever the counts and texts are. Row 1: 要確認 N and the section
chips (`SpecSectionChips`), all whole at the default window size with the chat panel open; in a narrower window the chips
scroll sideways under the mouse wheel, with a thin scroll bar under them only then. Row 2: the toggles, the status (cut
with … when there is no room), "N 則留言 · N 個回答" and 送出 review. Every jump of the tab (到規格, 下一個要確認,
要確認 N, `OpenCardSource-<slug>`, `ThreadDecisionOpenLink-<slug>`, `SpecApproveBlockedLink`, `ThreadDecisionDoneLink`) puts its target's top 24 px below the top of the scrolled area, even when it was already in
view; the page keeps 80 px of room at the bottom so the last item can rise above the Snackbar. 概要's 到卡片 uses the
same 24 px but scrolls only when the card is cut off or within 72 px of the bottom (the Snackbar).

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
| `DetailBack` | 「‹ 工作區」 |
| `DetailHeader` | Everything above the tab's content, review bar included; scrolls only in a window too small for it |
| `DetailTitle`, `DetailId`, `DetailBranch`, `DetailType` | Header texts |
| `DetailOpenFolder`, `DetailOpenTerminal`, `DetailAbandon` | The header buttons |
| `DetailAbandonDialog`, `DetailAbandonTitle` | The abandon dialog (Name = its title) and its title |
| `DetailAbandonReading`, `DetailAbandonNoCommits`, `DetailAbandonCommitCount`, `DetailAbandonCommits`, `DetailAbandonCommit-<n>` | What would be lost (`<n>` from 1, Name = sha + subject) |
| `DetailAbandonUncommitted`, `DetailAbandonAgentNote`, `DetailAbandonTerminalWarning` | The uncommitted line, the app-agent note, the terminal-agent warning |
| `DetailAbandonReason`, `DetailAbandonReasonHelp`, `DetailAbandonReadError`, `DetailAbandonError`, `DetailAbandonBusy` | Reason box and help, read failure, abandon failure, progress line |
| `DetailAbandonCancel`, `DetailAbandonRetry`, `DetailAbandonConfirm` | 取消, 重試 (after a failed read only), 放棄工作區 |
| `DetailPhaseBar`, `DetailPhase-<name>` | The bar (Name = phase; control type Custom) and each segment's label |
| `DetailTabs` | The tab strip; a tab outside its rectangle is scrolled out (its IsOffscreen stays false) |
| `DetailTab-Summary`, `DetailTab-Spec`, `DetailTab-Checks`, `DetailTab-Sketch` | Tab RadioButtons; the selected one: UIA SelectionItemPattern.IsSelected (only the selected tab's content ids are in the tree) |
| `DetailBadge-Spec`, `DetailBadge-SpecReview`, `DetailBadge-ChecksWaiting`, `DetailBadge-ChecksFailed`, `DetailBadge-Sketch` | Tab badges (only when shown); the 草圖 tab and its ids are in [sketch.md](sketch.md) |
| `DetailLoading`, `DetailError`, `DetailGone` | Page state lines |
| `DetailBanner` | The status banner (Name = "<state>：<message>") |
| `DetailState`, `NowText`, `NowTime` | The banner's state word, message and update time |
| `DetailBannerPhase`, `DetailBannerStep` | Line 2: the phase and the current step |
| `DetailBannerAction`, `DetailBannerOpenCount` | The banner's one button; the "另有 N 項待決定" chip |
| `DetailPausedText`, `DetailPausedToggle`, `DetailPausedReply`, `DetailPausedSend`, `DetailPausedError` | The stopped strip |
| `DetailSentCount`, `DetailNotTaken`, `DetailResend`, `DetailResendError` | Sent answers |
| `AgentCardList`, `DetailQuestion-<r>`, `DetailQuestionKind-<r>`, `DetailQuestionCard-<r>-<q>`, `DetailQuestionState-<r>-<q>`, `DetailQuestionText-<r>-<q>`, `DetailQuestionLink-<r>` | 概要's waiting cards; a question card and its parts (r = request id, q and o from 0) |
| `DetailQuestionOption-<r>-<q>-<o>`, `DetailQuestionOther-<r>-<q>`, `DetailQuestionOtherText-<r>-<q>`, `DetailQuestionSend-<r>`, `DetailQuestionMissing-<r>`, `DetailQuestionSendError-<r>` | Options (Name = label), 其他, 送出回答 and its texts |
| `DetailQuestionOpenPrButton-<r>`, `DetailQuestionAutoNote-<r>` | A PR / MR card's 開啟 PR and auto-answer line |
| `DetailQuestionConfirmPanel-<r>`, `DetailQuestionConfirmNote-<r>`, `DetailQuestionConfirmEsc-<r>`, `DetailQuestionConfirmBack-<r>`, `DetailQuestionConfirm-<r>` | A Merge card's confirm panel |
| `DetailQuestionAnswered-<r>`, `DetailQuestionAnsweredBy-<r>`, `DetailQuestionAnsweredText-<r>` | The receipt |
| `DetailPermission-<r>`, `DetailPermissionCommand-<r>`, `DetailPermissionReason-<r>`, `DetailPermissionAllow-<r>`, `DetailPermissionDeny-<r>`, `DetailPermissionDenyReason-<r>`, `DetailPermissionDenyCancel-<r>`, `DetailPermissionDenyConfirm-<r>`, `DetailPermissionAllowSession-<r>` | A permission card |
| `DetailPermissionKind-<r>`, `DetailPermissionUnchecked-<r>`, `DetailPermissionAction-<r>`, `DetailPermissionPath-<r>`, `DetailPermissionSummary-<r>`, `DetailPermissionFields-<r>`, `DetailPermissionShowAll-<r>`, `DetailPermissionDescription-<r>` | Its kind, the 未檢查 chip, what the call does, 顯示全部, the agent's description |
| `DetailPermissionHint-<r>`, `DetailPermissionSendError-<r>`, `DetailPermissionClose-<r>` | The line after a press that came too early; a refused answer and 關閉 |
| `DetailFailure`, `DetailFailureExitCode`, `DetailFailureLastLine`, `DetailFailureNoOutput`, `DetailFailureOutputToggle`, `DetailFailureOutput`, `DetailFailureOutputCopy` | What a failed agent left |
| `SummaryGoal`, `Number-<key>`, `NumberValue-<key>` | Goal; the number buttons and values, key `decisions`, `open`, `passed` |
| `ProgressList`, `ProgressFoldToggle`, `ProgressTodoToggle` | The Progress list and its two fold buttons (only when something folds) |
| `ProgressLine-<id>`, `ProgressMark-<id>`, `ProgressNote-<id>` | A Progress line (Name = step text), its mark and note |
| `SpecGoal`, `SpecOpenGroup` | 規格: goal, and the Open group; its cards' ids (`InboxCard-<ws>-<slug>`, `InboxCardQuestion-…`, `InboxCardOption-…-<n>` from 0, `InboxCardHint-…`, `InboxCardLocked-…`, …: [waiting.md](waiting.md)) |
| `Decision-<name>`, `Case-<id>`, `CaseGiven-<id>`, `CaseStep-<id>-<n>` | 規格: the commentable lines (Goal is `Goal`); `LineText-<anchor>`, `LineWhy-<anchor>` their texts |
| `SpecReviewBar`, `SpecSectionChips`, `SectionNav-<Goal\|Open\|Decisions\|Acceptance>`, `SpecSection_Open` | 規格: the two-row review bar, the chip strip of its first row, its section chips, the 待決定 heading |
| `ChangesOnlyToggle`, `ReviewStatus`, `ReviewDraftCount`, `ReviewSubmit`, `SpecTabDraftCount` | 只看變更 (n), status text, "N 則留言 · N 個回答", 送出 review, the "N 草稿" tab badge (its Name: "N 草稿：N 則留言 · N 個回答") |
| `ReviewSubmitPanel`, `ReviewOverallComment`, `ReviewSubmitConfirm`, `ReviewSubmitCancel` | The submit panel |
| `ReviewConfirm`, `ReviewConfirmSend`, `ReviewConfirmCancel` | The confirmation beside a terminal's agent or a visiting chat |
| `ReviewError`, `ReviewRetry`, `ReviewNoSession`, `ReviewStartSession` | Send failed + 重試; no session + 啟動 lead (opens the chat panel) |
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

### detail.entry / detail.default-tab / detail.header / detail.header-actions / detail.gone / detail.read-states / detail.tab-badges / detail.locale  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspaceDetailViewModelTests, WorkspaceGoneTests).

### summary.now-card / summary.goal-numbers / summary.progress / spec-tab.content / verify-tab.content  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SummaryTests, SpecTabTests, VerifyTabTests).
  summary.now-card now tests the banner's rules (the 現在 card was replaced).

### banner.states / banner.content / progress.short / progress.pulse / theme.running-color  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (BannerTests, SummaryTests, RunningColorTests).

### verify-tab.passed-note-muted / spec-tab.open-answerable / spec-tab.open-read-only / spec-tab.open-locked / spec-tab.open-unformatted / markdown.subset / markdown.link-opens  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (VerifyTabViewTests, SpecTabOpenTests, MarkdownTests).

### markdown.sections  [agent]
- Preconditions: a fixture workspace whose req Goal, Decisions, Open (question, option, why), Acceptance (given,
  steps), a Progress note (`progress set <id> doing --note`) and a step text hold **bold**, `code`, a list and a link;
  the app entered.
- Steps:
  1. 概要 and 規格 -> each text renders bold, code, list and link; `sforge ui tree` of `SpecGoal`, an
     `InboxCardQuestion-*`, `ProgressNote-<id>` and `ProgressLine-*` holds the words without ** or backticks.
- Evidence: screenshots and trees per step.

### detail.app-agent / now-card.failed  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AppAgentStateTests). Live: agent-state.live-working and
  agent-state.live-failure in [workspaces.md](workspaces.md).

### detail.banner-actions  [auto]
- 收尾 of a merged workspace; 看記錄, 重新啟動 agent (`DetailRestart`) and 不用處理 (`DetailDismiss`) of a failed agent:
  `dotnet test -c Release --filter "AC=detail.banner-actions"` (OneListActionsTests). 收尾 live:
  overview-one-list.live-single ([waiting.md](waiting.md)).

### now-card.app-session  [auto]
- With a session the app started: a waiting permission comes before every other rule (agent 等你允許：<tool>, 到卡片
  selects 概要 and asks for its card there); a working one reads agent 正在工作 with 看對話; idle has 看對話 only with an app
  session, a terminal's working agent has no button. Evidence:
  `dotnet test -c Release --filter "AC=now-card.app-session"` (NowCardAppSessionTests).

### detail.open  [agent]
- Preconditions: the fixture; the app launched with `--repo <fixture> --sforge <0.3.0 or later> --locale zh-TW`
  and a new `--data-dir`; `CheckEnter` clicked; the list shows S, I, V.
- Steps:
  1. Click `WorkspaceOpen-<I>` -> `DetailTitle`, `DetailState` 等你, `DetailId`, `DetailBranch`, `DetailType` feat;
     implement is the current segment; 概要 selected (`SummaryGoal` exists).
  2. `DetailBanner` is above `DetailPhaseBar`; `NowText` is the terminal waiting text with `NowTime`; `NumberValue-decisions/open/passed` and the
     `ProgressLine-*` marks and note match `sforge req show --json` and `sforge verify list --json` run in I; screenshot.
  3. Click `Number-open` -> 規格: `SpecGoal`, the `InboxCard-<I>-*` in `SpecOpenGroup`, the `Decision-*`, the `Case-*`; screenshot.
  4. `DetailBack`, open V -> 驗收 selected; the manual `CheckResult-*` 等你檢查 is above the auto one 通過; screenshot.
  5. `DetailBack`, open S -> 規格 selected.
- Evidence: tree.txt per step, the JSON of both commands, screenshots.

### banner.question-no-open-count  [auto]
- Evidence: `dotnet test -c Release --filter "AC=banner.question-no-open-count"` (BannerQuestionTests).

### detail.banner-ui  [agent]
- Preconditions: a fixture workshop with 2 Open entries (phase implement, a doing step); the app launched as in
  detail.open. The app follows the Windows theme: capture the theme Windows has; the light colors are covered by
  theme.running-color.
- Steps:
  1. Open the workshop -> `DetailBanner` above `DetailPhaseBar`, Name "等你：等你決定 2 項"; `DetailState` 等你,
     `DetailBannerAction` 到規格; no `NowAction`/`NowChat`, no state dot next to the title.
  2. Select 規格, then 驗收 -> `DetailBanner` stays.
  3. 概要, click `DetailBannerAction` -> 規格 is selected (`SpecGoal`).
  4. Delete the Open entries from the req -> within 3 s `DetailState` 閒置; line 2 still shows phase and step.
  5. Screenshot waiting and idle; bar, tint and the current phase segment match workshop-banner-v1.
- Evidence: tree.txt per step, screenshots.

### detail.running-row  [agent]
- Preconditions: a fixture workshop with a doing step and a terminal agent at work (`$env:CLAUDE_CODE_SESSION_ID`
  set to a fixture name, `state set running` inside it); Windows animation effects on.
- Steps:
  1. Open it -> `DetailState` 執行中, the banner and the current phase segment blue (App.Brush.Running).
  2. 概要: the current `ProgressLine-<id>` has a 4 px blue bar, a tint and 進行中; two screenshots 1.2 s apart differ
     in that row's background (the pulse).
  3. `ProgressFoldToggle` and `ProgressTodoToggle` show and hide the folded lines, their text switching to
     收起較早的步驟 / 收起後面的步驟 and their chevron from › to pointing down.
  4. The workspace list shows the workshop's state dot blue.
- Evidence: tree.txt, the screenshots, the sampled pixel series.

### detail.live  [agent]
- Preconditions: the app of detail.open on I's 概要; keep `$env:CLAUDE_CODE_SESSION_ID` set to a fixture name; do not
  click in the app during steps 1-3.
- Steps:
  1. `progress set 2 done`, `progress set 3 doing --note "測試卡住"` inside I -> within 3 s `ProgressMark-3` ▶ with
     `ProgressNote-3` "測試卡住", `ProgressMark-2` ☑ (`sforge ui wait ... --timeout 3`).
  2. `state set idle` inside I -> within 3 s `DetailState` 等你 and `NowText` "等你決定 1 項" (open questions win over the agent state).
  3. `abandon <I> --yes --reason verify` in the fixture -> within 3 s `WorkspacesPageTitle` shows, the list has no
     `WorkspaceRow-<I>`, and the Snackbar says "<title> 已結束" once.
- Evidence: tree.txt and a screenshot per step.

### subagent.stream-events / subagent.transcript / subagent.app-banner / subagent.several / subagent.terminal-banner / subagent.other-screens  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ClaudeSessionSubagentTests, ClaudeSubagentsTests,
  SubagentBannerTests, SubagentScreensTests).
- Where the subagents come from: an app session's stream-json `system/background_tasks_changed` (the whole list;
  `task_started` / `task_notification` keep it; task_type local_agent only, owned_by_subagent ignored); a session the
  app did not start: its transcript under `<claude config dir>\projects\*\<id>.jsonl`, an async_launched Agent result
  until a task-notification with its tool-use id, read every 5 s and after each list (TerminalSubagentSource); one
  whose `<id>\subagents\agent-<agentId>.jsonl` has not changed for 15 minutes no longer counts. Every screen counts
  them as 執行中 (list row, chat header, the close-app count); the chat composer stays as when idle (no stop button).

### subagent.live-app  [agent]
- Preconditions: a fixture workshop in the probe repository, the app on it with haiku claude-args.
- Steps:
  1. In its chat ask for one background Agent (description "Wait a minute") that waits about 75 s, and to end the turn
     -> after the turn ends: `DetailState` 執行中, `NowText` "subagent 正在工作", `DetailBannerStep` "subagent:
     general-purpose - Wait a minute"; the list row in `WorkspaceGroup-running`; the chat header 執行中 with the
     composer enabled and no stop button.
  2. Wait for the subagent and claude's follow-up turn -> 停下來了 everywhere.
- Evidence: tree dumps and window captures at both moments.

### subagent.live-terminal  [agent]
- Preconditions: the app of subagent.live-app; `scripts/terminal-claude.ps1` (haiku) in the workshop's worktree.
- Steps:
  1. Ask the terminal claude for one background Agent that waits about 80 s, ending its turn -> while `sforge list`
     says idle, within ~5 s `DetailState` 執行中, `NowText` "subagent 正在工作", `DetailBannerStep` "subagent:
     general-purpose - <description>"; the list row has the 終端機 chip.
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
- Preconditions: the default window size with the chat panel open; a workspace (in the probe repository) whose req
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
  3. Window 985 and 800 px wide (800 high), chat panel open, zh-TW and en -> `SpecReviewPrompt`, `LowConfidenceNext`, the
     blocked reason and `SpecApprove` lie whole inside `SpecReviewStop`; `Scroller` is at least 80 px high with the first
     lines of the spec in it; the wheel over the header scrolls to 送出 review. Other states: rewrite review-stop.json,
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
  Decisions, a case and an Open entry; the app entered; an app session started from the chat panel (a cheap model).
- Steps:
  1. 規格: hover a Decision line, `CommentAdd-Decision-<slug>`, type, Ctrl+Enter -> draft c1 under the line,
     `ReviewDraftCount` and `SpecTabDraftCount` count it; review.json holds it.
  2. Pick an Open option, `ReviewSubmit`, `ReviewOverallComment`, `ReviewSubmitConfirm` -> the chat panel shows the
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
  1. `sforge abandon <C> --yes` in a terminal -> within 3 s the workspace list and the Snackbar "<title> 已結束"; the
     chat panel keeps the conversation with a disabled composer.
  2. `NavChat` -> the chat is there; its chip reads 已結束 and is disabled; in the page `chat-workspace` is disabled and
     `chat-workspace-go` is not visible. A chat of a listed workspace has both enabled again.
- Evidence: UI trees, the page's DOM, screenshots.

### cli.abandon / abandon.preview / abandon.run / agent-sessions.end-workspace / detail.abandon-button / detail.abandon-dialog / detail.abandon-confirm  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SforgeCliAbandonTests, WorkspaceAbandonerTests,
  AgentSessionsEndWorkspaceTests, WorkspaceAbandonDialogTests).

### detail.abandon-live  [agent]
- Preconditions: a fixture repository (workspaces.md) with workspace A that has one commit and one uncommitted file,
  and workspace B in which `sforge state set running` was run; the app launched with `--repo` on the fixture's main
  checkout and a new data folder.
- Steps:
  1. Open A, `DetailAbandon` -> `DetailAbandonCommitCount` "會遺失 1 個 commit", `DetailAbandonCommit-1` the commit,
     `DetailAbandonUncommitted`, no `DetailAbandonTerminalWarning`; the focused element is `DetailAbandonCancel`; Esc
     closes the dialog and A stays.
  2. `DetailAbandon` again, a reason in `DetailAbandonReason`, `DetailAbandonConfirm` -> within 10 s the list without A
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

### answer.pr-card-read / answer.auto-answer / answer.detail-cards / answer.one-click / answer.merge-two-step / answer.pr-extra / answer.banner-to-card / answer.receipt  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (PrCardTests, MergeAnswererTests, DetailAgentCardsTests,
  DetailMergeConfirmTests, ChatPanelAskByAppTests, AgentCardViewTests, DetailFocusCardViewTests).

### permission-card.description / permission-card.guard-reasons / permission-card.unchecked / permission-card.readable-input / permission-card.long-content / permission-card.refused / permission-card.accessible / arrival-guard.timing / failure-output.banner / failure-output.chat / send-error.stays  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (PermissionCardTextTests, PermissionCardStateTests,
  PermissionCardViewTests, FailureOutputTests, SendErrorStaysTests; narrow windows: NarrowPermissionFailureTests). `chat/arrival.js` has no
  automated test: check the hold in the chat panel live.

### permission-card.live-keyboard  [agent]
- Preconditions: a fixture workspace with an app session; real keys and mouse (`sforge ui click` invokes a button and is not held).
- Steps:
  1. An unchecked card arrives while the chat's text box has the focus and a draft -> both unchanged.
  2. 「到卡片」 -> the focus is on `DetailPermissionCommand-<r>`; Enter answers nothing. Tab to 允許一次, Enter -> one allow.
  3. Send the page the focus message for a permission (no button of the app does) -> the focus is on `perm-deny-<r>`.
  4. 拒絕…, a reason, Esc -> back on 拒絕…; again and Enter -> denied with the reason.
- Evidence: the focused element of each step, the answers.

### permission-card.live-layout  [agent]
- Steps:
  1. Every state of the card, the failure strip and both send errors at 1280, 985 and 800, chat open and closed -> nothing cut,
     no horizontal scroll bar, all buttons whole.
  2. The 草圖 tab with a failed agent and a failed 接受, 985 -> 800 wide, down to the lowest window -> the app keeps running.
- Evidence: screenshots, UI tree.

### permission-card.live-flow  [agent]
- Preconditions: a throwaway repository whose remote is a local bare one, haiku, 手動確認.
- Steps:
  1. Ask for an edit -> 未檢查 with the change; the file changes only after the allow.
  2. Ask for `git push --force origin develop` -> the reasons in the interface language above guard's; deny -> the remote did not move.
  3. End the claude process -> the banner and the chat show the exit code and the last output, or that there is none.
- Evidence: screenshots, UI tree, events.jsonl.

### answer.live-question / answer.live-permission / answer.live-pr-auto / answer.live-merge  [agent]
- Preconditions: Live cases in [chat-panel.md](chat-panel.md) (probe repository, haiku). A plain permission card needs
  the session in 手動確認: in 自動 claude asks the app's permission tool only when a PreToolUse hook asks. The app
  always passes the sforge guard as such a hook with `--settings`, so a guarded command (`git push origin --delete ...`)
  brings its class A card in 自動 too, with or without the plugin (guard.auto-mode-asks).
- Steps: ask the agent for AskUserQuestion (one single-select question; a Merge card 合併 / 先不要; a PR card exactly as
  forge's phases/pr.md step 6) or a guarded command (`git push origin --delete feat/does-not-exist`), then drive the
  card by the ids above. live-pr-auto: a phase-pr workshop whose branch is merged into develop (e.g. reset the branch
  to develop), then re-activate the window: within ~5 s `DetailQuestionAnswered-<r>` reads app 已替你回答.
- Evidence: UI trees, screenshots, the session's events.jsonl (one answer, `byApp`).

### finished.detail / finished.checks  [auto]
`FinishedDetailTests`: `dotnet test -c Release --filter "AC=finished.detail|AC=finished.checks"`. Driven live by
finished.live ([workspaces.md](workspaces.md)).

## States
default: header, tabs, content / loading: "正在讀取工作區內容…" / error: the error line above the last content /
gone: the gone line, buttons disabled / disabled: the header buttons when gone; 放棄工作區 while reading, after a
failed read and while abandoning

## Gotchas
- `sforge ui click NavWorkspaces` on the selected rail item does not navigate (UIA select, no mouse event); go back
  with `DetailBack`.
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
