using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Localization;

/// <summary>How long an idle claude runs, in &lt;data-dir&gt;\settings.json (idle-setting).</summary>
public sealed class AppSettingsIdleStopTests
{
    private readonly FakeFileSystem _files = new();

    private TimeSpan? Load(string? text)
    {
        if (text is not null)
        {
            _files.Files[@"C:\data\settings.json"] = text;
        }

        return new AppSettings(@"C:\data", _files).LoadIdleStop();
    }

    [Theory]
    [Trait("AC", "idle-stop.setting")]
    [InlineData(null)]
    [InlineData("""{"locale":"en"}""")]
    [InlineData("""{"idleStopMinutes":-1}""")]
    [InlineData("""{"idleStopMinutes":"ten"}""")]
    [InlineData("{not json")]
    public void NothingUsable_Is30Minutes(string? text) => Assert.Equal(TimeSpan.FromMinutes(30), Load(text));

    [Fact]
    [Trait("AC", "idle-stop.setting")]
    public void ANumber_IsThatManyMinutes() => Assert.Equal(TimeSpan.FromMinutes(10), Load("""{"idleStopMinutes":10}"""));

    [Fact]
    [Trait("AC", "idle-stop.setting")]
    public void Zero_IsNever() => Assert.Null(Load("""{"idleStopMinutes":0}"""));
}
