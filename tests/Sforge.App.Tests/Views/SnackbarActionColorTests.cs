using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
using Sforge.App.Core.Theming;
using Sforge.App.Services.Ui;
using Sforge.App.Tests.Brand;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>The action of the app's Snackbar (看對話, 復原) is readable on the bar, whose colors are the other theme's.</summary>
public sealed class SnackbarActionColorTests
{
    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.Dark)]
    [Trait("AC", "snackbar.action-contrast")]
    public void TheActionText_HasAtLeast4Point5To1_OnTheBarAndUnderThePointer(AppTheme theme) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        new MaterialThemeApplier().Apply(theme);

        // Off the screen: the window extends the toolkit's action style once its Snackbar is loaded.
        var window = new MainWindow(new SnackbarMessageQueue(TimeSpan.FromSeconds(1)))
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            WindowState = WindowState.Normal,
            Left = -20000,
            Top = -20000,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            var bar = DetailLayout.Descendants(window).OfType<Snackbar>().Single();
            var action = ((SolidColorBrush)new Button { Style = bar.ActionButtonStyle }.Foreground).Color;

            foreach (var key in new[] { "MaterialDesign.Brush.SnackBar.Background", "MaterialDesign.Brush.SnackBar.MouseOver" })
            {
                var background = ((SolidColorBrush)Application.Current.FindResource(key)).Color;
                var contrast = Contrast(action, background);
                Assert.True(contrast >= 4.5, $"{theme}: {action} on {key} {background} is {contrast:F2}:1");
            }
        }
        finally
        {
            window.Close();
            new MaterialThemeApplier().Apply(AppTheme.Light);
        }
    });

    // WCAG 2 contrast ratio of two opaque colors.
    private static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }
}
