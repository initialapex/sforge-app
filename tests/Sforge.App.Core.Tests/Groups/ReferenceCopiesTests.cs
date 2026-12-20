using System.Diagnostics;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>The copies that agents read, with real git on throwaway repositories (reference-copy decision).</summary>
public sealed class ReferenceCopiesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-refs-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _remote;
    private readonly string _dev;
    private readonly ReferenceCopies _copies;

    public ReferenceCopiesTests()
    {
        Directory.CreateDirectory(_root);
        _remote = Path.Combine(_root, "remote.git");
        _dev = Path.Combine(_root, "dev");
        _copies = Later();
        Git(_root, "init", "-q", "--bare", "-b", "develop", _remote);
        Git(_root, "clone", "-q", _remote, _dev);
        Git(_dev, "checkout", "-q", "-B", "develop");
        Commit(_dev, "a.txt", "one");
        Git(_dev, "push", "-q", "origin", "develop");
    }

    public void Dispose()
    {
        // git writes its objects read-only.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private static (int ExitCode, string Output) TryGit(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in (string[])["-c", "user.name=t", "-c", "user.email=t@t", "-c", "core.autocrlf=false", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, (output + error.GetAwaiter().GetResult()).Trim());
    }

    private static string Git(string folder, params string[] arguments)
    {
        var (exitCode, output) = TryGit(folder, arguments);
        Assert.True(exitCode == 0, $"git {string.Join(' ', arguments)}: {output}");
        return output;
    }

    private static void Commit(string folder, string file, string text)
    {
        File.WriteAllText(Path.Combine(folder, file), text);
        Git(folder, "add", ".");
        Git(folder, "commit", "-q", "-m", text);
    }

    // Another computer pushed a newer develop; the developer's repository does not know it.
    private void PushFromElsewhere(string text)
    {
        var other = Path.Combine(_root, "other-" + text);
        Git(_root, "clone", "-q", "-b", "develop", _remote, other);
        Commit(other, "a.txt", text);
        Git(other, "push", "-q", "origin", "develop");
    }

    private string LocalOnly(string branch)
    {
        var local = Path.Combine(_root, "local");
        Git(_root, "init", "-q", "-b", branch, local);
        Commit(local, "a.txt", "local");
        return local;
    }

    private async Task<ReferenceCopy> PrepareAsync() => await _copies.PrepareAsync(_dev) ?? throw new InvalidOperationException("no copy");

    private static string Read(ReferenceCopy? copy, string file) => File.ReadAllText(Path.Combine(copy!.Path, file)).Trim();

    // The copies as another run of the app finds them: nothing counts as just fetched.
    private ReferenceCopies Later() => new(Path.Combine(_root, "data"), new ProcessRunner(), TimeProvider.System);

    [Fact]
    [Trait("AC", "references.copy")]
    public async Task TheCopy_IsAtTheNewestBaseBranchOfTheRemote_AndHasTheLocalBranches()
    {
        PushFromElsewhere("two");
        Git(_dev, "checkout", "-q", "-b", "feat/x");
        Commit(_dev, "b.txt", "feature");

        var copy = await PrepareAsync();

        Assert.Equal("two", Read(copy, "a.txt"));
        Assert.Equal(("dev", _dev, "origin/develop"), (copy.Name, copy.Source, copy.Ref));
        Assert.StartsWith(copy.Commit, Git(copy.Path, "rev-parse", "HEAD"), StringComparison.Ordinal);
        Assert.StartsWith(_copies.Folder, copy.Path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("feature", Git(copy.Path, "show", ReferenceCopies.CheckoutRemote + "/feat/x:b.txt"));
    }

    [Fact]
    [Trait("AC", "references.copy")]
    public async Task TheBaseBranch_IsTheOneOfTheRepositorysSettings()
    {
        Commit(_dev, ".sforge.json", """{"baseBranch":"trunk"}""");
        Git(_dev, "push", "-q", "origin", "develop:trunk");

        Assert.Equal("origin/trunk", (await PrepareAsync()).Ref);
    }

    [Fact]
    [Trait("AC", "references.copy")]
    public async Task AChangedCopy_IsCleanAndNewestAgain()
    {
        var first = await PrepareAsync();
        File.WriteAllText(Path.Combine(first.Path, "a.txt"), "changed");
        Commit(first.Path, "junk.txt", "junk");
        File.WriteAllText(Path.Combine(first.Path, "more.txt"), "more");
        PushFromElsewhere("two");

        var copy = await Later().PrepareAsync(_dev);

        Assert.Equal(first.Path, copy!.Path);
        Assert.Equal("two", Read(copy, "a.txt"));
        Assert.Equal(["a.txt"], Directory.EnumerateFiles(copy.Path).Select(Path.GetFileName));
    }

    [Fact]
    [Trait("AC", "references.copy")]
    public async Task WithoutTheRemote_TheCopyIsAtTheNewestVersionKnownHere()
    {
        PushFromElsewhere("two");
        Git(_dev, "fetch", "-q", "origin");
        Directory.Move(_remote, _remote + "-gone");

        var copy = await PrepareAsync();

        Assert.Equal(("two", "origin/develop"), (Read(copy, "a.txt"), copy.Ref));
    }

    [Theory]
    [InlineData("develop", "checkout/develop")]
    [InlineData("main", "checkout/main")]
    [Trait("AC", "references.copy")]
    public async Task ARepositoryWithoutARemote_GivesItsBaseBranch_ElseItsCurrentOne(string branch, string expected)
    {
        var copy = await _copies.PrepareAsync(LocalOnly(branch));

        Assert.Equal(("local", expected), (Read(copy, "a.txt"), copy!.Ref));
    }

    [Fact]
    [Trait("AC", "references.copy")]
    public async Task ABrokenCopy_IsMadeAgain_AndAFolderThatIsNoRepositoryGivesNone()
    {
        var first = await PrepareAsync();
        File.WriteAllText(Path.Combine(first.Path, ".git", "HEAD"), "broken");

        Assert.Equal("one", Read(await Later().PrepareAsync(_dev), "a.txt"));

        var plain = Directory.CreateDirectory(Path.Combine(_root, "plain")).FullName;
        Assert.Null(await _copies.PrepareAsync(plain));
        Assert.Null(await _copies.PrepareAsync(Path.Combine(_root, "gone")));
    }

    [Fact]
    [Trait("AC", "references.copy")]
    public async Task PreparingTwiceAtOnce_GivesTheSameCopy()
    {
        var copies = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => _copies.PrepareAsync(_dev)));

        Assert.Equal("one", Read(Assert.Single(copies.Distinct()), "a.txt"));
    }

    [Fact]
    [Trait("AC", "references.copy")]
    public async Task Prune_DeletesTheCopiesOfRepositoriesThatAreInNoGroup()
    {
        var kept = await PrepareAsync();
        var gone = await _copies.PrepareAsync(LocalOnly("develop"));

        _copies.Prune([_dev.ToUpperInvariant()]);

        Assert.True(Directory.Exists(kept.Path));
        Assert.False(Directory.Exists(gone!.Path));
    }

    [Fact]
    [Trait("AC", "references.source-untouched")]
    public async Task TheDevelopersRepository_IsNeverChanged_NorTheRemoteThroughTheCopy()
    {
        Git(_dev, "checkout", "-q", "-b", "feat/x");
        File.WriteAllText(Path.Combine(_dev, "a.txt"), "half done");
        File.WriteAllText(Path.Combine(_dev, "new.txt"), "new");
        PushFromElsewhere("two");
        string[] Look() => [Git(_dev, "status", "--porcelain", "--branch"), Git(_dev, "for-each-ref"), Git(_dev, "config", "--local", "--list"), Git(_remote, "for-each-ref")];
        var before = Look();

        var copy = await PrepareAsync();
        Commit(copy.Path, "a.txt", "hack");
        Assert.NotEqual(0, TryGit(copy.Path, "push", "origin", "HEAD:develop").ExitCode);
        Assert.NotEqual(0, TryGit(copy.Path, "push", "--force", ReferenceCopies.CheckoutRemote, "HEAD:develop").ExitCode);
        await Later().PrepareAsync(_dev);

        Assert.Equal(before, Look());
        Assert.Equal("half done", File.ReadAllText(Path.Combine(_dev, "a.txt")));
    }
}
