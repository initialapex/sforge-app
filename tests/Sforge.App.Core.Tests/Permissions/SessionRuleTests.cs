using System.Text.Json;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Tests.Permissions;

/// <summary>The rule "allow for this session" offers for a permission request (session-rule-derive).</summary>
public sealed class SessionRuleTests
{
    private static JsonElement Input(object input) => JsonSerializer.SerializeToElement(input);

    private static SessionRule? Bash(string command, PermissionRisk risk = PermissionRisk.Normal) =>
        SessionRules.For("Bash", Input(new { command }), risk);

    [Theory]
    [Trait("AC", "permission.session-rule")]
    [InlineData("git commit -m \"x\"", "git commit *")]
    [InlineData("mkdir a b", "mkdir *")]
    [InlineData("dotnet test -c Release", "dotnet test *")]
    [InlineData("ls", "ls *")]
    public void Bash_IsAPrefixRuleOfTheFirstWords(string command, string rule)
    {
        Assert.Equal(new SessionRule("Bash", rule), Bash(command));
    }

    [Theory]
    [Trait("AC", "permission.session-rule")]
    [InlineData("git -C x status")]
    [InlineData("git")]
    [InlineData("cd a && make")]
    [InlineData("a | b")]
    [InlineData("a; b")]
    [InlineData("echo $(date)")]
    [InlineData("echo `date`")]
    [InlineData("FOO=1 make")]
    [InlineData("echo one\necho two")]
    public void Bash_ChainedSubstitutedOrWithoutASubcommand_HasNoRule(string command)
    {
        Assert.Null(Bash(command));
    }

    [Theory]
    [Trait("AC", "permission.session-rule")]
    [InlineData("Edit", """{"file_path":"C:\\work\\a.txt","old_string":"x","new_string":"y"}""")]
    [InlineData("Write", """{"file_path":"C:\\work\\a.txt","content":"x"}""")]
    [InlineData("WebFetch", """{"url":"https://example.com","prompt":"read it"}""")]
    [InlineData("mcp__x__y", "{}")]
    public void OtherTools_AreTheWholeTool(string tool, string input)
    {
        using var document = JsonDocument.Parse(input);

        Assert.Equal(new SessionRule(tool, null), SessionRules.For(tool, document.RootElement, PermissionRisk.Normal));
    }

    [Fact]
    [Trait("AC", "permission.session-rule")]
    public void PowerShell_HasNoRule()
    {
        Assert.Null(SessionRules.For("PowerShell", Input(new { command = "New-Item x" }), PermissionRisk.Normal));
    }

    [Fact]
    [Trait("AC", "permission.session-rule")]
    public void RiskyBash_HasNoRule()
    {
        Assert.Null(Bash("git push --force", PermissionRisk.Risky));
    }
}
