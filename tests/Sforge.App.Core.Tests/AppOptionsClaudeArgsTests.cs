using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests;

/// <summary><c>--claude-args</c> adds arguments to every session the app starts (live-claude-args).</summary>
public sealed class AppOptionsClaudeArgsTests
{
    private const string Profile = @"C:\Users\dev";

    [Fact]
    [Trait("AC", "chat-session.extra-args")]
    public void ClaudeArgs_AreSplitAtSpaces_AlsoWhenTheyStartWithDashes()
    {
        var options = AppOptions.Parse(
            ["--claude-args", "--setting-sources project --strict-mcp-config --model haiku", "--locale", "en"], Profile);

        Assert.Equal(["--setting-sources", "project", "--strict-mcp-config", "--model", "haiku"], options.ClaudeArguments);
        Assert.Equal(AppLocale.English, options.Locale);
    }

    [Fact]
    [Trait("AC", "chat-session.extra-args")]
    public void ClaudeArgs_WithoutAValue_IsAnError() =>
        Assert.Throws<ArgumentException>(() => AppOptions.Parse(["--claude-args"], Profile));

    [Fact]
    [Trait("AC", "chat-session.extra-args")]
    public async Task StartAndResume_BothCarryTheExtraArguments()
    {
        var claude = new ConversationFixture(["--model", "haiku"]);

        await claude.Conversations.SendAsync(claude.W.Id, "hi");
        await claude.AnswerAndEndAsync();
        await claude.Conversations.SendAsync(claude.W.Id, "again");

        Assert.Equal(2, claude.Launcher.Created.Count);
        Assert.False(claude.Launcher.Created[0].Spec.Resume);
        Assert.True(claude.Launcher.Created[1].Spec.Resume);
        Assert.All(claude.Launcher.Created, s => Assert.Equal(["--model", "haiku"], s.Spec.ExtraArguments));
    }

    [Fact]
    [Trait("AC", "chat-session.extra-args")]
    public async Task WithoutTheOption_NoExtraArguments()
    {
        Assert.Empty(AppOptions.Parse([], Profile).ClaudeArguments);
        var claude = new ConversationFixture();

        await claude.Conversations.SendAsync(claude.W.Id, "hi");

        Assert.Empty(Assert.Single(claude.Launcher.Created).Spec.ExtraArguments);
    }
}
