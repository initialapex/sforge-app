using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Cli;

/// <summary>The sforge.exe whose guard a claude about to start runs (guard-find-or-refuse decision).</summary>
public sealed class SforgeFinderTests
{
    private const string Old = @"C:\p\sforge\0.5.0\tools\sforge.exe";
    private const string New = @"C:\p\sforge\0.6.0\tools\sforge.exe";
    private const string Folder = @"C:\work\repo";

    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly FakeProcessRunner _runner = new();

    public SforgeFinderTests() => _runner
        .On(r => r.Arguments.Contains("config"), FakeProcessRunner.Exited(1, string.Empty))
        .On(r => r.Arguments.Contains("plugin"), FakeProcessRunner.Exited(0, """[{ "id": "sforge@sforge", "enabled": true, "installPath": "C:\\p\\sforge\\0.6.0" }]"""));

    private SforgeFinder Finder(AppLocale locale = AppLocale.English) =>
        new(null, new SforgeExeLocator(_runner, _files.Contains), _files.Contains, new Localizer(locale));

    [Fact]
    [Trait("AC", "guard.find-again")]
    public async Task AKnownExeThatExists_IsUsed_WithoutASearch()
    {
        _files.UnionWith([Old, New]);

        Assert.Equal(Old, await Finder().FindAsync(Old, Folder));

        Assert.Empty(_runner.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Old)]
    [Trait("AC", "guard.find-again")]
    public async Task AnUnknownOrMissingExe_IsFoundAgain(string known)
    {
        _files.Add(New);

        Assert.Equal(New, await Finder().FindAsync(known, Folder));
    }

    [Theory]
    [InlineData(AppLocale.English, "environment check")]
    [InlineData(AppLocale.TraditionalChinese, "環境檢查")]
    [Trait("AC", "guard.refuse-without")]
    public async Task WithoutAnyExe_TheErrorNamesSforgeAndTheEnvironmentCheck(AppLocale locale, string where)
    {
        var error = await Assert.ThrowsAsync<SforgeNotFoundException>(() => Finder(locale).FindAsync(Old, Folder));

        Assert.Contains("sforge.exe", error.Message);
        Assert.Contains(where, error.Message);
    }
}
