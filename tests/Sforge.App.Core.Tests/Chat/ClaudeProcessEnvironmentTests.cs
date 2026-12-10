using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Tests.Chat;

public class ClaudeProcessEnvironmentTests
{
    internal static readonly string[] HostNames =
    [
        "CLAUDECODE", "CLAUDE_CODE_HOST_SESSION_ID", "CLAUDE_CODE_ENTRYPOINT", "CLAUDE_CODE_TERMINAL_MCP_TOOLS",
        "CLAUDE_CODE_SDK_HAS_HOST_AUTH_REFRESH", "CLAUDE_PID", "CLAUDE_AGENT_SDK_VERSION", "AI_AGENT",
    ];

    internal static readonly Dictionary<string, string> Others = new()
    {
        ["PATH"] = @"C:\Windows\System32",
        ["ANTHROPIC_BASE_URL"] = "https://api.anthropic.com",
        ["MCP_CONNECTION_NONBLOCKING"] = "true",
        ["DISABLE_AUTOUPDATER"] = "1",
    };

    internal static IReadOnlySet<string> RegistryNames { get; } =
        new HashSet<string>(["claude_code_git_bash_path", "Path"], StringComparer.OrdinalIgnoreCase);

    internal static Dictionary<string, string?> DesktopEnvironment(bool insideClaudeCode)
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["CLAUDE_CODE_HOST_SESSION_ID"] = "local_lead",
            ["CLAUDE_CODE_ENTRYPOINT"] = "claude-desktop",
            ["CLAUDE_CODE_TERMINAL_MCP_TOOLS"] = "mcp__ccd_turn__wrap_up",
            ["CLAUDE_CODE_SDK_HAS_HOST_AUTH_REFRESH"] = "1",
            ["CLAUDE_PID"] = "1234",
            ["CLAUDE_AGENT_SDK_VERSION"] = "0.3.335",
            ["AI_AGENT"] = "claude-code",
            ["CLAUDE_CODE_GIT_BASH_PATH"] = @"C:\Git\bin\bash.exe",
        };
        if (insideClaudeCode)
        {
            environment["CLAUDECODE"] = "1";
        }

        foreach (var (name, value) in Others)
        {
            environment[name] = value;
        }

        return environment;
    }

    [Fact]
    [Trait("AC", "chat-session.env-host-removed")]
    public void InsideClaudeCode_RemovesCandidatesTheRegistryDoesNotDefine()
    {
        var environment = DesktopEnvironment(insideClaudeCode: true);

        ClaudeProcessEnvironment.RemoveHostVariables(environment, RegistryNames);

        foreach (var name in HostNames)
        {
            Assert.False(environment.ContainsKey(name), name);
        }

        Assert.Equal(@"C:\Git\bin\bash.exe", environment["CLAUDE_CODE_GIT_BASH_PATH"]);
        foreach (var (name, value) in Others)
        {
            Assert.Equal(value, environment[name]);
        }
    }

    [Fact]
    [Trait("AC", "chat-session.env-outside-claude")]
    public void OutsideClaudeCode_LeavesTheEnvironmentAlone()
    {
        var expected = DesktopEnvironment(insideClaudeCode: false);
        var withRegistry = DesktopEnvironment(insideClaudeCode: false);
        var withoutRegistry = DesktopEnvironment(insideClaudeCode: false);

        ClaudeProcessEnvironment.RemoveHostVariables(withRegistry, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        ClaudeProcessEnvironment.RemoveHostVariables(withoutRegistry, null);

        Assert.Equal(expected.OrderBy(p => p.Key), withRegistry.OrderBy(p => p.Key));
        Assert.Equal(expected.OrderBy(p => p.Key), withoutRegistry.OrderBy(p => p.Key));
    }

    [Fact]
    [Trait("AC", "chat-session.env-fixed-list")]
    public void WithoutRegistry_RemovesTheFixedListAndKeepsUserSettings()
    {
        string[] host =
        [
            "CLAUDECODE", "CLAUDE_CODE_HOST_SESSION_ID", "CLAUDE_CODE_SESSION_ATTENDED", "CLAUDE_CODE_CHILD_SESSION",
            "CLAUDE_CODE_MESSAGING_SOCKET", "CLAUDE_CODE_SDK_HAS_HOST_AUTH_REFRESH", "CLAUDE_CODE_DESKTOP_APP_VERSION",
            "CLAUDE_CODE_ENTRYPOINT", "CLAUDE_CODE_TERMINAL_MCP_TOOLS", "CLAUDE_CODE_ACCOUNT_UUID",
            "CLAUDE_CODE_ORGANIZATION_UUID", "CLAUDE_CODE_USER_EMAIL", "CLAUDE_PID", "CLAUDE_EFFORT", "CLAUDE_JOB_DIR",
            "CLAUDE_AGENT_SDK_VERSION", "AI_AGENT",
        ];
        var user = new Dictionary<string, string>
        {
            ["CLAUDE_CODE_GIT_BASH_PATH"] = @"C:\Git\bin\bash.exe",
            ["CLAUDE_CODE_USE_BEDROCK"] = "1",
            ["CLAUDE_CONFIG_DIR"] = @"C:\claude-config",
        };

        // An ordinal dictionary: the rule must still find CLAUDECODE and compare names case-insensitively.
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var name in host)
        {
            environment[name] = "1";
        }

        foreach (var (name, value) in user)
        {
            environment[name] = value;
        }

        ClaudeProcessEnvironment.RemoveHostVariables(environment, null);

        foreach (var name in host)
        {
            Assert.False(environment.ContainsKey(name), name);
        }

        foreach (var (name, value) in user)
        {
            Assert.Equal(value, environment[name]);
        }
    }
}
