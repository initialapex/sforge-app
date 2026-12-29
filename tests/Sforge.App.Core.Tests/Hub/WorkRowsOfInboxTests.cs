using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>How the rows take over what the inbox lists, and the waits that are no item of it.</summary>
public sealed class WorkRowsOfInboxTests
{
    [Fact]
    [Trait("AC", "overview.order")]
    public void EveryItemOfTheInbox_IsInExactlyOneRow_InTheOrderOfItsSection_TheLongestWaitFirst()
    {
        var state = Sections.State();

        var rows = WorkRows.Of(state);

        Assert.Equal(
            ["20261211-w3", "20261211-w2", "20261211-w1", "20261211-w4", "20261211-w7", "20261211-w5", "20261211-w6"],
            rows.Select(r => r.WorkspaceId));
        Assert.Equal(
            InboxBuilder.Build(state).Sections.Sum(s => s.Items.Count),
            rows.Sum(r => (r.Item is null ? 0 : 1) + r.Others.Count));
        Assert.Equal(["p1", "p2"], rows[2].Others.Prepend(rows[2].Item!).Cast<PermissionItem>().Select(i => i.Permission.Ask.RequestId));
    }

    [Fact]
    [Trait("AC", "overview.order")]
    public void AMockupComesBeforeTheSpec_WhateverTheOrderInTheFile()
    {
        var state = HubState.Empty with
        {
            RepositoryPath = Repo,
            Loaded = true,
            Workspaces = [Ws("w")],
            Details = new Dictionary<string, WorkspaceDetail>(StringComparer.Ordinal)
            {
                ["w"] = Detail("w") with
                {
                    Stops = [new ReviewStop("s1", ReviewStopKind.SpecFinal, null, null, 1, Now), new ReviewStop("s2", ReviewStopKind.Mockup, 1, "mockup-v1.html", null, Now)],
                },
            },
        };

        var row = Assert.Single(WorkRows.Of(state));

        Assert.Equal(ReviewStopKind.Mockup, Assert.IsType<ReviewStopItem>(row.Item).Stop.Kind);
        Assert.Equal(ReviewStopKind.SpecFinal, Assert.IsType<ReviewStopItem>(Assert.Single(row.Others)).Stop.Kind);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, WorkRowKind.NewTask)]
    [Trait("AC", "overview.row-actions")]
    public void ADismissedNewTask_LeavesTheList_AndAnOpenOneStays(bool dismiss, WorkRowKind? expected)
    {
        var hub = new ForgeHub(null);
        hub.Apply(new RepositoryOpened(Repo, Now));
        hub.Apply(new AgentSessionOpened(S1, null, "chat", Now) { IsChat = true, IsNewTask = true });
        hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", Now));
        Assert.Equal(SessionActivity.Failed, Assert.Single(WorkRows.Of(hub.State)).Activity);

        if (dismiss)
        {
            hub.Apply(new AgentFailureDismissed(S1, Now));
        }

        Assert.Equal(expected, WorkRows.Of(hub.State).SingleOrDefault()?.Kind);
        Assert.False(Assert.Single(hub.State.Sessions).HiddenFromChats);
    }
}
