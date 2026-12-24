using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>Windows as the app sees it: the notices that popped up, and those in the notification center.</summary>
public sealed class FakeWindowsNotices : IWindowsNotices
{
    private readonly Dictionary<string, WindowsNotice> _current = new(StringComparer.Ordinal);

    public event EventHandler<string>? Clicked;

    /// <summary>Every notice that popped up, in order.</summary>
    public List<WindowsNotice> Popped { get; } = [];

    /// <summary>What the notification center holds now.</summary>
    public IReadOnlyCollection<WindowsNotice> Current => _current.Values;

    public void Show(WindowsNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        _current[notice.Tag] = notice;
        if (!notice.IsQuiet)
        {
            Popped.Add(notice);
        }
    }

    public void Remove(string tag) => _current.Remove(tag);

    public void Clear() => _current.Clear();

    public void Click(WindowsNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        Clicked?.Invoke(this, notice.Argument);
    }
}

public sealed class FakeForeground : IWindowForeground
{
    public bool IsForeground { get; set; }
}

/// <summary>The notices and the count over the app of <see cref="OneListHarness"/>; the window starts in the background.</summary>
public sealed class NoticeHarness : IDisposable
{
    private const string Data = @"C:\data";

    public NoticeHarness()
    {
        Notices = NewRun();
        Count = new WaitingCount(App.Hub, App.Window, Notices, App.Localizer);
        App.Window.ShowRequested += (_, _) => WindowShown++;
    }

    public OneListHarness App { get; } = new();

    public FakeWindowsNotices Windows { get; } = new();

    public FakeForeground Foreground { get; } = new();

    public FakeSnackbar Messages { get; } = new();

    public WaitingNotices Notices { get; }

    public WaitingCount Count { get; }

    /// <summary>How often the main window was asked to show.</summary>
    public int WindowShown { get; private set; }

    /// <summary>The notices as the next start of the app makes them, over the same data folder.</summary>
    public WaitingNotices NewRun() =>
        new(App.Hub, App.Window, Windows, Foreground, Messages, new AppSettings(Data, App.Files), App.Localizer, App.Time);

    /// <summary>The time in which several begin to wait together has passed.</summary>
    public void Settle() => App.Time.Advance(TimeSpan.FromSeconds(3));

    /// <summary>The app with the repository A open, everything in it read, and the notices started.</summary>
    public async Task StartSingleAsync(params Shop[] shops)
    {
        await App.OpenSingleAsync();
        App.Put(OneListHarness.A, shops);
        Notices.Start();
        Settle();
    }

    /// <summary>The app with the group open at A, everything in it read, and the notices started.</summary>
    public async Task StartGroupAsync(Shop[] a, Shop[] b)
    {
        await App.OpenGroupAsync();
        App.Put(OneListHarness.A, a);
        App.Put(OneListHarness.B, b);
        App.Put(OneListHarness.C);
        Notices.Start();
        Settle();
    }

    /// <summary>The prompt of <see cref="OneListHarness.AskQuestion"/> or <see cref="OneListHarness.AskPermission"/> was answered.</summary>
    public void Answer(string prefix, Guid session) => App.Hub.Apply(new PermissionResolved(prefix + "-" + session, OneListHarness.Now));

    public void Dispose() => App.Dispose();
}
