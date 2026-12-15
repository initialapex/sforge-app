using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Notes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Notes;

/// <summary>The sorter runs one short headless claude session per note (note-sorter.claude-run, notes.sort-failed).</summary>
public sealed class ClaudeNoteSorterTests
{
    private const string Folder = @"C:\Users\dev\.sforge\notes";
    private const string Amy = "問 amy release 日期";
    private const string Answer = """{"project":"sforge-app","category":"ToDo","text":"Ask Amy for the release date"}""";

    private static readonly IReadOnlyList<string> Projects = ["sforge-app", "sforge-cli", "家裡"];

    private readonly FakeSorterSessions _sessions = new();
    private readonly TimerWatchingTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 6, 0, 0, TimeSpan.Zero));

    private ClaudeNoteSorter Create() => new(_sessions.Create, Folder, _time);

    /// <summary>Starts a sort and waits until its message was sent.</summary>
    private async Task<(Task<NoteSorting?> Sort, FakeSorterSession Session)> SortUntilSentAsync()
    {
        var sort = Create().SortAsync(Amy, Projects);
        var session = await _sessions.CreatedAsync(0);
        await session.WhenSent;
        return (sort, session);
    }

    // The value after an option in an argument list; null when the option is missing or last.
    private static string? ValueAfter(IReadOnlyList<string> arguments, string option)
    {
        var at = arguments.ToList().IndexOf(option);
        return at < 0 || at + 1 >= arguments.Count ? null : arguments[at + 1];
    }

    // ---- note-sorter.claude-run ----

    [Fact]
    [Trait("AC", "note-sorter.claude-run")]
    public async Task Sort_StartsOneSession_InTheNotesFolder_WithTheSorterArguments()
    {
        var (sort, session) = await SortUntilSentAsync();
        session.Answer(Answer);
        await sort.Within();

        var spec = Assert.Single(_sessions.Created).Spec;
        Assert.True(session.Started);
        Assert.Equal(Folder, spec.WorkingDirectory);
        Assert.Equal("haiku", ValueAfter(spec.ExtraArguments, "--model"));
        Assert.Equal(string.Empty, ValueAfter(spec.ExtraArguments, "--tools"));
        Assert.Contains("--no-session-persistence", spec.ExtraArguments);
        Assert.Equal("project", ValueAfter(spec.ExtraArguments, "--setting-sources"));
    }

    [Fact]
    [Trait("AC", "note-sorter.claude-run")]
    public async Task Sort_PassesAJsonSchemaOfProjectCategoryAndText()
    {
        var (sort, session) = await SortUntilSentAsync();
        session.Answer(Answer);
        await sort.Within();

        var schema = ValueAfter(session.Spec.ExtraArguments, "--json-schema");
        Assert.NotNull(schema);
        using var document = JsonDocument.Parse(schema);
        var properties = document.RootElement.GetProperty("properties");
        Assert.True(properties.TryGetProperty("project", out _));
        Assert.True(properties.TryGetProperty("category", out _));
        Assert.True(properties.TryGetProperty("text", out _));
    }

    [Fact]
    [Trait("AC", "note-sorter.claude-run")]
    public async Task Sort_SendsOneMessage_WithTheNoteAndEveryCandidate()
    {
        var (sort, session) = await SortUntilSentAsync();
        session.Answer(Answer);
        await sort.Within();

        var message = Assert.Single(session.Sent);
        Assert.Contains(Amy, message, StringComparison.Ordinal);
        Assert.Contains("sforge-app", message, StringComparison.Ordinal);
        Assert.Contains("sforge-cli", message, StringComparison.Ordinal);
        Assert.Contains("家裡", message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "note-sorter.claude-run")]
    public async Task Sort_StopsTheSessionAfterTheTurn()
    {
        var (sort, session) = await SortUntilSentAsync();
        Assert.Equal(0, session.Stops);

        session.Answer(Answer);
        await sort.Within();

        Assert.True(session.Stops >= 1);
    }

    [Fact]
    [Trait("AC", "note-sorter.claude-run")]
    public async Task Sort_TheTurnsResult_IsTheAnswer()
    {
        var (sort, session) = await SortUntilSentAsync();

        session.Answer(Answer);

        Assert.Equal(new NoteSorting("sforge-app", NoteCategory.ToDo, "Ask Amy for the release date"), await sort.Within());
    }

    [Fact]
    [Trait("AC", "note-sorter.claude-run")]
    public void SorterArguments_HoldTheModelNoToolsNoPersistenceProjectSettingsAndSchema()
    {
        var arguments = ClaudeNoteSorter.SorterArguments;

        Assert.Equal("haiku", ValueAfter(arguments, "--model"));
        Assert.Equal(string.Empty, ValueAfter(arguments, "--tools"));
        Assert.Contains("--no-session-persistence", arguments);
        Assert.Equal("project", ValueAfter(arguments, "--setting-sources"));
        Assert.NotNull(ValueAfter(arguments, "--json-schema"));
    }

    // ---- notes.sort-failed: the sorter's part ----

    [Fact]
    [Trait("AC", "notes.sort-failed")]
    public async Task ClaudeCannotStart_IsNoAnswer()
    {
        _sessions.StartError = new InvalidOperationException("claude was not found");

        var answer = await Create().SortAsync(Amy, Projects).Within();

        Assert.Null(answer);
    }

    [Fact]
    [Trait("AC", "notes.sort-failed")]
    public async Task ErrorTurn_IsNoAnswer_AndTheSessionStops()
    {
        var (sort, session) = await SortUntilSentAsync();

        session.Answer(Answer, isError: true);

        Assert.Null(await sort.Within());
        Assert.True(session.Stops >= 1);
    }

    [Theory]
    [Trait("AC", "notes.sort-failed")]
    [InlineData("Sure! It belongs to sforge-app.")]
    [InlineData("""{"project":"sforge-app","category":"Someday","text":"x"}""")]
    [InlineData("""{"project":"sforge-app"}""")]
    [InlineData("")]
    public async Task AnswerOfTheWrongShape_IsNoAnswer(string result)
    {
        var (sort, session) = await SortUntilSentAsync();

        session.Answer(result);

        Assert.Null(await sort.Within());
    }

    [Fact]
    [Trait("AC", "notes.sort-failed")]
    public async Task ClaudeEndsBeforeTheTurn_IsNoAnswer()
    {
        var (sort, session) = await SortUntilSentAsync();

        session.Raise(new SessionEnded(session.SessionId, false, 1, "Invalid API key"));

        Assert.Null(await sort.Within());
    }

    [Fact]
    [Trait("AC", "notes.sort-failed")]
    public async Task TwoMinutesPass_IsNoAnswer_AndTheSessionStops()
    {
        var (sort, session) = await SortUntilSentAsync();
        await _time.WhenTimerCreated;

        _time.Advance(ClaudeNoteSorter.Limit + TimeSpan.FromSeconds(1));

        Assert.Null(await sort.Within());
        Assert.True(session.Stops >= 1);
    }
}
