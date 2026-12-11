using System.Diagnostics;
using System.Runtime.InteropServices;
using Sforge.App.Services.Ui;

namespace Sforge.App.Tests.Services;

// The real Windows clipboard, held by another thread: nothing is written, so the developer's clipboard stays as it is.
public class ClipboardServiceTests
{
    [Fact]
    [Trait("AC", "clipboard.write-refused")]
    public void TrySetText_WhenAnotherThreadHoldsTheClipboard_SaysFalseWithinThreeSeconds()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            // A locked Windows session refuses everyone, this thread too: then the write below is refused as well.
            var isOpen = SpinWait.SpinUntil(() => OpenClipboard(IntPtr.Zero), TimeSpan.FromSeconds(2));
            held.Set();
            release.Wait();
            if (isOpen)
            {
                CloseClipboard();
            }
        });
        holder.Start();
        held.Wait();

        bool? written = null;
        Exception? error = null;
        var elapsed = Stopwatch.StartNew();
        var writer = new Thread(() =>
        {
            try
            {
                written = new ClipboardService().TrySetText("clipboard.write-refused");
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        writer.SetApartmentState(ApartmentState.STA);
        writer.Start();
        writer.Join();
        elapsed.Stop();
        release.Set();
        holder.Join();

        Assert.Null(error);
        Assert.False(written);
        Assert.InRange(elapsed.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();
}
