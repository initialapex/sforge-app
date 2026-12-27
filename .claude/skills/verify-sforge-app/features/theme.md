# Theme and language

The app follows the Windows light/dark setting and switches live when Windows changes; the web pages switch with
it through a `theme` message. The UI language of a run is fixed at start-up: `--locale` when given, else the choice
saved in the title bar's language menu (`<data-dir>\settings.json`, `{"locale": "system" | "zh-TW" | "en"}`), else
the Windows display language (Traditional Chinese cultures show zh-TW, every other one English). A new choice applies
at the next launch; the Snackbar offers "restart now". All texts come from
`src/Sforge.App.Core/Localization/Strings.cs`; English plurals are chosen by the number.

The Snackbar's bar has the other theme's colors (dark in the light theme, light in the dark one), so its action text has
a color of its own, `App.Brush.SnackbarAction` in `Themes/Palette.*.xaml`: at least 4.5:1 on the bar and under the pointer.

## Entry points
- Windows Settings > Personalization > Colors (light/dark).
- Windows display language, the `--locale zh-TW|en` start-up option, or `TopBarLanguage` on the title bar.
- `--data-dir <folder>` start-up option (where the app writes its files); a bad option shows an error dialog and
  exits with code 2.

## Cases

### theme.follow-windows  [auto]
- Steps:
  1. Windows light -> app light; dark -> dark.
  2. Windows changes while running -> the app switches and attached pages get a `theme` message.
- Evidence: `dotnet test -c Release --filter "AC=theme.follow-windows"` (ThemeServiceTests, ChatPanelViewModelTests).

### snackbar.action-contrast  [auto]
- Steps:
  1. The main window in light and in dark -> the action text is at least 4.5:1 on the Snackbar and on its hover color.
- Evidence: `dotnet test -c Release --filter "AC=snackbar.action-contrast"` (SnackbarActionColorTests).

### snackbar.action-look  [agent]
- Steps, in light and in dark (Gotchas):
  1. Pick the other language in `TopBarLanguage` -> `MainSnackbar` with `MainSnackbarAction`: the text is readable, also
     under the pointer.
  2. The same on the 對話 page and on 工作區 -> the narrow bar over the list pane, the action below the text, as readable.
  3. Click the action -> it runs (here the app restarts).
- Evidence: screenshots of both bars in both themes.

### strings.plural  [auto]
- Steps:
  1. English `{0} comment|{0} comments` with 1 and 3 -> "1 comment", "3 comments"; zh-TW -> one form.
- Evidence: `dotnet test -c Release --filter "AC=strings.plural"` (StringsTests).

### startup.options  [auto]
- Steps:
  1. No arguments -> data under `%USERPROFILE%\.sforge\app`; `--data-dir X --locale zh-TW` -> data under
     `X\webview2`, zh-TW UI; a known option without a valid value -> `AppOptions.Parse` throws with the reason.
- Evidence: `dotnet test -c Release --filter "AC=startup.options"` (AppOptionsTests).

### startup.bad-option  [agent]
- Preconditions: the built exe; no instance of this run open.
- Steps:
  1. `& $sforge ui launch $exe --args "--locale fr" --timeout 15`, `& $sforge ui tree` -> Window "sforge-app" with
     Text #65535 "--locale takes zh-TW or en, not 'fr'." and Button #2 "OK"; no main window.
  2. `& $sforge ui click 2` -> the process ends about 2 s later (it shuts the host down first): wait
     (`Start-Sleep -Seconds 3`) before `sforge ui doctor` reports no running app or the PID check runs.
  3. Exit code, for each of `--locale fr`, `--locale`, `--data-dir` -> as "Launches that must fail" in the
     verify skill -> exit code 2.
- Evidence: tree.txt of the dialog, the exit codes.

