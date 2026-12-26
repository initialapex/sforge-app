# Handling what waits in its row, and the way through the detail page

A row of 總覽 ([groups.md](groups.md)) or of the workspace list ([workspaces.md](workspaces.md)) whose matter has a card expands in its
place: the same card, with the same draft, as on the detail page ([wait-card.md](wait-card.md)). Nothing done there changes the current
repository. An answer names repository, workspace (or session) and request; one that does not belong there is not sent, and the
row says so.

- Expands (down arrow): a question, a permission, Open entries that the app's agent can take, manual cases, all judged with the
  lead not told, a failure, an agent that stopped (its whole text and a reply box). Also in a chat without a workspace and in a
  new task. Everything else opens its page as before (right arrow): review stops, a terminal's agent, an open PR, Open entries
  without an app session, ready to close, running, idle.
- 開啟工作區 (開啟對話 of a chat) is on every row of 總覽, 開啟工作區 on every row of the workspace list. Allow is never on a collapsed row.
- One row at a time. A click or Enter on the row expands and collapses it. Esc takes one step back: the countdown, a step inside the
  card, then the row. Nothing asks about typed text: 有草稿 stays on the row. Tab goes from the row into the card and out below it.
- One matter shows, 另有 N 件 counts the rest; on the row 另有 … has a line of its own below the reason. After an answer the next one comes in the same place with the focus on its title,
  where Enter sends nothing. After the last one the row says what was sent and the focus goes to the next row that waits, which
  stays collapsed; from the last row to the first; to the header of a collapsed section without opening it; nowhere when nothing waits.
- A single question sends 5 s after the pick: the focus goes on at once, countdown and 復原 stay on the row. 通過 of a manual case
  keeps the row open until it is written.
- Not sent: the card stays with the reason and the answers. When the row was left by then, its reason reads 回答沒送出：….
- Handled elsewhere (the agent took it back, another screen, the app answered for a merged PR): the row stays open and says how it
  ended; what was typed can be copied; 到下一件 goes on.
- The rows keep their places while one is expanded, as while the list is in use ([waiting.md](waiting.md)); the counts are always
  right. Leaving the page collapses the row. A row the developer expands takes a press at once; a card that comes by itself waits 0.5 s.
- An answer to Open entries sends no line comments of 規格; the card says how many stay there.

The way through the detail page:

- 下一件等你：<title> (`DetailNextWaiting`) and F8 open the next matter in the order of the list the developer came from, round from the
  last to the first, without agents that only stopped. In another repository the button names it and `DetailNextRepoNote` says
  會切換到 …; its first visit shows its environment check when that has something to fix. The focus lands on the title of what waits.
  Nothing else waits: `DetailNextNoneText`, and F8 does nothing. An answer alone never leaves the page.
- F8 on a list moves the focus to the next row that waits and expands nothing. It also works from the web page of the chat panel.
- `DetailBack` reads ‹ 回總覽 or ‹ 回工作區 and returns to the row that opened the page, with the same scroll position, also after several
  F8; when that row is gone, to the one in its place. A page that no row opened goes back to 工作區. Alt+Left does the same, but not in
  a text box or a web page ([textkeys.md](textkeys.md)).

Behind it: `WaitDesk` (what was typed, errors per address) and `WaitPlace` (which card one screen shows) serve the detail page and both
lists; `InPlaceRows` holds the expanded row of a list, `InPlaceUse` its keys and focus.

## AutomationIds

`<k>` is `<r>-<id>`, for a chat or new task `<r>-<session>`; on the workspace list without a group just `<id>`. The parts of a card keep
their `Detail…` and `Check…` ids: only one card shows at a time.

| AutomationId | What it is |
|---|---|
| `Overview{,Chat,Pending}Open-<k>`, `WorkspaceOpen-<k>` | 開啟工作區 / 開啟對話 |
| `WorkspaceToggle-<k>` | The row's own button on the workspace list (on 總覽 the row itself, `OverviewWorkspace-<k>`) |
| `{Overview,OverviewChat,OverviewPending,Workspace}Card-<k>` | What the row shows below itself |
| `{…}Draft-<k>` | 有草稿 on a collapsed row |
| `OverviewUndo-<k>`, `WorkspaceUndo-<k>` | 復原 on the row while an answer counts down |
| `{…}Handled-<k>`, `{…}HandledNext-<k>` | How the matter ended elsewhere, 到下一件 |
| `DetailBack`, `DetailNextWaiting`, `DetailNextRepoNote`, `DetailNextNoneText` | The first line of the detail page |

