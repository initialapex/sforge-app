# Theme and language

The app follows the Windows light/dark setting and switches live when Windows changes; the web pages switch with
it through a `theme` message. The UI language follows the Windows display language (Traditional Chinese
cultures show zh-TW, every other one English) unless `--locale` fixes it. All texts come from
`src/Sforge.App.Core/Localization/Strings.cs`; English plurals are chosen by the number.

## Entry points
- Windows Settings > Personalization > Colors (light/dark).
- Windows display language, or the `--locale zh-TW|en` start-up option.
- `--data-dir <folder>` start-up option (where the app writes its files).

## Cases

### theme.follow-windows  [auto]
- Steps:
  1. Windows light -> app light; dark -> dark.
  2. Windows changes while running -> the app switches and attached pages get a `theme` message.
- Evidence: `dotnet test -c Release --filter "AC=theme.follow-windows"` (ThemeServiceTests, ChatPanelViewModelTests).

### strings.plural  [auto]
- Steps:
  1. English `{0} comment|{0} comments` with 1 and 3 -> "1 comment", "3 comments"; zh-TW -> one form.
- Evidence: `dotnet test -c Release --filter "AC=strings.plural"` (StringsTests).

### startup.options  [auto]
- Steps:
  1. No arguments -> data under `%USERPROFILE%\.sforge\app`; `--data-dir X --locale zh-TW` -> data under
     `X\webview2`, zh-TW UI; a bad value -> error message and exit code 2.
- Evidence: `dotnet test -c Release --filter "AC=startup.options"` (AppOptionsTests).

## States
light / dark / zh-TW / en; loading, empty, error, disabled: n/a

## Gotchas
- Do not change the Windows theme or language to verify: that is the developer's system setting. Use
  `--locale`; the live theme switch is covered by the auto tests.
