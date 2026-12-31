# The agents of a workspace: the block above its content, their conversations, a quiet one

Right of the workspace list, one block between the header and what is under it says what the workspace does: the state in one
sentence, the phases, and the stage, where every agent at work is a figure. It is the same block at the same place over 內容
([detail.md](detail.md)) and 對話 ([conversation.md](conversation.md)). A chat without a workspace has it too: that of a new task
with the phases (Before the workspace is there, below), an ordinary one without; a finished workspace has none, and 放大畫面 of 草圖 ([sketch.md](sketch.md)) hides it.

## The state sentence

`status-text` holds the state word, `status-sentence` and a time. It is a live region, and its tooltip has the whole text. The sentence takes at most two
lines; a long task is cut with …, never its time. `status-go` leads to what waits. The rules behind it are those of the
content ([detail.md](detail.md)); what it says:

| State | Sentence | `status-go` |
|---|---|---|
| 進行中 | The lead alone (its own background commands included): "lead 接著處理中". One other: "<name> 正在做<task>" ("<name> 正在<task>" for a verifier, Explore, or a task that starts with 修正; "<name> 正在工作" without a known task), "<name> 在等背景指令", "背景指令 <task> 執行中", then "已 N 分鐘". Several: "N 個 agent、M 個背景指令正在執行", then "N 個很久沒動靜" | none |
| 需要你 | "lead 問了 N 題", "有 N 項等你決定" | 前往回答 |
| | "<who> 要執行指令，等你允許" ("要使用 <tool>"), "app 的另一個對話在這個工作區等你回覆" | 前往處理 |
| | "審查 mockup v<N>", "審查規格，準備定稿", "確認 N 個低信心項目" | 前往審查 |
| | "有 N 項要你手動驗收" | 前往驗收; 開始驗收 with a run command, which it runs ([open-program.md](open-program.md)) |
| | "驗收都記下來了，但 lead 還沒收到" | 前往驗收 |
| | "用量上限已重置，可以繼續" | 繼續: sends 繼續; beside another agent it shows the conversation instead |
| | "agent 在終端機等你回覆，請回到終端機", "PR #n 已開好，還沒合併" | none |
| lead 停下來了 | The first paragraph of its last text in 「」, or "沒有留下文字". A press on it (`status-said`) shows the conversation at its end | none |
| 用量上限 | "<time> 重置" or "還不知道什麼時候重置" | none |
| lead 異常結束 | "結束代碼 N" or "沒有啟動" | 看原因: the conversation at its end |
| 已結案 | "PR/MR 已合併進 <base>" | none |
| 閒置 | "沒有等你的事" | none |

A prompt or Open entries: in 內容 `status-go` puts the focus on the wait card ([wait-card.md](wait-card.md)), in 對話 on the card
there. For the others it opens the content at the place: the newest waiting mockup, the first item to check, the first card to
judge.

Behind 需要你 a second line (`status-also`) says what still runs: "進行中 1 個 agent、1 個背景指令正在執行", or for a single one its
name, task and time with 看對話 / 看輸出 (`status-also-show`).

A result line (`status-result`) stays for the last subagent that failed ("<name> <task>失敗") or for a verifier that ended with every
agent case judged at HEAD: "agent 驗收 13 項過 12 項" with "沒過：<ids>", or "agent 驗收 13 項全過". 看對話 (`status-result-show`) makes
it go; the all-passed one has no button and goes when the next agent starts. Not in 已結案.

### Before the workspace is there

