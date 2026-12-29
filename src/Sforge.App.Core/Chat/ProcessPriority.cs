using System.ComponentModel;
using System.Diagnostics;

namespace Sforge.App.Core.Chat;

/// <summary>Keeps the agents' work out of the way of the developer's foreground programs.</summary>
public static class ProcessPriority
{
    /// <summary>
    /// Puts a started process below normal priority; Windows passes that on to the child processes it starts later.
    /// False when the process has ended or may not be changed.
    /// </summary>
    public static bool TryLower(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }
}
