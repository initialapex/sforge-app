# Changelog

## v0.1.0 (2026-12-17)

### Features

- Screen A: open a folder and check the setup (#3)
- headless claude sessions and MCP permission back end (#4)
- Workspace list (B) and the shared app state hub (#5)
- clone a repository from a remote (#6)
- custom title bar in place of the Windows title bar (#8)
- add the workspace details slice (req show and verify list per workspace) (#9)
- show the workspace detail page from the list (#10)
- show what needs the developer, most urgent first (#11)
- talk with a workspace's agent in the chat panel (#12)
- apply the sforge brand to the README, icon, title bar and start screen (#17)
- read-only decision cards without an app session, send answers to the app's agent with one (#20)
- pick the UI language on the title bar and remember it (#19)
- start chats from the app's 對話 page (#23)
- quick notes from the tray, sorted by an agent in the background (#24)
- abandon a workspace from the app (#25)
- run sessions in auto mode, switch the permission mode, allow a rule for the session (#26)

### Fixes

- capture the whole window at high DPI and derive the string count (#7)
- show one agent state everywhere and keep a failure after a restart (#13)
- say when a copy did not reach the clipboard (#14)
- show each agent's real state when a terminal's agent works beside the app's (#15)
- resume the conversation that was current after /clear (#16)
- never lose the quiet relist, and make two flaky Core tests deterministic (#21)
- test(hub): wait for the end of timer-started lists instead of 150 ms (#22)

### Other changes

- initialize repository
- set up sforge (#1)
- v0.1 spikes (WebView2 airspace, permission timeout) and project skeleton (#2)
- build(release): version from git tags and the win-x64 release zip (APP-11) (#18)