A new task (`NewTaskStart`, an agent's open_task) whose workspace is not there yet says instead:

| State | Sentence |
|---|---|
| 進行中 | "lead 正在建立工作區", also while other agents run; "已 N 分鐘" from the first whole minute on, or "N 分鐘沒有新動作" |
| lead 異常結束 | "工作區還沒建好，結束代碼 N" (or "沒有啟動"), with 看原因 |
| 閒置 | "還沒有建立工作區" |

需要你, lead 停下來了 and 用量上限 read as above. All six phases are gray, and none is the current one. The words change at the moment
the workspace is there.

## The phases

`status-phase`: 規格, 鎖定測試, 實作, 驗證, 整合, PR/MR; the done ones with ✓, the current one bold and underlined, all done once merged. After
驗證 stands "之後你驗收 N 項" (`status-your-turn`), and "你驗收 N 項" in orange when the manual cases wait
([manual-checks.md](manual-checks.md)).

## The stage

Who stands on it: the app's lead; its subagents at any depth; its background commands; and the sessions of `sforge list` that are
not the app's, a role of the meeting room (會議室) or a lead in a terminal (終端機), with their subagents. The commands of a terminal's lead do not show. A role's task is the name of its
meeting thread. Without the app's lead an idle terminal lead stands there, else nobody.

- It shows in every phase while the app's lead is there, also alone, and stays, also empty, once there was an agent. With nobody to
  show there is none. 收起小人 / 顯示小人 (`status-figures`) is one choice for all workspaces, kept
  over a restart (`stageFolded` in `<data-dir>\settings.json`).
- Folded, with more than one at work and nothing that needs you, the rows of those at work show in its place.
- Height of the right side: under 600 the stage is lower and has no bubbles, under 440 there is none. It is also lower on
  規格 and 草圖 in 內容, and while the lead is stopped, at a limit, crashed or closed.
- A figure has a name, a state line and, in a bubble, the last whole text it said (the lead's question: "有 N 題要問你：…",
  with the first question). Bubble, tooltip and spoken name have the words of a text or a question without markdown marks, but every
  character of a command or a pattern. Once one at
  work calls a tool after that text, the bubble says its newest action until it speaks again: 正在修改 / 正在讀取 <file name>, 正在執行
  <first line of the command>, 正在搜尋 <pattern>, 正在讀取網頁 <url>, 正在交辦 <task>, 正在使用 <tool>. An action stands at least 2 s, then the
  newest one shows; it is typed within 0.6 s. A text is typed at 0.045 s a letter and stands 2 s more, at most 6 s since it was said,
  before an action takes its place. A new text or another state shows at once. One that asks, is
  quiet or waits (the lead for an agent: 等 agent) shows no action. Where only one bubble fits, the last one that spoke has it. A figure
  that waits, is quiet or stopped has a chip instead of the state line: ◆ what it needs from you (◆ 等你允許, ◆ 等你回答, …), "⧗ 等指令 N 分",
  "◷ 沒動靜 N 分", "‖ 停下來了", "‖ <time> 重置", "✕ 異常結束", "✓ 已結案".
- lead, implementer, verifier, test-lead, ui-ux and the four that review a spec have a look and a movement of their own; every other
  agent looks like Explore. test-lead (a high bun) sorts cards into an orange and a blue box, art-design holds color cards against a picture on an easel, software-architect-designer measures a model
  storey by storey, normal-user (no desk) taps a phone and wonders, pro-user works a laptop and a mouse with both hands.
- Below its figure software-architect-designer is `architect`; the tooltip, the UIA name, the sentence, the list and the
  conversation have the whole name.
- Who speaks nods and waves for 1.7 s: the head and the left arm turn there from the work and back to it, without a jump.
- A figure needs 118 px. When not all fit, those that need you stay first, then the lead, the quiet ones, the others; the last
  place is `status-more` ("+N", 還有 N 個, 看清單), which opens the list.
- `status-agents` ("看 N 個 agent", "看 N 項工作" with commands, 收起清單 while open; absent for fewer than two) shows the list in place of the
  stage, at most 35 % of the height: those at work, then "沒有在執行 N 個", newest first. A row has the name, task, source, state (失敗, 完成,
  已停止, 你停止了, …), the result and the time. The result is the first line of its last text that is no heading. In a narrow window
  the result gives way first, then the task, with …; the row's tooltip has all of the task. Another workspace closes it.
- The figures move 15 times a second, and not at all while the stage is folded or out of sight, the window is minimized,
  Windows animation effects are off, or no figure works.
- The one whose conversation shows is underlined (UIA ItemStatus 目前顯示).
- Keys: the stage and the list are one Tab stop each; Left / Right, Home and End move, Enter is a click. A screen reader hears the
  name, source, task (at most 80 characters), state, "最後說：…" (an action without 最後說) and what a press does (看對話, 看輸出, 開啟可以做的事, 回到 lead 的對話).
  When the figure or row with the focus goes, the same agent's other row or the neighbour gets it, else the sentence: Tab and the
  arrows go on from there.

An idle role is under 沒有在執行. A terminal lead whose turn ended while its agents work stays with 等 agent and is not counted.

### The house of a new task

Until its workspace is there the lead builds a house, with "建立工作區中" below its name; a screen reader hears 正在建立工作區. The house has no
AutomationId. An ordinary chat has none.

- One round takes 14.2 s: nine parts fall one after the other, stop just above their place, and the hammer puts them there; then the
  whole house goes up and the next one begins, with another roof (three in turn). It is no progress: the time is in the sentence.
- When the workspace is there, the same figure stays: within 2.6 s the missing parts fall, the windows light up, a flag comes, the
  house goes up, and the lead goes to its desk. From another workspace there is no such transition.
- It is half built (five parts, dark windows, no flag) and still while the lead needs you, stopped, is at a limit, crashed, is idle, quiet or
  waits for its command, with the hammer on the floor; with the Windows animation effects off the lead holds the hammer up, and the
  usual look comes at once. After an answered prompt it begins with an empty place.

## An agent's conversation

A figure, a row, 看對話, or the link in the row of the lead's conversation shows the agent's conversation in the same page, read-only:
"唯讀：<name> · <task>" (`agent-readonly`, one line, cut with …, whole in its tooltip) with 回到 lead (`agent-back`) in the place of the message box, whose
unsent text is kept.
Esc goes back too, wherever the focus is, also on the window itself (`MainWindow`, after a press on 內容 and on 對話). A menu, a dialog or the
panel of a quiet agent takes the Esc first, and in 內容 or on another page it leaves the agent open. The conversation begins with what the agent was asked (lead 交辦, or the name of the agent that started it), then its texts and tools; of a tool's output the last
200 lines. An agent that it started has a row there. While it shows, the page gets only its entries.

- A role or a terminal's agent comes from `<claude config dir>\projects\*\<session id>.jsonl`, read every 0.5 s while its conversation
  shows, else every 5 s. Only the last 2 MB are read at first ("更早的內容沒有顯示"). Unreadable: "還沒有可以看的對話", and the stage says only
  "<name> 正在工作".
- A background command shows the last 200 lines of its output file, read every 0.5 s, with a copy button; "還沒有輸出"; "輸出已被 Claude Code
  清掉" when the file is gone.

In the lead's conversation beside the list an agent is one row when it starts ("已交給 <name>：<task>", "開始 背景指令：<task>") and it says there how it
ended ("<name> <task> 結束：「…」" with the same result as its row in the list, or 完成, 失敗, 已停止, 你停止了), with 看對話 / 看輸出.
When claude ends, every agent that still ran says 已停止 there at once, also one that claude had woken after its end.

## A quiet agent

An agent at work without a text, tool call or result for 10 minutes (`--quiet-after <seconds>` at the start of the app, for checks) is
quiet: gray, still, with its chip, and the sentence says "N 分鐘沒有新動作". It does not count as waiting. Not for commands, for one that
waits for a command or for you, an idle one, or one with an agent below it that is not quiet itself; for the app's lead only while nobody else runs.

A press on it opens a panel (`agent-actions`) instead of its conversation: "N 分鐘沒有新動作。它可能還在想，也可能不會再動。" with

- 看對話, which has the focus;
- 請 lead 處理, with a lead of the app: sends "<name>「<task>」N 分鐘沒有新動作，請看一下它的狀況，需要時停掉重做。";
- 停止…, for the app's subagents and the roles. It asks "要停止 <name> 嗎？", says that half-done files stay and the other work goes on, and has the
  focus on 取消. A subagent is stopped by claude's `stop_task`, a role by `claude stop <first 8 characters of its session id>`, after which the
  app tells its lead in a message (a lead in a terminal has to be told there).

A terminal's agent has only 看對話 and "要停止，請回到那個終端機。". What fails is said in the panel (`agent-actions-error`), and the agent
stays. The panel closes with Esc, a press elsewhere, when the window moves or changes size, when another page or view shows, and when the
agent acts again or ends.

## Entry points

- `WorkspaceOpen-<id>` and `WorkspaceChat-<id>` ([workspaces.md](workspaces.md)) show the block; `PendingChat-<session id>` that of a chat
  without a workspace.
- An agent's conversation: `agent-<id>`, `status-also-show`, `status-result-show`, the page's `card-<id>`.
- The panel: `agent-<id>` of a quiet agent.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `status-text`, `status-sentence`, `status-said` | The group (Name = state, sentence, time), its sentence, and the button around it when the lead stopped |
| `status-go`, `status-figures`, `status-agents` | To what waits; 收起小人 / 顯示小人; the list |
| `status-phase`, `status-your-turn` | The phases; the manual cases |
| `status-also`, `status-also-show`, `status-result`, `status-result-show` | What runs behind 需要你; the last result; their 看對話 |
| `status-stage`, `status-more` | The stage; its last place when crowded |
| `agent-lead`, `agent-<id>` | A figure or a row. `<id>` is the tool-use id of a subagent or a command, the session id of a role or a terminal's lead |
| `agent-readonly`, `agent-back` | The line in the place of the message box, 回到 lead |
| `agent-actions`, `agent-actions-show`, `agent-actions-lead`, `agent-actions-stop` | The panel: 看對話, 請 lead 處理, 停止… |
| `agent-stop-no`, `agent-stop-yes`, `agent-actions-error` | 取消, 停止, what went wrong |

In the page: `card-<id>` (看對話 / 看輸出 of a row), `output-copy-<n>` (copy of a command's output); the rest as in
[conversation.md](conversation.md).

## Driving it

- `sforge ui tree --id status-text` and `--id status-stage` read the block; the words of a conversation come from the page
  ([scripts/chat-page.ps1](../scripts/chat-page.ps1), `[data-id=chat-stream]`). The states change fast: sample both every second
  and write down the changes.
- Live cases: the launch of [conversation.md](conversation.md) (probe repository, haiku, a DevTools port). From the shell of an agent
  remove its `CLAUDE*` and `AI_AGENT` environment variables first.
- To have time to look, ask for agents that run `python -c "import time; time.sleep(45)"`. `--quiet-after 30` makes such an agent quiet.
- A role: `sforge meet run` of ui-ux in the workspace. A terminal's lead: `claude --bg` in the worktree; it prints a short id, and
  `claude stop <id>` ends it. Claude must trust the folder of both ("Workspace not trusted" otherwise).
- The panel is a window of its own: `window.ps1 -Action capture` leaves it out. Bring the window to the front and take
  `sforge ui screenshot`.

## Cases

### stage.phase-pr-mr / stage.generic-pr-mr  [auto]
Texts that do not know the platform say PR/MR: `dotnet test -c Release --filter "AC=stage.phase-pr-mr|AC=stage.generic-pr-mr"`
(StagePhaseTests, PrMrTextsTests).

### stage.phase-pr-mr-app  [agent]
- Steps: open a live workspace -> the last phase of `status-phase` is PR/MR, and the row is neither cut nor wrapped.
- Evidence: `sforge ui tree --id status-phase`, a screenshot.

### stage.sentence / stage.phases / stage.behind-need / stage.nested  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (StageSentenceTests, StagePhaseTests, StageBehindNeedTests,
  AgentListTests; lines of real agents: RealAgentDataTests, StageRealAgentTests).

### stage.appears / stage.fold / stage.dense-tabs / stage.low-window / stage.same-place / stage.actions-kept  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (StageVisibilityTests, StageFoldTests, StageLayoutTests, StagePlaceTests,
  StageActionsTests).