## Driving notes

- Use the group fixture of [groups.md](groups.md). Rows with prompts need an app session: a real agent ([chat-panel.md](chat-panel.md), Live
  cases) or a scripted claude.
- `sforge ui click` invokes a button without the pointer. For focus, Tab, F8 and Alt+Left send real keys ([send-keys.ps1](../scripts/send-keys.ps1)).
- 通過 and 不通過 need a CLI whose `verify record` has `--commit` ([manual-checks.md](manual-checks.md)).

## Cases

### answer-in-place.expand-one / answer-in-place.which-rows / answer-in-place.same-card / answer-in-place.several / answer-in-place.right-target / answer-in-place.no-blind-allow / answer-in-place.after-send / answer-in-place.undo / answer-in-place.paused / answer-in-place.send-failed / answer-in-place.decision-only / answer-in-place.draft-kept  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AnswerInPlaceTests).

### waiting-list.frozen / waiting-list.handled-elsewhere / waiting-list.late-card  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WaitingListTests).

### next-waiting.detail / next-waiting.lists / detail-back.origin / detail-back.alt-left  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (NextWaitingTests, DetailBackTests). Beyond the cases: DetailRouteTests,
  NextMatterFocusTests, TabIntoCardTests, RowTextTests, and DeferredHubTests: the hub of the app applies an input only after the
  press that gave it, which the other test hubs do not show.

### overview-list.unchanged / detail-page.unchanged  [agent]
- Preconditions: the group fixture, alpha current; rows of beta that failed, stopped, can be closed and have an open PR.
- Steps:
  1. On collapsed rows of beta: 收尾 (cancel, then confirm), 重新啟動 agent, 不用處理, 開啟 PR -> each works, `TopBarRepoName` stays alpha/repo.
  2. Up, Down, Home, End, Right, Left on 總覽 -> as in [groups.md](groups.md); with nothing expanded the list is one Tab stop.
  3. `OverviewWaitingCount`, `NavOverviewCount` and the labels of the repositories agree.
  4. The wait-card, pr-wait, ask and manual-check tests pass.
- Evidence: UI trees, the test output.

### answer-in-place.live  [agent]
- Preconditions: as above, with a real agent (haiku) in a workspace of beta that asks one question of two parts and one permission.
- Steps:
  1. 總覽: `OverviewWorkspace-beta/repo-<id>`, answer, send -> at most 2 clicks to the card; the agent names both answers;
     `TopBarRepoName` alpha/repo.
  2. Expand the permission, allow -> the command ran once.
  3. Workspace list: a decision and a manual verdict of beta -> the agent got the answers; the verdict is in beta's workspace only.
  4. A question with the keyboard only, on 總覽.
- Evidence: UI trees, screenshots, `events.jsonl`, `verify.json`.

### next-waiting.live  [agent]
- Steps:
  1. Scroll 總覽, open a row's workspace, F8 twice, once into the other repository and once from the chat composer -> the right
     workspace each time.
  2. `DetailBack` -> 總覽 with the same scroll position and the focus on the same row.
- Evidence: UI trees with the scroll position, the focused element.

### answer-in-place.look  [agent]
- Steps:
  1. 1280, 985 and 800 wide, 800 high, both themes, both languages: 總覽, the workspace list and the detail page, collapsed and with every
     kind of card -> no cut text, overlap or horizontal scroll bar. The command of a permission and the names of the questions may end
     in … with a tooltip.
  2. 1280x800 -> the first row of 總覽 starts within 20 % of the window's height, within 30 % with a repository that cannot be read.
  3. 800x500, and 150 % -> every button of an expanded card can be scrolled to.
- Evidence: screenshots, bounds in the UI tree.

### answer-in-place.no-focus-steal  [agent]
- Steps:
  1. The app in the background, then the developer typing in 筆記; another workspace asks -> foreground window, caret, text and page
     are unchanged.
- Evidence: the focus before and after.
