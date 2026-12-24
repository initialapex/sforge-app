using System.Xml.Linq;
using Microsoft.Win32;
using Sforge.App.Services;
using Sforge.App.Services.Ui;

namespace Sforge.App.Tests.Services;

/// <summary>What the notices are registered as (notice-identity decision), below a throwaway key instead of HKEY_CURRENT_USER.</summary>
public sealed class WindowsNoticesTests : IDisposable
{
    private const string Default = @"C:\Users\me\.sforge\app";
    private const string Exe = @"C:\apps\sforge app\sforge-app.exe";

    private readonly string _name = @"Software\Sforge.App.Tests-" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _user;

    public WindowsNoticesTests() => _user = Registry.CurrentUser.CreateSubKey(_name);

    public void Dispose()
    {
        _user.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_name);
    }

    [Fact]
    public void TheDefaultFolder_IsPlainSforge_AndAnotherOneCarriesItsName()
    {
        var usual = NoticeIdentity.Of(Default, Default, Exe);
        var other = NoticeIdentity.Of(@"D:\data\probe", Default, Exe);

        Assert.Equal(("Sforge.App", "sforge", $"\"{Exe}\""), (usual.AppId, usual.DisplayName, usual.Command));
        Assert.Equal(("sforge (probe)", $"\"{Exe}\" --data-dir \"D:\\data\\probe\""), (other.DisplayName, other.Command));
        Assert.StartsWith("Sforge.App.", other.AppId, StringComparison.Ordinal);
        Assert.NotEqual(usual.ActivatorId, other.ActivatorId);
    }

    [Theory]
    [InlineData(@"d:\DATA\probe\")]
    [InlineData(@"D:\data\x\..\probe")]
    public void AFolder_HasOneIdentity_HoweverItIsWritten(string folder)
    {
        var expected = NoticeIdentity.Of(@"D:\data\probe", Default, Exe);
        var same = NoticeIdentity.Of(folder, Default, Exe);

        Assert.Equal((expected.AppId, expected.ActivatorId), (same.AppId, same.ActivatorId));
    }

    [Fact]
    public void OrphansGo_ButNotOurOwn_NorAFolderThatExists_NorAKeyThatIsNotOurs()
    {
        var mine = NoticeIdentity.Of(@"D:\data\mine", Default, Exe);
        var kept = NoticeIdentity.Of(@"D:\data\kept", Default, Exe);
        var gone = NoticeIdentity.Of(@"D:\data\gone", Default, Exe);
        foreach (var identity in new[] { mine, kept, gone })
        {
            identity.Register(_user);
        }

        _user.CreateSubKey(@"Software\Classes\AppUserModelId\Sforge.App.Foreign").Dispose();

        var removed = mine.RemoveOrphans(_user, folder => folder == kept.Folder);

        Assert.Equal([gone.AppId], removed);
        Assert.Equal(new[] { mine.AppId, kept.AppId, "Sforge.App.Foreign" }.Order(), Names("AppUserModelId"));
        Assert.Equal(new[] { mine, kept }.Select(i => i.ActivatorId.ToString("B")).Order(), Names("CLSID"));
    }

    [Fact]
    public void TheContent_KeepsTheArgumentWhole_AndDropsWhatXmlHasNoFormFor()
    {
        var argument = "{\"r\":\"C:\\\\a & b\",\"m\":\"<x>\"}";
        var xml = XElement.Parse(WindowsNotices.ContentOf(new WindowsNotice("t", "a\u0001b & <c>", "😀" + new string('x', 1000), argument)));

        var texts = xml.Descendants("text").Select(t => t.Value).ToList();
        Assert.Equal(argument, xml.Attribute("launch")?.Value);
        Assert.Equal("ab & <c>", texts[0]);
        Assert.StartsWith("😀x", texts[1], StringComparison.Ordinal);
        Assert.EndsWith("x…", texts[1], StringComparison.Ordinal);
        Assert.Equal(400, texts[1].Length);
    }

    [Fact]
    public void ANoticeOfOnlyAName_HasOneLine() =>
        Assert.Single(XElement.Parse(WindowsNotices.ContentOf(new WindowsNotice("t", "a", string.Empty, "x"))).Descendants("text"));

    private IEnumerable<string> Names(string key)
    {
        using var opened = _user.OpenSubKey(@"Software\Classes\" + key);
        return opened!.GetSubKeyNames().Order();
    }
}