### building.shows / building.states / building.loop / building.motion / building.handover  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (BuildingSceneTests, BuildingPoseTests, BuildingHandoverTests).

### stage.figure-looks / stage.crowd / stage.list / stage.result / stage.keys / stage.motion  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (StageFigureTests, StageCrowdTests, StageListTests, StageResultTests,
  StageKeysTests, StageEscTests, StageKeepFocusTests, LongTaskTests, StageRealAgentTests, StageMotionTests).

### stage.spec-role-looks / stage.spec-role-work / stage.spec-role-speaks / stage.speaking-head / stage.short-name  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SpecRoleFigureTests, SpecRoleNameTests).

### stage.spec-role-app  [agent]
- Preconditions: a stand-in `claude.exe` that starts subagents named `sforge:<role>` for the four spec roles, in dark and light.
- Steps:
  1. All four at work -> each has its own look, tool and movement; none has a broken box.
  2. So many that each has 118 px, the roles from the meeting room -> no name is cut, no hand or desk covers a neighbour's name.
  3. Let them speak, go quiet (`--quiet-after`) and ask for permission -> the bubble without a jump of the head, gray, the raised
     hand.
- Evidence: screenshots, UI trees.

### stage.spec-role-motion-you  [manual]
- Preconditions: the four spec roles at work, as in stage.spec-role-app.
- Steps:
  1. Watch a few rounds of each -> smooth, at a good speed, and each is told apart at a glance.
