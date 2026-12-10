using Sforge.App.Core.Clone;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Clone;

public sealed class SshHostKeysTests : IDisposable
{
    private const string GitSsh = @"C:\Program Files\Git\usr\bin\ssh.exe";
    private const string GitHubEd25519 = "AAAAC3NzaC1lZDI1NTE5AAAAIOMqqnkVzrm0SdG6UOoqKLsabgH5C9okWi0dh2l9GKJl";
    private const string GitHubFingerprint = "SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-ssh-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static bool IsGit(ProcessRequest r, string argument) => r.FileName == "git" && r.Arguments.Contains(argument);

    // ---- step 1: the ssh program ----

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public async Task SshProgram_ConfiguredSshCommand_IsUsed()
    {
        var runner = new FakeProcessRunner()
            .On(r => IsGit(r, "core.sshCommand"), FakeProcessRunner.Exited(0, "C:/Windows/System32/OpenSSH/ssh.exe\n"))
            .On(r => IsGit(r, "--exec-path"), FakeProcessRunner.Exited(0, "C:/Program Files/Git/ucrt64/libexec/git-core\n"));
        var keys = new SshHostKeys(runner, path => path.Replace('/', '\\') is @"C:\Windows\System32\OpenSSH\ssh.exe" or GitSsh);

        var program = await keys.SshProgramAsync();

        Assert.Equal("C:/Windows/System32/OpenSSH/ssh.exe", program.GitCommand);
        Assert.NotNull(program.Executable);
        Assert.Equal(@"C:\Windows\System32\OpenSSH\ssh.exe", program.Executable.Replace('/', '\\'));
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public async Task SshProgram_NoConfig_IsGitForWindowsOwnSsh()
    {
        var runner = new FakeProcessRunner()
            .On(r => IsGit(r, "core.sshCommand"), FakeProcessRunner.Exited(1, string.Empty))
            .On(r => IsGit(r, "--exec-path"), FakeProcessRunner.Exited(0, "C:/Program Files/Git/ucrt64/libexec/git-core\n"));
        var keys = new SshHostKeys(runner, path => string.Equals(path, GitSsh, StringComparison.OrdinalIgnoreCase));

        var program = await keys.SshProgramAsync();

        Assert.Equal("ssh", program.GitCommand);
        Assert.Equal(GitSsh, program.Executable);
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public async Task SshProgram_NoGitForWindowsSsh_IsSshByName()
    {
        var runner = new FakeProcessRunner()
            .On(r => IsGit(r, "core.sshCommand"), FakeProcessRunner.Exited(1, string.Empty))
            .On(r => IsGit(r, "--exec-path"), FakeProcessRunner.Exited(0, "/usr/lib/git-core\n"));
        var keys = new SshHostKeys(runner, _ => false);

        var program = await keys.SshProgramAsync();

        Assert.Equal("ssh", program.GitCommand);
        Assert.Equal("ssh", program.Executable);
    }

    // ---- step 2: ssh -G ----

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public void SshConfig_GivesHostPortAndTheFirstKnownHostsFile()
    {
        const string output = "user initi\nhostname github.com\nport 22\nuserknownhostsfile /c/Users/x/.ssh/known_hosts /c/Users/x/.ssh/known_hosts2\nbatchmode no\n";

        var endpoint = SshHostKeys.ParseSshConfig(output);

        Assert.Equal(new SshEndpoint("github.com", 22, @"C:\Users\x\.ssh\known_hosts"), endpoint);
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public void SshConfig_OfWindowsOpenSsh_KeepsItsPath()
    {
        const string output = "hostname ssh.github.com\nport 443\nuserknownhostsfile C:\\Users\\initi/.ssh/known_hosts C:\\Users\\initi/.ssh/known_hosts2\n";

        var endpoint = SshHostKeys.ParseSshConfig(output);

        Assert.NotNull(endpoint);
        Assert.Equal("ssh.github.com", endpoint.HostName);
        Assert.Equal(443, endpoint.Port);
        Assert.Equal(@"C:\Users\initi\.ssh\known_hosts", endpoint.KnownHostsFile.Replace('/', '\\'));
    }

    [Theory]
    [Trait("AC", "clone.host-keys")]
    [InlineData("/c/Users/x/.ssh/known_hosts", @"C:\Users\x\.ssh\known_hosts")]
    [InlineData("/d/a b/k", @"D:\a b\k")]
    [InlineData(@"C:\Users\x\.ssh\known_hosts", @"C:\Users\x\.ssh\known_hosts")]
    public void MsysPath_BecomesAWindowsPath(string path, string expected) => Assert.Equal(expected, SshHostKeys.FromMsysPath(path));

    // ---- step 3: ssh-keyscan ----

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public void PickKey_PrefersEd25519_AndComputesItsFingerprint()
    {
        var output =
            "# github.com:22 SSH-2.0-53fa68c0\n" +
            "github.com ssh-rsa AAAAB3NzaC1yc2EAAAADAQABAAABgQCj7ndNxQowgcQnjshcLrqPEiiphnt+VTTvDP6mHBL9j1aNUkY4Ue1gvwnGLVlOhGeYrnZaMgRK6+PKCUXaDbC7qtbW8gIkhL7aGCsOr/C56SJMy/BCZfxd1nWzAOxSDPgVsmerOBYfNqltV9/hWCqBywINIR+5dIg6JTJ72pcEpEjcYgXkE2YEFXV1JHnsKgbLWNlhScqb2UmyRkQyytRLtL+38TGxkxCflmO+5Z8CSSNY7GidjMIZ7Q4zMjA2n1nGrlTDkzwDCsw+wqFPGQA179cnfGWOWRVruj16z6XyvxvjJwbz0wQZ75XK5tKSb7FNyeIEs4TT4jk+S4dhPeAUC5y+bDYirYgM4GC7uEnztnZyaVWQ7B381AK4Qdrwt51ZqExKbQpTUNn+EjqoTwvqNj4kqx5QUCI0ThS/YkOxJCXmPUWZbhjpCg56i+2aB6CmK2JGhn57K5mj0MNdBXA4/WnwH6XoPWJzK5Nyu2zB3nAZp+S5hpQs+p1vN1/wsjk=\n" +
            "github.com ecdsa-sha2-nistp256 AAAAE2VjZHNhLXNoYTItbmlzdHAyNTYAAAAIbmlzdHAyNTYAAABBBEmKSENjQEezOmxkZMy7opKgwFB9nkt5YRrYMjNuG5N87uRgg6CLrbo5wAdT/y6v0mKV0U2w0WZ2YB/++Tpockg=\n" +
            $"github.com ssh-ed25519 {GitHubEd25519}\n";

        var key = SshHostKeys.PickKey(output);

        Assert.NotNull(key);
        Assert.Equal("ED25519", key.Type);
        Assert.Equal(GitHubFingerprint, key.Fingerprint);
        Assert.Equal($"github.com ssh-ed25519 {GitHubEd25519}", key.KnownHostsLine);
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public void PickKey_WithoutEd25519_TakesEcdsa_ThenRsa()
    {
        const string ecdsa = "h ecdsa-sha2-nistp256 AAAAE2VjZHNhLXNoYTItbmlzdHAyNTYAAAAIbmlzdHAyNTYAAABBBEmKSENjQEezOmxkZMy7opKgwFB9nkt5YRrYMjNuG5N87uRgg6CLrbo5wAdT/y6v0mKV0U2w0WZ2YB/++Tpockg=";
        const string rsa = "h ssh-rsa AAAAB3NzaC1yc2EAAAADAQABAAAAgQC7";

        Assert.Equal("ECDSA", SshHostKeys.PickKey($"{rsa}\n{ecdsa}\n")!.Type);
        Assert.Equal("RSA", SshHostKeys.PickKey($"# h:22 SSH-2.0\n{rsa}\n")!.Type);
        Assert.Null(SshHostKeys.PickKey("# h:22 SSH-2.0-x\n"));
        Assert.Null(SshHostKeys.PickKey(string.Empty));
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public void Fingerprint_IsSha256OfTheKeyBlob() => Assert.Equal(GitHubFingerprint, SshHostKeys.Fingerprint(GitHubEd25519));

    // ---- step 4: trust ----

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public void AppendKnownHost_CreatesTheFolderAndTheFile()
    {
        var file = Path.Combine(_root, ".ssh", "known_hosts");

        SshHostKeys.AppendKnownHost(file, $"github.com ssh-ed25519 {GitHubEd25519}");

        Assert.Equal($"github.com ssh-ed25519 {GitHubEd25519}\n", File.ReadAllText(file).Replace("\r\n", "\n"));
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public void AppendKnownHost_KeepsTheFile_AndStartsOnANewLine()
    {
        var file = Path.Combine(_root, ".ssh", "known_hosts");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "old.example ssh-ed25519 AAAA");

        SshHostKeys.AppendKnownHost(file, "new.example ssh-ed25519 BBBB");

        Assert.Equal("old.example ssh-ed25519 AAAA\nnew.example ssh-ed25519 BBBB\n", File.ReadAllText(file).Replace("\r\n", "\n"));
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public async Task Trust_WritesToTheKnownHostsFileThatSshReads()
    {
        var file = Path.Combine(_root, "home", ".ssh", "known_hosts");
        var msys = "/" + char.ToLowerInvariant(file[0]) + file[2..].Replace('\\', '/');
        var runner = new FakeProcessRunner()
            .On(r => IsGit(r, "core.sshCommand"), FakeProcessRunner.Exited(1, string.Empty))
            .On(r => IsGit(r, "--exec-path"), FakeProcessRunner.Exited(0, "C:/Program Files/Git/ucrt64/libexec/git-core\n"))
            .On(r => r.FileName == GitSsh && r.Arguments.Contains("-G"), FakeProcessRunner.Exited(0, $"hostname github.com\nport 22\nuserknownhostsfile {msys} {msys}2\n"));
        var keys = new SshHostKeys(runner, path => string.Equals(path, GitSsh, StringComparison.OrdinalIgnoreCase));
        var address = GitRemoteAddress.TryParse("git@github.com:initialapex/sforge-app.git")!;

        await keys.TrustAsync(address, new HostKey("ED25519", GitHubFingerprint, $"github.com ssh-ed25519 {GitHubEd25519}"));

        Assert.Equal($"github.com ssh-ed25519 {GitHubEd25519}\n", File.ReadAllText(file).Replace("\r\n", "\n"));
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public async Task Scan_RunsKeyscanBesideTheSsh_WithTheResolvedHostAndPort()
    {
        const string keyscan = @"C:\Program Files\Git\usr\bin\ssh-keyscan.exe";
        var runner = new FakeProcessRunner()
            .On(r => IsGit(r, "core.sshCommand"), FakeProcessRunner.Exited(1, string.Empty))
            .On(r => IsGit(r, "--exec-path"), FakeProcessRunner.Exited(0, "C:/Program Files/Git/ucrt64/libexec/git-core\n"))
            .On(r => r.FileName == GitSsh && r.Arguments.Contains("-G"), FakeProcessRunner.Exited(0, "hostname ssh.github.com\nport 443\nuserknownhostsfile /c/u/.ssh/known_hosts\n"))
            .On(r => r.FileName == keyscan, FakeProcessRunner.Exited(0, $"[ssh.github.com]:443 ssh-ed25519 {GitHubEd25519}\n", "# ssh.github.com:443 SSH-2.0-x\n"));
        var keys = new SshHostKeys(runner, path => path is GitSsh or keyscan);

        var key = await keys.ScanAsync(GitRemoteAddress.TryParse("git@github-work:acme/x.git")!);

        Assert.NotNull(key);
        Assert.Equal(GitHubFingerprint, key.Fingerprint);
        Assert.Equal($"[ssh.github.com]:443 ssh-ed25519 {GitHubEd25519}", key.KnownHostsLine);
        var scan = Assert.Single(runner.Requests, r => r.FileName == keyscan);
        Assert.Contains("ssh.github.com", scan.Arguments);
        Assert.Contains("443", scan.Arguments);
    }

    [Fact]
    [Trait("AC", "clone.host-keys")]
    public async Task Scan_WithoutAnSshProgramFile_GivesNoKey()
    {
        var runner = new FakeProcessRunner()
            .On(r => IsGit(r, "core.sshCommand"), FakeProcessRunner.Exited(0, "plink -batch\n"))
            .On(r => IsGit(r, "--exec-path"), FakeProcessRunner.Exited(0, "C:/Program Files/Git/ucrt64/libexec/git-core\n"));
        var keys = new SshHostKeys(runner, _ => false);

        Assert.Null(await keys.ScanAsync(GitRemoteAddress.TryParse("git@github.com:a/b.git")!));
    }

    // ---- the ssh -T command shown on the login failure panel ----

    [Theory]
    [Trait("AC", "clone.host-keys")]
    [InlineData(GitSsh, "git@github.com:acme/x.git", "& \"C:\\Program Files\\Git\\usr\\bin\\ssh.exe\" -T git@github.com")]
    [InlineData(GitSsh, "ssh://git@host:2222/fw/m", "& \"C:\\Program Files\\Git\\usr\\bin\\ssh.exe\" -T git@host -p 2222")]
    [InlineData("ssh", "git@github.com:acme/x.git", "ssh -T git@github.com")]
    public void TestCommand_UsesTheSameSsh(string executable, string address, string expected) =>
        Assert.Equal(expected, SshHostKeys.TestCommand(new SshProgram("ssh", executable), GitRemoteAddress.TryParse(address)!));
}
