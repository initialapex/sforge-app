using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Tests;

public class AppOptionsTests
{
    private const string Profile = @"C:\Users\dev";

    [Fact]
    [Trait("AC", "startup.options")]
    public void Parse_NoArguments_UsesTheUsersSforgeFolderAndFollowsWindows()
    {
        var options = AppOptions.Parse([], Profile);

        Assert.Equal(@"C:\Users\dev\.sforge\app", options.DataRoot);
        Assert.Equal(@"C:\Users\dev\.sforge\app\webview2", options.WebView2Folder);
        Assert.Null(options.Locale);
    }

    [Fact]
    [Trait("AC", "startup.options")]
    public void Parse_DataDirAndLocale_OverrideTheDefaults()
    {
        var options = AppOptions.Parse(["--data-dir", @"D:\run\data", "--locale", "zh-TW"], Profile);

        Assert.Equal(@"D:\run\data", options.DataRoot);
        Assert.Equal(@"D:\run\data\webview2", options.WebView2Folder);
        Assert.Equal(AppLocale.TraditionalChinese, options.Locale);
    }

    [Fact]
    [Trait("AC", "startup.options")]
    public void Parse_UnknownArgument_IsIgnored()
    {
        var options = AppOptions.Parse(["--something", "--locale", "en"], Profile);

        Assert.Equal(AppLocale.English, options.Locale);
    }

    [Theory]
    [Trait("AC", "startup.options")]
    [InlineData("--data-dir")]
    [InlineData("--locale")]
    [InlineData("--locale", "fr")]
    [InlineData("--data-dir", "--locale")]
    public void Parse_MissingOrWrongValue_Throws(params string[] args)
    {
        Assert.Throws<ArgumentException>(() => AppOptions.Parse(args, Profile));
    }
}
