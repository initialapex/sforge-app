using Sforge.App.Core.Mentions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Mentions;

/// <summary>What the list after @ holds, and in which order (mention-design).</summary>
public sealed class MentionSearchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly MentionRepository App = new("app", @"C:\work\app");

    private static MentionEntry[] Entries(params string[] paths) => [.. paths.Select(p => new MentionEntry(App, p))];

    private static string[] Find(MentionEntry[] entries, string query) => [.. MentionSearch.Find(entries, query, App).Select(e => e.Path)];

    [Fact]
    [Trait("AC", "mention.search")]
    public async Task TheRepositorysFiles_AreTheTrackedAndTheNewOnes_WithTheirFolders_WithoutTheIgnored()
    {
        using var repo = new TempFolder();
        var runner = new ProcessRunner();
        async Task Git(params string[] arguments) =>
            Assert.Equal(0, (await runner.RunAsync(new ProcessRequest("git", arguments, repo.Path, TimeSpan.FromSeconds(30)))).ExitCode);
        repo.Write("src/old.cs", "x");
        repo.Write("src/removed.cs", "x");
        repo.Write(".gitignore", "bin/\n");
        await Git("init", "-q");
        await Git("add", ".");
        File.Delete(Path.Combine(repo.Path, "src", "removed.cs"));
        repo.Write("docs/操作 手冊.md", "x");
        repo.Write("bin/app.dll", "x");

        var entries = await new GitMentionFiles(runner).ListAsync(new MentionRepository("app", repo.Path));

        Assert.Equal([".gitignore", "docs/", "docs/操作 手冊.md", "src/", "src/old.cs"], entries!.Select(e => e.Path).Order(StringComparer.Ordinal));
        Assert.All(entries!.Where(e => !e.IsFolder), e => Assert.NotNull(e.ChangedAt));
    }

    [Fact]
    [Trait("AC", "mention.search")]
    public async Task AFolderThatIsNoRepository_CannotBeRead()
    {
        using var folder = new TempFolder();

        Assert.Null(await new GitMentionFiles(new ProcessRunner()).ListAsync(new MentionRepository("gone", Path.Combine(folder.Path, "gone"))));
    }

    [Fact]
    [Trait("AC", "mention.search")]
    public void TheStartOfTheName_ThenTheName_ThenThePath_ThenItsLettersInOrder()
    {
        var entries = Entries("x/VeryIdleEwer.cs", "view/other.cs", "src/HomeView.xaml", "src/ViewHost.cs", "readme.md");

        Assert.Equal(["src/ViewHost.cs", "src/HomeView.xaml", "view/other.cs", "x/VeryIdleEwer.cs"], Find(entries, "VIEW"));
    }

    [Fact]
    [Trait("AC", "mention.search")]
    public void LettersInOrder_FindAName_ButNotAcrossThePath()
    {
        var entries = Entries("src/HomeViewModel.cs", "scripts/copy/old/title.txt");

        Assert.Equal(["src/HomeViewModel.cs"], Find(entries, "hvm"));
        Assert.Empty(Find(entries, "scott"));
    }

    [Fact]
    [Trait("AC", "mention.search")]
    public void AFolder_ComesAfterTheFilesOfItsKind_AndAShorterPathFirst()
    {
        var entries = Entries("skills/", "a/longer/way/skill.md", "a/skill.md", "a/myskill.md");

        Assert.Equal(["a/skill.md", "a/longer/way/skill.md", "skills/", "a/myskill.md"], Find(entries, "skill"));
    }

    [Fact]
    [Trait("AC", "mention.search")]
    public void APathWithASlash_GoesIntoTheFolder()
    {
        Assert.Equal(["src/a.cs"], Find(Entries("src/a.cs", "docs/a.cs"), "src/a"));
    }

    [Fact]
    [Trait("AC", "mention.search")]
    public void NothingTyped_ListsTheFilesThatChangedLast()
    {
        MentionEntry[] entries =
        [
            new(App, "old.cs", Now.AddDays(-2)), new(App, "src/", Now), new(App, "new.cs", Now), new(App, "mid.cs", Now.AddHours(-1)),
        ];

        Assert.Equal(["new.cs", "mid.cs", "old.cs"], Find(entries, string.Empty));
    }

    [Fact]
    [Trait("AC", "mention.search")]
    public void TheList_HasAtMost50()
    {
        Assert.Equal(50, Find([.. Enumerable.Range(0, 80).Select(i => new MentionEntry(App, $"file{i}.cs"))], "file").Length);
    }
}
