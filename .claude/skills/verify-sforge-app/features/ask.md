# AskUserQuestion: the question card

An app session's agent that calls AskUserQuestion is never asked for permission. claude sends the call to the
permission tool like any tool (in every permission mode); `PermissionBroker` raises `PermissionAsked` as for any tool,
but its `Questions` (`AskUserQuestion.Read`) are set, it has no session rule and no guard run. The screens show it as a
question card instead of a permission card. It waits on the workspace's detail page ([wait-card.md](wait-card.md)); the
conversation shows the same card ([conversation.md](conversation.md)). An input without readable questions (no `questions`
array, a question without text or an option without label) keeps the ordinary permission card. The workspace's Open cards
stay away meanwhile ([waiting.md](waiting.md)).

- Card: agent 問你 N 個問題; per question, in this order: its header chip and state, 原因 (or 背景), the question in bold,
  可複選 for multiSelect, the options below each other (name, 建議, 優點, 缺點, 依據), 其他 last with a text box, 建議理由. What
  the agent did not write has no title; nothing is cut. Several questions have an index on top with the answer of each.
- Reading (`DecisionFormat`, shared with the Open cards; the format is sforge's `decision-format.md`): the last line of the
  question is the question, the lines before it 原因; an option's description is split at 優點：/ 缺點：/ 建議： (Pros, Cons,
  Recommended). A description that does not fit shows as written with a hint, an older one without the format just as written.
- 建議: the option whose description has it, or whose label ends in (Recommended), which the shown name leaves out. When it
  is not clear which option is meant, none is marked and the recommendation shows below as written. Nothing is picked ahead.
- 背景: without 原因, the last text (20 characters or more) that the lead wrote before the question in the same turn, 3 lines,
  展開 for the rest. 依據: an option's `preview`, folded.
- Every text of the card is markdown, on both pages, the cancelled card too. 背景 also has tables (`md:FoldedMarkdownBlocks`; `fitTables` in
  `chat/ask.js`): one that is too wide wraps inside its cells and never scrolls sideways. Where an option is quoted (你回答了,
  上一題已送出, the countdown on the other tabs and in the list, `QuestionStatus`, accessible names) its words show without the
  symbols. Text typed under 其他 shows as typed, and claude gets its own label unchanged. HTML shows as text.
- The picks are one draft in the hub (`QuestionDraft`, by request id), the same in every place that shows the question. It
  survives a page change, not an app restart.
- One question with one pick: the pick counts down 5 s (將送出：<option>, 復原, 立即送出) and is then sent. The countdown is
  the app's (`QuestionDesk`), so it goes on when the page is left; the workspace's row and the line on the other tabs show it with 復原,
  and the row still counts as 等你. It stands still while the pointer or the focus is on the countdown or on a 復原, not on an
  option. Another pick starts again at 5 s, 其他 stops it, and closing the app sends nothing.
- Several questions, multiSelect and 其他 have no countdown: 送出回答, disabled with the names of the unanswered questions.
- Keys, the same on the detail page and in the chat: up / down move the focus only, Enter or Space picks, Esc undoes, Ctrl+Enter sends now, Enter in
  其他 sends (not while an input method composes).
- A card that came or moved by itself takes no click, Enter, Space or Ctrl+Enter for 0.5 s and says so (`ArrivalGuard`,
  `chat/arrival.js`); 復原 and Esc always work, and what the developer picks is no arrival. It never takes the focus.
- Nothing that arrives moves the card in use, that is while the pointer or the focus is on a card that takes an answer or a
  judgement. The conversation stays (`chat/place.js`); 規格 and 驗收 scroll by what stands above them grows or shrinks
  (`WaitingCards`). After it they go back, or stay where the developer has scrolled
  since. Otherwise nothing scrolls and no empty room is left, and a conversation at its end follows, also after a pick on the detail page.
- A screen reader hears each start, undo, send, failed send and cancellation once, from the window's `QuestionStatus`,
  never from the page.
- Answer: `PermissionAnswer.Answered`, sent to claude as `{"behavior":"allow","updatedInput":{...input,"answers":
  {"<question>":"<answer>"}}}`, always the agent's own question and label; a multiSelect answer is the picked labels joined with ", ", 其他's text last. claude's
  tool result reads `Your questions have been answered: "<question>"="<answer>"...` (or `The user answered: ...`).