- Evidence: the developer's judgement.

### stage.test-lead-look / stage.test-lead-work / stage.test-lead-speaks  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (TestLeadFigureTests).

### stage.test-lead-app  [agent]
- Preconditions: as stage.spec-role-app, with `sforge:test-lead` beside other roles.
- Steps: those of stage.spec-role-app. Its bun shows also when it is gray, and the bubble does not cover its face.
- Evidence: screenshots, UI trees.

### stage.test-lead-motion-you  [manual]
- Preconditions: test-lead at work, as in stage.test-lead-app.
- Steps:
  1. Watch a few rounds -> smooth, at a good speed, and it is clear that it sorts.
- Evidence: the developer's judgement.

### bubble-action.replaces-old-text / .lead-and-others / .words / .hold / .other-states / .bubble-stays / .spoken / .typed-fast / .handover / .text-hold  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (StageActionTests, StageActionFlowTests, StageTextHoldTests; without a case StageActionEdgeTests).

### stage-question.no-symbols / .cjk-bold / .several / .literal-kept  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (StageQuestionTextTests).

### stage-question.live  [agent]
- Preconditions: a workspace in the probe repository, launched as in Driving it.
- Steps:
  1. Ask the lead to ask with AskUserQuestion "Format check: should the answer use **bold** and `code`?" -> the bubble, the name of
     `agent-lead` and its tooltip have the words without `**` and backticks; the question card shows bold and code.
  2. Answer, then ask for a command with `**` or backticks in it, without text -> 正在執行 shows the command as it is written.
