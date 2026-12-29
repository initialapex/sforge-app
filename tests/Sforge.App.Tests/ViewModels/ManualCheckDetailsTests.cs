using Sforge.App.Core.Checks;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The details of the accepted mockup: what a file of the evidence is, and which CLI is too old (old-cli-version decision).</summary>
public sealed class ManualCheckDetailsTests
{
    private readonly ChecksHarness _h = new ChecksHarness("m1").Listed();

    [Theory]
    [InlineData("shot.png", 90_000L, "截圖")]
    [InlineData("run.log", 14L * 1024, "記錄檔 · 14 KB")]
    [InlineData("run.log", 1L, "記錄檔 · 1 KB")]
    [InlineData("run.log", 1536L * 1024, "記錄檔 · 1.5 MB")]
    [InlineData("run.log", null, "記錄檔")]
    public void AFile_SaysItsKind_AndItsSizeWhenItIsNoImage(string name, long? size, string detail)
    {
        var card = Checks(new Evidence(@"C:\e\" + name, size), _h.Recorder).Cards.Single();

        Assert.Equal((name, detail), (card.EvidenceFiles.Single().Name, card.EvidenceFiles.Single().Detail));
    }

    [Theory]
    [InlineData("0.6.1")]
    [InlineData(null)]
    public void ATooOldCli_IsNamedWhenItCanBeRead_WithWhatIsNeeded(string? version)
    {
        var text = Checks(_h.Evidence, new OldRecorder(version)).Cards.Single().ErrorText;

        Assert.Contains("--commit", text);
        Assert.Equal(version is not null, text!.Contains("目前是 0.6.1", StringComparison.Ordinal));
    }

    private ManualChecksViewModel Checks(ICheckEvidence evidence, ICheckRecorder recorder)
    {
        var desk = new ManualCheckDesk(
            _h.H.Hub, _h.H.Details, recorder, _h.Handoffs, evidence, _h.Conversations, new RecordingFileOpener(), _h.H.Folders, _h.Clipboard,
            new Localizer(AppLocale.TraditionalChinese), _h.H.Time);
        var checks = desk.For(null, ChecksHarness.Id);
        checks.Enter();
        return checks;
    }

    private sealed class Evidence(string path, long? size) : ICheckEvidence
    {
        public IReadOnlyList<string> Files(string worktree, string caseId) => [path];

        public long? SizeOf(string path) => size;
    }

    private sealed class OldRecorder(string? version) : ICheckRecorder
    {
        public void Use(string repository, string exePath)
        {
        }

        public Task<bool> IsSupportedAsync(string? repository, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<string?> VersionAsync(string? repository, CancellationToken cancellationToken = default) => Task.FromResult(version);

        public Task<CheckRecordResult> RecordAsync(
            string? repository, string worktree, string caseId, CheckVerdict verdict, string commit, string? note, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CheckRecordResult(CheckRecordStatus.CliTooOld));
    }
}
