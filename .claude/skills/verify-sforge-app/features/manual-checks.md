# Manual checks (cards of 驗收)

On 驗收 of a live workspace each manual case is a card (`Views/ManualCheckCards.xaml`) that the developer judges there.
The cards, their pinned versions and their drafts belong to `ManualCheckDesk`, not to the page, until the app ends. A
finished workspace keeps the read-only rows of [detail.md](detail.md). Cases are judged in phase verify, integrate and pr;
before that the cards read 驗證階段才檢查. They wait for the developer only while no lead or agent of the workspace works, the terminal's
included; a background command alone does not hold them back, since it may be the program to look at.

A project with a run command has a line about the program above the cards: [open-program.md](open-program.md).

- Card: result chip, `CheckCommit-<id>` (the version checked, HEAD when the card first came into sight), given, steps
  (做什麼 / 應該看到什麼, stacked below a card width), then the folded `CheckEvidenceToggle-<id>` or `CheckEvidenceEmpty-<id>`.
  An agent's INCONCLUSIVE is what it saw (`CheckObservation-<id>`), no verdict; its FAIL shows without buttons.
- 通過: `CheckStatus-<id>` 已記為通過 with `CheckUndo-<id>` for 5 s, then it is written. Leaving the tab, page or workspace,
  the tray, the end of the app, or 通過 on another card writes it at once.
- 不通過…: `CheckSeen-<id>` is required; `CheckFailSend-<id>` (Ctrl+Enter) writes it, `CheckFailCancel-<id>` (Esc) keeps the text.
- The app runs `sforge verify record <case> PASS|FAIL --by developer --commit <full sha> [--note]`. When HEAD moved,
  nothing is written: `CheckStale-<id>`, and `CheckRepin-<id>` moves this card alone to the new version. A commit that
  changes nothing in `.sforge` shows after up to about a minute; the CLI refuses the old version meanwhile.
- `CheckError-<id>` stays until a retry works or it is closed. A CLI without `--commit` in `verify --help` shows
  sforge CLI 太舊 with its version, and nothing can be judged.
- `CheckRejudge-<id>` 改判… for the developer's own results; `CheckRejudgeCancel-<id>` keeps the result.
- A button that has just appeared takes no click, Enter or Space for 0.5 s.

`ChecksHandoff`, the line below the cards, once all are judged: the lead's app session is told by itself; not delivered, also when it ends before it answers ->
`ChecksHandoffRetry`; no session -> `ChecksHandoffStart` 啟動 agent 繼續; a lead at work or waiting in a terminal -> the
sentence (the value of `ChecksHandoffMessage`, not its name) and `ChecksHandoffCopy`; an idle one, which the app cannot tell from a closed terminal ->
the same, with a quiet `ChecksHandoffStart` 終端機已關閉，改由 app 啟動. Until the lead was told or the sentence copied, the
workspace waits (驗收都記下來了，但 lead 還沒收到, `status-go` 前往驗收); `.sforge/check-handoff.json` keeps that over a restart.

## How to drive

Never judge a case of a real worktree: it writes a developer's verdict. Use the fixture of [detail.md](detail.md) with
manual cases, `verify record <case> INCONCLUSIVE --by verifier --note "..."`, and an image and a text file in
`.sforge/evidence/<case>/`. Pass `--sforge` a CLI whose `verify --help` lists `--commit`.

| AutomationId | What it is |
|---|---|
| `Check-<id>` | The card; it takes the focus from `status-go` 前往驗收 or 開始驗收 |
| `CheckEvidenceFile-<id>-<n>`, `CheckEvidenceOpen-<id>` | An evidence file (n from 1), its folder; both open with the default program |
| `CheckPass-<id>`, `CheckFail-<id>`, `CheckRetry-<id>`, `CheckErrorClose-<id>` | 通過, 不通過…, 重試, 關閉 |
| `ChecksHandoffText` | What the lead knows |

## Cases

### manual-check.card-content  [agent]
- Preconditions: phase verify, two manual cases without a result at HEAD, one with a screenshot and a log file.
- Steps:
  1. Open 驗收 -> each card has `CheckCommit` (HEAD's short commit), given, steps, `CheckPass` and `CheckFail`.
  2. The one with evidence has `CheckEvidenceToggle`, folded; the other `CheckEvidenceEmpty`.
  3. `CheckEvidenceToggle` -> two `CheckEvidenceFile`, with the kind and the log's size; one opens in its default program.
  4. Width 800, then the dark theme ([theme.md](theme.md)) -> no text is cut or hard to read.
- Evidence: UI tree, screenshots.

### manual-check.keyboard  [agent]
- Steps:
  1. Tab -> evidence, 不通過…, 通過, the next card; the focus is always visible.
  2. Enter on `CheckPass` -> the focus is on `CheckUndo`; Enter again at once does nothing.
  3. Judge the other card 不通過 with the keyboard only.
  4. Commit in the worktree while the focus is elsewhere -> `CheckStale` shows and the focus stays.
- Evidence: the focused AutomationId per step, `verify.json`.

### manual-check.start-button  [agent]
- Preconditions: the first manual case is judged, the second is not.
- Steps:
  1. On 概要, `status-go` 前往驗收 -> 驗收, the second card in view and focused.
  2. Again on 驗收 -> the same card flashes and is focused.
  3. Enter right after -> `verify.json` is unchanged.
- Evidence: the focused AutomationId, screenshots, the hash of `verify.json`.

### manual-check.cli-binds-commit  [agent]
- Preconditions: a CLI with `--commit`; 驗收 shows version A.
- Steps:
  1. Commit B, `CheckPass` at once, wait 5 s -> no result at B; `CheckStale`.
  2. `CheckRepin`, `CheckPass`, wait 5 s -> a PASS by developer at B's full sha.
- Evidence: `verify.json`, screenshots.

### manual-check.pass-undo / manual-check.one-countdown / manual-check.leave-writes-now / manual-check.leave-scope / manual-check.fail-needs-note / manual-check.record-command / manual-check.head-moved / manual-check.return-version / manual-check.old-cli / manual-check.error-stays / manual-check.rejudge / manual-check.observation / manual-check.no-pass-all / manual-check.card-reuse  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (CheckRecorderTests, ManualCheckWaitTests,
  ManualCheckCardTests, ManualChecksHandoffTests, ManualCheckCardViewTests).

### manual-check.notify-lead / manual-check.notify-failed / manual-check.agent-dies / manual-check.no-session / manual-check.terminal-lead / manual-check.idle-terminal-lead / manual-check.undelivered-waits  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ManualChecksHandoffTests, ManualCheckWaitTests).
