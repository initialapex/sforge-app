using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The roles that <c>sforge list --json</c> names.</summary>
public sealed class ListedRoleTests
{
    private const string Json = """
        {
          "exitCode": 0,
          "message": "...",
          "data": { "workshops": [
            { "id": "w1", "title": "A", "type": "feat", "phase": "spec", "branch": "feat/a", "path": "C:\\work\\repo\\.claude\\worktrees\\w1", "state": "running", "stateUpdatedAt": "2026-12-10T10:00:00+08:00",
              "sessions": [
                { "id": "05e0be32-8af8-4c98-8523-4aa5b43bd302", "role": "lead", "state": "running", "updatedAt": "2026-12-10T10:00:00+08:00" },
                { "id": "72f4495d-ba08-43cb-9372-ef75040af87a", "role": "ui-ux", "state": "running", "updatedAt": "2026-12-10T09:59:00+08:00" },
                { "id": "82f4495d-ba08-43cb-9372-ef75040af87a", "state": "idle", "updatedAt": "2026-12-10T09:58:00+08:00" }
              ] }
          ] }
        }
        """;

    [Fact]
    [Trait("AC", "roles.status")]
    public async Task EverySession_KeepsItsRole()
    {
        var hub = new ForgeHub(null);
        var runner = new FakeProcessRunner().On(_ => true, FakeProcessRunner.Exited(0, Json));
        using var source = new WorkspaceSource(hub, runner, new FakeRepositoryWatcher(), new FakeTimeProvider(Now));

        await source.OpenAsync(Repo, @"C:\t\sforge.exe");

        Assert.Equal(["lead", "ui-ux", null], hub.State.Workspaces.Single().Sessions!.Select(s => s.Role));
    }

    private sealed class FakeRepositoryWatcher : IRepositoryWatcher
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public void Watch(string repository, IReadOnlyList<string> workspacePaths)
        {
        }

        public void Dispose()
        {
        }
    }
}
