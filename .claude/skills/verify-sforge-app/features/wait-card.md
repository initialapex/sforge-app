# What waits on the detail page: one card

What the agent asks shows once, as one card (`DetailWaitCard`) between the block with the state sentence ([stage.md](stage.md)) and the tabs.
The conversation is not needed to answer, and shows the same card. What else can stand there: [detail.md](detail.md).

- What it shows: the prompts of the app's session of this workspace (question, permission), oldest first; then the Open entries
  that can be answered now, as one card. The shown one is never replaced while it waits: `DetailWaitCardMoreText` "另有 N 件"
  counts the rest (other prompts, the Open entries as one, a review stop, the manual cases as one). It is text only.
- Review stops, manual cases, a failure and an agent in a terminal have no card; `status-go` leads to their place.
- 概要 shows the whole card. The other tabs show one line (`DetailWaitLineButton`) that opens it in place: the tab stays, 收起
  (`DetailWaitCardCollapseButton`) or Esc makes it a line again and keeps the draft. Changing the tab folds it, and the next
  matter comes as a line there. While an answer counts down the line says so, with 復原.
- The first tab of a page that opens is 概要 when a card waits. An open page never changes its tab by itself.
- Title: "agent 等你回答 N 個問題：<headers>", "agent 等你允許：<tool>" (risky: 有風險的指令，等你允許), "PR #62 已開好，還沒合併" ("MR !17 …"),
  "等你決定：要不要合併到 <base>", "等你決定 N 項：<slugs>". A risky card has the error color and a warning sign, every other one the
  color of 等你.
- The card is at most half the window high. Its middle scrolls; the title and the foot with the send button stay in sight.
- Sending leaves a receipt in the place of the card, or the next matter in the same place.

Typing: each letter in 其他 (question, Open entry) and in the reason of a denial is a draft that goes to the hub at once. The page keeps
every list whose content did not change (`Collections.Keep`, records that compare their lists by content), so a letter builds
no other element again; the same holds for any other hub change and for a spec read again. A new property of such a record
has to take part in its `Equals`.

Focus: a card that arrives never takes it. Opening the line gives it to
the picked option, else the first; for a PR / MR card to 開啟 PR, for a Merge card to the title, for a permission to 拒絕…. 收起 and Esc
give it to the line. When the card goes while it has the focus, the next card's title gets it (on another tab the line), else
the receipt, else the state sentence. A focus elsewhere stays. Enter and Space on a title do nothing. Esc takes one step at a
time: first it undoes the countdown, then it collapses.

## Kinds of card

- Question ([ask.md](ask.md): its parts, keys, countdown and cancellation). A PR / MR card (one question, header exactly `PR` /
  `MR`, its link in the question; `PrCard.Read`) has 「開啟 PR #n ↗」 (「開啟 MR !n ↗」) as its primary button, which only opens the
  page, the same link in the question, and in the foot "在 GitHub 合併後不用回來點：app 看到合併，會替你選「<option 1>」。", whose
  place the countdown takes. Nothing says that checks passed or that it can be merged. A `Merge` card's option 1 carries
  "class A · 兩步": picking it sends nothing and opens the red confirm panel above the foot (`git merge --no-ff <branch>`, 返回,
  確定合併到 <base>); 返回 or Esc puts the focus back on option 1; 確定合併 sends at once, option 2 counts down like any other.
- Open entries: only when the app has a session that can take answers; without one the state sentence reads "有 N 項等你決定" and `status-go` goes to 規格.
  Entries locked by `after:` and sent ones are left out. The picks are the hub's drafts, the same as on 規格. 送出回答 (Ctrl+Enter)
  sends one message with one line per question; comments stay drafts, which `DetailWaitCardHintText` says. A failed send keeps
  the card and the answers (`DetailWaitCardErrorText`, 再送一次). Beside another agent the button asks once: 仍要送出.
- Permission, the same card in the conversation, in this order: the kind; why to be careful; what the call does; 「agent 的說明」 (the
  `description` of a Bash or PowerShell call, no heading without one); 拒絕…, 這段 session 都允許 and 允許一次.
  - Risky (guard findings): deny is the default, allow once only. The reason is in the interface language by guard's rule code
    (`GuardReasonText`), guard's own sentence small below; an unknown code shows that sentence only. A guard that could not
    check says so, with its error below.
  - 未檢查 (every tool but Bash and PowerShell): a chip and a reminder, no default button, and Enter does nothing.
  - Edit, Write and NotebookEdit show the action, the file (relative inside the worktree, else the full path), a summary and
    the lines (Edit with − and +); other tools list their fields; an unknown shape shows the JSON as it is. More than twelve
    lines fold: 還沒顯示完 and 顯示全部. The text, its copy and what a screen reader reads are whole also while folded.
  - The reason after 拒絕… is a draft of the hub: the detail page and the conversation show the same text, and one typed
    elsewhere opens the box without taking the focus.
  - An answer to a prompt that claude withdrew keeps the card as 請求已取消, with 關閉 only; nothing waits for it, and 關閉 in
    either place removes both cards. A card withdrawn before any press just leaves.