- Evidence: a screenshot of the stage and the card, the UI tree of `status-stage`, the tooltip.

### bubble-action.live  [agent]
- Preconditions: a workspace in the probe repository, launched as in Driving it, Windows animation effects on. Sample the bubble
  of `agent-lead` and the newest tool of the conversation several times a second.
- Steps:
  1. Ask the lead to say a sentence, then to read files, search and run commands without text -> the bubble follows the newest tool of
     the conversation, each action about 2 s or more.
  2. It says its conclusion -> the bubble has the last text it said.
  3. Ask for commands of 60 letters and more in a row -> each is typed completely before the next one comes.
  4. Ask for a command and then, without text, for a background agent, with and without run_in_background in the call -> the bubble
     goes to 正在交辦 …, and the old text does not come back.
  5. Ask for a sentence and a command right after it -> the sentence is typed, stands about 2 s more, then the action shows.
- Evidence: the samples as a time series, screenshots of the stage.

### stage.live  [agent]
- Preconditions: a workspace in the probe repository, launched as in Driving it.
- Steps:
  1. Ask the lead for a background subagent that starts another one, a foreground subagent that sleeps 45 s, and a background command -> each
     comes to `status-stage`, the inner one too, and `status-sentence` counts them.
  2. Have the lead ask one AskUserQuestion after the foreground one ends, while the others run -> `status-text` 需要你 and
     `status-also` at the same time.
  3. Answer and wait until all ended -> the figures leave, the stage stays, `status-agents` lists them under 沒有在執行.
