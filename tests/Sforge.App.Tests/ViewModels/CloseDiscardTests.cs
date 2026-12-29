using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The close may delete uncommitted files only when the developer agreed to the list and they are still there.</summary>
public sealed class CloseDiscardTests
{
    private readonly Closer _closer = new();
    private readonly CloseFlow _flow;

    public CloseDiscardTests() => _flow = new CloseFlow(
        _closer,
        new Localizer(AppLocale.TraditionalChinese),
        null,
        new CloseTarget(@"C:\work\a", "same", @"C:\work\a\.claude\worktrees\same", "Same", "develop"),
        () => { });

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [Trait("AC", "close.discard-confirmed")]
    public async Task TheClose_MayDeleteFiles_OnlyWhenTheConfirmedOnesAreStillThere(bool whenAsked, bool whenConfirmed, bool discards)
    {
        _closer.Files = whenAsked ? ["left.txt"] : [];
        await _flow.AskAsync();
        _closer.Files = whenConfirmed ? ["left.txt"] : [];
        await _flow.ConfirmAsync();

        Assert.Equal([discards], _closer.Discards);
        Assert.Null(_flow.Error);
    }

    private sealed class Closer : IWorkspaceCloser
    {
        public string[] Files { get; set; } = [];

        public List<bool> Discards { get; } = [];

        public void Use(string repository, string exePath)
        {
        }

        public Task<UncommittedFiles> ReadUncommittedAsync(string worktree, CancellationToken cancellationToken = default) =>
            Task.FromResult(new UncommittedFiles(Files, null));

        public Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default) =>
            CloseAsync(null, workspaceId, false, cancellationToken);

        public Task<string?> CloseAsync(string? repository, string workspaceId, CancellationToken cancellationToken = default) =>
            CloseAsync(repository, workspaceId, false, cancellationToken);

        public Task<string?> CloseAsync(string? repository, string workspaceId, bool discardUncommitted, CancellationToken cancellationToken = default)
        {
            Discards.Add(discardUncommitted);
            return Task.FromResult<string?>(null);
        }
    }
}
