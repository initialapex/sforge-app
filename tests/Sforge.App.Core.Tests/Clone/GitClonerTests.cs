using System.Diagnostics;
using Sforge.App.Core.Clone;

namespace Sforge.App.Core.Tests.Clone;

public sealed class GitClonerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-clone-tests", Guid.NewGuid().ToString("N"));

    public GitClonerTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            ForceDelete(_root);
        }
        catch (IOException)
        {
            // A leftover temp folder does not change a result.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }
    }

    // ---- clone.failure-kind ----

    [Fact]
    [Trait("AC", "clone.failure-kind")]
    public void HostKeyVerificationFailed_Alone_IsAnUnknownHost() =>
        Assert.Equal(CloneFailure.HostKeyUnknown, GitCloner.Classify(
            "Cloning into 'C:\\x'...\nHost key verification failed.\nfatal: Could not read from remote repository.\n\nPlease make sure you have the correct access rights\nand the repository exists.\n"));

    [Fact]
    [Trait("AC", "clone.failure-kind")]
    public void IdentificationChanged_IsAChangedHostKey() =>
        Assert.Equal(CloneFailure.HostKeyChanged, GitCloner.Classify(
            "@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@\n" +
            "@    WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED!     @\n" +
            "@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@@\n" +
            "IT IS POSSIBLE THAT SOMEONE IS DOING SOMETHING NASTY!\n" +
            "Host key for github.com has changed and you have requested strict checking.\n" +
            "Host key verification failed.\n" +
            "fatal: Could not read from remote repository.\n"));

    [Fact]
    [Trait("AC", "clone.failure-kind")]
    public void PermissionDeniedPublickey_IsALoginFailure() =>
        Assert.Equal(CloneFailure.AuthFailed, GitCloner.Classify(
            "Cloning into 'C:\\x'...\ngit@github.com: Permission denied (publickey).\nfatal: Could not read from remote repository.\n"));

    [Fact]
    [Trait("AC", "clone.failure-kind")]
    public void RepositoryNotFound_IsOther() =>
        Assert.Equal(CloneFailure.Other, GitCloner.Classify(
            "Cloning into 'C:\\x'...\nremote: Repository not found.\nfatal: repository 'https://github.com/a/b.git/' not found\n"));

    // ---- clone.run ----

    [Fact]
    [Trait("AC", "clone.run")]
    public void StartInfo_HasTheCloneArguments_AndNoWindow()
    {
        var info = GitCloner.StartInfo("git", "git@github.com:acme/x.git", @"C:\Work\x", "ssh", Inherited(), null);

        Assert.Equal("git", info.FileName);
        Assert.Equal(["clone", "--progress", "--", "git@github.com:acme/x.git", @"C:\Work\x"], info.ArgumentList);
        Assert.True(info.CreateNoWindow);
        Assert.False(info.UseShellExecute);
        Assert.True(info.RedirectStandardError);
    }

    [Fact]
    [Trait("AC", "clone.run")]
    public void StartInfo_Environment_NeverPromptsOnAConsole_ButLetsGcmShowItsWindow()
    {
        var info = GitCloner.StartInfo("git", "https://h/a/b.git", @"C:\Work\b", "ssh", Inherited(), null);

        Assert.Equal("0", info.Environment["GIT_TERMINAL_PROMPT"]);
        Assert.False(info.Environment.ContainsKey("GCM_INTERACTIVE") && info.Environment["GCM_INTERACTIVE"] is not null);
        Assert.False(info.Environment.ContainsKey("GIT_ASKPASS") && info.Environment["GIT_ASKPASS"] is not null);
        Assert.Equal("ssh -o BatchMode=yes", info.Environment["GIT_SSH_COMMAND"]);
        Assert.Equal(@"C:\Windows", info.Environment["PATH"]);
    }

    [Fact]
    [Trait("AC", "clone.run")]
    public void StartInfo_UsesTheConfiguredSshCommand_PlusBatchMode()
    {
        var info = GitCloner.StartInfo("git", "git@h:a/b.git", @"C:\Work\b", "C:/Windows/System32/OpenSSH/ssh.exe", Inherited(), null);

        Assert.Equal("C:/Windows/System32/OpenSSH/ssh.exe -o BatchMode=yes", info.Environment["GIT_SSH_COMMAND"]);
    }

    [Fact]
    [Trait("AC", "clone.run")]
    public void StartInfo_KeepsANonEmptyAskPass_AndAddsTheExtraEnvironmentLast()
    {
        var inherited = new Dictionary<string, string?>(Inherited()) { ["GIT_ASKPASS"] = @"C:\tools\askpass.exe" };
        var extra = new Dictionary<string, string?> { ["GIT_CONFIG_COUNT"] = "1", ["GIT_TERMINAL_PROMPT"] = "0" };

        var info = GitCloner.StartInfo("git", "https://h/a/b.git", @"C:\Work\b", "ssh", inherited, extra);

        Assert.Equal(@"C:\tools\askpass.exe", info.Environment["GIT_ASKPASS"]);
        Assert.Equal("1", info.Environment["GIT_CONFIG_COUNT"]);
    }

    [Fact]
    [Trait("AC", "clone.run")]
    public async Task Clone_LocalRepository_Succeeds_WithProgress_AndTheBranch()
    {
        var source = CreateSource("trunk");
        var destination = Path.Combine(_root, "copy");
        var seen = new List<CloneProgress>();

        var result = await new GitCloner("git", new SshStub()).CloneAsync(FileUrl(source), destination, new Inline(seen.Add));

        Assert.True(result.Success, result.Output);
        Assert.Equal(CloneFailure.None, result.Failure);
        Assert.Equal("trunk", result.Branch);
        Assert.True(File.Exists(Path.Combine(destination, "readme.txt")));
        Assert.Contains(seen, p => p.Phase == ClonePhase.Receiving);
    }

    [Fact]
    [Trait("AC", "clone.run")]
    public async Task Clone_MissingRepository_FailsAsOther_AndLeavesNoFolder()
    {
        var destination = Path.Combine(_root, "copy");

        var result = await new GitCloner("git", new SshStub()).CloneAsync(FileUrl(Path.Combine(_root, "no-such-repo")), destination, null);

        Assert.False(result.Success);
        Assert.Equal(CloneFailure.Other, result.Failure);
        Assert.False(string.IsNullOrWhiteSpace(result.Output));
        Assert.False(Directory.Exists(destination));
    }

    [Fact]
    [Trait("AC", "clone.run")]
    public async Task Cancel_EndsTheClone_StopsGit_AndRemovesTheNewFolder()
    {
        var destination = Path.Combine(_root, "copy");
        var (result, pid, elapsed) = await CancelHangingCloneAsync(destination);

        Assert.Equal(CloneFailure.Canceled, result.Failure);
        Assert.True(elapsed < TimeSpan.FromSeconds(10), $"took {elapsed}");
        Assert.True(HasExited(pid), "git is still running");
        Assert.False(Directory.Exists(destination));
    }

    [Fact]
    [Trait("AC", "clone.run")]
    public async Task Cancel_IntoAnEmptyFolder_LeavesItEmpty()
    {
        var destination = Path.Combine(_root, "empty");
        Directory.CreateDirectory(destination);

        var (result, pid, _) = await CancelHangingCloneAsync(destination);

        Assert.Equal(CloneFailure.Canceled, result.Failure);
        Assert.True(HasExited(pid), "git is still running");
        Assert.True(Directory.Exists(destination));
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
    }

    // A source that never answers: git waits on `sh -c "sleep 30"` (ext transport, allowed through git config in the environment).
    private static async Task<(CloneResult Result, int Pid, TimeSpan Elapsed)> CancelHangingCloneAsync(string destination)
    {
        var extra = new Dictionary<string, string?>
        {
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = "protocol.ext.allow",
            ["GIT_CONFIG_VALUE_0"] = "always",
        };
        var cloner = new GitCloner("git", new SshStub(), extra);
        var pid = 0;
        cloner.Started += id => pid = id;
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        var watch = Stopwatch.StartNew();
        var result = await cloner.CloneAsync("ext::sh -c sleep% 30", destination, null, cancel.Token);
        watch.Stop();

        Assert.NotEqual(0, pid);
        return (result, pid, watch.Elapsed);
    }

    private static Dictionary<string, string?> Inherited() => new()
    {
        ["PATH"] = @"C:\Windows",
        ["GCM_INTERACTIVE"] = "never",
        ["GIT_ASKPASS"] = string.Empty,
    };

    private static bool HasExited(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.WaitForExit(5000);
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    private static string FileUrl(string path) => "file:///" + path.Replace('\\', '/');

    private string CreateSource(string branch)
    {
        var source = Path.Combine(_root, "source");
        Directory.CreateDirectory(source);
        Git(source, "init", "-q", "-b", branch);
        File.WriteAllText(Path.Combine(source, "readme.txt"), "hello");
        Git(source, "add", "readme.txt");
        Git(source, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "one");
        return source;
    }

    private static void Git(string folder, params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
    }

    private static void ForceDelete(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
    }

    private sealed class Inline(Action<CloneProgress> report) : IProgress<CloneProgress>
    {
        public void Report(CloneProgress value) => report(value);
    }

    private sealed class SshStub : ISshHostKeys
    {
        public Task<SshProgram> SshProgramAsync(CancellationToken cancellationToken = default) => Task.FromResult(new SshProgram("ssh", "ssh"));

        public Task<HostKey?> ScanAsync(GitRemoteAddress address, CancellationToken cancellationToken = default) => Task.FromResult<HostKey?>(null);

        public Task TrustAsync(GitRemoteAddress address, HostKey key, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