- Evidence: UI trees, screenshots, events.jsonl.

### stage.look  [agent]
- Preconditions: five scenes: several at work; one of each state; more than fit; the lead stopped; merged. A
  stand-in `claude.exe` first on PATH that plays stream-json lines makes them without cost.
- Steps:
  1. Each scene in dark and light ([theme.md](theme.md), Gotchas), 1280 and 800 wide, at 100 % and 150 % scaling -> the parts are in the order
     above, no Chinese text is cut off, no figure or bubble covers another one's name.
- Evidence: the screenshots. StageLookTests covers the layout without a window.

### stage.cpu  [agent]
- Preconditions: a Release build, 6 agents at work, the window in the foreground.
- Steps:
  1. `TotalProcessorTime` of the app over 20 s, with the stage and with 收起小人, several rounds in turn -> the stage costs at most
     10 % of one core more.
  2. The same minimized -> as folded, within 1 %.
- Evidence: the numbers of each round (one round is not enough: the app's other work varies). Compare medians of 2 s windows in
  alternating order. `TotalProcessorTime` counts in ticks of 15.6 ms and can miss short frames: `QueryProcessCycleTime` does not.
  Other test runs on the machine make the numbers useless.

### stage.real-rate  [agent]
- Preconditions: as stage.cpu, with a trial build that logs `StageClock.Frames`.
- Steps:
  1. Count for 10 s, three rounds -> 14 to 16 frames a second on average in each.
- Evidence: the counts.

### stage.same-look  [agent]
- For a change of how the figures are drawn that must not change their look.
- Steps:
  1. Draw `BlockFigure` of the base and of the branch offscreen, every role and look, at the same seconds, and compare the
     pixels -> the same shapes and poses; only edges, or colors by 1 or 2 levels of 255, differ.
- Evidence: the numbers and a side-by-side picture.

### stage.figures-you  [manual]
- Preconditions: the app with an agent at work, one that waits for a command and a quiet one.
- Steps:
  1. Look at the figures, their movement and the bubbles -> they look right to the developer.
- Evidence: the developer's judgement.

### stage.go-targets / stage.says-what-waits  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"`. The tests build the real block beside the page with `StageBeside`.

### stage.far-reset / stage.go-visitor-beside-own  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (PausedAgentTests, VisitingChatDetailTests). For another chat of the app that
  waits here, `status-go` shows that chat, also when the workspace has a conversation of its own; the title, the block and the
  selected row stay with this workspace.

### stage.far-reset-live  [agent]
- Preconditions: as stage.live-actions; the stand-in answers with a `rate_limit_event` (status rejected) that resets in 70 days, longer
  than a timer takes.
- Steps:
  1. Send a message -> `status-text` 用量上限 with the date of the reset, no `status-go`, and the app runs on.
  2. Go to 對話, 內容 and the other pages and back -> the same text; `sforge ui doctor` still finds the process.
- Evidence: UI trees, `sforge ui doctor`, screenshots.

### stage.live-actions  [agent]
- Preconditions: a fixture repository with one workspace per state, a stand-in `claude.exe` for the agent, a fresh `--data-dir`.
- Steps:
  1. Bring each state of The state sentence about and click its action -> it leads where that table and the notes below it say.
  2. Click 重新啟動 of a failed agent -> the agent runs again; 收尾 of a merged workspace -> the dialog, with the focus on 取消.
- Evidence: UI trees before and after each click. To prove a refactor, run the same script on a build of the base and compare.

### agent-chat.open / agent-chat.stream / agent-chat.full-text / agent-chat.history / agent-chat.command / agent-chat.steps-in-own  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AgentChatTests, ClaudeSessionSubagentTests, AgentTranscriptTests,
  SessionHistoryTests, CommandOutputTests).

