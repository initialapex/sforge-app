using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public sealed class VersionViewModelTests
{
    private const string DevelopmentVersion = "0.1.0-alpha2-750-gce4e03f-dirty";

    private readonly FakeClipboard _clipboard = new();
    private readonly FakeNotifications _notifications = new();

    private VersionViewModel Create(string version, AppLocale locale = AppLocale.TraditionalChinese) =>
        new(version, _clipboard, _notifications, new Localizer(locale));

    [Theory]
    [Trait("AC", "titlebar.version-text")]
    [InlineData("0.8.0")]
    [InlineData("0.8.0-12-g1a2b3c4")]
    [InlineData(DevelopmentVersion)]
    public void Text_IsTheWholeVersion(string version) => Assert.Equal(version, Create(version).Text);

    [Theory]
    [Trait("AC", "titlebar.version-text")]
    [InlineData(AppLocale.TraditionalChinese, "0.8.0", "sforge-app 0.8.0，按一下複製")]
    [InlineData(AppLocale.TraditionalChinese, DevelopmentVersion, "sforge-app 0.1.0-alpha2-750-gce4e03f-dirty，按一下複製")]
    [InlineData(AppLocale.English, "0.8.0", "sforge-app 0.8.0 - click to copy")]
    public void ToolTip_NamesTheAppAndSaysThatAClickCopies(AppLocale locale, string version, string expected) =>
        Assert.Equal(expected, Create(version, locale).ToolTipText);

    [Theory]
    [Trait("AC", "titlebar.version-copy")]
    [InlineData(AppLocale.TraditionalChinese, "已複製版本號")]
    [InlineData(AppLocale.English, "Version copied")]
    public void Copy_PutsOnlyTheWholeVersionOnTheClipboardAndSaysSo(AppLocale locale, string message)
    {
        Create(DevelopmentVersion, locale).CopyCommand.Execute(null);

        Assert.Equal(DevelopmentVersion, _clipboard.Text);
        Assert.Equal([message], _notifications.Shown);
    }

    [Theory]
    [Trait("AC", "titlebar.version-copy")]
    [InlineData(AppLocale.TraditionalChinese, "沒有複製成功：剪貼簿目前無法使用，請再按一次")]
    [InlineData(AppLocale.English, "Not copied: the clipboard is not available. Try again.")]
    public void Copy_WhenTheClipboardRefuses_SaysOnlyThat(AppLocale locale, string message)
    {
        _clipboard.Refuses = true;

        Create("0.8.0", locale).CopyCommand.Execute(null);

        Assert.Equal([message], _notifications.Shown);
    }
}
