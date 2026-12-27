using System.Collections.Concurrent;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>How soon the transcripts of sessions that the app did not start reach the hub (transcript-reader).</summary>
public sealed class TranscriptSourceTests : IDisposable
{
    private const string Ui = "7e5a0000-1111-2222-3333-444455556666";
    private const string Art = "8e5a0000-1111-2222-3333-444455556666";

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly Reader _reader = new();
    private readonly TranscriptSource _source;
    private readonly ConcurrentQueue<TranscriptRead> _applied = new();

    public TranscriptSourceTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _source = new TranscriptSource(_hub, _reader, _time);
        _hub.Changed += (_, e) =>
        {
            if (e.Input is TranscriptRead read)
            {
                _applied.Enqueue(read);
            }
        };
    }

    public void Dispose() => _source.Dispose();

    // Both sessions were read once after the list.
    private async Task List()
    {
        _reader.Add(Ui, "ui one");
        _reader.Add(Art, "art one");
        _hub.Apply(new WorkspacesListed(
            [Ws("w1") with { Sessions = new ListedSessions([new ListedSession(Ui, AgentActivity.Running, Now) { Role = "ui-ux" }, new ListedSession(Art, AgentActivity.Running, Now) { Role = "art-designer" }]) }], Now));
        await Until(() => _hub.State.ReadTranscripts.Count == 2);
        _applied.Clear();
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private List<string> Texts(string session) => [.. _hub.State.ReadTranscripts[session].Entries.OfType<AgentMessage>().Select(m => m.Text)];

    [Fact]
    [Trait("AC", "roles.chat")]
    public async Task ANewLineOfTheOneBeingViewed_IsThereAfterHalfASecond()
    {
        await List();
        _source.View(Ui);
        _reader.Add(Ui, "ui two");

        _time.Advance(TimeSpan.FromSeconds(0.5));
        await Until(() => Texts(Ui).Count == 2);

        Assert.Equal(["ui one", "ui two"], Texts(Ui));
        Assert.Equal("ui two", Assert.IsType<AssistantText>(Assert.Single(Assert.Single(_applied).Part.Events).Event).Text);
    }

    [Fact]
    [Trait("AC", "roles.chat")]
    public async Task TheOthers_AreReadEveryFiveSeconds()
    {
        await List();
        _source.View(Ui);
        _reader.Add(Ui, "ui two");
        _reader.Add(Art, "art two");

        for (var half = 0; half < 9; half++)
        {
            _time.Advance(TimeSpan.FromSeconds(0.5));
        }

        await Until(() => Texts(Ui).Count == 2);
        await Task.Delay(50);
        Assert.Equal(["art one"], Texts(Art));

        _time.Advance(TimeSpan.FromSeconds(0.5));
        await Until(() => Texts(Art).Count == 2);
    }

    [Fact]
    [Trait("AC", "roles.chat")]
    public async Task ReadsThatFindNothingNew_DoNotReachTheHub()
    {
        await List();
        _source.View(Ui);
        var before = _reader.Reads;

        _time.Advance(TimeSpan.FromSeconds(0.5));
        await Until(() => _reader.Reads > before);
        await Task.Delay(50);

        Assert.Empty(_applied);
    }

    private sealed class Reader : ITranscriptReader
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, List<TimedEvent>> _new = [];
        private readonly HashSet<string> _known = [];
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public void Add(string session, string text)
        {
            lock (_gate)
            {
                _new.TryAdd(session, []);
                _new[session].Add(new TimedEvent(new AssistantText(Guid.Parse(session), text), Now));
            }
        }

        public TranscriptPart? ReadNew(string sessionId)
        {
            lock (_gate)
            {
                Interlocked.Increment(ref _reads);
                if (!_new.TryGetValue(sessionId, out var events))
                {
                    return null;
                }

                TimedEvent[] part = [.. events];
                events.Clear();
                return new TranscriptPart(part, _known.Add(sessionId), false);
            }
        }
    }
}
