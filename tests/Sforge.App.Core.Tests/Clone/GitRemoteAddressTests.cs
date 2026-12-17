using Sforge.App.Core.Clone;

namespace Sforge.App.Core.Tests.Clone;

public class GitRemoteAddressTests
{
    [Fact]
    [Trait("AC", "clone.address-parse")]
    public void ScpLikeSsh_IsParsed()
    {
        var address = GitRemoteAddress.TryParse("git@github.com:acme/meter-fw.git");

        Assert.NotNull(address);
        Assert.Equal(RemoteKind.Ssh, address.Kind);
        Assert.Equal("git", address.User);
        Assert.Equal("github.com", address.Host);
        Assert.Null(address.Port);
        Assert.Equal("acme/meter-fw", address.Path);
        Assert.Equal("meter-fw", address.Name);
        Assert.Equal("github.com/acme/meter-fw", address.Display);
        Assert.Equal("git@github.com:acme/meter-fw.git", address.Url);
    }

    [Fact]
    [Trait("AC", "clone.address-parse")]
    public void SshUrl_WithPort_IsParsed()
    {
        var address = GitRemoteAddress.TryParse("ssh://git@git.corp.local:2222/fw/meter-fw");

        Assert.NotNull(address);
        Assert.Equal(RemoteKind.Ssh, address.Kind);
        Assert.Equal("git", address.User);
        Assert.Equal("git.corp.local", address.Host);
        Assert.Equal(2222, address.Port);
        Assert.Equal("fw/meter-fw", address.Path);
        Assert.Equal("meter-fw", address.Name);
    }

    [Fact]
    [Trait("AC", "clone.address-parse")]
    public void SshUrl_WithoutUser_UsesGit_AndDropsGitAndSlash()
    {
        var address = GitRemoteAddress.TryParse("ssh://host/x/y.git/");

        Assert.NotNull(address);
        Assert.Equal(RemoteKind.Ssh, address.Kind);
        Assert.Equal("git", address.User);
        Assert.Equal("host", address.Host);
        Assert.Equal("x/y", address.Path);
        Assert.Equal("y", address.Name);
    }

    [Theory]
    [Trait("AC", "clone.address-parse")]
    [InlineData("https://github.com/acme/device-app.git", "github.com", null, "acme/device-app", "device-app")]
    [InlineData("https://git.corp.local:8443/fw/meter-fw/", "git.corp.local", 8443, "fw/meter-fw", "meter-fw")]
    [InlineData("http://git.corp.local/fw/meter-fw", "git.corp.local", null, "fw/meter-fw", "meter-fw")]
    public void Https_IsParsed(string text, string host, int? port, string path, string name)
    {
        var address = GitRemoteAddress.TryParse(text);

        Assert.NotNull(address);
        Assert.Equal(RemoteKind.Https, address.Kind);
        Assert.Null(address.User);
        Assert.Equal(host, address.Host);
        Assert.Equal(port, address.Port);
        Assert.Equal(path, address.Path);
        Assert.Equal(name, address.Name);
    }

    [Theory]
    [Trait("AC", "clone.address-parse")]
    [InlineData("github.com/acme/x")]
    [InlineData(@"C:\Work\x")]
    [InlineData("file:///c/x")]
    [InlineData("git@github.com:")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void NotAnAddress_IsNull(string? text) => Assert.Null(GitRemoteAddress.TryParse(text));

    [Fact]
    [Trait("AC", "clone.address-parse")]
    public void LeadingAndTrailingSpaces_AreIgnored()
    {
        var address = GitRemoteAddress.TryParse("  git@github.com:acme/meter-fw.git  ");

        Assert.NotNull(address);
        Assert.Equal("acme/meter-fw", address.Path);
    }

    [Theory]
    [Trait("AC", "clone.address-parse")]
    [InlineData("git@github.com:acme/meter-fw.git", "https://github.com/acme/meter-fw.git")]
    [InlineData("ssh://git@host:2222/fw/m", "https://host/fw/m.git")]
    [InlineData("https://github.com/acme/device-app.git", "https://github.com/acme/device-app.git")]
    public void ToHttpsUrl_GivesTheHttpsAddress(string text, string https) =>
        Assert.Equal(https, GitRemoteAddress.TryParse(text)!.ToHttpsUrl());
}
