using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Sforge.App.Tests.Brand;

namespace Sforge.App.Tests.Views;

/// <summary>How bold words of the agent's markdown look in the conversation page, drawn by a real WebView2 with the page's styles.</summary>
public sealed class PageBoldTests
{
    // The parent of a window that never shows (HWND_MESSAGE).
    private static readonly IntPtr NoWindow = new(-3);

    private sealed record Look(int Marked, int Beside, double MarkedWidth, double BesideWidth);

    [Fact]
    [Trait("AC", "page-bold.in-bold-text")]
    public void InTextThatIsBold_AMarkedWord_LooksLikeItsNeighbours()
    {
        string[] places =
        [
            "<div class='ev-ask'><p class='qt'>{0}</p></div>",
            "<div class='ev-ask'><span class='l'>{0}</span></div>",
            "<dl class='ev-asked'><dd>{0}</dd></dl>",
            "<div class='ev-withdrawn'><p class='qv'>{0}</p></div>",
            "<div class='md'><h2>{0}</h2></div>",
            "<div class='md'><table><tr><th>{0}</th></tr></table></div>",
        ];

        Assert.All(LooksOf(places), look =>
        {
            Assert.Equal((700, 700), (look.Marked, look.Beside));
            Assert.Equal(look.BesideWidth, look.MarkedWidth, 0.1);
        });
    }

    [Fact]
    [Trait("AC", "page-bold.in-plain-text")]
    public void InPlainText_AMarkedWord_StandsOut()
    {
        var looks = LooksOf(
            "<div class='md'><p>{0}</p></div>",
            "<div class='ev-ask'><span class='d'>{0}</span></div>",
            "<div class='ev-ask'><p class='qt'>{0}</p></div>");

        Assert.Equal([(700, 400), (700, 400), (700, 700)], looks.Select(l => (l.Marked, l.Beside)));
    }

    // The same word marked and unmarked in each place, as the page draws it.
    private static List<Look> LooksOf(params string[] places)
    {
        var html = string.Concat(places.Select(p => string.Format(CultureInfo.InvariantCulture, p, "<span>bold</span> <strong>bold</strong>")));
        var script = $$"""
            (() => {
              const place = document.createElement('div');
              place.innerHTML = {{JsonSerializer.Serialize(html)}};
              document.body.append(place);
              const weight = e => Number(getComputedStyle(e).fontWeight), width = e => e.getBoundingClientRect().width;
              return [...place.querySelectorAll('strong')].map(marked => {
                const beside = marked.previousElementSibling;
                return { Marked: weight(marked), Beside: weight(beside), MarkedWidth: width(marked), BesideWidth: width(beside) };
              });
            })()
            """;
        var looks = JsonSerializer.Deserialize<List<Look>>(AppResources.Run(() => Finish(InPageAsync(script))))!;
        Assert.Equal(places.Length, looks.Count);
        return looks;
    }

    private static async Task<string> InPageAsync(string script)
    {
        var data = Directory.CreateTempSubdirectory("sforge-page-").FullName;
        var environment = await CoreWebView2Environment.CreateAsync(null, data);
        var ended = new TaskCompletionSource();
        environment.BrowserProcessExited += (_, _) => ended.TrySetResult();
        var controller = await environment.CreateCoreWebView2ControllerAsync(NoWindow);
        try
        {
            var page = controller.CoreWebView2;
            page.SetVirtualHostNameToFolderMapping("page.invalid", Path.Combine(AppContext.BaseDirectory, "web"), CoreWebView2HostResourceAccessKind.Allow);
            var loaded = new TaskCompletionSource<bool>();
            page.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
            page.Navigate("https://page.invalid/chat/index.html");
            Assert.True(await loaded.Task, "The page did not load.");
            return await page.ExecuteScriptAsync(script);
        }
        finally
        {
            controller.Close();

            // The browser holds its files until it ends.
            await Task.WhenAny(ended.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            try
            {
                Directory.Delete(data, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left in the temp folder.
            }
        }
    }

    // WebView2 answers through the dispatcher of its thread.
    private static T Finish<T>(Task<T> task)
    {
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        if (!task.IsCompleted)
        {
            Dispatcher.PushFrame(frame);
        }

        return task.GetAwaiter().GetResult();
    }
}
