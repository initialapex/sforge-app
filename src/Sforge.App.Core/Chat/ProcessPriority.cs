using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sforge.App.Core.Chat;

/// <summary>Keeps the agents' work out of the way of the developer's foreground programs.</summary>
public static class ProcessPriority
{
    private const int BasicLimitInformation = 2;
    private const uint LimitPriorityClass = 0x20;

    /// <summary>
    /// Holds a started process and every process it starts later below normal priority, with a Windows job object.
    /// Setting the priority of the process alone is not enough: the C# compiler server starts at normal, and the nodes
    /// MSBuild keeps for the next build go back to normal by themselves. False when the process has ended or may not be
    /// changed.
    /// </summary>
    public static bool TryLower(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        var job = CreateJobObjectW(IntPtr.Zero, null);
        if (job == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var limits = new JobLimits { LimitFlags = LimitPriorityClass, PriorityClass = (uint)ProcessPriorityClass.BelowNormal };
            return SetInformationJobObject(job, BasicLimitInformation, ref limits, Marshal.SizeOf<JobLimits>())
                && AssignProcessToJobObject(job, process.SafeHandle);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            return false;
        }
        finally
        {
            // The job and its limit last as long as a process is in it.
            _ = CloseHandle(job);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int informationClass, ref JobLimits limits, int length);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, SafeHandle process);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    // JOBOBJECT_BASIC_LIMIT_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }
}
