# Editing keys in text boxes

In every text box of the app the caret keys only edit the text: Home, End, Page Up, Page Down and the arrows, alone
or with Shift, Ctrl or Alt, move the caret or the selection and never switch the page. This holds for the WPF
TextBoxes (they handle the keys themselves) and for the fields of the web pages (the conversation beside the workspace list and the one of the 對話 page).

The web pages are app screens, not a browser: WebView2's browser keys are off (`AreBrowserAcceleratorKeysEnabled`),
so F5, Ctrl+R, Alt+Left/Right, Ctrl+P and Ctrl+F do nothing there. Other keys of the page still reach the app, so
Ctrl+N from a composer opens a new chat and F8 goes to the next matter that waits. Outside text boxes WPF's own keys stay: with the focus on a rail item, Up
and Down move between pages.

How: WebView2 raises every key the page does not consume as PreviewKeyDown and a bubbling KeyDown on itself, and the
browser drops a key WPF marks handled. A TabControl (the navigation rail) takes Home and End. `AppWebView`, made by
`BridgedWebView`'s only factory, does not re-raise KeyDown or KeyUp for the caret keys.

## Cases

### textkeys.web-page-keys-stay
- level: auto
- The app's web view on the middle tab of a TabControl: Home, End, PageUp, PageDown and the arrows forwarded as the
  WebView2 control does keep the tab, stay unhandled, and do not reach the window; Escape reaches the window.
- evidence: `AppWebViewKeyTests`

### textkeys.chat-page-composer
- level: agent
- The 對話 page composer with two lines and the caret in the middle: each of the 22 chords of
  `scripts/web-key-probe.ps1 -Page page` keeps NavChat and the focus in `chat-composer`; Home/End go to the line
  bounds, Shift selects, Ctrl+Home/End go to the text bounds.

### textkeys.chat-panel-composer
- level: agent
- The composer beside the workspace list (after `WorkspaceChat-<id>`): the same chords with `-Page panel` keep
  NavWorkspaces and move the caret the same way.

### textkeys.wpf-textboxes
- level: agent
- `ChatSearchTextBox` with one line: the chords of `scripts/key-probe.ps1` keep NavChat and the focus in the box.
  Shift+Down leaves a single-line WPF TextBox's caret where it is (Shift+Up selects to the start): WPF's own behavior.

### textkeys.browser-keys-off
- level: agent
- With a marker set in the page beside the workspace list (`window.__mark = 1`) and the focus in its composer: F5, Ctrl+R, Alt+Left and
  Alt+Right keep the marker and the address (add a history entry first to give Back and Forward somewhere to go).
  Ctrl+N in the composer selects NavChat with a new chat.

### textkeys.outside-keep
- level: agent
- Focus on `NavWorkspaces` (UI Automation SetFocus), Down (real key) -> `NavIssues` is selected.

## Driving notes

- Real keys only, through [scripts/send-keys.ps1](../scripts/send-keys.ps1) (it refuses while the desktop is
  locked). The probes focus the box through UI Automation, set its text and caret, press one chord, and read the
  page again; a chord that switched the page is undone before the next one.
- `web-key-probe.ps1` needs the DevTools port of the run (`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`). It never sends
  the composer; do not add Enter or Ctrl+Enter to its key list. Now and then a chord reads back an unchanged caret:
  press it again before you call it a failure.
