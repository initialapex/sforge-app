using Sforge.App.Core.Checks;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Checks;

/// <summary>What the card says about the exe and the evidence beside the results themselves.</summary>
public sealed class CheckDetailsTests : IDisposable
{
    private const string Repo = @"C:\work\repo";

    private readonly string _folder = Directory.CreateTempSubdirectory("sforge-app-evidence").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task TheVersion_IsWhatTheExeSays_OrNullWhenItDoesNotAnswer()
    {
        var runner = new FakeProcessRunner().On(r => r.Arguments.Contains("--version"), FakeProcessRunner.Exited(0, "0.6.1\n"));
        var recorder = new CheckRecorder(runner);
        Assert.Null(await recorder.VersionAsync(Repo));

        recorder.Use(Repo, @"C:\t\sforge.exe");
        Assert.Equal("0.6.1", await recorder.VersionAsync(Repo));

        var silent = new CheckRecorder(new FakeProcessRunner());
        silent.Use(Repo, @"C:\t\sforge.exe");
        Assert.Null(await silent.VersionAsync(Repo));
    }

    [Fact]
    public void TheSize_IsTheFiles_OrNullWhenItIsGone()
    {
        var path = Path.Combine(_folder, "run.log");
        File.WriteAllBytes(path, new byte[2050]);

        Assert.Equal(2050, new CheckEvidence().SizeOf(path));
        Assert.Null(new CheckEvidence().SizeOf(Path.Combine(_folder, "gone.log")));
    }
}
