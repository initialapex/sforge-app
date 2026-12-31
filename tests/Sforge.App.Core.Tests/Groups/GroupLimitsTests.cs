using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>What the open group does at its edges: a copy that takes long, an edit that removes the current repository.</summary>
public sealed class GroupLimitsTests : IDisposable
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private const string C = @"C:\work\c";
    private static readonly RepositoryGroup Group = new("g1", "sforge", [A, B, C]);

    private readonly FakeTimeProvider _time = new(InboxFixture.Now);
    private readonly ForgeHub _hub = new(null);
    private readonly Copies _copies = new();
    private readonly OpenGroup _open;

    public GroupLimitsTests() => _open = new OpenGroup(_hub, _ => new Feed(), _copies, _time);

    public void Dispose() => _open.Dispose();

    [Fact]
    public async Task ACopyThatTakesLong_DoesNotKeepTheAgentWaiting()
    {
        _open.Open(Group);
        _copies.Slow = B;

        var copies = _open.ForAsync(A);
        await Task.Delay(100);
        Assert.False(copies.IsCompleted);
        _time.Advance(OpenGroup.PrepareLimit);

        Assert.Equal([C], (await copies.WaitAsync(TimeSpan.FromSeconds(10))).Select(c => c.Source));
    }

    [Fact]
    public async Task ACanceledStart_IsCanceled()
    {
        _open.Open(Group);
        _copies.Slow = B;
        using var cancel = new CancellationTokenSource();

        var copies = _open.ForAsync(A, cancel.Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => copies);
    }

    [Fact]
    public void AnEditThatRemovesTheCurrentRepository_ClosesTheGroup()
    {
        _open.Open(Group);
        _open.Enter(A);

        _open.Open(Group with { Folders = [B, C] });

        Assert.Null(_open.Current);
        Assert.Empty(_hub.State.Others);
    }

    private sealed class Feed : IRepositoryFeed
    {
        public Task OpenAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Dispose()
        {
        }
    }

    private sealed class Copies : IReferenceCopies
    {
        public string? Slow { get; set; }

        public Task<ReferenceCopy?> PrepareAsync(string source, CancellationToken cancellationToken = default) =>
            source == Slow
                ? new TaskCompletionSource<ReferenceCopy?>().Task
                : Task.FromResult<ReferenceCopy?>(new ReferenceCopy(source, source, source, "origin/develop", "abc1234"));

        public void Prune(IEnumerable<string> sources)
        {
        }
    }
}
