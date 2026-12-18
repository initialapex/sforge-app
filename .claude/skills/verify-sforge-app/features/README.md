# sforge-app feature map

Current behavior of the app, one file per user-visible feature. Case ids are `<feature>.<case>`, the same ids
that tests (`[Trait("AC", ...)]`), req files and PRs use.

| Feature | File | Cases |
|---|---|---|
| Shell: navigation and chat panel | [shell.md](shell.md) | shell.navigation, shell.chat-panel |
| Title bar, window buttons and the repository menu | [titlebar.md](titlebar.md) | titlebar.maximized-inset, titlebar.texts, titlebar.palette, titlebar.window-title, titlebar.repo-menu-commands, titlebar.bar-colors, titlebar.start-layout, titlebar.app-layout, titlebar.hit-areas, titlebar.logo, titlebar.maximize-restore, titlebar.minimize, titlebar.close, titlebar.repo-menu, titlebar.window-title-app, titlebar.mouse-window, titlebar.snap-layouts, titlebar.look-and-menu |
| Bridge between C# and the web pages | [bridge.md](bridge.md) | bridge.roundtrip |
| Chat panel (screen E): a conversation with a workspace's agent | [chat-panel.md](chat-panel.md) | transcript.entries, transcript.tool-line, transcript.state, chat.start, chat.send, chat.stop, chat.permission, chat.focus, chat.messages, chat.history, app.close-while-running, chat.live-turn, chat.live-permission, chat.live-stop, chat.live-resume, chat.failed-session, chat.sanitize, chat.live-close, chat.collapse-own, thread.subagent-parse, thread.subagent-fold, thread.subagent-detail, thread.subagent-history, chat.typing-subagent, thread.subagent-live, thread.empty-turn, thread.agent-running, thread.agent-history, thread.turnend-live |
| AskUserQuestion: the question card (chat and inbox) | [ask.md](ask.md) | ask.parse, ask.answer-wire, ask.transcript, ask.inbox, ask.chat-answer, ask.live-chat, ask.live-inbox |
| Issues: the tracker's open issues, create one, start a task from one | [issues.md](issues.md) | cli.issue-list, cli.issue-show, cli.issue-create, issues.task-prompt, issues.page-states, issues.rows, issues.filters, issues.refresh-triggers, issues.detail, issues.start-task, issues.create, shell.issues-nav, issues.live, issues.live-too-old |
| Chats: the 對話 page, prompting without a workspace | [chats.md](chats.md) | chats.new-in-main, chats.link-workspace, chats.list, chats.draft, chats.kept, chats.delete, chats.search, chats.failed-readonly, chats.enter-parse, chats.link-on-enter, chats.link-on-enter-later, chats.link-only-chats, chats.page, chats.opens-workspace, chats.link-live, chats.look |
| Theme and language (the language menu) | [theme.md](theme.md) | theme.follow-windows, strings.plural, startup.options, startup.bad-option, language.resolve, language.settings-file, language.menu, language.restart, language.titlebar-button, language.persist, language.restart-now |
| Start screen: open a folder | [start.md](start.md) | start.recent-list, start.machine-line, start.drop-folder, start.screen, start.logo-card, start.drag-drop |
| Brand: icon, mark, logo, README logo, notices | [brand.md](brand.md) | brand.drawings-match-svg, brand.render-no-seams, readme.logo, brand.notices, brand.exe-icon, brand.window-icon, readme.github-themes, brand.live-dpi-theme |
| Clone from a remote | [clone.md](clone.md) | clone.address-parse, clone.form, clone.progress-parse, clone.failure-kind, clone.run, clone.host-keys, clone.flow, clone.entry, clone.https, clone.cancel, clone.ssh-first-host, clone.ssh-host-changed |
| Chat session (back end) | [chat-session.md](chat-session.md) | chat-session.start-args, chat-session.resume-args, chat-session.mcp-config, chat-session.env-host-removed, chat-session.env-outside-claude, chat-session.env-fixed-list, chat-session.send, chat-session.events, chat-session.turn-cost, chat-session.stop, chat-session.interrupt, chat-session.extra-args, chat-session.set-mode, chat-session.live |
| Permission prompts (back end, no screen) | [permission.md](permission.md) | permission.pipe-current-user, permission.ask-allow, permission.ask-deny, permission.risk, permission.progress, permission.app-unreachable, permission.withdrawn, permission.session-rule, permission.allow-session, permission.mcp-mode |
| Permission mode and allow for the session (chat composer, inbox card) | [permission-mode.md](permission-mode.md) | permission-mode.default, permission-mode.start-default, chat-mode.pick, chat-mode.pick-idle, permission.session-offer, permission-mode.live, permission-mode.switch-failed-view |
| Environment check and the top bar | [envcheck.md](envcheck.md) | envcheck.items, envcheck.enter-rule, envcheck.app-fix, envcheck.terminal-fix, envcheck.cli-problem, envcheck.ready-repo, envcheck.fresh-repo, envcheck.not-a-repo, envcheck.cli-too-old, cli.exe-locator, cli.json-client, startup.repo-option |
| Workspace list (screen B) and the state hub | [workspaces.md](workspaces.md) | hub.snapshot-changes, hub.list-failure, hub.dispatch, cli.list-fields, workspaces.refresh-triggers, workspaces.file-watch, workspaces.rows, workspaces.page-states, shell.landing, app.workspace-source, workspaces.list, workspaces.live-update, cli.req-show, cli.verify-list, hub.details, details.read-triggers, details.concurrency, workspaces.file-watch-verify, workspaces.badges, workspaces.app-agent, workspaces.terminal-mark, agent-state.both-agents, agent-state.leftover, agent-state.failure-restored, agent-state.live-working, agent-state.live-failure, agent-state.live-terminal, agent-state.terminal-sessions, agent-state.own-ids, agent-state.resumed-in-terminal, agent-state.both-active, cli.list-sessions, workspaces.relist-active, workspaces.quiet-relist, workspaces.quiet-after-run, agent-state.live-two-agents, agent-state.live-interrupt, agent-state.live-own-ids, agent-state.live-older-cli, workspaces.state-before-hook, workspaces.new-task-send, workspaces.new-task-first-message, workspaces.new-task-unavailable, workspaces.empty-text, workspaces.pending-row, workspaces.pending-to-workspace, workspaces.pending-failed, workspaces.pending-waiting, workspaces.pending-remove, workspaces.pending-kept, workspaces.pending-retry-resend, workspaces.new-task-live, workspaces.new-task-look |
| Workspace detail (screen D) | [detail.md](detail.md) | detail.entry, detail.default-tab, detail.header, detail.app-agent, detail.header-actions, detail.gone, detail.read-states, detail.tab-badges, summary.now-card, summary.goal-numbers, summary.progress, now-card.app-session, now-card.failed, spec-tab.content, verify-tab.content, detail.locale, detail.open, detail.live, detail.buttons, cli.abandon, abandon.preview, abandon.run, agent-sessions.end-workspace, detail.abandon-button, detail.abandon-dialog, detail.abandon-confirm, detail.abandon-live, detail.abandon-live-app-agent, verify-tab.passed-note-muted, spec-tab.open-answerable, spec-tab.open-read-only, spec-tab.open-locked, spec-tab.open-unformatted, markdown.subset, markdown.link-opens, markdown.sections, subagent.stream-events, subagent.transcript, subagent.app-banner, subagent.several, subagent.terminal-banner, subagent.other-screens, subagent.live-app, subagent.live-terminal |
| Inbox (screen C): what waits for the developer | [inbox.md](inbox.md) | inbox.hub-permissions, inbox.hub-sessions, inbox.hub-drafts, inbox.hub-merges, inbox.agent-sessions, inbox.permission-live, inbox.merge-rule, inbox.merge-triggers, inbox.sections, inbox.permission-card, inbox.failed-card, inbox.failure-restored, inbox.failure-dismissed, inbox.open-conversation, inbox.terminal-wait, inbox.cards, inbox.hub-sent, inbox.card-answerable, inbox.card-send, inbox.card-sent, inbox.card-send-failed, inbox.card-send-confirm, inbox.verify-item, inbox.close-item, inbox.page-states, inbox.rail-count, inbox.landing, inbox.live, inbox.live-answer, inbox.live-send, inbox.live-close, inbox.live-landing-empty, decision-card.long-option-wraps |
| Quick notes: tray, floating icon, note box, sorter, Notes page | [quick-notes.md](quick-notes.md) | notes.folder, notes.save-first, notes.sorted-move, notes.unsure, notes.sort-failed, notes.resume-pending, notes.one-at-a-time, notes.candidates, notes.markdown, notes.edit, note-sorter.claude-run, note-sorter.live, note-box.enter, note-box.draft, note-box.save-failed, tray.close-hides, tray.exit, floating.place, notes-page.tabs, notes-page.search, notes-page.done, notes-page.edit, notes-page.pending, start.notes, quick-notes.app-flow, quick-notes.tray |
| Editing keys in text boxes, browser keys off in web pages | [textkeys.md](textkeys.md) | textkeys.web-page-keys-stay, textkeys.chat-page-composer, textkeys.chat-panel-composer, textkeys.wpf-textboxes, textkeys.browser-keys-off, textkeys.outside-keep |
| Copying to the clipboard, and a refused write | [clipboard.md](clipboard.md) | clipboard.write-refused, clipboard.repo-menu-failure, clipboard.clone-failure, clipboard.envcheck-feedback, clipboard.live |
| Release: version from git tags and the release zip | [release.md](release.md) | build.tests-pass, version.from-tag, package.zip, package.runs |

## Common preconditions

- Built with `dotnet build -c Release`; launched as the verify skill says, with `--data-dir` under
  `.sforge/scratch/`, an explicit `--locale`, and, to reach the app itself, `--repo` this worktree with
  `--sforge` a CLI that has `doctor`.
- WebView2 runtime installed (Windows 11 has it).

## Driving conventions

- `sforge ui` with AutomationIds only. Wait until `ChatPanelStatus` is gone before driving anything that needs
  the web page, and read the page with `scripts/chat-page.ps1`.
- One instance per run; close it with `sforge ui close`. Closing the main window only hides it to the tray, so
  `sforge ui close` ends the process by force (quick-notes.md).

## Proof rules

- A case is PASS only when every step's observable result was seen in this run, with evidence in
  `.sforge/evidence/<case id>/`.
- Auto cases are proven by their tests (`dotnet test -c Release --filter "AC=<case id>"`). The filter runs both
  test projects; the one without tests for that case prints "No test matches the given testcase filter". That
  line is harmless: the case passes when the other project reports its tests passed.
