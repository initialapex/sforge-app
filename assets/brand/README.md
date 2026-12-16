# Brand files

Copies from the sforge repository (develop 38d886e, `assets/brand/`), written by its generator. Do not edit
them: regenerate in sforge and copy them here again.

| File | Used for |
|------|----------|
| `svg/sforge-logo-on-light.svg`, `svg/sforge-logo-on-dark.svg` | The README header; the source of the start screen logo |
| `sforge.ico` | The exe icon and the window icon (taskbar, Alt+Tab, system menu) |
| `svg/sforge-mark-on-dark.svg` | The source of the title bar mark |

The app draws the mark and the logo from XAML copies of the SVG geometry in `src/Sforge.App/Themes`
(`Brand.xaml` and `Brand.Image.Logo` in each palette); `BrandDrawingTests` checks them against these files.
