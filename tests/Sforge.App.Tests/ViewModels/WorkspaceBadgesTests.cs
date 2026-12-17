using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The inbox counts on the workspace rows and the failed state (list-badges decision).</summary>
public sealed class WorkspaceBadgesTests
{
    private readonly FakeTimeProvider _time = new(Now);
    private readonly InboxHub _fixture = new();

    private WorkspacesViewModel Create() =>
        new(_fixture.Hub, new FakeWorkspaceSource(), new Localizer(AppLocale.TraditionalChinese), _time);

    private static WorkspaceRowViewModel Row(WorkspacesViewModel page, string id) =>
        page.Groups.SelectMany(g => g.Rows).Single(r => r.Id == id);

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void Rows_ShowTheirInboxCounts()
    {
        _fixture.Sections();

        var page = Create();

        Assert.Equal([new WorkspaceBadgeViewModel(W4.Id, "decide", "2 待決定", BadgeTone.Attention)], Row(page, W4.Id).Badges);
        Assert.Equal([new WorkspaceBadgeViewModel(W1.Id, "permission", "2 權限確認", BadgeTone.Warning)], Row(page, W1.Id).Badges);
        var verify = Assert.Single(Row(page, W5.Id).Badges);
        Assert.Equal(("verify", "1 要驗收"), (verify.Kind, verify.Text));
        Assert.Equal([new WorkspaceBadgeViewModel(W6.Id, "merged", "已合併", BadgeTone.Success)], Row(page, W6.Id).Badges);
        Assert.Equal("WorkspaceBadge-decide-20261209-device-refresh", Row(page, W4.Id).Badges[0].AutomationId);
    }

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void RowsWithoutItems_ShowNoBadge()
    {
        _fixture.Sections();

        var page = Create();

        Assert.Empty(Row(page, W3.Id).Badges);
        Assert.Empty(Row(page, W2.Id).Badges);
    }

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void PermissionsWithoutARiskyOne_AreAttention()
    {
        _fixture.Sections();
        var page = Create();

        _fixture.Hub.Apply(new PermissionResolved("p1", Now));

        Assert.Equal([new WorkspaceBadgeViewModel(W1.Id, "permission", "1 權限確認", BadgeTone.Attention)], Row(page, W1.Id).Badges);
    }

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void FailedAppSession_StoppedWithError_FirstInWaiting()
    {
        _fixture.Sections();

        var page = Create();

        var waiting = page.Groups[0];
        Assert.Equal("waiting", waiting.Key);
        var w2 = waiting.Rows[0];
        Assert.Equal(W2.Id, w2.Id);
        Assert.Equal("failed", w2.StateKey);
        Assert.Equal("已停止（錯誤）", w2.StateText);
        Assert.True(w2.IsFailed);
        Assert.False(Row(page, W1.Id).IsFailed);
    }
}
