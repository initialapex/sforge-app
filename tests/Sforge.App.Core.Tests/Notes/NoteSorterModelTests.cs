using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Notes;

/// <summary>The model of new agents is not the note sorter's (note-sorter-model).</summary>
public sealed class NoteSorterModelTests
{
    [Fact]
    [Trait("AC", "agent-model.notes-unchanged")]
    public async Task WithAnotherModelSaved_ANoteIsStillSortedWithHaiku()
    {
        new AgentModelSetting(new AppSettings(@"C:\data", new FakeFileSystem())).Save(AgentModel.Opus);
        var sessions = new FakeSorterSessions();
        var sort = new ClaudeNoteSorter(sessions.Create, @"C:\notes", TimeProvider.System).SortAsync("ask amy", ["sforge-app"]);
        var session = await sessions.CreatedAsync(0);
        await session.WhenSent;
        session.Answer("""{"project":"sforge-app","category":"ToDo","text":"Ask Amy"}""");
        await sort.Within();

        Assert.Null(session.Spec.Model);
        var arguments = session.Spec.ExtraArguments.ToList();
        Assert.Equal("haiku", arguments[arguments.IndexOf("--model") + 1]);
        Assert.DoesNotContain("opus", arguments);
    }
}
