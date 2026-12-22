using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Localization;

/// <summary>The model of new agents in &lt;data-dir&gt;\settings.json, beside the locale and the permission mode (settings-key).</summary>
public sealed class AppSettingsModelTests
{
    private const string Data = @"C:\data";
    private const string File = @"C:\data\settings.json";

    private readonly FakeFileSystem _files = new();

    private AppSettings Create() => new(Data, _files);

    private string? Saved(string key)
    {
        using var document = JsonDocument.Parse(_files.Files[File]);
        return document.RootElement.GetProperty(key).GetString();
    }

    [Fact]
    [Trait("AC", "agent-model.setting")]
    public void NoSettingsFile_IsTheDefault() => Assert.Equal(AgentModel.Default, Create().LoadModel());

    [Theory]
    [Trait("AC", "agent-model.setting")]
    [InlineData(AgentModel.Fable, "fable")]
    [InlineData(AgentModel.Opus, "opus")]
    [InlineData(AgentModel.Sonnet, "sonnet")]
    [InlineData(AgentModel.Haiku, "haiku")]
    public void SavedModel_LoadsBack_AndTheFileHoldsItsAlias(AgentModel model, string alias)
    {
        Create().SaveModel(model);

        Assert.Equal(alias, Saved("model"));
        Assert.Equal(model, Create().LoadModel());
    }

    [Theory]
    [Trait("AC", "agent-model.setting")]
    [InlineData("""{"model":"no-such-model"}""")]
    [InlineData("""{"model":3}""")]
    [InlineData("{not json")]
    public void UnusableValue_IsTheDefault(string text)
    {
        _files.Files[File] = text;

        Assert.Equal(AgentModel.Default, Create().LoadModel());
    }

    [Fact]
    [Trait("AC", "agent-model.setting")]
    public void SavingOneKey_KeepsTheOthers()
    {
        _files.Files[File] = """{"locale":"en","permissionMode":"manual"}""";

        Create().SaveModel(AgentModel.Opus);

        Assert.Equal("en", Saved("locale"));
        Assert.Equal("manual", Saved("permissionMode"));

        Create().SaveLocale(LocaleChoice.TraditionalChinese);

        Assert.Equal("opus", Saved("model"));
    }

    [Fact]
    [Trait("AC", "agent-model.setting")]
    public void SavingTheDefault_ReplacesASavedModel()
    {
        Create().SaveModel(AgentModel.Opus);

        Create().SaveModel(AgentModel.Default);

        Assert.Equal(AgentModel.Default, Create().LoadModel());
    }
}
