using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace Sforge.App.Tests.Brand;

/// <summary>
/// The app's compiled resource dictionaries, loaded from sforge-app.dll on one STA thread that every brand test
/// shares (WPF objects belong to the thread that made them). Brand.xaml goes into the Application's resources
/// first, as App.xaml merges it before the palette; a palette is then loaded the way MaterialThemeApplier loads it.
/// </summary>
internal static class AppResources
{
    public const string Brand = "pack://application:,,,/sforge-app;component/Themes/Brand.xaml";
    public const string LightPalette = "pack://application:,,,/sforge-app;component/Themes/Palette.Light.xaml";
    public const string DarkPalette = "pack://application:,,,/sforge-app;component/Themes/Palette.Dark.xaml";

    private static readonly Lazy<Dispatcher> Thread = new(StartThread);
    private static readonly Lock Turn = new();

    /// <summary>
    /// Runs <paramref name="work"/> on the shared STA thread, with the Application and Brand.xaml set up. One work at a time:
    /// when it pumps the dispatcher, the work of another test must not run in between. WPF would, for example, take the radio
    /// buttons of both tests' views as one group, as long as the views have no window.
    /// </summary>
    public static T Run<T>(Func<T> work)
    {
        // Work that calls Run again already has the turn.
        if (Thread.Value.CheckAccess())
        {
            return Invoke(work);
        }

        lock (Turn)
        {
            return Invoke(work);
        }
    }

    private static T Invoke<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        Thread.Value.Invoke(() =>
        {
            try
            {
                EnsureBrandMerged();
                result = work();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result;
    }

    public static void Run(Action work) => Run(() =>
    {
        work();
        return true;
    });

    /// <summary>A resource of a dictionary file of the app; call on the shared thread.</summary>
    public static T Get<T>(string dictionary, string key)
        where T : class
    {
        var resources = new ResourceDictionary { Source = new Uri(dictionary) };
        Assert.True(resources.Contains(key), $"{dictionary} has no resource {key}");
        var value = resources[key] as T;
        Assert.True(value is not null, $"{key} in {dictionary} is not a {typeof(T).Name}");
        return value!;
    }

    private static void EnsureBrandMerged()
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var merged = app.Resources.MergedDictionaries;
        if (!merged.Any(d => d.Source?.OriginalString == Brand))
        {
            merged.Add(new ResourceDictionary { Source = new Uri(Brand) });
        }
    }

    private static Dispatcher StartThread()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new System.Threading.Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "brand tests (STA)",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }
}
