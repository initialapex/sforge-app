# Tasks that a chat opens (open_task)

Every claude session of the app has the MCP tool `mcp__sforge_app__open_task(request, repository?)`, served beside
`approve` by the same `sforge-app.exe --mcp-permission` process ([permission.md](permission.md)). One call opens one task:
the app starts a new lead as the start page does ([home.md](home.md); same first message, same row, [workspaces.md](workspaces.md)),
so the task gets a workspace with a conversation of its own. The page, the selected row and the calling chat stay as they are.

`repository` is the folder name or full path of the caller's own repository (the default) or another one of the open
group; a name that two of them share is refused with their paths. claude reads
`{"opened":true,"session":"<id>","repository":"<path>"}` or `{"opened":false,"error":"<reason>"}`: a repository outside
the group, an empty request, an unknown caller, a lead that did not start (its chat has 再試一次), or no running app. One
failed call does not affect the others. No permission mode asks about the call: the broker allows `open_task` at once,
because the tool's description tells the agent to have the split confirmed first.

## Entry points
- `PermissionTool` (the tool), `PermissionBroker.Tasks` -> `AgentSessions.OpenTaskAsync` (Sforge.App.Core).

## Cases

### open-task.same-repo / open-task.group-repo / open-task.refused / open-task.start-failure / open-task.mcp  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (OpenTaskTests, OpenTaskToolTests).

### open-task.live  [agent]
- Preconditions: a logged-in claude with haiku, the probe repository, the app launched as
  [conversation.md](conversation.md) says (its `$claudeArgs` loads the plugin); a chat on the 對話 page, set to 手動確認.
- Steps:
  1. Ask it to open two tiny tasks with `open_task`, the split already confirmed -> two calls with `opened: true`, no
     permission card, the same page and conversation; the 工作區 page has two new rows.
  2. Both leads made their workspace -> `WorkspaceState-<id>` of each, and no 終端機 in the row's tooltip.
  3. `WorkspaceChat-<id>` of each -> its own conversation, whose first message is that task's request.
  4. A message in one -> the same claude process answers; `events.jsonl` of the other and of the first chat do not change.
- Evidence: screenshots, the page's text, the three `events.jsonl`.

## Gotchas
- The new leads start in the default permission mode, which is the last one picked: after 手動確認 they stop on cards for
  their own calls. Allow those, or switch the leads to 自動.
