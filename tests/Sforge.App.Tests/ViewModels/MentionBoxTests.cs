using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>@ in the message box: the list, the pick, and the message (mention-design).</summary>
public sealed class MentionBoxTests
{
    private static BoxHarness Open(bool inGroup = false)
    {
        var h = new BoxHarness();
        h.Mentions.Paths[BoxHarness.App] = ["src/HomeView.xaml", "docs/操作 手冊.md", "docs/"];
        h.Mentions.Paths[BoxHarness.Tools] = ["src/HomeTool.cs"];
        h.Mentions.Paths[BoxHarness.Docs] = ["home.md"];
        if (inGroup)
        {
            h.Repositories = [new("app", BoxHarness.App), new("tools", BoxHarness.Tools), new("docs", BoxHarness.Docs)];
        }

        h.Box.Show("a");
        return h;
    }

    private static string[] Listed(BoxHarness h) => [.. h.Box.Mention.Entries.Select(e => e.Repository.Name + ":" + e.Path)];

    // ---------- mention.pick ----------

    [Theory]
    [InlineData("@", true)]
    [InlineData("看 @", true)]
    [InlineData("請看@", true)]
    [InlineData("（@", true)]
    [InlineData("第一行\n@", true)]
    [InlineData("me@", false)]
    [InlineData("a1@", false)]
    [Trait("AC", "mention.pick")]
    public void TheList_OpensAfterABlankChineseOrPunctuation_ButNotInAnAddress(string typed, bool opens)
    {
        using var h = Open();

        h.Type(typed);

        Assert.Equal(opens, h.Box.Mention.IsOpen);
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void PastedText_NeverOpensIt()
    {
        using var h = Open();
        h.Clipboard.Content = new ClipboardContent { HasText = true };

        Assert.False(h.Box.Paste());
        h.Box.Text = "看 @home";

        Assert.False(h.Box.Mention.IsOpen);
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void Enter_WritesTheMention_WithBlanksAroundIt()
    {
        using var h = Open();
        h.Type("請看@homev");

        Assert.True(h.Box.Press(MentionKey.Enter));

        Assert.Equal("請看 @src/HomeView.xaml ", h.Box.Text);
        Assert.Equal(h.Box.Text.Length, h.Box.Caret);
        Assert.False(h.Box.Mention.IsOpen);
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void APathWithABlankOrChinese_IsQuoted()
    {
        using var h = Open();
        h.Type("@手冊");

        h.Box.Press(MentionKey.Enter);

        Assert.Equal("@\"docs/操作 手冊.md\" ", h.Box.Text);
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void Tab_GoesIntoAFolder_AndMarksAFile()
    {
        using var h = Open();
        h.Type("@docs");
        Assert.Equal("app:docs/", Listed(h)[0]);

        Assert.True(h.Box.Press(MentionKey.Tab));

        Assert.True(h.Box.Mention.IsOpen);
        Assert.Equal("@docs/", h.Box.Text);
        Assert.Contains("app:docs/操作 手冊.md", Listed(h));

        h.Type("手");
        h.Box.Press(MentionKey.Tab);
        Assert.Equal("@\"docs/操作 手冊.md\" ", h.Box.Text);
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void Escape_ClosesTheListOnly_AndItStaysClosedForThisAt()
    {
        using var h = Open();
        h.Type("@ho");

        Assert.True(h.Box.Press(MentionKey.Escape));
        h.Type("m");

        Assert.False(h.Box.Mention.IsOpen);
        Assert.Equal("@hom", h.Box.Text);
        Assert.False(h.Box.Press(MentionKey.Escape));
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void ABlank_ClosesIt()
    {
        using var h = Open();
        h.Type("@ho ");

        Assert.False(h.Box.Mention.IsOpen);
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void WithoutAMatch_EnterIsTheTextBoxs()
    {
        using var h = Open();
        h.Type("@scott");

        Assert.Equal("沒有符合「scott」的檔案", h.Box.Mention.EmptyText);
        Assert.False(h.Box.Press(MentionKey.Enter));
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public async Task Sending_ClosesTheList_AndMarksNothing()
    {
        using var h = Open();
        h.Type("@homev");

        await h.Box.SendCommand.ExecuteAsync(null);

        Assert.Equal("@homev", Assert.Single(h.Sent).Message);
        Assert.False(h.Box.Mention.IsOpen);
    }

    [Fact]
    [Trait("AC", "mention.pick")]
    public void TheArrows_MoveTheSelection()
    {
        using var h = Open(inGroup: true);
        h.Type("@home");
        var entries = h.Box.Mention.Entries;
        Assert.Same(entries[0], h.Box.Mention.Selected);

        Assert.True(h.Box.Press(MentionKey.Down));

        Assert.Same(entries[1], h.Box.Mention.Selected);
        h.Box.Press(MentionKey.Up);
        Assert.Same(entries[0], h.Box.Mention.Selected);
    }

    // ---------- mention.group ----------

    [Fact]
    [Trait("AC", "mention.group")]
    public void InAGroup_EveryRepositoryIsSearched_AndAnotherOnesFileNamesIt()
    {
        using var h = Open(inGroup: true);
        h.Type("@home");
        Assert.Equal(["app:src/HomeView.xaml", "docs:home.md", "tools:src/HomeTool.cs"], Listed(h));

        h.Box.Press(MentionKey.Down);
        h.Box.Press(MentionKey.Enter);

        Assert.Equal("@docs:home.md ", h.Box.Text);
    }

    [Fact]
    [Trait("AC", "mention.group")]
    public void ARepositoryThatCannotBeRead_IsNamed_AndTheOthersAreSearched()
    {
        using var h = Open(inGroup: true);
        h.Mentions.Unreadable.Add(BoxHarness.Docs);

        h.Type("@home");

        Assert.Equal(["app:src/HomeView.xaml", "tools:src/HomeTool.cs"], Listed(h));
        Assert.Equal("沒有搜尋 docs：讀不到這個 repo。", h.Box.Mention.RepositoryErrorText);
    }

    [Fact]
    [Trait("AC", "mention.group")]
    public void TheStartPageInAGroup_NamesTheCurrentRepositoryToo()
    {
        using var h = Open(inGroup: true);
        h.NamesRepositories = true;
        h.Type("@homev");

        h.Box.Press(MentionKey.Enter);

        Assert.Equal("@app:src/HomeView.xaml ", h.Box.Text);
    }

    // ---------- mention.send ----------

    [Fact]
    [Trait("AC", "mention.send")]
    public async Task TheMessage_HasPathsTheAgentCanRead()
    {
        using var h = Open(inGroup: true);
        h.Files.Fake.Files[@"C:\work\app\src\HomeView.xaml"] = "x";
        h.Files.Fake.Files[@"C:\work\tools\src\HomeTool.cs"] = "x";
        h.Type("照著 @homet");
        h.Box.Press(MentionKey.Enter);
        h.Type("改 @homev");
        h.Box.Press(MentionKey.Enter);

        await h.Box.SendCommand.ExecuteAsync(null);

        Assert.Equal("照著 @\"C:\\work\\tools\\src\\HomeTool.cs\" 改 @\"src/HomeView.xaml\"", Assert.Single(h.Sent).Message);
    }

    [Fact]
    [Trait("AC", "mention.send")]
    public async Task AMarkedFileThatIsGone_StopsTheSend_UntilTheDeveloperWantsItAnyway()
    {
        using var h = Open();
        h.Type("看 @homev");
        h.Box.Press(MentionKey.Enter);
        h.Type("和 @typed");

        await h.Box.SendCommand.ExecuteAsync(null);

        Assert.Empty(h.Sent);
        Assert.Equal("沒有送出：找不到 src/HomeView.xaml。", h.Box.MentionError);

        await h.Box.SendAnywayCommand.ExecuteAsync(null);

        Assert.Equal("看 @\"src/HomeView.xaml\" 和 @typed", Assert.Single(h.Sent).Message);
        Assert.Null(h.Box.MentionError);
    }
}
