using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Sforge.App.Core.Checks;

/// <summary>The Windows calls of <see cref="ProgramLauncher"/>: a process in a job object, and the windows of its processes.</summary>
internal static class ProgramNative
{
    private const uint CreateNoWindow = 0x08000000;
    private const uint ExtendedStartupInfo = 0x00080000;
    private const int UseStdHandles = 0x100;
    private const nint HandleList = 0x00020002;
    private const nint JobList = 0x0002000D;
    private const int BasicProcessIdList = 3;
    private const int MoreData = 234;
    private const int ExtendedStyle = -20;
    private const int ToolWindow = 0x80;
    private const int AppWindow = 0x40000;
    private const uint Close = 0x0010;
    private const int Restore = 9;

    private delegate bool WindowCallback(nint window, nint parameter);

    /// <summary>A job without limits: closing its handle ends none of its processes (app-exit decision).</summary>
    public static SafeFileHandle CreateJob()
    {
        var job = CreateJobObject(0, null);
        return job.IsInvalid ? throw new Win32Exception() : job;
    }

    /// <summary>
    /// Starts <paramref name="commandLine"/> as a member of <paramref name="job"/> from its first moment on, so that nothing it
    /// starts escapes. It inherits the two given handles and no other one of this process.
    /// </summary>
    /// <param name="input">Its standard input; inheritable.</param>
    /// <param name="output">Its standard output and error; inheritable.</param>
    public static SafeProcessHandle Start(string program, string commandLine, string folder, SafeFileHandle job, SafeFileHandle input, SafeFileHandle output)
    {
        nint size = 0;
        InitializeProcThreadAttributeList(0, 2, 0, ref size);
        var attributes = Marshal.AllocHGlobal(size);
        var values = Marshal.AllocHGlobal(3 * nint.Size);
        var isInitialized = false;
        try
        {
            isInitialized = InitializeProcThreadAttributeList(attributes, 2, 0, ref size);
            Marshal.WriteIntPtr(values, 0, input.DangerousGetHandle());
            Marshal.WriteIntPtr(values, nint.Size, output.DangerousGetHandle());
            Marshal.WriteIntPtr(values, 2 * nint.Size, job.DangerousGetHandle());
            if (!isInitialized
                || !UpdateProcThreadAttribute(attributes, 0, HandleList, values, 2 * nint.Size, 0, 0)
                || !UpdateProcThreadAttribute(attributes, 0, JobList, values + (2 * nint.Size), nint.Size, 0, 0))
            {
                throw new Win32Exception();
            }

            var startup = new StartupInfoEx
            {
                Size = Marshal.SizeOf<StartupInfoEx>(),
                Flags = UseStdHandles,
                Input = input.DangerousGetHandle(),
                Output = output.DangerousGetHandle(),
                Error = output.DangerousGetHandle(),
                Attributes = attributes,
            };
            // Windows writes into the command line.
            if (!CreateProcess(program, (commandLine + '\0').ToCharArray(), 0, 0, true, CreateNoWindow | ExtendedStartupInfo, 0, folder, ref startup, out var process))
            {
                throw new Win32Exception();
            }

            CloseHandle(process.Thread);
            return new SafeProcessHandle(process.Process, ownsHandle: true);
        }
        finally
        {
            if (isInitialized)
            {
                DeleteProcThreadAttributeList(attributes);
            }

            Marshal.FreeHGlobal(values);
            Marshal.FreeHGlobal(attributes);
            GC.KeepAlive(input);
            GC.KeepAlive(output);
            GC.KeepAlive(job);
        }
    }

    /// <summary>The exit code of the process; null while it runs.</summary>
    public static int? ExitCode(SafeProcessHandle process) =>
        WaitForSingleObject(process, 0) == 0 && GetExitCodeProcess(process, out var code) ? code : null;

    /// <summary>The ids of the processes that run in the job.</summary>
    public static HashSet<uint> ProcessIds(SafeFileHandle job)
    {
        const int Header = 2 * sizeof(uint);
        for (var room = 64; ; room *= 4)
        {
            var size = Header + (room * nint.Size);
            var list = Marshal.AllocHGlobal(size);
            try
            {
                if (QueryInformationJobObject(job, BasicProcessIdList, list, size, out _))
                {
                    return [.. Enumerable.Range(0, Marshal.ReadInt32(list, sizeof(uint))).Select(i => (uint)Marshal.ReadIntPtr(list, Header + (i * nint.Size)))];
                }

                if (Marshal.GetLastPInvokeError() != MoreData)
                {
                    return [];
                }
            }
            finally
            {
                Marshal.FreeHGlobal(list);
            }
        }
    }

    public static void EndAll(SafeFileHandle job) => TerminateJobObject(job, 1);

    /// <summary>
    /// The windows that the developer can see of these processes, the topmost first. Without the helpers that a runtime creates:
    /// those have no size, or are tool windows without a place in the taskbar.
    /// </summary>
    public static List<nint> Windows(HashSet<uint> processes)
    {
        var windows = new List<nint>();
        if (processes.Count > 0)
        {
            EnumWindows(
                (window, _) =>
                {
                    if (IsWindowVisible(window)
                        && GetWindowThreadProcessId(window, out var process) != 0 && processes.Contains(process)
                        && (GetWindowLong(window, ExtendedStyle) & (ToolWindow | AppWindow)) != ToolWindow
                        && GetWindowRect(window, out var place) && place.Right > place.Left && place.Bottom > place.Top)
                    {
                        windows.Add(window);
                    }

                    return true;
                },
                0);
        }

        return windows;
    }

    /// <summary>What the X of the window does. A window that waits for its own dialog takes no click on its X either.</summary>
    public static void AskToClose(nint window)
    {
        if (IsWindowEnabled(window))
        {
            PostMessage(window, Close, 0, 0);
        }
    }

    public static void BringToFront(nint window)
    {
        if (IsIconic(window))
        {
            // Async: a program that hangs does not hold up this one.
            ShowWindowAsync(window, Restore);
        }

        SetForegroundWindow(window);
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(nint attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(SafeFileHandle job, int kind, nint information, int size, out int returned);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InitializeProcThreadAttributeList(nint list, int count, int flags, ref nint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateProcThreadAttribute(nint list, uint flags, nint attribute, nint value, nint size, nint previous, nint returned);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint list);

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcess(
        string program, [In, Out] char[] commandLine, nint processAttributes, nint threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint flags, nint environment, string folder, ref StartupInfoEx startup, out ProcessInformation process);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out int exitCode);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    /// <summary>The code page of a console program; 950 on a zh-TW Windows.</summary>
    [DllImport("kernel32.dll")]
    public static extern int GetOEMCP();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out Rectangle place);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint first, nint second);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindowAsync(nint window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public int ProcessId;
        public int ThreadId;
    }

    // STARTUPINFOEXW; the fields that stay 0 have no meaning here.
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public int Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int CharactersX;
        public int CharactersY;
        public int Fill;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public nint Reserved2;
        public nint Input;
        public nint Output;
        public nint Error;
        public nint Attributes;
    }
}
