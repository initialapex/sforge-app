using Sforge.App.Core.Mentions;

namespace Sforge.App.Core.Tests.Mentions;

/// <summary>Files of several repositories in one list (mention-search-folders).</summary>
public sealed class MentionGroupTests
{
    private static readonly MentionRepository App = new("app", @"C:\work\app");
    private static readonly MentionRepository Cli = new("cli", @"C:\work\cli");
    private static readonly MentionRepository Docs = new("work/docs", @"C:\work\docs");

    private static readonly MentionEntry[] Entries =
    [
        new(Docs, "a/Skill.md"), new(Cli, "Skill.md"), new(App, "deep/in/Skill.md"), new(App, "other.md"),
    ];

    private static (string, string)[] Find(string query) => [.. MentionSearch.Find(Entries, query, App).Select(e => (e.Repository.Name, e.Path))];

    [Fact]
    [Trait("AC", "mention.group")]
    public void EveryRepositoryIsSearched_AndTheCurrentOneGoesFirstAmongEquals() =>
        Assert.Equal([("app", "deep/in/Skill.md"), ("cli", "Skill.md"), ("work/docs", "a/Skill.md")], Find("skill"));

    [Theory]
    [InlineData("cli:skill", "cli", "Skill.md")]
    [InlineData("CLI:", "cli", "Skill.md")]
    [InlineData("work/docs:sk", "work/docs", "a/Skill.md")]
    [Trait("AC", "mention.group")]
    public void ANameAndAColon_SearchThatRepositoryOnly(string query, string repository, string path) =>
        Assert.Equal([(repository, path)], Find(query));
}
