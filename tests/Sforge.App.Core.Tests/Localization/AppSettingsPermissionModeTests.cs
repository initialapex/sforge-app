using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Localization;

/// <summary>The default permission mode of new sessions in &lt;data-dir&gt;\settings.json, beside the locale (settings-file).</summary>
public sealed class AppSettingsPermissionModeTests
{
    private const string Data = @"C:\data";
    private const string File = @"C:\data\settings.json";

    private readonly FakeFileSystem _files = new();

    private AppSettings Create() => new(Data, _files);

    private JsonElement Saved()
    {
        using var document = JsonDocument.Parse(_files.Files[File]);
        return document.RootElement.Clone();
    }

    [Fact]
    [Trait("AC", "permission-mode.default")]
    public void NoSettingsFile_TheDefaultIsAuto()
    {
        Assert.Equal(PermissionMode.Auto, Create().LoadPermissionMode());
    }

    [Fact]
    [Trait("AC", "permission-mode.default")]
    public void SaveAcceptEdits_LoadsItBack_AndTheFileHoldsIt()
    {
        Create().SavePermissionMode(PermissionMode.AcceptEdits);

        Assert.Equal(PermissionMode.AcceptEdits, Create().LoadPermissionMode());
        Assert.Equal("acceptEdits", Saved().GetProperty("permissionMode").GetString());
    }

    [Theory]
    [Trait("AC", "permission-mode.default")]
    [InlineData("""{"permissionMode":"bypassPermissions"}""")]
    [InlineData("{not json")]
    public void UnusableValue_IsAuto(string text)
    {
        _files.Files[File] = text;

        Assert.Equal(PermissionMode.Auto, Create().LoadPermissionMode());
    }

    [Fact]
    [Trait("AC", "permission-mode.default")]
    public void SavingOneKey_KeepsTheOther()
    {
        _files.Files[File] = """{"locale":"en"}""";

        Create().SavePermissionMode(PermissionMode.Manual);

        Assert.Equal("en", Saved().GetProperty("locale").GetString());
        Assert.Equal("manual", Saved().GetProperty("permissionMode").GetString());

        Create().SaveLocale(LocaleChoice.TraditionalChinese);

        Assert.Equal("zh-TW", Saved().GetProperty("locale").GetString());
        Assert.Equal("manual", Saved().GetProperty("permissionMode").GetString());
        Assert.Equal(PermissionMode.Manual, Create().LoadPermissionMode());
    }
}
