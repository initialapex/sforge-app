# Bridge

The chat panel's web page (`https://sforge-ui.invalid/chat/index.html`, files from `src/Sforge.App.Web`) talks
to C# only through the WebView2 message channel, JSON `{ "type": ... }`. On load the page sends `ready`; C#
answers `init` with theme, locale and the whole string table; the page shows a "bridge test" view with what it
received and answers `init-ack`; C# then shows the connected status. Later `theme` messages switch the page's
theme. Navigation to any other origin is blocked.

## Entry points
- App start (the chat panel loads the page).

## Cases

### bridge.roundtrip  [agent]
- Preconditions: app launched with `--locale zh-TW`.
- Steps:
  1. Count the string entries with the command in the verify skill (Drive) -> N.
  2. Wait for the handshake -> `sforge ui wait ChatPanelStatus --match "網頁已連線"` -> "網頁已連線 · zh-TW ·
     <light|dark> · N 個字串" (theme as Windows has it).
  3. Look at the page -> screenshot -> the page shows "橋接測試" and "收到 N 個字串 · zh-TW · <theme>", the same
     values as the status (C# sets the status only from the page's `init-ack`).
- Evidence: the output of the count command, `sforge ui read ChatPanelStatus` output, and the screenshot of the window.

## States
default: connected / loading: "正在連線網頁…" until the page answers / error: "網頁無法載入：<reason>" when
WebView2 is missing or the page fails / empty, disabled: n/a

## Gotchas
- The page's text is not in the UI Automation tree (the `ChatWebView` pane shows only "chat"); prove what the
  page received through `ChatPanelStatus` plus the screenshot.
- The number of strings changes whenever `Strings.cs` changes: never write it into a case; count it from the
  source as the verify skill says, and match the pattern in waits.
