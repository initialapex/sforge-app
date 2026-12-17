using Sforge.App.Core.Clone;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// Answers clones from a queue (success on "develop" when empty). With <see cref="Gate"/> set, a clone waits until the
/// gate opens or its token is cancelled (then it ends as <see cref="CloneFailure.Canceled"/>).
/// </summary>
public sealed class FakeGitCloner : IGitCloner
{
    public Queue<CloneResult> Results { get; } = new();

    public List<(string Url, string Destination)> Calls { get; } = [];

    public TaskCompletionSource? Gate { get; set; }

    public IProgress<CloneProgress>? Progress { get; private set; }

    public CancellationToken Token { get; private set; }

    public FakeGitCloner Then(CloneFailure failure, string output = "", string? branch = null)
    {
        Results.Enqueue(new CloneResult(failure, output, branch));
        return this;
    }

    public async Task<CloneResult> CloneAsync(string url, string destination, IProgress<CloneProgress>? progress, CancellationToken cancellationToken = default)
    {
        Calls.Add((url, destination));
        Progress = progress;
        Token = cancellationToken;
        if (Gate is { } gate)
        {
            using var registration = cancellationToken.Register(() => gate.TrySetResult());
            await gate.Task;
            if (cancellationToken.IsCancellationRequested)
            {
                return new CloneResult(CloneFailure.Canceled, string.Empty, null);
            }
        }

        return Results.Count > 0 ? Results.Dequeue() : new CloneResult(CloneFailure.None, string.Empty, "develop");
    }
}

/// <summary>Scans <see cref="Key"/> and records the keys it is asked to trust.</summary>
public sealed class FakeSshHostKeys : ISshHostKeys
{
    public SshProgram Program { get; set; } = new("ssh", @"C:\Program Files\Git\usr\bin\ssh.exe");

    public HostKey? Key { get; set; } = new("ED25519", "SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU", "github.com ssh-ed25519 AAAA");

    public List<GitRemoteAddress> Scanned { get; } = [];

    public List<HostKey> Trusted { get; } = [];

    public Task<SshProgram> SshProgramAsync(CancellationToken cancellationToken = default) => Task.FromResult(Program);

    public Task<HostKey?> ScanAsync(GitRemoteAddress address, CancellationToken cancellationToken = default)
    {
        Scanned.Add(address);
        return Task.FromResult(Key);
    }

    public Task TrustAsync(GitRemoteAddress address, HostKey key, CancellationToken cancellationToken = default)
    {
        Trusted.Add(key);
        return Task.CompletedTask;
    }
}

public static class Eventually
{
    /// <summary>Waits until <paramref name="condition"/> holds (progress may arrive through a synchronization context).</summary>
    public static async Task Until(Func<bool> condition, string because = "condition")
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Timed out waiting for " + because);
            }

            await Task.Delay(10);
        }
    }
}
