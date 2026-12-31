# Changelog

## v0.10.0 (2027-01-01)

### Features

- give the test lead its own figure (#98)

### Fixes

- show tables and headings in the stopped agent's card (#96)
- show no markdown marks in summaries and the folded stopped card (#97)

## v0.9.0 (2026-12-31)

### Features

- remove the quick notes and the Issues page (#94)
- show the app version beside the app name; a click copies it (#95)

### Fixes

- show the lead's question without markdown marks in its bubble (#92)
- keep a bold word as bold as its bold title (#93)

### Other changes

- run the live permission test in manual mode (#91)

## v0.8.0 (2026-12-31)

### Features

- show what an agent does now in its bubble (#87)
- show the figures from the start of a task, with a house while the workspace is created (#88)
- give the four roles that review a spec their own figures (#89)

### Fixes

- keep typing in a card's box fast on a large spec (#83)
- name the MR as well as the PR for GitLab users (#84)
- show the texts of the question card as markdown (#85)

### Other changes

- wait for the file writes before a wait-start test ends (#86)
- run one test at a time on the shared view thread (#90)

## v0.7.0 (2026-12-30)

### Features

- stop idle claudes and resume them on the next message (#79)
- open the program to check with 開始驗收 (#81)
- draw the figures 15 times a second (#82)

### Fixes

- ask before running beside an app older than 0.6.0 (#76)
- survive a far reset, end a woken agent's row, open the visitor that waits (#78)
- open a row of the workspace list only with Enter or a click, not when an arrow key moves the focus to it

### Performance

- lower the cost of the app's background reads (#77)
- run claude and its builds below normal priority (#80)

### Other changes

- delete the old status banner's data and the steps under an Agent row (#75)

## v0.6.0 (2026-12-29)

### Features

- judge manual cases on their cards (#65)
- tell in Windows when an agent begins to wait (#66)
- show enough on the card and after a failure to decide (#67)
- show enough on a waiting card to decide, with an undo (#68)
- show what waits as one card, without opening the chat (#69)
- handle what waits in its row, without leaving the list (#70)
- keep the workspace list beside the open workspace, and start work from a start page (#71)
- paste pictures and files, and mark files with @, in one shared message box (#73)
- show what the lead and every agent do, and open each agent's conversation (#74)

### Fixes

- list uncommitted files before closing deletes them (#63), also with sforge CLI 0.7.0, which refuses to delete them unasked
- say truthfully whether something waits for the developer (#64)
- keep an agent working while it waits for a background command (#72)

## v0.5.0 (2026-12-23)

### Breaking changes

- the inbox page is gone: what waits is listed on the overview (a repository group) or the workspaces page, and handled on the detail page (#62)

### Features

- one list of work for every repository: the overview shows each workspace once, what waits on top (#62)
- the workspaces page has a section for each repository of a group (#62)
- start a new task in any repository of a group from one box (#62)
- dismiss a failed chat on the chat page (#62)

### Fixes

- keep every text of the overview, workspaces and detail pages readable in a narrow window (#62)

## v0.4.0 (2026-12-23)

### Features

- pick the model of new agents on the title bar (#56)
- copy buttons on the text blocks of a conversation (#60)
- open the PR or MR page from the inbox and the overview (#61)

### Fixes

- give every task that a chat opens its own lead (#54)
- show an asking agent's questions in one section only (#55)
- update every screen when a workspace is abandoned or closed (#58)
- give a next step when every comment is resolved (#59)
- show a workspace at a review stop as waiting for you (#57)

## v0.3.0 (2026-12-20)

### Features

- Link a chat to its workspace when it enters the worktree, and start a new task from the workspaces page (#43)
- Issues page: list, create, and start a task from the repository's open issues (#48)
- use the app icon with rounder corners (#49)
- Sketch tab and developer review stops while a spec is discussed (#50)
- show the brand icon in the notification area (#52)
- see several repositories together and let an agent read the others (#53)

### Fixes

- keep the sforge guard in auto mode without the plugin (#42)
- never run an agent without the sforge guard, and make the Snackbar action readable (#51)

### Other changes

- talk to the developer in zh-TW (#41)

## v0.2.0 (2026-12-18)

### Features

- status banner on every tab and a short Progress (#27)
- collapse long own messages; answer AskUserQuestion as a question card (#29)
- show a running background subagent in the workshop banner (#34)
- line comments on the spec tab, like a code review (feature F) (#35)
- list finished workshops under 已結束 and open them read-only (#33)
- answer the agent's questions and permissions on the workshop's 概要 (#40)

### Fixes

- passed-check color, answerable Open cards, wrapped options, req markdown (#28)
- keep caret keys of text boxes in the page (#30)
- show either the empty state or the no-match state, never both (#31)
- give Ctrl+N an empty prompt and keep unsent drafts as rows (#32)
- fold a subagent's messages under its Agent call (#36)
- ViewModelRulesTests walker mis-skips the IL switch operand (#37)
- one turn end after a background subagent, and its Agent row runs until it ends (#38)
- fold long agent replies, name the spec badge by its text, show the app's CLI version, keep Ctrl+Enter on one line (#39)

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
