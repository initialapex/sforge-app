# sforge-app feature map

Current behavior of the app, one file per user-visible feature. Case ids are `<feature>.<case>`, the same ids
that tests (`[Trait("AC", ...)]`), req files and PRs use.

| Feature | File | Cases |
|---|---|---|
| Shell: navigation and chat panel | [shell.md](shell.md) | shell.navigation, shell.chat-panel |
| Bridge between C# and the web pages | [bridge.md](bridge.md) | bridge.roundtrip |
| Theme and language | [theme.md](theme.md) | theme.follow-windows, strings.plural, startup.options, startup.bad-option |

## Common preconditions

- Built with `dotnet build -c Release`; launched as the verify skill says, with `--data-dir` under
  `.sforge/scratch/` and an explicit `--locale`.
- WebView2 runtime installed (Windows 11 has it).

## Driving conventions

- `sforge ui` with AutomationIds only. Wait for `ChatPanelStatus` to read "connected" before driving anything
  that needs the web page.
- One instance per run; close it with `sforge ui close`.

## Proof rules

- A case is PASS only when every step's observable result was seen in this run, with evidence in
  `.sforge/evidence/<case id>/`.
- Auto cases are proven by their tests (`dotnet test -c Release --filter "AC=<case id>"`).