- After it: answered -> the grey summary 你回答了 with header → answer, the AskUserQuestion tool line ends 已回答;
  withdrawn (停止, claude cancelled, the process ended) -> the line 這些問題已取消 · time, the tool line 已取消. When an answer
  was begun, a card stays on the detail page that says 你的回答沒有送出, with the questions, the answers, 複製我的回答 and 關閉; the conversation
  shows the answers below its line. It does not count as waiting, and leaves with 關閉, the workspace or the app.
- While it waits: the card's title reads agent 等你回答 N 個問題：<headers joined with 、, at most 3 then 等>, the state sentence lead 問了 N 題 ([stage.md](stage.md)); the 對話 row reads 等你回答 (a permission keeps 等你允許).
- PR / MR and Merge cards: [wait-card.md](wait-card.md).

## The page's `data-id`s (chat)

r is the request id; q and o count from 0.

- Card: `ask-<r>`, `ask-title-<r>`, `ask-missing-<r>`, `ask-send-<r>`, `ask-send-hint-<r>`, `ask-send-error-<r>`, `ask-early-<r>`
- Countdown: `ask-countdown-<r>`, `ask-countdown-text-<r>`, `ask-undo-<r>`, `ask-send-now-<r>`
- Question, each `-<r>-<q>`: `ask-card`, `ask-index`, `ask-state`, `ask-cause`, `ask-background`, `ask-background-toggle`,
  `ask-question`, `ask-hint`, `ask-why`, `ask-recommend-text`, `ask-other`, `ask-other-text`
- Option, each `-<r>-<q>-<o>`: `ask-option`, `ask-option-pros`, `ask-option-cons`, `ask-option-recommend`, `ask-option-evidence`,
  `ask-option-preview`
- After it: `ask-answered-<r>` (summary), `ask-withdrawn-<r>` (line), `ask-cancelled-answer-<r>-<q>`, `ask-copy-answer-<r>`

The page sends `ask-pick`, `ask-undo`, `ask-send-now` and `ask-hold`; the app answers with the entry.

## AutomationIds (detail page)

Each starts with `DetailQuestion`.

- `-<r>`: the card itself, `Missing`, `Send`, `SendHint`, `SendError`, `Early`, `Countdown`, `CountdownText`, `Undo`, `SendNow`;
  a PR / MR card also `Link`, `OpenPrButton`, `AutoNote`
- `-<r>-<q>`: `Card`, `Index`, `State` (等你決定 / 已選，待送出 / 將送出), `Cause`, `Background`, `BackgroundToggle`, `Text`, `Hint`, `Why`,
  `RecommendText`, `Other`, `OtherText`
- `-<r>-<q>-<o>`: `Option` (Name = label and 建議, HelpText = pros and cons), `OptionPros`, `OptionCons`, `OptionRecommend`,
  `OptionEvidence`, `OptionPreview`
- The cancelled card, `-<r>`: `Cancelled`, `CancelledDetails`, `CancelledEarly`, `CopyAnswer`, `Dismiss`; `CancelledAnswer-<r>-<q>`

The Open cards of 規格 have the same parts as `InboxCard…-<ws>-<slug>` ([waiting.md](waiting.md)), with `Evidence`, `EvidenceText` and
`IfWrong`, without 背景, index, countdown and cancelled card. Elsewhere: `DetailBannerCountdown`, `DetailBannerUndo`,
`WorkspaceUndo-<ws>`, `QuestionStatus`.

## Cases

### ask.parse, ask.answer-wire, ask.transcript, ask.inbox, ask.chat-answer  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (AskUserQuestionTests through the real MCP protocol and pipe;
  ChatPanelAskTests; DetailQuestionCardTests, QuestionWaitingTextsTests, ChatRowQuestionTests).

### inbox.pr-link, inbox.pr-link-only-pr  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (DetailPrLinkTests).

### decision-card.full-format, .missing-fields, .unknown-format, .original-text-back, .background, .recommend-match, .preview, .shared-picks, .multi-index, .countdown, .countdown-pause, .countdown-leave, .countdown-pr, .countdown-ends, .cancelled, .spec-cards  [auto]
- `dotnet test -c Release --filter "AC=decision-card.<name>"` (DecisionFormatTests; DecisionCardTests, QuestionCountdownTests,
  QuestionCountdownRowsTests, DecisionCardViewTests).

### question-markdown.background, .all-texts, .table, .answer-unchanged, .pr-link, .quoted-option, .cjk-bold, .link-color  [auto]
- `dotnet test -c Release --filter "AC=question-markdown.<name>"` (QuestionMarkdownTests, QuestionMarkdownElsewhereTests).

