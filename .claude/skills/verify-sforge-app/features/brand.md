# Brand

The sforge brand comes from the sforge repository's generator: `assets/brand/` holds `sforge.ico` and the SVGs,
copied unchanged ([assets/brand/README.md](../../../../assets/brand/README.md)). WPF has no SVG, so
`src/Sforge.App/Themes/Brand.xaml` (the mark) and the two palettes (`Brand.Image.Logo`) redraw them as
`DrawingImage`s: ink and ember in one group under the SVG's mask outline as its clip, so no cut between colors.
`sforge.ico` is the exe icon, the window icon, and the tray icon: a dark tile whose corner radius is a quarter of
its side. The tray takes the image of the system's small icon size, or the next larger one. The README starts with the logo in a `<picture>` that follows GitHub's theme. The wordmark is Sora outlines: `THIRD_PARTY_NOTICES.md` (root, and next to the exe).
Where the mark and logo appear: [titlebar.md](titlebar.md) (`TitleBarLogo`), [start.md](start.md) (`StartLogo`).

## Cases

### brand.drawings-match-svg / brand.render-no-seams / brand.icon-corners / brand.tray-icon / readme.logo / brand.notices  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (BrandDrawingTests, BrandRenderTests at 96/120/144
  DPI on both bars and both cards, AppIconTests, TrayIconTests, ReadmeLogoTests, ThirdPartyNoticesTests).

### brand.exe-icon  [agent]
- Steps:
  1. `THIRD_PARTY_NOTICES.md` next to `sforge-app.exe` equals the root file.
  2. The exe's icon resource holds the frames of `sforge.ico` (16/24/32/48/64/256), equal byte for byte; File
     Explorer (large icons) shows the sforge tile.
- Evidence: comparison output, File Explorer screenshot (crop out the navigation pane: it shows account folders).

### brand.window-icon  [agent]
- Steps:
  1. WM_GETICON ICON_SMALL / ICON_BIG equal the ICO frames of the scale's small and large icon sizes.
  2. The taskbar button shows the sforge tile.
  3. A real Alt+Space and a real right-click on the bar open the system menu (Restore, Move, Size, Minimize,
     Maximize, Close); Esc closes it.
- Evidence: helper output, screenshots. Gotcha in [titlebar.md](titlebar.md): the first right-click on the mark
  after Alt+Space.

### brand.tray-icon-shown  [agent]
- Steps: start the app; the notification area, or its overflow flyout, shows the sforge tile, sharp. The tray icon
  is not in the app's UI Automation tree.
- Evidence: a screenshot cropped to the icon (the notification area shows the developer's other programs).

### readme.github-themes  [agent]
- Steps: open the pushed branch's README on github.com in the built-in browser with `colorScheme` light, then
  dark (reload after each) -> `img.currentSrc` is the on-light / on-dark logo, 56 px tall, above "sforge-app".
  Reset the viewport to `desktop` after. Never sign in.
- Evidence: two screenshots and the currentSrc values.

### brand.live-dpi-theme  [manual]
- Steps: the developer sets 125 %, then 150 %, and switches light/dark once; looks at the title bar mark, the start
  logo, the taskbar, Alt+Tab and the system menu -> sharp, no seam or fringe. The agent captures the window and
  zoomed crops each time.
- Status: confirmed at 200 % dark only (e49285c); 125 %, 150 % and the light theme are still to test.
