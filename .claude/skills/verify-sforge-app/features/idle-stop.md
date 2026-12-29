# Idle claudes stop and come back

The claude of a conversation stays after it answered. Once it has been idle for the limit the app stops it, with its
language servers and other children, and the next message resumes the conversation (`--resume`). The developer sees nothing
of it: the conversation, its place in the lists and its state (閒置) stay, there is no failure and no notice.

The limit is `idleStopMinutes` in `<data folder>\settings.json`, read at the start of the app: 30 when it is missing or
unusable, 0 for never. No screen shows it. The app looks every 30 seconds, so the stop comes up to 30 s after the limit.

Idle means: no turn, no background subagent, command or Monitor, no prompt that waits, no refused permission card, and no
planned wakeup. claude keeps wakeups only in its process and does not list them, so the app reads them from the results of
ScheduleWakeup, CronCreate and CronDelete (`wakeup` and `wakeupCancelled` in `events.jsonl`). A subagent has only the cron
tools and their results are plain text; a job whose time is not readable there counts as a repeating one. The limit counts from the last
activity or the time of the last one-time wakeup; a repeating cron job keeps its claude until it is deleted.

The resumed claude keeps the mode, the model and the rules of 這段 session 都允許 (`--allowedTools`) of the conversation. Any
other resume, after a failure or a restart of the app, takes the default mode and no rules ([permission-mode.md](permission-mode.md)).

## Entry points
- `IdleStopper` (the timer), `AgentSessions.StopIdleAsync`, `WorkspaceSessions.IdleSince` (the rule), `AppSettings.LoadIdleStop`.

## Cases

### idle-stop.after-limit / idle-stop.never-while-busy / idle-stop.scheduled-wakeup / idle-stop.message-race / idle-stop.quiet / idle-stop.keeps-settings / idle-stop.setting  [auto]
- `dotnet test Sforge.App.slnx -c Release --filter "AC=<case id>"` (IdleStopTests, IdleStopEdgeTests,
  ClaudeSessionWakeupTests, ClaudeSessionSubagentWakeupTests, AppSettingsIdleStopTests, IdleStopNoticeTests).

### idle-stop.live  [agent]
- Preconditions: the Release build launched as [conversation.md](conversation.md) says, with a fresh data folder whose
  `settings.json` is `{"idleStopMinutes":1}`; a C# repository and the csharp-ls plugin, so that claude has a language server.
- Steps:
  1. Ask it to remember a word and to use the LSP tool once; note the process tree of its claude and the memory. Wait 1.5
     minutes after the answer -> claude, csharp-ls and every other child are gone.
  2. Look at the conversation and the list -> 閒置, no failure line, no Windows notice; nothing moved.
  3. Ask for the word -> the right answer from one new claude with `--resume`, the same `--permission-mode` and model.
- Evidence: process lists with private memory, `events.jsonl`, the time to the first text, screenshots.

### idle-stop.live-busy  [agent]
- Preconditions: as above.
- Steps:
  1. Ask for a background command of 3 minutes and an end of the turn -> the same claude is there after 2 minutes and tells the end.
  2. Ask for a ScheduleWakeup in 2 minutes -> the same claude is there and the wakeup fires.
  3. Let a subagent plan a recurring CronCreate job -> `events.jsonl` has its `wakeup`, and the claude is there after 2 minutes;
     then have the job deleted.
  4. Wait 1.5 minutes more -> claude is gone.
- Evidence: process lists, `events.jsonl`, screenshots.
