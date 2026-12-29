using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.PermissionCardHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The agent's description on a permission card (agent-description).</summary>
public sealed class PermissionCardTextTests
{
    [Fact]
    [Trait("AC", "permission-card.description")]
    public void TheDescription_IsShownBesideTheWholeCommand()
    {
        var card = View(Request("p", "Bash", new { command = "dotnet test", description = "Run the tests" }, PermissionRisk.Normal));

        Assert.Equal(("dotnet test", "Run the tests"), (card.CommandText, card.DescriptionText));
    }

    [Fact]
    [Trait("AC", "permission-card.description")]
    public void ARiskyCommand_KeepsGuardsReason_BesideTheDescription()
    {
        var card = View(Request("p", "PowerShell", new { command = "git push --force", description = "Update the branch" }, PermissionRisk.Risky,
            new GuardFinding("git-push-force", "Force push rewrites history on the remote.")));

        Assert.Equal("強制推送會改寫遠端的歷史。", Assert.Single(card.Reasons!).Text);
        Assert.Equal("Update the branch", card.DescriptionText);
    }

    [Theory]
    [Trait("AC", "permission-card.description")]
    [InlineData("""{"command":"git status"}""")]
    [InlineData("""{"command":"git status","description":"  "}""")]
    [InlineData("""{"command":"git status","description":7}""")]
    public void WithoutADescription_ThereIsNone(string input)
    {
        using var document = JsonDocument.Parse(input);

        var card = View(Request("p", "Bash", document.RootElement, PermissionRisk.Normal));

        Assert.Equal(("git status", null), (card.CommandText, card.DescriptionText));
    }
}

/// <summary>guard's reasons in the interface language with its own sentences (guard-reason-language, guard-text-table).</summary>
public sealed class GuardReasonTextTests
{
    private static PermissionView Card(AppLocale locale, params GuardFinding[] findings) =>
        View(Request("p", "Bash", new { command = "x" }, PermissionRisk.Risky, findings), locale);

    public static TheoryData<string, string, string, string> Rules => new()
    {
        { "git-push-protected", "Pushes to the protected branch 'develop'.", "推送到受保護的分支。", "Pushes to a protected branch." },
        { "git-push-protected", "Pushes the current branch 'main', which is protected.", "推送到受保護的分支。", "Pushes to a protected branch." },
        { "git-push-protected", "The guard cannot tell in which repository this push runs.", "無法確定會推送到哪個分支，可能是受保護的分支。", "The target of this push is not certain; it may be a protected branch." },
        { "git-push-protected", "The line names more than 5 folders.", "無法確定會推送到哪個分支，可能是受保護的分支。", "The target of this push is not certain; it may be a protected branch." },
        { "git-push-protected", "The settings of the repository cannot be read.", "無法確定會推送到哪個分支，可能是受保護的分支。", "The target of this push is not certain; it may be a protected branch." },
        { "git-push-force", "o", "強制推送會改寫遠端的歷史。", "A force push rewrites history on the remote." },
        { "git-push-all", "o", "會推送所有分支，包括受保護的分支。", "Pushes every branch, the protected ones too." },
        { "git-push-delete", "o", "會刪除遠端的分支或標籤。", "Deletes a remote branch or tag." },
        { "git-push-tags", "o", "會推送所有標籤，可能包括正式版本。", "Pushes all tags, which may include release tags." },
        { "git-push-release-tag", "o", "推送正式版本的標籤。", "Pushes a release tag." },
        { "git-branch-force-delete", "o", "強制刪除分支，可能失去還沒合併的 commit。", "Force-deletes a branch; unmerged commits can be lost." },
        { "gh-pr-merge", "o", "合併 PR，這由你決定。", "Merges a pull request, which is your decision." },
        { "glab-mr-merge", "o", "合併 MR，這由你決定。", "Merges a merge request, which is your decision." },
        { "gh-release", "o", "會發佈或修改 release，外面的人看得到。", "Publishes or changes a release that others can see." },
        { "gh-repo", "o", "會建立或修改 GitHub 上的 repository。", "Creates or changes a repository on GitHub." },
        { "sforge-abandon", "o", "放棄任務，會刪除它的分支和還沒合併的 commit。", "Abandons a task: its branch and unmerged commits are deleted." },
        { "sforge-release-finish", "o", "完成發佈：合併進 main 和 develop、加標籤並推送。", "Finishes a release: merges into main and develop, tags, and pushes." },
        { "esp-efuse", "o", "燒錄或保護 eFuse，無法復原。", "Burns or protects eFuses; this cannot be undone." },
        { "esp-erase", "o", "會清除 flash，包括 NVS 和校正資料。", "Erases flash, NVS and calibration data included." },
        { "esp-security", "o", "啟用 flash 加密或 secure boot，第一次使用可能會燒錄 eFuse。", "Flash encryption or secure boot can burn eFuses on first use." },
        { "stm32-option-bytes", "o", "修改 option bytes 或全部清除，可能鎖住或清空裝置。", "Option bytes or a full erase can lock or wipe the device." },
        { "nrf-erase", "o", "會清空整個裝置，包括 UICR。", "Wipes the whole device, UICR included." },
        { "west-erase", "o", "會清除整個 flash。", "Erases the whole flash." },
    };

