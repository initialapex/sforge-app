using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.InboxHub;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What waits on the workspace rows, in the words of the overview, and the failed state (row-reason decision).</summary>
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

        Assert.Equal(("2 題等你決定", null), (Row(page, W4.Id).ReasonText, Row(page, W4.Id).OtherText));
        Assert.Equal(("等你允許：Bash · git push --force origin feat/x", "另有 1 權限確認"), (Row(page, W1.Id).ReasonText, Row(page, W1.Id).OtherText));
        Assert.Equal(("還有 1 個 case 要你手動檢查", null), (Row(page, W5.Id).ReasonText, Row(page, W5.Id).OtherText));
        Assert.Equal(("分支已合併進 develop，可以收尾", "close"), (Row(page, W6.Id).ReasonText, Row(page, W6.Id).StateKey));
        Assert.Equal("WorkspaceReason-20261209-device-refresh", Row(page, W4.Id).ReasonAutomationId);
    }

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void RowsWithoutItems_ShowNoBadge()
    {
        _fixture.Sections();

        var page = Create();

        Assert.Equal("agent 在終端機等你", Row(page, W3.Id).ReasonText);
        Assert.Null(Row(page, W3.Id).OtherText);
        Assert.Null(Row(page, W2.Id).OtherText);
    }

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void PermissionsWithoutARiskyOne_AreAttention()
    {
        _fixture.Sections();
        var page = Create();

        _fixture.Hub.Apply(new PermissionResolved("p1", Now));

        Assert.Equal(("waiting", "等你允許：Bash · dotnet add package X", null), (Row(page, W1.Id).StateKey, Row(page, W1.Id).ReasonText, Row(page, W1.Id).OtherText));
    }

    [Fact]
    [Trait("AC", "workspaces.badges")]
    public void FailedAppSession_StoppedWithError_InWaiting_AfterALongerWait()
    {
        _fixture.Sections();

        var page = Create();

        var waiting = page.Groups[0];
        Assert.Equal("waiting", waiting.Key);

        // The agents that stopped are first, the longest wait before the others, as on 總覽 (waiting-order).
        Assert.Equal([W3.Id, W2.Id, W1.Id], waiting.Rows.Take(3).Select(r => r.Id));
        var w2 = waiting.Rows[1];
        Assert.Equal("failed", w2.StateKey);
        Assert.Equal("已停止（錯誤）", w2.StateText);
        Assert.True(w2.IsFailed);
        Assert.False(Row(page, W1.Id).IsFailed);
    }
}