### question-markdown.chat-page, .live-app  [agent]
- Preconditions: Live cases in [conversation.md](conversation.md); light and dark; 1280 and 800 wide. The agent writes a text with
  bold, code, a link, HTML and a five-column table, then asks a question whose texts and option names have markdown.
- Steps:
  1. The card on the detail page and in the conversation -> no `**`, backtick or `|` is left; 展開 shows the whole table, which
     needs no sideways scrolling at 800, also after a resize; HTML is text and does not run.
  2. Pick, look at another tab and the list, let it be sent -> the option's words without symbols everywhere; claude's transcript has
     the original label.

### page-bold.in-bold-text, .in-plain-text  [auto]
- `dotnet test -c Release --filter "AC=page-bold.<name>"` (PageBoldTests: a real WebView2 with the page's styles).

### page-bold.live  [agent]
- Preconditions: Live cases in [conversation.md](conversation.md).
- Steps:
  1. The lead asks "Format check: should the answer use **bold** and `code`?" with bold in the option descriptions -> in the title,
     bold as a whole, the marked word is as bold as its neighbours; in a description it stands out.
  2. The lead writes a heading with a bold Latin word -> the word is not thinner than the rest.
- Evidence: a screenshot, and `getComputedStyle` of the page's `strong` elements ([scripts/chat-page.ps1](../scripts/chat-page.ps1)).

### decision-card.keyboard  [agent]
- Preconditions: a waiting single-select question on the detail page; then the same in the chat (對話 page).
- Steps:
  1. Up / down -> the focus moves, nothing is picked.
  2. Enter -> picked, the countdown starts; Esc -> undone, the focus on the option it came from.
  3. Enter, Ctrl+Enter -> sent at once.

### decision-card.guards  [agent]
- Preconditions: the focus in the message box; the agent then asks.
- Steps:
  1. The card comes while typing -> the focus and every character stay in the box.
  2. Click an option about every 60 ms from before the card comes, then again with Enter -> the first pick is 0.5 s or more after it.
  3. Rest the pointer on an option (the chat at its end; the card; 規格 at 800 wide) and let a second question come -> that option has not moved.

### decision-card.accessible  [agent]
- Steps:
  1. The option's Name holds the label and 建議, its HelpText the pros and cons.
  2. Listen for LiveRegionChanged from another process, the card on the detail page, then in the conversation -> start, undo and send once each, no seconds.

### decision-card.live  [agent]
- Preconditions: Live cases in [conversation.md](conversation.md); the agent asks in the format.
- Steps:
  1. The card, and the 對話 page for the same question -> the same content.
  2. Pick -> the row in the list says 將送出：<option> with `WorkspaceUndo-<id>`; after 5 s claude's transcript has the original label.
  3. Ask again, pick, `chat-stop` -> the card keeps the answer and says that it was not sent.

### decision-card.layout  [agent]
- Preconditions: the longest content; light and dark; 1280 and 800 wide.
- Steps:
  1. Text wraps, nothing is cut or overflows; pros and cons are below each other when narrow.
  2. Start the countdown at the start, the middle and the end of the page -> the options have not moved; 復原 is in sight.

### ask.live-chat  [agent]
- Preconditions: Live cases in [conversation.md](conversation.md) (probe repository, haiku, a DevTools port).
- Steps:
  1. Ask the agent to use AskUserQuestion once with two questions, one multiSelect, one option with a long
     description -> `ask-<r>` with readable text and wrapped tiles, no `perm-<r>`; `WorkspaceReason-<id>` names the questions.
  2. Pick an option, 其他 with text in the other question -> `ask-send-<r>` enabled; 送出回答 -> `ask-answered-<r>`
     lists both answers, the row no longer waits, the agent's next text states them.
- Evidence: DOM dumps, screenshots, the session's `events.jsonl`.

### ask.live-inbox  [agent]  (on the detail page; not driven yet)
- Steps:
  1. One question; `DetailQuestionOption-<r>-0-1`, `DetailQuestionSendNow-<r>` -> the card leaves, the conversation shows
     `ask-answered-<r>`, the agent states the answer.
  2. Ask again, `chat-stop` while it waits -> `ask-withdrawn-<r>`, the tool line 已取消, the card leaves.
- Evidence: UI trees, DOM dumps, screenshots.
