# Release: version and zip

The version comes from the git tags: `tools/Update-GitVersion.ps1`, imported through `tools/GitVersion.targets` by
both `src/` projects, writes `obj/.../GitVersion.g.cs` before the compiler. Product version = the tag without `v`
(`0.1.0-alpha1`), `X.Y.Z-N-g<sha>` N commits later, `0.1.0-unknown` without a tag; file version = the numbers
only (`0.1.0.0`). `tools/Build-ReleasePackage.ps1` (the `packageCommand` of `.sforge.json`) publishes
`src/Sforge.App` self-contained for win-x64 into `artifacts/publish/win-x64`, zips it with
`tools/New-ReleasePackage.ps1` and `tools/package.psd1`, and writes `dist/sforge-app-v<version>-win-x64.zip`. The
sforge plugin's `Install-SforgeApp.ps1` installs that zip.

## Cases

All run in a throwaway clone under `.sforge/scratch/` (tags and commits there only; never in the worktree).

### build.tests-pass  [auto]
- Steps: `dotnet build -c Release`, `dotnet test -c Release --no-build` -> 0 warnings, every test passes;
  `git status --porcelain` empty.

### version.from-tag  [agent]
- Steps:
  1. Tag HEAD `v0.1.0-alpha1`, build -> `sforge-app.exe` and `Sforge.App.Core.dll`: ProductVersion `0.1.0-alpha1`,
     FileVersion `0.1.0.0`.
  2. One empty commit, build -> ProductVersion `0.1.0-alpha1-1-g<sha>`.
  3. `git status --porcelain` empty after each build.
- Evidence: `(Get-Item <exe>).VersionInfo` output.

### package.zip  [agent]
- Steps:
  1. On the tagged commit run the `packageCommand` -> exit 0, one zip `dist/sforge-app-v0.1.0-alpha1-win-x64.zip`,
     one `Package:` line naming it.
  2. Its entries equal the files of `artifacts/publish/win-x64` (about 460); `sforge-app.exe`,
     `WebView2Loader.dll`, `web/` at the top, no wrapping folder.
  3. `sforge release package --json` accepts it and prints its SHA256; `git status --porcelain` empty.
- Gotchas: an untagged commit after a tag still packages, named after `X.Y.Z-N-g<sha>`; only a clone with no
  version tag is refused, and only after the publish.

### package.runs  [agent]
- Steps:
  1. Unpack the zip into a new folder under `.sforge/scratch/`, launch that `sforge-app.exe` as the verify skill
     says (`--repo` this worktree) -> the app enters the repository; `WorkspaceChat-<id>` of any
     workspace shows `ChatWebView` and no `ChatStatus`.
  2. The exe's ProductVersion is the version in the zip name.
- Evidence: `sforge ui doctor`, screenshot, version output.