- A card that appears by itself, or moves because another one left, takes no click, Enter or Space on its buttons for 0.5 s
  (`ArrivalGuard`, `chat/arrival.js`); such a press shows 這張卡剛出現… and the buttons stay in place. Cards that are there when
  the page opens answer at once.
- Ended without an answer (a question whose answer was begun, a refused permission): whole on 概要 while nothing else waits,
  else one line above the card (`DetailCancelledToggle-<r>`). It is not counted.
- Receipt (`DetailQuestionAnswered-<r>`, `<r>` is `open` for the Open entries), above the tabs until the session's next prompt:
  你回答了 with "header → answer" lines, or "app 已替你回答 <header> 卡" plus "HH:mm 看到 PR #n 已合併進 <base>。agent 會自己再確認一次，然後收尾。". When
  the next question already waits it is one line in that card. A withdrawn question or an answered permission leaves none.
- Auto-answer (`MergeAnswerer`): when the merge check ([waiting.md](waiting.md)) lists the workspace merged while its session
  waits on a PR / MR card, the app answers option 1 once (`PermissionAnswer.ByApp`). A squash merge is not seen as merged, so
  its card waits for a click.

## An open PR without a card

The app knows the PR from a PR / MR card that its session showed, also after a restart. When no card waits, the agent does not
work and the branch is not merged, the state sentence reads 需要你 "PR #62 已開好，還沒合併", with `DetailOpenPr` and `DetailMergedButton` 已合併，請 lead 收尾
(已合併，啟動 lead 收尾 without a running lead). That one sends the lead a message; the app closes nothing itself. The last text of an
agent that stopped, with its reply box, stays below. While the agent works the state is 進行中 and `DetailOpenPr` stays. The
workspace counts as waiting on every list. A phase-pr workspace whose PR the app never saw does not: it is stopped or idle with
停在 PR/MR 階段，app 還沒看到合併.

## AutomationIds

`<r>` is the request id.

| AutomationId | What it is |
|---|---|
| `DetailWaitCard`, `DetailWaitCardTitleText`, `DetailWaitCardMoreText`, `DetailWaitCardCollapseButton` | The card (Name = its title), 另有 N 件, 收起 (only when opened on another tab) |
| `DetailWaitLine`, `DetailWaitLineButton`, `DetailBannerCountdown`, `DetailBannerUndo` | The line on the other tabs; the answer that counts down there, and its 復原 |
| `DetailOpenCards`, `DetailOpenCard…-<ws>-<slug>` | The Open entries and their parts, named as `InboxCard…` of 規格 ([waiting.md](waiting.md)) |
| `DetailWaitCardSendButton`, `DetailWaitCardMissingText`, `DetailWaitCardHintText`, `DetailWaitCardErrorText`, `DetailWaitCardEarlyText` | Foot of the Open entries: 送出回答 / 再送一次 / 仍要送出, 還有 N 題沒回答, the unsent comments, why it was not sent, a press that came too early |
| `DetailQuestion…-<r>` | A question, its countdown and the cancelled card: [ask.md](ask.md) |
| `DetailQuestionOpenPrButton-<r>`, `DetailQuestionLink-<r>`, `DetailQuestionAutoNote-<r>` | A PR / MR card's button, link and auto-answer line |
| `DetailQuestionConfirmPanel-<r>`, `DetailQuestionConfirmNote-<r>`, `DetailQuestionConfirmEsc-<r>`, `DetailQuestionConfirmBack-<r>`, `DetailQuestionConfirm-<r>` | A Merge card's confirm panel |
| `DetailQuestionAnswered-<r>`, `DetailQuestionAnsweredBy-<r>`, `DetailQuestionAnsweredText-<r>` | The receipt |
| `DetailCancelledToggle-<r>` | 展開 / 收起 of what ended while something else waits |
| `DetailPermission-<r>`, `DetailPermissionCommand-<r>`, `DetailPermissionReason-<r>`, `DetailPermissionAllow-<r>`, `DetailPermissionDeny-<r>`, `DetailPermissionDenyReason-<r>`, `DetailPermissionDenyCancel-<r>`, `DetailPermissionDenyConfirm-<r>`, `DetailPermissionAllowSession-<r>` | A permission card |
| `DetailPermissionUnchecked-<r>`, `DetailPermissionAction-<r>`, `DetailPermissionPath-<r>`, `DetailPermissionSummary-<r>`, `DetailPermissionFields-<r>`, `DetailPermissionShowAll-<r>`, `DetailPermissionDescription-<r>` | Its 未檢查 chip, what the call does, 顯示全部, the agent's description |
| `DetailPermissionHint-<r>`, `DetailPermissionSendError-<r>`, `DetailPermissionClose-<r>` | The line after a press that came too early; a refused answer and 關閉 |
| `DetailOpenPr`, `DetailMergedButton`, `DetailMergedError`, `DetailBannerDetailText` | An open PR: its buttons, what failed, and what the app knows of the merge |

