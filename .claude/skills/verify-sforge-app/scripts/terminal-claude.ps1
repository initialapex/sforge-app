<#
.SYNOPSIS
    Runs a real interactive claude in a pseudo console, as a terminal does, without a window.

.DESCRIPTION
    Runs until claude ends, so start it hidden (example). <Control>\pid.txt holds claude's process id, <Control>\screen.txt
    its raw output. Each line added to <Control>\in.txt is typed into it; "\r" is Enter, "\e" Esc, "\x03" Ctrl+C. The
    variables of a surrounding Claude Code session are left out, so this claude is a session of its own.

.EXAMPLE
    Start-Process powershell -WindowStyle Hidden -ArgumentList "-NoProfile -File $script -Control $term -Folder $worktree -ClaudeArguments `"--model haiku`""
    Add-Content $term\in.txt 'Reply with ok', '\r' -Encoding ascii
#>
param(
    [Parameter(Mandatory = $true)][string]$Control,
    [Parameter(Mandatory = $true)][string]$Folder,
    [string]$ClaudeArguments = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

public static class TerminalClaude
{
    [StructLayout(LayoutKind.Sequential)]
    struct Coord { public short X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfoEx
    {
        public int cb; public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError, lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("kernel32", SetLastError = true)] static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, IntPtr attributes, int size);
    [DllImport("kernel32")] static extern int CreatePseudoConsole(Coord size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr console);
    [DllImport("kernel32")] static extern void ClosePseudoConsole(IntPtr console);
    [DllImport("kernel32", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
    [DllImport("kernel32", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessW(string app, StringBuilder command, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr environment, string folder, ref StartupInfoEx startup, out ProcessInformation process);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    static void Check(bool ok) { if (!ok) throw new Win32Exception(); }

    public static void Run(string control, string folder, string commandLine)
    {
        Directory.CreateDirectory(control);
        var typed = Path.Combine(control, "in.txt");
        File.WriteAllText(typed, "");

        SafeFileHandle inRead, inWrite, outRead, outWrite;
        Check(CreatePipe(out inRead, out inWrite, IntPtr.Zero, 0));
        Check(CreatePipe(out outRead, out outWrite, IntPtr.Zero, 0));
        IntPtr console;
        Marshal.ThrowExceptionForHR(CreatePseudoConsole(new Coord { X = 140, Y = 45 }, inRead, outWrite, 0, out console));

        // 0x00020016 is PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE, 0x00080000 EXTENDED_STARTUPINFO_PRESENT. STARTF_USESTDHANDLES
        // (0x100) without handles keeps the program from writing to this script's own redirected output.
        var size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
        var list = Marshal.AllocHGlobal(size);
        Check(InitializeProcThreadAttributeList(list, 1, 0, ref size));
        Check(UpdateProcThreadAttribute(list, 0, (IntPtr)0x00020016, console, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero));
        var startup = new StartupInfoEx { cb = Marshal.SizeOf(typeof(StartupInfoEx)), dwFlags = 0x100, lpAttributeList = list };
        ProcessInformation process;
        Check(CreateProcessW(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false, 0x00080000, IntPtr.Zero, folder, ref startup, out process));
        File.WriteAllText(Path.Combine(control, "pid.txt"), process.dwProcessId.ToString());
        inRead.Dispose();
        outWrite.Dispose();

        var reader = new Thread(() =>
        {
            using (var screen = new FileStream(outRead, FileAccess.Read))
            using (var log = new FileStream(Path.Combine(control, "screen.txt"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                var buffer = new byte[4096];
                int n;
                while ((n = screen.Read(buffer, 0, buffer.Length)) > 0) { log.Write(buffer, 0, n); log.Flush(); }
            }
        });
        reader.IsBackground = true;
        reader.Start();

        using (var keys = new FileStream(inWrite, FileAccess.Write))
        {
            long at = 0;
            while (WaitForSingleObject(process.hProcess, 100) != 0)
            {
                string added;
                using (var file = new FileStream(typed, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (file.Length <= at) continue;
                    file.Position = at;
                    added = new StreamReader(file, Encoding.UTF8).ReadToEnd();
                    at = file.Position;
                }

                foreach (var line in added.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var bytes = Encoding.UTF8.GetBytes(line.Trim('\r', '\uFEFF').Replace("\\r", "\r").Replace("\\e", "\x1b").Replace("\\x03", "\x03"));
                    keys.Write(bytes, 0, bytes.Length);
                    keys.Flush();

                    // Text and the Enter after it in one go would be a paste.
                    Thread.Sleep(500);
                }
            }
        }

        ClosePseudoConsole(console);
    }
}
'@

foreach ($name in @([Environment]::GetEnvironmentVariables().Keys)) {
    if ($name -like 'CLAUDE*' -or $name -eq 'AI_AGENT') { [Environment]::SetEnvironmentVariable($name, $null) }
}
$resolve = $ExecutionContext.SessionState.Path
[TerminalClaude]::Run($resolve.GetUnresolvedProviderPathFromPSPath($Control), $resolve.GetUnresolvedProviderPathFromPSPath($Folder), "`"$((Get-Command claude -CommandType Application | Select-Object -First 1).Source)`" $ClaudeArguments")