### conversation.woken-agent-ends  [auto]
- Evidence: `dotnet test -c Release --filter "AC=conversation.woken-agent-ends"` (WokenAgentRowTests).

### agent-chat.live  [agent]
- Preconditions: as stage.live; unsent text in `chat-composer`.
- Steps:
  1. Ask for a foreground subagent that says a sentence, sleeps 45 s and says another; click its `agent-<id>` during the sleep -> its
     text and tools are in the page within 2 s, `agent-readonly` names it, `chat-composer` is not in the tree.
  2. Esc -> the lead's conversation, without the subagent's texts; `chat-composer` has the unsent text.
- Evidence: DOM dumps, screenshots.

### roles.status / roles.reader / roles.chat  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ListedRoleTests, AgentListTests, TranscriptReaderTests, TranscriptSourceTests,
  AgentChatTests).

### roles.live  [agent]
- Preconditions: a workspace in the probe repository with a role at work and a terminal's lead that started a background subagent (Driving it).
- Steps:
  1. Look at `status-stage` and the list -> the role with 會議室, the terminal's lead with 終端機, and its subagent.
  2. Click each -> its conversation grows while it works; `agent-readonly`, no message box.
- Evidence: screenshots, DOM dumps.

### quiet.mark / quiet.panel / quiet.stop-subagent / quiet.stop-role  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (QuietAgentTests, OuterAgentTests, QuietPanelTests, ClaudeSessionStopTaskTests, StopRoleTests).

### quiet.live-stop  [agent]
- Preconditions: as stage.live with `--quiet-after 30`; two background subagents in a long sleep, one of which started another one,
  and a role.
- Steps:
  1. Click a quiet `agent-<id>`, `agent-actions-stop`, `agent-stop-yes` -> its row says 你停止了, the other one goes on, the lead says
     that it was stopped.
  2. The same with the role -> the lead's conversation has the message "我停止了會議室的 …" and the lead answers.
- Evidence: screenshots, events.jsonl.

### quiet.popup  [agent]
- Preconditions: 對話 shows; a quiet figure.
- Steps:
  1. Click it -> the whole panel is over the web page.
  2. Open it again and move the window; again and `DetailShowContent`; again and `NavChat` -> it is closed each time.
- Evidence: screen shots, UI trees.

### chat.stop-turn  [auto]
- Evidence: `dotnet test -c Release --filter "AC=chat.stop-turn"` (ChatStopPlaceTests). 停止 of the lead's turn: [conversation.md](conversation.md).

## Gotchas
- After the last agent ends the sentence stays "lead 接著處理中" for up to 30 s, until the lead's next turn begins.
- The list of agents of an old conversation is rebuilt from its events.jsonl; the texts that claude did not send then are missing.
