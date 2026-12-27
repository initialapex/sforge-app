using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>A repository of the group that cannot be read says why in its section, with what repairs it (compact-top decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class RepositoryRepairTests
{
    [Fact]
    [Trait("AC", "overview-top.labels")]
    public void AFolderThatIsGone_KeepsItsReasonAndItsRepair() => PagesBench.Run(
        b =>
        {
            b.H.Files.Directories.Remove(C);
            b.H.Break(C, "gone");
        },
        b =>
        {
            Assert.Contains("找不到資料夾", b.Text("WorkspaceRepo-docs"), StringComparison.Ordinal);
            Assert.Contains(C, Assert.IsType<string>(b["WorkspaceRepoState-docs"].ToolTip), StringComparison.Ordinal);

            b.Click("WorkspaceRepoFix-docs");
            Assert.IsType<GroupEditorViewModel>(b.H.Window.Page);
        });

    [Fact]
    [Trait("AC", "overview-top.labels")]
    public void ARepositoryWithoutSforge_GoesToItsCheck() => PagesBench.Run(
        b =>
        {
            b.H.Files.Files.Remove(C + @"\.sforge.json");
            b.H.Put(C);
        },
        b =>
        {
            List<OpenTarget> opened = [];
            b.H.Workspaces.OpenRequested += (_, target) => opened.Add(target);

            b.Click("WorkspaceRepoFix-docs");

            Assert.Equal([new RepositoryTarget(C)], opened);
        });
}
