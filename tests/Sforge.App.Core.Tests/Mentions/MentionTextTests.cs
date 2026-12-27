using Sforge.App.Core.Mentions;

namespace Sforge.App.Core.Tests.Mentions;

/// <summary>How a mention is written in the box, in the message and in the conversation (mention-format).</summary>
public sealed class MentionTextTests
{
    private static readonly MentionRepository App = new("app", @"C:\work\app\.claude\worktrees\w1");
    private static readonly MentionRepository Tools = new("tools", @"C:\work\my tools");

    [Theory]
    [InlineData("src/a.cs", false, "@src/a.cs")]
    [InlineData("src/a.cs", true, "@app:src/a.cs")]
    [InlineData("docs/操作 手冊.md", false, "@\"docs/操作 手冊.md\"")]
    [InlineData("docs/操作.md", true, "@\"app:docs/操作.md\"")]
    [InlineData("src/", false, "@src/")]
    [Trait("AC", "mention.pick")]
    public void AMention_IsShort_AndQuotedWhenItMustBe(string path, bool withRepository, string expected) =>
        Assert.Equal(expected, MentionText.Write(new MentionEntry(App, path), withRepository));

    [Fact]
    [Trait("AC", "mention.send")]
    public void TheMessage_HasARelativePathForTheAgentsFolder_AndTheFullOneElsewhere()
    {
        MentionEntry[] picked = [new(App, "src/a.cs"), new(Tools, "docs/操作.md")];

        var message = MentionText.ToMessage("照著 @\"tools:docs/操作.md\" 改 @src/a.cs ，問 @scott", picked, App.Folder);

        Assert.Equal("照著 @\"C:\\work\\my tools\\docs\\操作.md\" 改 @\"src/a.cs\" ，問 @scott", message);
    }

    [Fact]
    [Trait("AC", "mention.send")]
    public void AMentionThatNamesTheAgentsRepository_IsRelativeToo()
    {
        Assert.Equal("看 @\"src/a.cs\" 。", MentionText.ToMessage("看 @app:src/a.cs 。", [new(App, "src/a.cs")], App.Folder));
    }

    [Fact]
    [Trait("AC", "mention.send")]
    public void AMention_DoesNotReachIntoALongerOne()
    {
        var message = MentionText.ToMessage("@src/a.cs @src/a.csproj", [new(App, "src/a.cs"), new(App, "src/a.csproj")], App.Folder);

        Assert.Equal("@\"src/a.cs\" @\"src/a.csproj\"", message);
    }

    [Fact]
    [Trait("AC", "mention.send")]
    public void TheConversation_ShowsTheShortFormAgain()
    {
        MentionEntry[] picked = [new(App, "src/a.cs"), new(Tools, "docs/操作.md")];
        const string Typed = "照著 @\"tools:docs/操作.md\" 改 @src/a.cs ，問 @scott";

        Assert.Equal(Typed, MentionText.ToShown(MentionText.ToMessage(Typed, picked, App.Folder), [App, Tools]));
    }
}
