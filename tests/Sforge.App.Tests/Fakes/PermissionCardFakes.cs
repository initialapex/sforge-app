using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>One workspace w1 whose app session asks for permissions, and its detail page.</summary>
public sealed class PermissionCardHarness
{
    public static readonly Guid S = Guid.Parse("aaaaaaaa-6666-6666-6666-666666666666");

    public PermissionCardHarness()
    {
        H.List(DetailHarness.Ws("w1"));
        H.Read("w1", DetailHarness.Req(), DetailHarness.Verify());
        H.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", DetailHarness.Now));
    }

    public DetailHarness H { get; } = new();

    public FakeChatPanel Chat { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public static string Worktree => DetailHarness.Ws("w1").Path;

    /// <summary>A request with the whole <paramref name="input"/>, as claude sends it.</summary>
    public static PermissionAsked Request(string id, string tool, object input, PermissionRisk risk, params GuardFinding[] findings) =>
        new(S, id, tool, "tool-" + id, JsonSerializer.SerializeToElement(input), risk, findings, null) { WorkingDirectory = Worktree };

    public void Ask(PermissionAsked asked) => H.Hub.Apply(new PermissionRequested(asked, H.Time.GetUtcNow()));

    public WorkspaceDetailViewModel Page(AppLocale locale = AppLocale.TraditionalChinese, IAgentSessions? sessions = null)
    {
        var page = new WorkspaceDetailViewModel(
            H.Hub, H.Details, H.Navigation, H.Folders, H.Terminal, new Localizer(locale), H.Time, Chat,
            null, null, H.Notifications, H.Motion, null, null, new FakeLinkOpener(), null, sessions ?? H.Sessions, clipboard: Clipboard);
        page.Open("w1");
        return page;
    }

    /// <summary>The card of one request, as both places show it.</summary>
    public static PermissionView View(PermissionAsked asked, AppLocale locale = AppLocale.TraditionalChinese)
    {
        var h = new PermissionCardHarness();
        h.Ask(asked);
        return Assert.IsType<PermissionItemViewModel>(Assert.Single(h.Page(locale).AgentCards)).View;
    }
}
