# Chat session (back end)

`Sforge.App.Core.Chat`: the app starts and resumes headless claude sessions (APP-22) and reports what happens in
them as `ChatEvent` records (`SessionStarted`, `SessionInitialized`, `TextDelta`, `AssistantText`, `ToolCalled`,
`ToolResult`, `AgentTaskStarted`, `AgentTaskEnded`, `TurnCompleted`, `SessionEnded`, …), raised as `IClaudeSession.EventReceived`. `AgentSessions` feeds
them into the state hub, where the conversation pages read them ([conversation.md](conversation.md)).

Each session is one `claude -p --input-format stream-json --output-format stream-json --verbose
--include-partial-messages --forward-subagent-text (--session-id|--resume) <id> --name <workshop id>-<role> --mcp-config
<data folder>\sessions\<id>\mcp.json --permission-prompt-tool mcp__sforge_app__approve --permission-mode <mode>` process
in the worktree. Every new, resumed and restarted session starts in the default mode: `permissionMode` (`manual`,
`acceptEdits`, `auto`) in `<data folder>\settings.json`, auto before any pick. `SetPermissionModeAsync` switches a
running claude with a `control_request` (subtype set_permission_mode), waits 10 s for the `control_response` of its
`request_id`, and raises `PermissionModeChanged` on success.
The MCP config names this exe in `--mcp-permission` mode (see [permission.md](permission.md)). The environment
loses the variables of a Claude Code host (the sforge-cli `RoleProcessEnvironment` rule). `total_cost_usd` is the
session's total, also across `--resume`; a turn's cost is the difference. `InterruptAsync` ends the running
turn with a `control_request` (subtype interrupt); the process stays and takes the next message. `StopTaskAsync` stops one subagent or background
command the same way (subtype stop_task with its task id, 10 s for the answer). `--claude-args` adds
arguments after the standard ones, for checks. Stop closes stdin and kills the process
tree after 5 s; the app's exit stops every session it started.

claude and everything it starts later (the permission tool, shells, builds, tests, the build servers it starts) run below
normal priority (base priority 6), held by a Windows job object, so a process cannot raise itself. The app and its own
`sforge` and git calls stay at normal (8). A build server that something else started before is not lowered; one that an
agent started serves the developer's builds below normal too, until it ends.

## Entry points
- `ClaudeSessionLauncher.Create(ClaudeSessionSpec)` then `StartAsync`, `SendAsync`, `StopAsync`, `SetPermissionModeAsync` (registered in DI).

## Cases

### chat-session.start-args, resume-args, mcp-config, send, events, turn-cost, stop  [auto]
- The exact argument list, MCP config, stdin line, event order of a recorded turn, per-turn cost and stop
  behavior: `dotnet test -c Release --filter "AC=<case id>"` (`tests/Sforge.App.Core.Tests/Chat/ClaudeSessionTests.cs`).

### chat-session.env-host-removed, env-outside-claude, env-fixed-list  [auto]
- The environment rule: `tests/Sforge.App.Core.Tests/Chat/ClaudeProcessEnvironmentTests.cs`.

### chat-session.interrupt, chat-session.extra-args, chat-session.set-mode  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (ClaudeSessionInterruptTests, AppOptionsClaudeArgsTests).

### chat-session.low-priority, chat-session.priority-held, chat-session.priority-failure  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (InteractiveProcessPriorityTests, InteractiveProcessPriorityHeldTests).

### chat-session.low-priority-live, permission.low-priority-live  [agent]
- Preconditions: a workspace of the probe repo with a small solution of several .NET projects; permission mode 手動; see
  [conversation.md](conversation.md), Live cases.
- Steps:
  1. Ask the agent for two full `dotnet build`s in one command, with an own `MSBUILDNODEHANDSHAKESALT` and
     `-p:SharedCompilationId=<name>` so that it starts its own nodes and compiler server; meanwhile run
     `scripts/agent-priority.ps1 tree -ProcessId <pid of claude>` -> exit code 0: all are at 6 in both builds; the app is at 8.
  2. Allow the command of one permission card and deny another with a reason -> it ran; the agent knows the reason.
- Evidence: the script's output, DOM dumps.

### chat-session.build-time  [agent]
- Preconditions: no other build runs, and no app of this worktree (the build replaces its exe).
- Steps:
  1. `scripts/agent-priority.ps1 build -Pairs 5` -> exit code 0: below normal is at most 10 % slower (median).
- Evidence: the script's output.

### chat-session.live  [agent]
- Preconditions: a logged-in claude; the probe repo; see "Live claude" in the verify skill.
- Steps:
  1. New session, send `Reply with the single word: one.` -> TextDelta and AssistantText contain "one";
     TurnCompleted success, total > 0, turn cost = total.
  2. Stop; resume the same id with that total; send `Reply with the single word: two.` -> SessionInitialized
     reports the same id; turn cost = new total - old total > 0.
- Evidence: the test output and `<test>.events.jsonl` in `SFORGE_LIVE_EVIDENCE`.

## Gotchas
- claude reads stdin as UTF-8 without BOM, one JSON object per line.
- In stream-json input mode claude prints a `system init` line at every turn, so `SessionInitialized` comes once
  per turn, not once per process.
- `total_cost_usd` carries float noise (`0.0016910100000000002`); it is read exactly as decimal, so turn costs
  carry the same digits. Round only for display.
- With `--include-partial-messages` an assistant message arrives as several `assistant` lines, one per content
  block; text also streams as `stream_event` `text_delta` lines before its `assistant` line.
