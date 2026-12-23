# AskUserQuestion: the question card

An app session's agent that calls AskUserQuestion is never asked for permission. claude sends the call to the
permission tool like any tool (in every permission mode); `PermissionBroker` raises `PermissionAsked` as for any tool,
but its `Questions` (`AskUserQuestion.Read`) are set, it has no session rule and no guard run. The screens show it as a
question card instead of a permission card, with the same rules: it waits in the conversation and on the
workspace's 概要, and an answer in either place settles both. An input without readable questions (no `questions`
array, a question without text or an option without label) keeps the ordinary permission card. The workspace's Open cards
stay away meanwhile ([waiting.md](waiting.md)).

- Card: agent 問你 N 個問題; per question its header chip, the question in bold, 可複選 for multiSelect, the options as
  full-width tiles (bold label, muted description, both wrap, never cut), 其他 last with a text box. A single-select
  question keeps one pick (其他 included); 其他 without text is no answer. 送出回答 stays disabled with 還有 N 題沒回答
  until every question has an answer; Enter in the card sends (not while an input method composes).
- Answer: `PermissionAnswer.Answered`, sent to claude as `{"behavior":"allow","updatedInput":{...input,"answers":
  {"<question>":"<answer>"}}}`; a multiSelect answer is the picked labels joined with ", ", 其他's text last. claude's
  tool result reads `Your questions have been answered: "<question>"="<answer>"...` (or `The user answered: ...`).
- After it: answered -> the grey summary 你回答了 with header → answer, the AskUserQuestion tool line ends 已回答;
  withdrawn (停止, claude cancelled, the process ended) -> the line 這些問題已取消 · time, the tool line 已取消.
- While it waits: the workspace banner reads agent 等你回答 N 個問題：<headers joined with 、, at most 3 then 等> with
  到卡片, and the card also waits on the workshop's 概要 ([detail.md](detail.md), Agent cards); the chat header and the 對話 row read 等你回答 (a permission keeps 等你允許).
- A PR / MR card (one question, header exactly `PR` / `MR`, its link in the question) shows on 概要
  ([detail.md](detail.md), Agent cards) with the link in the question, 「開啟 PR #n ↗」 / 「開啟 MR !n ↗」, which opens the page and
  answers nothing, and the auto-answer line.
- The picks are per place: a pick on 概要 does not show on the panel's card before it is sent.

## The page's `data-id`s (chat)

`ask-<r>` (card), `ask-title-<r>`, `ask-question-<r>-<q>`, `ask-option-<r>-<q>-<o>`, `ask-other-<r>-<q>`,
`ask-other-text-<r>-<q>`, `ask-missing-<r>`, `ask-send-<r>`, `ask-answered-<r>` (summary), `ask-withdrawn-<r>`
(line); r is the request id, q and o count from 0. The page answers with `{type:'ask-answer', requestId, answers:
[{picked, other}]}`.

## AutomationIds (概要)

`DetailQuestion-<r>`, `DetailQuestionKind-<r>`, `DetailQuestionCard-<r>-<q>`, `DetailQuestionState-<r>-<q>` (等你決定 /
已選，待送出), `DetailQuestionText-<r>-<q>`, `DetailQuestionOption-<r>-<q>-<o>`, `DetailQuestionOther-<r>-<q>`,
`DetailQuestionOtherText-<r>-<q>`, `DetailQuestionMissing-<r>`, `DetailQuestionSendError-<r>`, `DetailQuestionSend-<r>`; a PR / MR card also
`DetailQuestionLink-<r>`, `DetailQuestionOpenPrButton-<r>`, `DetailQuestionAutoNote-<r>`.

## Cases

### ask.parse, ask.answer-wire, ask.transcript, ask.inbox, ask.chat-answer  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (AskUserQuestionTests through the real MCP protocol and pipe;
  ChatPanelAskTests; DetailQuestionCardTests, QuestionWaitingTextsTests, ChatRowQuestionTests).

### inbox.pr-link, inbox.pr-link-only-pr  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (DetailPrLinkTests). Driven live by overview.live-pr-link
  ([groups.md](groups.md)).

### ask.live-chat  [agent]
- Preconditions: Live cases in [chat-panel.md](chat-panel.md) (probe repository, haiku, a DevTools port).
- Steps:
  1. Ask the agent to use AskUserQuestion once with two questions, one multiSelect, one option with a long
     description -> `ask-<r>` with readable text and wrapped tiles, no `perm-<r>`; the banner reads agent 等你回答 2 個問題：….
  2. Pick an option, 其他 with text in the other question -> `ask-send-<r>` enabled; 送出回答 -> `ask-answered-<r>`
     lists both answers, the card on 概要 is gone, the agent's next text states them.
- Evidence: DOM dumps, screenshots, the session's `events.jsonl`.

### ask.live-inbox  [agent]  (on 概要; not driven since the inbox was removed)
- Steps:
  1. One question; `DetailQuestionOption-<r>-0-1`, `DetailQuestionSend-<r>` -> the card leaves, the panel shows
     `ask-answered-<r>`, the agent states the answer.
  2. Ask again, `chat-stop` while it waits -> `ask-withdrawn-<r>`, the tool line 已取消, the card on 概要 leaves.
- Evidence: UI trees, DOM dumps, screenshots.
