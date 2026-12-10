using Sforge.App.Core.Permissions;

namespace Sforge.App;

/// <summary>
/// The exe's entry point. <c>sforge-app.exe --mcp-permission ...</c> is the permission tool that claude starts
/// (a stdio MCP server, no window, APP-22); any other start opens the app.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains(PermissionMcpServer.ModeArgument, StringComparer.Ordinal))
        {
            return PermissionMcpServer.RunAsync(args).GetAwaiter().GetResult();
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