## Cases

### wait-card.in-place / wait-card.permission / wait-card.no-replace / wait-card.other-tab / wait-card.first-tab / wait-card.send-failed / wait-card.review-jump / wait-card.cancelled / wait-card.countdown-focus  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WaitCardTests). Focus and look beyond the cases: WaitCardFocusTests,
  WaitCardLookTests.

### wait-card.open-items  [auto]
- Evidence: `dotnet test -c Release --filter "AC=wait-card.open-items"` (WaitCardOpenItemsTests).

### pr-wait.card / pr-wait.no-card  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (PrWaitTests).

### wait-card.live-layout  [agent]
- Preconditions: a workspace whose agent waits on two long questions. Dark and light: [theme.md](theme.md), Gotchas.
- Steps:
  1. 1280, 985 and 800 wide -> the card is at most half the window high, the questions scroll, the send
     button is whole, nothing overflows sideways.
  2. Dark, then light -> the text and the options are readable.
- Evidence: a screenshot per size, the bounds in the UI tree.

### wait-card.live-keyboard  [agent]
- Preconditions: as above, the focus in a `CommentBox-<anchor>` of 規格 with text; only the keyboard (Driving conventions in
  [README.md](README.md)).
- Steps:
  1. A new question comes -> the focus, the tab and the text are unchanged.
  2. Go to `DetailWaitLineButton`, Enter -> the card opens, the focus is on the first option.
  3. Up / down -> only the focus moves; Enter or Space picks. Both picked, Ctrl+Enter -> sent; the focus is on
     `DetailWaitLineButton` (another matter waits) or on the receipt (none).
  4. One single question: pick, Esc -> the countdown is undone, the card stays open; Esc -> the line.
  5. Open a PR card -> the focus is on `DetailQuestionOpenPrButton-<r>`, no answer is sent.
- Evidence: the AutomationId of the focused element per step.

### wait-card.notice-landing  [agent]
- Preconditions: the main window in the tray; a workspace in phase spec.
- Steps:
  1. It begins to wait; click its notice (`scripts/click-notice.ps1`) -> its page on 概要, the focus on
     `DetailWaitCardTitleText`; Enter -> no answer is sent.
- Evidence: the focused element, a screenshot.

### detail-card.live-flow  [agent]
- Preconditions: Live cases in [conversation.md](conversation.md) (probe repository), 手動確認; the content stays open.
- Steps:
  1. Ask the agent for one AskUserQuestion with two questions; answer on the card -> its next sentence names both answers and
     `DetailLastLineButton` shows it.
  2. Ask for a command that needs a permission; `DetailPermissionAllow-<r>` -> it ran.
  3. In the whole run the chat was not needed and the tab never changed by itself.
- Evidence: screenshots, UI trees, `events.jsonl`.

### answer.pr-card-read / answer.auto-answer / answer.detail-cards / answer.one-click / answer.merge-two-step / answer.pr-extra / answer.banner-to-card / answer.receipt  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (PrCardTests, MergeAnswererTests, DetailAgentCardsTests,
  DetailMergeConfirmTests, ChatPanelAskByAppTests, AgentCardViewTests).

### answer.live-question / answer.live-permission / answer.live-pr-auto / answer.live-merge  [agent]
- Preconditions: Live cases in [conversation.md](conversation.md) (probe repository, haiku). A plain permission card needs
  the session in 手動確認: in 自動 claude asks the app's permission tool only when a PreToolUse hook asks. The app
  always passes the sforge guard as such a hook with `--settings`, so a guarded command (`git push origin --delete ...`)
  brings its class A card in 自動 too, with or without the plugin (guard.auto-mode-asks).
