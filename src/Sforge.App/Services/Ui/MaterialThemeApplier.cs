using System.Windows;
using System.Windows.Media;
using MaterialDesignColors;
using MaterialDesignThemes.Wpf;
using Sforge.App.Core.Theming;

namespace Sforge.App.Services.Ui;

/// <summary>
/// Applies a theme to the WPF UI: swaps the app palette dictionary (Themes/Palette.*.xaml) and gives the
/// Material Design theme its colors from that palette, so both use one set of values.
/// </summary>
public sealed class MaterialThemeApplier : IThemeApplier
{
    private static readonly Uri LightPalette = new("pack://application:,,,/sforge-app;component/Themes/Palette.Light.xaml");
    private static readonly Uri DarkPalette = new("pack://application:,,,/sforge-app;component/Themes/Palette.Dark.xaml");

    // A key every palette dictionary defines; it identifies the palette among the merged dictionaries.
    private const string PaletteMarker = "App.Color.Ink";

    private readonly PaletteHelper _paletteHelper = new();

    public void Apply(AppTheme theme)
    {
        var palette = new ResourceDictionary { Source = theme == AppTheme.Dark ? DarkPalette : LightPalette };
        var merged = Application.Current.Resources.MergedDictionaries;
        var index = merged.ToList().FindIndex(d => d.Contains(PaletteMarker));
        if (index >= 0)
        {
            merged[index] = palette;
        }
        else
        {
            merged.Add(palette);
        }

        Color Pick(string key) => (Color)palette[key];

        var material = _paletteHelper.GetTheme();
        material.SetBaseTheme(theme == AppTheme.Dark ? BaseTheme.Dark : BaseTheme.Light);

        // Primary is black on white in light and white on black in dark; the secondary color is the muted orange.
        material.SetPrimaryColor(Pick("App.Color.Primary"));
        material.PrimaryMid = new ColorPair(Pick("App.Color.Primary"), Pick("App.Color.OnPrimary"));
        material.SetSecondaryColor(Pick("App.Color.Attention"));
        material.Background = Pick("App.Color.Surface");
        material.Foreground = Pick("App.Color.Ink");
        material.ForegroundLight = Pick("App.Color.Muted");
        material.Cards.Background = Pick("App.Color.Sunken");
        material.ValidationError = Pick("App.Color.Error");
        _paletteHelper.SetTheme(material);
    }
}
