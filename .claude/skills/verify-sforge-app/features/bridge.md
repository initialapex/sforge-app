# Bridge

The web page of the conversations (`https://sforge-ui.invalid/chat/index.html`, files from `src/Sforge.App.Web`) talks
to C# only through the WebView2 message channel, JSON `{ "type": ... }` (`Sforge.App.Core/Bridge`). On load the page
sends `ready`; C# answers `init` with theme, locale and the whole string table; the page writes them on its `html`
element (`lang`, `data-theme`, `data-string-count`) and answers `init-ack`; C# then sends the conversation
([conversation.md](conversation.md)). `WebContent` answers every request on the page's origin: the files of the web folder, and
below `/sent/` a picture of a sent message, which the page names by its place in the conversation, never by a path. Later `theme` messages switch the page's theme. An unknown or malformed message is
dropped and logged. Navigation to any other origin is blocked.

## Entry points
- The first visit of the workspaces page in a run loads the page beside its list (`ChatWebView`); entering a repository loads
  that of the 對話 page (`ChatPageWebView`).

## Cases

### bridge.roundtrip  [agent]
- Preconditions: app launched with `--locale zh-TW` and a DevTools port, a conversation shown beside the list (see the verify skill, Launch).
- Steps:
  1. Count the string entries with the command in the verify skill (Drive) -> N.
  2. `chat-page.ps1 -Expr "JSON.stringify([document.documentElement.lang, document.documentElement.dataset.theme,
     document.documentElement.dataset.stringCount])"` -> `zh-TW`, the theme Windows has for apps, and N.
  3. `sforge ui tree` -> `ChatWebView`, no `ChatStatus` (C# hides it only after the page's `init-ack`).
- Evidence: the output of the count command, the page's values, the tree.

## States
default: connected / loading: "正在連線網頁…" until the page answers / error: "網頁無法載入：<reason>" when
WebView2 is missing or the page fails / empty, disabled: n/a

## Gotchas
- The page's text is not in the UI Automation tree (the `ChatWebView` pane shows only "chat"): read the page through
  DevTools.
- The number of strings changes whenever `Strings.cs` changes: never write it into a case; count it from the
  source as the verify skill says, and match the pattern in waits.
