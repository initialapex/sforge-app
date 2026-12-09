using System.Globalization;
using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Tests.Localization;

public class StringsTests
{
    [Fact]
    [Trait("AC", "strings.plural")]
    public void Format_English_ChoosesSingularForOne()
    {
        Assert.Equal("{0} comment|{0} comments", Strings.Get(AppLocale.English, "comments.count"));

        Assert.Equal("1 comment", Strings.Format(AppLocale.English, "comments.count", 1));
    }

    [Fact]
    [Trait("AC", "strings.plural")]
    public void Format_English_ChoosesPluralForThree()
    {
        Assert.Equal("3 comments", Strings.Format(AppLocale.English, "comments.count", 3));
    }

    [Fact]
    [Trait("AC", "strings.plural")]
    public void Format_TraditionalChinese_HasOneForm()
    {
        Assert.Equal("1 則留言", Strings.Format(AppLocale.TraditionalChinese, "comments.count", 1));
        Assert.Equal("3 則留言", Strings.Format(AppLocale.TraditionalChinese, "comments.count", 3));
    }

    [Theory]
    [Trait("AC", "strings.plural")]
    [InlineData(AppLocale.English)]
    [InlineData(AppLocale.TraditionalChinese)]
    public void Table_HasTextForEveryKey(AppLocale locale)
    {
        var table = Strings.Table(locale);

        Assert.Equal(Strings.Keys.OrderBy(k => k, StringComparer.Ordinal), table.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(table, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value), entry.Key));
    }

    [Fact]
    public void Table_TraditionalChineseHasOnlyOneFormPerKey()
    {
        Assert.All(Strings.Table(AppLocale.TraditionalChinese), entry => Assert.DoesNotContain("|", entry.Value, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("zh-TW", AppLocale.TraditionalChinese)]
    [InlineData("zh-HK", AppLocale.TraditionalChinese)]
    [InlineData("zh-Hant", AppLocale.TraditionalChinese)]
    [InlineData("zh-CN", AppLocale.English)]
    [InlineData("en-US", AppLocale.English)]
    [InlineData("ja-JP", AppLocale.English)]
    public void FromCulture_FollowsTheDisplayLanguage(string culture, AppLocale expected)
    {
        Assert.Equal(expected, AppLocales.FromCulture(CultureInfo.GetCultureInfo(culture)));
    }
}