    [Theory]
    [MemberData(nameof(Rules))]
    [Trait("AC", "permission-card.guard-reasons")]
    public void EveryRule_IsInTheInterfaceLanguage_WithGuardsSentence(string rule, string original, string chinese, string english)
    {
        foreach (var (locale, text) in new[] { (AppLocale.TraditionalChinese, chinese), (AppLocale.English, english) })
        {
            var reason = Assert.Single(Card(locale, new GuardFinding(rule, original)).Reasons!);
            Assert.Equal(text, reason.Text);
            Assert.Equal([original], reason.Originals);
        }
    }

    [Fact]
    [Trait("AC", "permission-card.guard-reasons")]
    public void TwoSentencesOfOneRule_AreOneText_WithBothOriginals()
    {
        var reasons = Card(AppLocale.TraditionalChinese,
            new GuardFinding("git-push-force", "Force push rewrites history on the remote."),
            new GuardFinding("git-push-force", "'+feat/x' is a forced refspec."),
            new GuardFinding("git-push-release-tag", "'v1.4.0' is a release tag.")).Reasons!;

        Assert.Equal(["強制推送會改寫遠端的歷史。", "推送正式版本的標籤。"], reasons.Select(r => r.Text));
        Assert.Equal(["Force push rewrites history on the remote.", "'+feat/x' is a forced refspec."], reasons[0].Originals);
    }

    [Fact]
    [Trait("AC", "permission-card.guard-reasons")]
    public void AnUnknownRule_ShowsGuardsSentenceOnly()
    {
        var reason = Assert.Single(Card(AppLocale.TraditionalChinese, new GuardFinding("docker-push", "Pushing an image is outward-facing.")).Reasons!);

        Assert.Equal("Pushing an image is outward-facing.", reason.Text);
        Assert.Empty(reason.Originals);
    }

    [Fact]
    [Trait("AC", "permission-card.guard-reasons")]
    public void AGuardThatCouldNotCheck_IsRisky_AndSaysSoWithTheError()
    {
        var card = View(Request("p", "Bash", new { command = "x" }, PermissionRisk.Risky) with { Note = "sforge.exe timed out after 15 s." });

        Assert.Equal((true, true), (card.IsRisky, card.IsDenyDefault));
        var reason = Assert.Single(card.Reasons!);
        Assert.Equal("sforge guard 沒能檢查這個指令，所以當成有風險。", reason.Text);
        Assert.Equal(["sforge.exe timed out after 15 s."], reason.Originals);
    }
}

/// <summary>Edit, Write, NotebookEdit and other tools as something to read (readable-input, tool-input-shapes).</summary>
public sealed class ToolInputTextTests
{
    private static PermissionContent Content(string tool, object input) =>
        Assert.IsType<PermissionContent>(View(Request("p", tool, input, PermissionRisk.Unchecked)).Content);

