using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;
using Sforge.App.Views.QuickNotes;
using Sforge.App.Views.Tray;
using Windows.UI.Notifications;

namespace Sforge.App.Services.Ui;

/// <summary>
/// The notices over Windows' own API (windows-notice-api decision). A click comes only through the COM class that
/// <see cref="Start"/> registers: the event of the notice itself would report the same click again, and not to a later run.
/// Whatever Windows refuses is written to the trace and otherwise ignored: the counts still tell what waits.
/// </summary>
/// <param name="post">Brings a click to the UI thread, once the app can open something.</param>
public sealed class WindowsNotices(NoticeIdentity identity, Action<Action> post) : IWindowsNotices, IDisposable
{
    // The whole notice may have 5 KB; the argument needs its part and cannot be cut.
    private const int TitleLimit = 200;
    private const int TextLimit = 400;

    private const string Group = "w";
    private const uint LocalServer = 4;
    private const uint MultipleUse = 1;

    private ToastNotifier? _notifier;
    private uint _registration;

    public event EventHandler<string>? Clicked;

    /// <summary>Registers the notices for the current user and takes clicks from now on; on the UI thread, once.</summary>
    public void Start()
    {
        string? icon = null;
        Try(() => icon = SaveIcon(Path.Combine(identity.Folder, "notice-icon.png")));
        Try(() => identity.Register(Registry.CurrentUser, icon));
        Try(() =>
        {
            Marshal.ThrowExceptionForHR(CoRegisterClassObject(identity.ActivatorId, new ActivatorFactory(OnActivated), LocalServer, MultipleUse, out _registration));
        });

        // Off the UI thread: a folder on a network drive that is gone takes long to look for.
        _ = Task.Run(() => Try(() =>
        {
            foreach (var gone in identity.RemoveOrphans(Registry.CurrentUser, Directory.Exists))
            {
                Try(() => ToastNotificationManager.History.Clear(gone));
            }
        }));
    }

    public void Show(WindowsNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        Try(() =>
        {
            var content = new Windows.Data.Xml.Dom.XmlDocument();
            content.LoadXml(ContentOf(notice));
            _notifier ??= ToastNotificationManager.CreateToastNotifier(identity.AppId);
            _notifier.Show(new ToastNotification(content) { Tag = notice.Tag, Group = Group, SuppressPopup = notice.IsQuiet });
        });
    }

    public void Remove(string tag) => Try(() => ToastNotificationManager.History.Remove(tag, Group, identity.AppId));

    public void Clear() => Try(() => ToastNotificationManager.History.Clear(identity.AppId));

    /// <summary>A click from now on starts the app again.</summary>
    public void Dispose()
    {
        if (_registration != 0)
        {
            Try(() => Marshal.ThrowExceptionForHR(CoRevokeClassObject(_registration)));
            _registration = 0;
        }
    }

    /// <summary>The notice as Windows takes it.</summary>
    public static string ContentOf(WindowsNotice notice) =>
        new XElement(
            "toast",
            new XAttribute("launch", notice.Argument),
            new XElement(
                "visual",
                new XElement(
                    "binding",
                    new XAttribute("template", "ToastGeneric"),
                    new XElement("text", Clean(notice.Title, TitleLimit)),
                    notice.Text.Length > 0 ? new XElement("text", Clean(notice.Text, TextLimit)) : null)))
        .ToString(SaveOptions.DisableFormatting);

    // Windows takes the picture from a file only. In the data folder it stays when this version of the app is removed.
    private static string SaveIcon(string path)
    {
        if (!File.Exists(path))
        {
            var frames = BitmapDecoder.Create(TrayIcon.BrandIcon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frames.MaxBy(f => f.PixelWidth)!));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var file = File.Create(path);
            encoder.Save(file);
        }

        return path;
    }

    // An agent writes these texts: XML has no form for most control characters, and half a surrogate pair is none either.
    private static string Clean(string text, int limit)
    {
        var kept = string.Concat(text.EnumerateRunes().Where(r => !r.IsBmp || XmlConvert.IsXmlChar((char)r.Value)).Select(r => r.ToString()));
        if (kept.Length <= limit)
        {
            return kept;
        }

        var end = char.IsHighSurrogate(kept[limit - 2]) ? limit - 2 : limit - 1;
        return kept[..end] + "…";
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            // Notices can be off, broken, or missing in this Windows; the app works without them.
            Trace.TraceWarning("Windows notices: " + e.Message);
        }
    }

    // Windows calls this on any thread and waits for it: only hand the click over.
    private void OnActivated(string argument) => post(() => Clicked?.Invoke(this, argument));

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(in Guid type, [MarshalAs(UnmanagedType.IUnknown)] object factory, uint context, uint flags, out uint registration);

    [DllImport("ole32.dll")]
    private static extern int CoRevokeClassObject(uint registration);
}

/// <summary>What Windows calls when a notice is clicked (notificationactivationcallback.h).</summary>
[ComImport]
[Guid("53E31837-6600-4A81-9395-75CFFE746F94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface INotificationActivationCallback
{
    void Activate([MarshalAs(UnmanagedType.LPWStr)] string appId, [MarshalAs(UnmanagedType.LPWStr)] string? argument, IntPtr data, uint count);
}

/// <summary>COM's own class factory interface.</summary>
[ComImport]
[Guid("00000001-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IClassFactory
{
    [PreserveSig]
    int CreateInstance(IntPtr outer, in Guid type, out IntPtr created);

    [PreserveSig]
    int LockServer([MarshalAs(UnmanagedType.Bool)] bool locked);
}

/// <summary>Gives Windows the object that takes the clicks.</summary>
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
public sealed class ActivatorFactory : IClassFactory
{
    private const int NoAggregation = unchecked((int)0x80040110);

    private readonly Activator _activator;

    internal ActivatorFactory(Action<string> activated) => _activator = new Activator(activated);

    int IClassFactory.CreateInstance(IntPtr outer, in Guid type, out IntPtr created)
    {
        created = IntPtr.Zero;
        if (outer != IntPtr.Zero)
        {
            return NoAggregation;
        }

        var unknown = Marshal.GetIUnknownForObject(_activator);
        try
        {
            return Marshal.QueryInterface(unknown, type, out created);
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    int IClassFactory.LockServer(bool locked) => 0;

    /// <summary>The object behind a click.</summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class Activator : INotificationActivationCallback
    {
        private readonly Action<string> _activated;

        internal Activator(Action<string> activated) => _activated = activated;

        void INotificationActivationCallback.Activate(string appId, string? argument, IntPtr data, uint count) => _activated(argument ?? string.Empty);
    }
}
