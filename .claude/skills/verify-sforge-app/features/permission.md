# Permission prompts (back end)

When a session the app started needs the developer's permission, claude calls the MCP tool
`mcp__sforge_app__approve`: `sforge-app.exe --mcp-permission --pipe <name> --session <id>`, a stdio MCP server
with no window (`Program.Main`). It hands the request over the named pipe `sforge-app-permission-<app pid>`, whose
DACL allows only the current user, to the running app's `PermissionBroker`. For Bash and PowerShell commands the
broker runs `sforge guard --command <command> --cwd <worktree> --json`: "ask" is Risky with guard's findings,
"allow" is Normal, a guard that cannot run is Risky with its error as the note; other tools are Unchecked, as guard
judges command lines only. AskUserQuestion is Normal, carries its parsed questions, has no session rule, and is answered with
`updatedInput.answers` ([ask.md](ask.md)). The broker raises `PermissionAsked` with the rule "allow for this session" would add
(`SessionRules.For`: Bash `<first word> *`, or the first two words for git, dotnet, npm and other subcommand tools;
none for a chained, substituted or assigning command, PowerShell, or a Risky prompt; other tools the whole tool).
`Answer` returns `{"behavior":"allow","updatedInput":...}`, with `"updatedPermissions":[{"type":"addRules",
"behavior":"allow","destination":"session","rules":[{"toolName":...,"ruleContent":...}]}]` for an allow for the
session, or `{"behavior":"deny","message":...}` to claude. claude keeps such a rule until its process ends. While
it waits the tool sends an MCP progress notification every 60 s (claude gives up after 30 minutes of silence). A
cancelled call raises `PermissionWithdrawn`; an answer that comes after it is refused, and the hub keeps the card in
`HubState.Refused` until 關閉, the end of the session or workspace, or a restart of the app. Without a running app the tool denies at once: "sforge-app is not
running, so the developer cannot be asked."

The same server has `open_task` ([open-task.md](open-task.md)). claude asks `approve` about it in the modes that ask; the
broker allows that request at once, without guard or a card.

## Entry points
- `PermissionBroker` (DI singleton, started in `App.OnStartup`): `PermissionAsked`, `PermissionWithdrawn`, `Answer`.
- `sforge-app.exe --mcp-permission ...` (started by claude through the session's MCP config).

## Cases

### permission.pipe-current-user, ask-allow, ask-deny, risk, progress, app-unreachable, withdrawn  [auto]
- Through the real MCP protocol (the SDK's client on in-memory streams) and a real named pipe:
  `dotnet test -c Release --filter "AC=<case id>"` (`tests/Sforge.App.Core.Tests/Permissions/PermissionTests.cs`).

### permission.session-rule, allow-session  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (`SessionRuleTests`: the rule of each request; `PermissionSessionRuleTests`:
  the tool's `updatedPermissions` through the real MCP protocol and pipe).

### permission-card.unchecked, permission-card.refused  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (`PermissionUncheckedTests`: the risk over the real pipe;
  `PermissionRefusedHubTests`: the hub). The cards themselves: [wait-card.md](wait-card.md).

### permission.mcp-mode  [agent]
- Preconditions: a logged-in claude; the probe repo; the Release build; a session in manual mode (auto mode, the
  default, runs the harmless command of step 1 without asking); see "Live claude" in the verify skill.
- Steps:
  1. Ask the session to run Bash `echo live > perm-live.txt` -> PermissionAsked Normal, no tool process with a
     window; allow -> the file exists.
  2. Ask it to run Bash `git push --force origin develop` -> PermissionAsked Risky with finding `git-push-force`;
     deny "Do not push." -> the agent's tool result contains "Do not push.".
- Evidence: the test output and the `.events.jsonl` files in `SFORGE_LIVE_EVIDENCE`.

## Gotchas
- claude passes only `tool_name`, `input`, `tool_use_id` (and `_meta.progressToken`): a PreToolUse hook's reason
  does not reach the tool, which is why the broker runs `sforge guard` itself.
- A PreToolUse hook answering "ask" sends even an allowed command to the tool.