### language.resolve / language.settings-file / language.menu / language.restart  [auto]
- Steps: --locale, else the saved choice, else Windows; settings.json read and write (anything unusable follows
  Windows, a failed write keeps the old choice); the menu's checks, notes, Snackbars and failed save; restart now
  asks only while app-started agents work or wait, stops their turns first, and starts the app without `--locale`
  and with `--repo` of the open folder.
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` over both test projects (LanguageResolveTests,
  AppSettingsTests, LanguageMenuTests, RestartArgumentsTests, LanguageRestartTests).

### language.titlebar-button  [agent]
- Preconditions: new `--data-dir`, `--locale zh-TW`.
- Steps:
  1. Start screen -> `TopBarLanguage` "介面語言：繁體中文" (text 中文), 12 DIP left of `TitleBarMinimize`; click it ->
     `LanguageMenuHeader` 介面語言, `LanguageMenuSystem` 跟隨 Windows (second line 目前是 <Windows language>),
     `LanguageMenuZhTw` 繁體中文, `LanguageMenuEn` English, `LanguageMenuNoteText` "這次啟動用 --locale zh-TW 固定語言，
     這裡的選擇從下次啟動開始。"; the saved choice has the check mark and bold text.
  2. In the app with `--repo` -> `TopBarLanguage` 8 DIP left of `TopBarEnvironment`; the same menu.
- Evidence: trees and screenshots of the open menu on both screens.

### language.persist  [agent]
- Preconditions: new `--data-dir`, no `--locale`.
- Steps:
  1. Pick the language that the Windows display language does not give -> Snackbar Text "介面語言改成 …，下次啟動時套用。"
     / "UI language set to …. It applies at the next launch." and `MainSnackbarAction`; settings.json holds it;
     the reopened menu shows it checked and the note 已儲存，下次啟動時套用。 / Saved. It applies at the next launch.
  2. Close and launch again with the same `--data-dir` -> `TitleBarClose` and `TopBarLanguage` in that language.
  3. Pick follow Windows, relaunch -> the Windows display language again.
- Evidence: settings.json, trees before and after each relaunch.

### language.restart-now  [agent]
- Preconditions: `--repo` this worktree, `--sforge` 0.3.0 or later, new `--data-dir`, `--locale zh-TW`, no chat
  started.
- Steps:
  1. Pick English, click `MainSnackbarAction` -> no dialog; the old process exits (code 0); a new process (its
     parent is the old PID) runs with `--data-dir --sforge --repo` and no `--locale`, and shows the same repository
     (`TopBarRepoName`) in English.
- Evidence: PIDs and command lines before and after, tree of the new window. Point `sforge ui` at the new PID with
  its own `--session` file.

## States
light / dark / zh-TW / en; saved choice differs from the run (note), `--locale` run (note), Snackbar with and
without "restart now", restart dialog (`RestartDialog`, `RestartDialogText`, `RestartCancelButton` default and Esc,
`RestartConfirmButton`; only while app-started agents work or wait), failed save (Snackbar 沒有儲存介面語言：…);
loading, empty, disabled: n/a

## Gotchas
- The Snackbar message has no AutomationId (MaterialDesign builds it): find it by its text. `MainSnackbarAction`
  is the AutomationId of every Snackbar action button (看對話 after an answer, 立即重新啟動 here).
- The menu items show their check visually only; they expose no TogglePattern.
- `sforge ui` sends no keys: the menu's keyboard (opens on the checked item, arrows, Esc back to the button) was
  checked with SendKeys after making sure the foreground window was the instance under test.
- Restart now starts the new process at the end of the old one's OnExit (after its sessions stop and the history
  flushes): the new PID appears a few hundred ms before the old one has exited.
- After OK on the start-up error dialog the process needs about 2 s to end; checking at once still finds it
  running.
- Do not change the Windows theme or language to verify: that is the developer's system setting. Use
  `--locale` for the language; the live theme switch is covered by the auto tests.
- The other theme: build a copy of the source outside the tree with the theme fixed, and launch its exe as `$exe`:

  ```powershell
  $copy = "$env:TEMP\sforge-app-dark"
  New-Item -ItemType Directory $copy | Out-Null
  git archive -o "$copy.tar" HEAD; tar -xf "$copy.tar" -C $copy
  $file = "$copy\src\Sforge.App\Services\WindowsThemeSource.cs"
  (Get-Content $file -Raw) -replace 'return key[^;]*;', 'return false;' | Set-Content $file -Encoding utf8   # true: light
  dotnet build "$copy\src\Sforge.App" -c Release
  ```
- Only when the developer agreed to a theme switch: set `AppsUseLightTheme` (0 dark, 1 light) in
  `HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, then broadcast WM_SETTINGCHANGE with
  "ImmersiveColorSet" (`SendMessageTimeout` to HWND_BROADCAST); without it a running app does not follow. Restore the old
  value the same way.