- Steps: ask the agent for AskUserQuestion (one single-select question; a Merge card 合併 / 先不要; a PR card exactly as
  forge's phases/pr.md step 6) or a guarded command (`git push origin --delete feat/does-not-exist`), then drive the
  card by the ids above. live-pr-auto: a phase-pr workshop whose branch is merged into develop (e.g. reset the branch
  to develop), then re-activate the window: within ~5 s `DetailQuestionAnswered-<r>` reads app 已替你回答. A PR card with a public pull request URL: its link and
  `DetailQuestionOpenPrButton-<r>` each open the page in the default browser, and the card still waits.
- Evidence: UI trees, screenshots, the session's events.jsonl (one answer, `byApp`).

### permission-card.description / permission-card.guard-reasons / permission-card.unchecked / permission-card.readable-input / permission-card.long-content / permission-card.refused / permission-card.accessible / arrival-guard.timing / failure-output.banner / failure-output.chat / send-error.stays  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (PermissionCardTextTests, PermissionUncheckedCardTests,
  PermissionRefusedTests, PermissionLongContentTests, PermissionAccessibilityTests, ArrivalGuardTests, FailureOutputTests, SendErrorStaysTests; narrow windows: NarrowPermissionFailureTests). `chat/arrival.js` has no
  automated test: check the hold in the conversation live.

### permission-card.live-keyboard  [agent]
- Preconditions: a fixture workspace with an app session; real keys and mouse (`sforge ui click` invokes a button and is not held).
- Steps:
  1. An unchecked card arrives while the chat's text box has the focus and a draft -> both unchanged.
  2. On another tab than 概要, `DetailWaitLineButton`, Enter -> the focus is on `DetailPermissionDeny-<r>`. Tab to 允許一次, Enter -> one allow.
  3. Send the page the focus message for a permission (no button of the app does) -> the focus is on `perm-deny-<r>`.
  4. 拒絕…, a reason, Esc -> back on 拒絕…; again and Enter -> denied with the reason.
- Evidence: the focused element of each step, the answers.

### permission-card.live-layout  [agent]
- Steps:
  1. Every state of the card, the failure strip and both send errors at 1280, 985 and 800, in the content and the conversation -> nothing cut,
     no horizontal scroll bar, all buttons whole.
  2. The 草圖 tab with a failed agent and a failed 接受, 985 -> 800 wide, down to the lowest window -> the app keeps running.
- Evidence: screenshots, UI tree.

### permission-card.live-flow  [agent]
- Preconditions: a throwaway repository whose remote is a local bare one, haiku, 手動確認.
- Steps:
  1. Ask for an edit -> 未檢查 with the change; the file changes only after the allow.
  2. Ask for `git push --force origin develop` -> the reasons in the interface language above guard's; deny -> the remote did not move.
  3. End the claude process -> the content and the chat show the exit code and the last output, or that there is none.
- Evidence: screenshots, UI tree, events.jsonl.

### typing.keeps-page / typing.same-cause-boxes / detail.unchanged-kept  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (TypingKeepsPageTests; ContentEqualityTests for a property that
  an `Equals` misses).

### typing.live-speed  [agent]
- Preconditions: Live cases in [conversation.md](conversation.md); the window maximized, a group open, a workspace with a large
  req (about 40 decisions, 25 cases, 50 steps) whose agent waits on a single-select question; 其他 picked.
- Steps:
  1. Type single keys and runs of 10 with real keys (`scripts/send-keys.ps1`) while the UI thread is sampled from another
     process (`SendMessageTimeout` with WM_NULL) -> no block above 100 ms, also not in a control without keys.
- Evidence: the list of blocks per round.

### typing.live-behavior  [agent]
- Preconditions: as above.
- Steps:
  1. Mixed Chinese and English text, another page and back -> the text is kept, the row reads 有草稿.
  2. The conversation shows the same text; text added there shows on the card.
  3. Pick an option, then 復原 -> the countdown ends, nothing is sent.
  4. Compose with the Chinese input method, choose another candidate, Enter -> the text is right, nothing is sent.
  5. The last key and Ctrl+Enter without a pause -> `events.jsonl` has the whole text.
- Evidence: screenshots, `events.jsonl`.

## Gotchas
- A phase-pr branch without a commit of its own counts as merged, so the app answers its PR card itself. Give the fixture's
  branch a commit when the card has to wait.
