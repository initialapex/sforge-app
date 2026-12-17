using System.Windows;
using System.Windows.Controls;
using MaterialDesignThemes.Wpf;
using Sforge.App.Tests.Brand;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>
/// Every view's XAML loads with the app's resources, as App.xaml merges them: a value the XAML parser refuses (an
/// unknown enum name in a style setter, a missing resource key) fails here instead of when the app starts
/// (8a66edf exited on startup with every other test green).
/// </summary>
public sealed class ViewLoadTests
{
    private const string Defaults = "pack://application:,,,/MaterialDesignThemes.Wpf;component/Themes/MaterialDesign2.Defaults.xaml";
    private const string Styles = "pack://application:,,,/sforge-app;component/Themes/AppStyles.xaml";
    private const string Templates = "pack://application:,,,/sforge-app;component/Views/ViewTemplates.xaml";

    private static readonly string[] ViewNames = typeof(MainWindow).Assembly.GetTypes()
        .Where(t => t.Namespace == typeof(MainWindow).Namespace && !t.IsAbstract
                    && (typeof(UserControl).IsAssignableFrom(t) || typeof(Window).IsAssignableFrom(t)))
        .Select(t => t.Name)
        .Order(StringComparer.Ordinal)
        .ToArray();

    public static TheoryData<string> Views => new(ViewNames);

    [Fact]
    public void TheViewsAreFound() => Assert.Contains(nameof(MainWindow), ViewNames);

    [Theory]
    [MemberData(nameof(Views))]
    public void TheViewsXaml_Loads(string view) => AppResources.Run(() =>
    {
        EnsureAppResources();
        var type = typeof(MainWindow).Assembly.GetTypes().Single(t => t.Name == view && t.Namespace == typeof(MainWindow).Namespace);

        // MainWindow takes the shared Snackbar queue; the other views have no parameters.
        var element = type == typeof(MainWindow)
            ? new MainWindow(new SnackbarMessageQueue(TimeSpan.FromSeconds(1)))
            : Activator.CreateInstance(type);

        if (element is Window window)
        {
            window.Close();
        }
    });

    // The dictionaries of App.xaml in its order; the brand geometry is already merged by AppResources.
    // Call on the AppResources thread; other view tests use it too.
    internal static void EnsureAppResources()
    {
        var merged = Application.Current!.Resources.MergedDictionaries;
        if (merged.OfType<BundledTheme>().Any())
        {
            return;
        }

        merged.Insert(0, new BundledTheme { BaseTheme = BaseTheme.Light, PrimaryColor = MaterialDesignColors.PrimaryColor.Grey, SecondaryColor = MaterialDesignColors.SecondaryColor.Orange });
        merged.Insert(1, new ResourceDictionary { Source = new Uri(Defaults) });
        foreach (var source in new[] { AppResources.LightPalette, Styles, Templates })
        {
            merged.Add(new ResourceDictionary { Source = new Uri(source) });
        }
    }
}