    [Fact]
    [Trait("AC", "permission-card.readable-input")]
    public void AnEdit_ShowsTheFileAndTheChangedLines()
    {
        var content = Content("Edit", new
        {
            file_path = Worktree + @"\src\a.txt",
            old_string = "alpha\nbeta\ngamma",
            new_string = "alpha\nBETA\ndelta\ngamma",
            replace_all = false,
        });

        Assert.Equal((PermissionContentKind.Edit, "編輯檔案", @"src\a.txt", "−1 +2 行"), (content.Kind, content.ActionText, content.Path, content.SummaryText));
        Assert.Equal(
            [
                new PermissionLine(PermissionLineKind.Same, "alpha"),
                new PermissionLine(PermissionLineKind.Removed, "beta"),
                new PermissionLine(PermissionLineKind.Added, "BETA"),
                new PermissionLine(PermissionLineKind.Added, "delta"),
                new PermissionLine(PermissionLineKind.Same, "gamma"),
            ],
            content.Lines);
        Assert.Empty(content.Fields);
    }

    [Fact]
    [Trait("AC", "permission-card.readable-input")]
    public void AnEditOfEveryMatch_OutsideTheWorktree_SaysSo_WithTheFullPath()
    {
        var content = Content("Edit", new { file_path = @"C:\Users\x\.gitconfig", old_string = "a", new_string = "b", replace_all = true });

        Assert.Equal((@"C:\Users\x\.gitconfig", "−1 +1 行 · 取代檔案裡所有相同的文字"), (content.Path, content.SummaryText));
    }

    [Fact]
    [Trait("AC", "permission-card.readable-input")]
    public void AWrite_ShowsTheContent_AndThatAnExistingFileIsReplaced()
    {
        var content = Content("Write", new { file_path = Worktree + @"\b.txt", content = "line one\nline two\n" });

        Assert.Equal((PermissionContentKind.Write, "寫入整個檔案", "b.txt", "2 行 · 已有的檔案會被取代"), (content.Kind, content.ActionText, content.Path, content.SummaryText));
        Assert.Equal(["line one", "line two"], content.Lines.Select(l => l.Text));
    }

    [Fact]
    [Trait("AC", "permission-card.readable-input")]
    public void ANotebookEdit_ShowsTheCell_AndTheFieldsWithoutAPlace()
    {
        var content = Content("NotebookEdit", new { notebook_path = Worktree + @"\n.ipynb", cell_id = "c1", new_source = "x = 2", edit_mode = "replace" });

        Assert.Equal((PermissionContentKind.Notebook, "編輯 notebook", "n.ipynb", "儲存格 c1 · 新內容 1 行"), (content.Kind, content.ActionText, content.Path, content.SummaryText));
        Assert.Equal(["x = 2"], content.Lines.Select(l => l.Text));
        Assert.Equal([new PermissionField("edit_mode", "replace")], content.Fields);
    }

    [Fact]
    [Trait("AC", "permission-card.readable-input")]
    public void AnotherTool_ListsItsFields_InOrder()
    {
        var content = Content("mcp__mail__send_message", new { to = "a@example.com", body = "Hi\nthere", urgent = true });

        Assert.Equal(PermissionContentKind.Fields, content.Kind);
        Assert.Equal(
            [new PermissionField("to", "a@example.com"), new PermissionField("body", "Hi\nthere"), new PermissionField("urgent", "true")],
            content.Fields);
    }

    [Theory]
    [Trait("AC", "permission-card.readable-input")]
    [InlineData("""{"file_path":42,"old_string":"a","new_string":"b"}""")]
    [InlineData("""{"file_path":"a.txt","patch":"@@"}""")]
    public void AnUnknownShape_IsShownAsItIs(string input)
    {
        using var document = JsonDocument.Parse(input);

        var card = View(Request("p", "Edit", document.RootElement, PermissionRisk.Unchecked));

        Assert.Equal((PermissionContentKind.Raw, "看不懂這個輸入的格式，照原樣顯示："), (card.Content!.Kind, card.Content.SummaryText));
        using var shown = JsonDocument.Parse(card.CommandText);
        Assert.True(JsonElement.DeepEquals(document.RootElement, shown.RootElement));
    }
}
