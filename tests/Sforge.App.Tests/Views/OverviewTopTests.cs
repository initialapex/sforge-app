using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The top of 總覽 is one line, so that what waits begins higher (compact-top decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class OverviewTopTests
{
    private static List<OverviewTarget> Opened(InPlaceBench b)
    {
        List<OverviewTarget> opened = [];
        b.H.Overview.OpenRequested += (_, target) => opened.Add(target);
        return opened;
    }

    [Fact]
    [Trait("AC", "overview-top.labels")]
    public void EveryRepository_IsALabelOnTheTitlesLine_WithItsCount() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"), new Shop("b2"));
            b.AskCommand(B, "b1", "p1");
            b.AskCommand(B, "b2", "p2");
        },
        b =>
        {
            var title = b["OverviewPageTitle"];
            var bottom = b.Top("OverviewPageTitle") + title.ActualHeight;
            foreach (var name in (string[])["app", "tools", "docs"])
            {
                b.In("OverviewRepos", "OverviewRepo-" + name);
                Assert.Contains(name, b.Text("OverviewRepo-" + name), StringComparison.Ordinal);
                Assert.True(b.Top("OverviewRepo-" + name) < bottom, name + " is below the title.");
            }

            Assert.Contains("2", b.Text("OverviewRepo-tools"), StringComparison.Ordinal);
            Assert.Contains("目前", b.Text("OverviewRepo-app"), StringComparison.Ordinal);
            Assert.DoesNotContain("目前", b.Text("OverviewRepo-tools"), StringComparison.Ordinal);
            Assert.False(b.Shows("OverviewLead"));
            Assert.Equal(b.H.Overview.Lead, title.ToolTip);

            var opened = Opened(b);
            b.Click("OverviewRepo-tools");
            Assert.Equal([new RepositoryTarget(B)], opened);
        });

    [Fact]
    [Trait("AC", "overview-top.labels")]
    public void ARepositoryThatIsStillRead_SaysSoOnItsLabel() => InPlaceBench.Run(_ => { }, b =>
    {
        // Listed, but what its workspace says is not read yet.
        b.Hub.Apply(new Sforge.App.Core.Hub.RepositoryRead(B, [GroupHarness.Ws(B, "b1")], true, Now, null, new Dictionary<string, Sforge.App.Core.Hub.WorkspaceDetail>(), [], Now));
        ViewHost.Drain();

        Assert.Contains("讀取中", b.Text("OverviewRepo-tools"), StringComparison.Ordinal);
        Assert.True(b.Top("OverviewRepo-tools") < b.Top("OverviewPageTitle") + b["OverviewPageTitle"].ActualHeight);
    });

    [Fact]
    [Trait("AC", "overview-top.labels")]
    public void AFolderThatIsGone_KeepsItsReasonAndItsRepair() => InPlaceBench.Run(
        b =>
        {
            b.H.Files.Directories.Remove(C);
            b.H.Break(C, "gone");
        },
        b =>
        {
            Assert.Contains("找不到資料夾", b.Text("OverviewRepoError-docs"), StringComparison.Ordinal);
            Assert.Contains(C, b.Text("OverviewRepoError-docs"), StringComparison.Ordinal);

            b.Click("OverviewRepoFix-docs");
            Assert.IsType<GroupEditorViewModel>(b.H.Window.Page);
        });

    [Fact]
    [Trait("AC", "overview-top.labels")]
    public void ARepositoryWithoutSforge_GoesToItsCheck() => InPlaceBench.Run(
        b =>
        {
            b.H.Files.Files.Remove(C + @"\.sforge.json");
            b.H.Put(C);
        },
        b =>
        {
            Assert.False(string.IsNullOrWhiteSpace(b.Text("OverviewRepoError-docs")));

            var opened = Opened(b);
            b.Click("OverviewRepoFix-docs");
            Assert.Equal([new RepositoryTarget(C)], opened);
        });

    [Fact]
    [Trait("AC", "overview-top.labels")]
    public void WhatTheAgentsRead_IsAtTheFootOfThePage() => InPlaceBench.Run(b => b.H.Put(B, new Shop("b1")), b =>
    {
        var foot = Math.Max(b.Top("OverviewWorkspacesList"), b.Top("OverviewIssuesTitle"));

        Assert.True(b.Top("OverviewAgentReads") > foot, "OverviewAgentReads is not at the foot.");
        Assert.Contains("編輯專案組", b.Text("OverviewPage"), StringComparison.Ordinal);
    });
}
