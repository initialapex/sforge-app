using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Tests.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Messages;

/// <summary>What claude gets of a message with attachments (image-message, files-as-at-path).</summary>
public sealed class ClaudeSessionAttachmentTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("0f3c1f4e-9f1d-4a77-9d2e-2b1b1c1d1e2f");

    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private async Task<JsonArray> ContentAsync(string message)
    {
        var starter = new FakeInteractiveProcessStarter();
        var environment = new FakeEnvironmentSource(
            ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: false), ClaudeProcessEnvironmentTests.RegistryNames);
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\app\sforge-app.exe", _folder.Path), starter, environment, new FakePermissionRegistry("pipe"), TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(Id, "n", @"C:\work\app", @"C:\tools\sforge.exe"));
        await session.StartAsync();
        await session.SendAsync(message);
        var line = Assert.Single(starter.Last.StdinText.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        return JsonNode.Parse(line)!["message"]!["content"]!.AsArray();
    }

    private static string TextOf(JsonArray content) => (string)Assert.Single(content, b => (string?)b!["type"] == "text")!["text"]!;

    [Theory]
    [InlineData("shot.png", "image/png")]
    [InlineData("photo.JPG", "image/jpeg")]
    [InlineData("photo.jpeg", "image/jpeg")]
    [InlineData("move.gif", "image/gif")]
    [InlineData("page.webp", "image/webp")]
    [Trait("AC", "attachments.send")]
    public async Task AnImage_GoesAsItsContent_WithItsPathInTheText(string name, string mediaType)
    {
        byte[] bytes = [1, 2, 3, 250];
        var path = _folder.Write(name, bytes);

        var content = await ContentAsync(MessageFormat.Compose("看這張圖", [new Attachment(path, AttachmentKind.Image)]));

        var source = Assert.Single(content, b => (string?)b!["type"] == "image")!["source"]!;
        Assert.Equal(("base64", mediaType), ((string)source["type"]!, (string)source["media_type"]!));
        Assert.Equal(bytes, Convert.FromBase64String((string)source["data"]!));
        var text = TextOf(content);
        Assert.StartsWith("看這張圖", text, StringComparison.Ordinal);
        Assert.Contains(path, text, StringComparison.Ordinal);

        // @ would make claude read it a second time.
        Assert.DoesNotContain("@", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public async Task FilesAndFolders_GoAsQuotedMentionsOfTheirFullPath()
    {
        var file = _folder.Write(@"my logs\app log.txt", "x");
        var folder = Path.GetDirectoryName(file)!;

        var content = await ContentAsync(MessageFormat.Compose(
            "第一行\n第二行", [new Attachment(file, AttachmentKind.File), new Attachment(folder, AttachmentKind.Folder)]));

        var lines = TextOf(content).Split('\n');
        Assert.Single(content);
        Assert.Equal(["第一行", "第二行"], lines[..2]);
        Assert.Contains($"@\"{file}\"", lines);
        Assert.Contains($"@\"{folder}\"", lines);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public async Task APictureThatIsGoneByNow_LeavesTheTextToSend()
    {
        var content = await ContentAsync(MessageFormat.Compose("hi", [new Attachment(Path.Combine(_folder.Path, "gone.png"), AttachmentKind.Image)]));

        Assert.StartsWith("hi", TextOf(content), StringComparison.Ordinal);
        Assert.Single(content);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("mail me@example.com\n\nlast line")]
    [InlineData("")]
    [Trait("AC", "attachments.send")]
    public void WhatWasComposed_IsReadBack(string text)
    {
        Attachment[] attachments =
        [
            new(@"C:\data\shot 1.png", AttachmentKind.Image),
            new(@"C:\work\操作 手冊.md", AttachmentKind.File),
        ];

        Assert.Equal(text, MessageFormat.Compose(text, []));
        var parsed = MessageFormat.Parse(MessageFormat.Compose(text, attachments));
        Assert.Equal(text, parsed.Text);
        Assert.Equal(attachments, parsed.Attachments);
        Assert.Empty(MessageFormat.Parse(text).Attachments);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public async Task ARetryOfAnUnansweredChat_SendsThePictureAgain()
    {
        var store = new AttachmentStore(_folder.Path);
        var launcher = new FakeSessionLauncher();
        var hub = new ForgeHub(null);
        hub.Apply(new RepositoryOpened(InboxFixture.Repo, InboxFixture.Now));
        var sessions = new AgentSessions(hub, launcher.Create, new FakePermissionEvents(), TimeProvider.System, attachments: store);
        sessions.Use(ConversationFixture.SforgeExe);
        var draft = store.SaveDraft([7, 7]);
        var id = await sessions.StartChatAsync(MessageFormat.Compose("look", [new Attachment(draft, AttachmentKind.Image)]));
        var first = launcher.Created[^1];
        first.Raise(new SessionEnded(first.SessionId, false, 1, "boom"));
        await first.Completion;
        store.Discard(draft);

        await sessions.RestartAsync(id!.Value);

        var again = launcher.Created[^1];
        Assert.NotSame(first, again);
        var image = Assert.Single(MessageFormat.Parse(Assert.Single(again.Sent)).Attachments);
        Assert.Equal([7, 7], await File.ReadAllBytesAsync(image.Path));
    }
}
