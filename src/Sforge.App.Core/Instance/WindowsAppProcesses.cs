using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Sforge.App.Core.Instance;

/// <summary>The processes of sforge-app.exe in this Windows session, read from Windows.</summary>
/// <remarks>
/// It keeps every process that <see cref="List"/> gave open until it is disposed: Windows gives a process id to no other
/// process while a handle to the first one is open, so an id always means the listed process.
/// </remarks>
public sealed class WindowsAppProcesses : IAppProcesses, IDisposable
{
    private const string ProcessName = "sforge-app";

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint SYNCHRONIZE = 0x100000;
    private const uint WAIT_TIMEOUT = 0x102;
    private const int ProcessCommandLineInformation = 60;
    private const uint WM_QUERYENDSESSION = 0x11;
    private const nint ENDSESSION_CLOSEAPP = 1;
    private const uint SMTO_ABORTIFHUNG = 2;

    // For each window; an app that is ending already may answer late or never.
    private const uint AnswerMilliseconds = 5000;

    private readonly ConcurrentDictionary<int, SafeProcessHandle> _listed = new();

    public IReadOnlyList<AppProcess> List()
    {
        var found = new List<AppProcess>();
        foreach (var process in Process.GetProcessesByName(ProcessName))
        {
            using (process)
            {
                if (Open(process.Id) is { } handle && IsRunning(process.Id))
                {
                    found.Add(new AppProcess(process.Id, VersionOf(PathOf(handle)), ArgumentsOf(handle)));
                }
            }
        }

        return found;
    }

    public bool IsRunning(int id) => _listed.TryGetValue(id, out var handle) && WaitForSingleObject(handle, 0) == WAIT_TIMEOUT;

    public void RequestEnd(int id)
    {
        var windows = new List<IntPtr>();
        EnumWindows(
            (window, _) =>
            {
                if (IsOf(window, id))
                {
                    windows.Add(window);
                }

                return true;
            },
            IntPtr.Zero);

        // Hidden windows too: an app in the tray has no other, and WPF answers on one that is never shown.
        foreach (var window in windows)
        {
            // Windows can give the handle of a closed window to another process.
            if (IsRunning(id) && IsOf(window, id))
            {
                SendMessageTimeout(window, WM_QUERYENDSESSION, 0, ENDSESSION_CLOSEAPP, SMTO_ABORTIFHUNG, AnswerMilliseconds, out _);
            }
        }
    }

    public void Dispose()
    {
        foreach (var handle in _listed.Values)
        {
            handle.Dispose();
        }
    }

    // Null when it cannot be opened, or is no sforge-app of this session.
    private SafeProcessHandle? Open(int id)
    {
        if (_listed.TryGetValue(id, out var listed))
        {
            return listed;
        }

        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, false, id);

        // The id can have gone to another process since the list was read; from here on it cannot.
        if (!handle.IsInvalid
            && string.Equals(Path.GetFileNameWithoutExtension(PathOf(handle)), ProcessName, StringComparison.OrdinalIgnoreCase)
            && ProcessIdToSessionId(id, out var session)
            && ProcessIdToSessionId(Environment.ProcessId, out var ownSession)
            && session == ownSession
            && _listed.TryAdd(id, handle))
        {
            return handle;
        }

        handle.Dispose();
        return null;
    }

    private static string? PathOf(SafeProcessHandle handle)
    {
        var path = new StringBuilder(short.MaxValue);
        var length = path.Capacity;
        return QueryFullProcessImageName(handle, 0, path, ref length) ? path.ToString() : null;
    }

    private static string? VersionOf(string? path)
    {
        try
        {
            return path is null ? null : FileVersionInfo.GetVersionInfo(path).ProductVersion;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string[]? ArgumentsOf(SafeProcessHandle handle)
    {
        // The first call only tells the size.
        _ = NtQueryInformationProcess(handle, ProcessCommandLineInformation, IntPtr.Zero, 0, out var size);
        if (size < Marshal.SizeOf<UNICODE_STRING>())
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, buffer, size, out _) < 0)
            {
                return null;
            }

            var text = Marshal.PtrToStructure<UNICODE_STRING>(buffer);
            return text.Length == 0 ? null : Split(Marshal.PtrToStringUni(text.Buffer, text.Length / sizeof(char)));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    // Without the program, which comes first.
    private static string[]? Split(string commandLine)
    {
        var list = CommandLineToArgvW(commandLine, out var count);
        if (list == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return [.. Enumerable.Range(1, Math.Max(0, count - 1)).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size)) ?? string.Empty)];
        }
        finally
        {
            LocalFree(list);
        }
    }

    private static bool IsOf(IntPtr window, int id) => GetWindowThreadProcessId(window, out var owner) != 0 && owner == id;

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ProcessIdToSessionId(int id, out uint session);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle handle, uint flags, StringBuilder path, ref int length);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(SafeProcessHandle handle, int kind, IntPtr buffer, int size, out int needed);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int id);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, nint wParam, nint lParam, uint flags, uint milliseconds, out IntPtr result);
}
