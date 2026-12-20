using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

public sealed class OpenGroupTests : IDisposable
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private const string C = @"C:\work\c";
    private static readonly RepositoryGroup Group = new("g1", "sforge", [A, B, C]);

    private readonly ForgeHub _hub = new(null);
    private readonly Dictionary<string, FakeFeed> _feeds = new(StringComparer.OrdinalIgnoreCase);
    private readonly FakeReferenceCopies _copies = new();
    private readonly OpenGroup _open;

    public OpenGroupTests() => _open = new OpenGroup(_hub, Feed, _copies, new FakeTimeProvider(InboxFixture.Now));

    public void Dispose() => _open.Dispose();

    private FakeFeed Feed(string repository) => _feeds[repository] = new FakeFeed();

    private IEnumerable<string> Followed => _feeds.Where(f => f.Value is { Opened: true, Disposed: false }).Select(f => f.Key).Order();

    private void EnterA()
    {
        _open.Open(Group);
        _open.Enter(A);
        _hub.Apply(new RepositoryOpened(A, InboxFixture.Now));
    }

    [Fact]
    [Trait("AC", "group-hub.feeds")]
    public void TheOthersAreFollowed_TheCurrentOneIsNot_AndASwitchSwapsThem()
    {
        var changed = 0;
        _open.Changed += (_, _) => changed++;

        EnterA();
        Assert.Equal([B, C], Followed);
        Assert.Equal(Group, _open.Current);
        Assert.Equal([B, C], _hub.State.Others.Keys.Order());
        Assert.True(changed > 0);

        var c = _feeds[C];
        _open.Enter(B);
        _hub.Apply(new RepositoryOpened(B, InboxFixture.Now));
        Assert.Equal([A, C], Followed);
        Assert.Same(c, _feeds[C]);
    }

    [Fact]
    [Trait("AC", "group-hub.feeds")]
    public void Close_StopsEveryFeed_AndTheHubHasOneRepository()
    {
        EnterA();

        _open.Close();

        Assert.Empty(Followed);
        Assert.Null(_open.Current);
        Assert.Empty(_hub.State.Others);
    }

    [Fact]
    [Trait("AC", "group-hub.feeds")]
    public void EnteringARepositoryOutsideTheGroup_ClosesIt()
    {
        EnterA();

        _open.Enter(@"C:\work\other");

        Assert.Null(_open.Current);
        Assert.Empty(Followed);
    }

    [Fact]
    [Trait("AC", "group-hub.feeds")]
    public void SavingTheOpenGroup_KeepsTheFeedsThatStay()
    {
        EnterA();
        var b = _feeds[B];

        _open.Open(Group with { Name = "new", Folders = [A, B] });

        Assert.Equal([B], Followed);
        Assert.Same(b, _feeds[B]);
        Assert.Equal("new", _open.Current!.Name);
    }

    [Fact]
    [Trait("AC", "group-hub.feeds")]
    public async Task Refresh_ReadsEveryFollowedRepository_AlsoWhenOneFails()
    {
        EnterA();
        _feeds[B].Failure = new IOException("gone");

        await _open.RefreshAsync();

        Assert.Equal((1, 1), (_feeds[B].Refreshes, _feeds[C].Refreshes));
    }

    [Theory]
    [InlineData(A)]
    [InlineData(A + @"\.claude\worktrees\20261219-x")]
    [InlineData("c:/work/a/")]
    [Trait("AC", "references.which")]
    public async Task AnAgentOfARepository_ReadsTheOthersOfTheGroup(string folder)
    {
        EnterA();

        var copies = await _open.ForAsync(folder);

        Assert.Equal([B, C], copies.Select(c => c.Source));
    }

    [Theory]
    [InlineData(@"C:\work\other")]
    [InlineData(@"C:\work\a-second")]
    [Trait("AC", "references.which")]
    public async Task AnAgentOutsideTheGroup_ReadsNone(string folder)
    {
        EnterA();

        Assert.Empty(await _open.ForAsync(folder));
    }

    [Fact]
    [Trait("AC", "references.which")]
    public async Task WithTheSwitchOff_OrNoGroup_ThereAreNone()
    {
        Assert.Empty(await _open.ForAsync(A));
        _open.Open(Group with { AgentsRead = false });
        _open.Enter(A);

        Assert.Empty(await _open.ForAsync(A));
        Assert.Empty(_copies.Prepared);
    }

    [Fact]
    [Trait("AC", "references.which")]
    public async Task ACopyThatCannotBeMade_IsLeftOut()
    {
        EnterA();
        _copies.Missing.Add(B);

        Assert.Equal([C], (await _open.ForAsync(A)).Select(c => c.Source));
    }

    private sealed class FakeFeed : IRepositoryFeed
    {
        public bool Opened { get; private set; }

        public bool Disposed { get; private set; }

        public int Refreshes { get; private set; }

        public Exception? Failure { get; set; }

        public Task OpenAsync(CancellationToken cancellationToken = default)
        {
            Opened = true;
            return Task.CompletedTask;
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            Refreshes++;
            return Failure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class FakeReferenceCopies : IReferenceCopies
    {
        private readonly object _gate = new();

        public List<string> Prepared { get; } = [];

        public HashSet<string> Missing { get; } = [];

        public Task<ReferenceCopy?> PrepareAsync(string source, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                Prepared.Add(source);
                return Task.FromResult(Missing.Contains(source)
                    ? null
                    : new ReferenceCopy(Path.GetFileName(source), source, @"C:\data\references\" + Path.GetFileName(source), "origin/develop", "abc1234"));
            }
        }

        public void Prune(IEnumerable<string> sources)
        {
        }
    }
}
