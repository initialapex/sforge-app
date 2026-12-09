# sforge-app

The Windows desktop app of the [sforge](https://github.com/initialapex/sforge) Claude Code plugin: an inbox
of the developer's decisions and a view of every workshop (task), its spec, its screens, and its acceptance,
with the agents of each workshop running in the background.

It reads everything through the sforge CLI (`sforge ... --json`, from
[sforge-cli](https://github.com/initialapex/sforge-cli)) and runs Claude Code headless for the roles.

Status: in development; nothing is released yet.

## Stack

WPF on .NET 10 (self-contained), MVVM with CommunityToolkit.Mvvm, MaterialDesignThemes, and WebView2 for
the views drawn in HTML.
