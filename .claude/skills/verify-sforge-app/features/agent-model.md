# Model of new agents

The title bar button `TopBarModel` ("新 agent：<model>") sets the model of the agents that the app starts from now on:
new chats and workspace leads. The choice is `model` in `<data folder>\settings.json` (`default`, `fable`, `opus`,
`sonnet`, `haiku`; anything else counts as the default) and is passed as `--model <alias>` after `--permission-mode`.
The default passes no `--model`, so claude follows the developer's Claude Code settings.

An agent that runs is never touched. A conversation that resumes gets `--model` with the model its last init line
reported, not the setting: after a `/clear` without a new answer claude would fall back to its default model. One that
never answered starts over with the setting. Subagents follow their lead, meeting roles are started by sforge-cli, and
the note sorter always uses haiku ([quick-notes.md](quick-notes.md)).

A `--model X` or `--model=X` in `--claude-args` comes last on the command line, so it wins for the whole run, also for
resumed conversations. The resumed conversation then reports that model, and keeps it in later runs.

## Entry points
- `TopBarModel`, in the app only (no agent starts from the start screen or the check).
- `AgentModelSetting` (the saved choice and the model of `--claude-args`), read by `AgentSessions` at each start.

## UI map

| AutomationId | What it is |
|---|---|
| `TopBarModel` | Robot icon and "新 agent：<model>", trimmed over 170 DIP; Name and tooltip "新開 agent 的模型：<model>" in full; 8 DIP left of `TopBarLanguage` |
| `ModelMenuHeader`, `ModelMenuScopeText` | 新開 agent 的模型; 已啟動的 agent 和舊對話不變 |
| `ModelMenuDefault` | 預設, second line 跟隨 Claude Code 設定 |
| `ModelMenuFable`, `ModelMenuOpus`, `ModelMenuSonnet`, `ModelMenuHaiku` | The aliases; the check is on the saved choice |
| `ModelMenuNoteText` | Only when `--claude-args` names a model: which one, and that a choice applies once a launch names none |
| `MainSnackbar` | Only for a failed save, and for a pick in a run whose `--claude-args` names a model |

## Cases

### agent-model.setting / agent-model.start-args / agent-model.new-sessions / agent-model.resume / agent-model.menu-pick / agent-model.save-failed / agent-model.launch-override / agent-model.notes-unchanged  [auto]
- `dotnet test Sforge.App.slnx -c Release --filter "AC=<case id>"` (AppSettingsModelTests, ClaudeSessionModelTests,
  AgentModelSessionsTests, NoteSorterModelTests, ModelMenuTests).

### agent-model.live  [agent]
- Preconditions: the Release build launched as [conversation.md](conversation.md) says, with a fresh data folder and
  `--claude-args '--setting-sources project --strict-mcp-config --plugin-dir <the sforge plugin folder>'` (no `--model`).
- Steps:
  1. Pick `ModelMenuHaiku`, start chat A -> its claude's command line has `--model haiku`; its init event reports a haiku.
  2. Pick `ModelMenuSonnet` while A's claude runs -> the same process; A's next answer is still from the haiku.
  3. Start chat B -> `--model sonnet`; it reports a sonnet.
  4. End the app and launch it with the same data folder -> the button reads "新 agent：Sonnet"; a message to A starts
     claude with `--resume` and `--model <the haiku's full name>`, which answers.
- Evidence: command lines (`Get-CimInstance Win32_Process`), the init lines of `sessions/<id>/events.jsonl`, screenshots.

### agent-model.menu-view  [agent]
- Steps:
  1. Start screen and check -> no `TopBarModel`; `TopBarLanguage` where [theme.md](theme.md) says.
  2. In the app -> `TopBarModel` 8 DIP left of `TopBarLanguage`; the menu as in the UI map, readable in both themes.
  3. Keyboard: Tab to the button, Enter -> focus on the checked choice; Down, Enter picks; Esc closes; focus is back on
     the button each time.
  4. Open the language menu while this one is open, and the other way round -> the new menu stays open.
  5. Width 800 -> all three buttons whole, a long repository name trimmed. Inactive window -> dims like `TopBarLanguage`.
  6. `--locale en` -> "New agents: Default" and the English menu.
- Evidence: values read and screenshots.

## Gotchas
- The menu closes when the app loses the focus: open it and read or pick within one PowerShell call.
- A run with `--model` in `--claude-args`, as most cases of other features use, shows that model on the button whatever
  is saved.
