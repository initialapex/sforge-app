using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Messages;

/// <summary>Where pasted pictures are kept, and when they go (screenshot-files).</summary>
public sealed class AttachmentStoreTests : IDisposable
{
    private readonly TempFolder _data = new();
    private readonly TempFolder _developer = new();

    public void Dispose()
    {
        _data.Dispose();
        _developer.Dispose();
    }

    private static string Message(string path) => MessageFormat.Compose("look", [new Attachment(path, AttachmentKind.Image)]);

    private static string PictureOf(string message) => Assert.Single(MessageFormat.Parse(message).Attachments).Path;

    private (AgentSessions Sessions, FakeSessionLauncher Launcher, SessionHistory History, ForgeHub Hub) Run()
    {
        var hub = new ForgeHub(null);
        var time = new FakeTimeProvider(InboxFixture.Now);
        var history = new SessionHistory(hub, _data.Path, time);
        var launcher = new FakeSessionLauncher();
        var sessions = new AgentSessions(hub, launcher.Create, new FakePermissionEvents(), time, attachments: new AttachmentStore(_data.Path));
        sessions.Use(ConversationFixture.SforgeExe);
        hub.Apply(new RepositoryOpened(InboxFixture.Repo, InboxFixture.Now));
        hub.Apply(new WorkspacesListed([], InboxFixture.Now));
        return (sessions, launcher, history, hub);
    }

    [Fact]
    [Trait("AC", "attachments.files-kept")]
    public async Task ASentPicture_IsThereAfterARestart_AlsoWhenItsDraftIsGone()
    {
        var store = new AttachmentStore(_data.Path);
        var draft = store.SaveDraft([1, 2]);
        var (sessions, launcher, history, _) = Run();
        var id = await sessions.StartChatAsync(Message(draft));
        store.Discard(draft);
        Assert.False(File.Exists(draft));
        await history.FlushAsync();
        history.Dispose();

        new AttachmentStore(_data.Path).ClearDrafts();
        var (_, _, again, hub) = Run();
        await again.FlushAsync();

        var told = hub.State.Transcripts[id!.Value].Entries.OfType<DeveloperMessage>().Single().Text;
        Assert.Equal(Assert.Single(launcher.Created[^1].Sent), told);
        Assert.Equal([1, 2], await File.ReadAllBytesAsync(PictureOf(told)));
        again.Dispose();
    }

    [Fact]
    [Trait("AC", "attachments.files-kept")]
    public async Task ADeletedChat_TakesItsPictureAlong_AndLeavesTheDevelopersFile()
    {
        var copied = _developer.Write("photo.png", [9]);
        var store = new AttachmentStore(_data.Path);
        var (sessions, launcher, history, _) = Run();
        var id = await sessions.StartChatAsync(MessageFormat.Compose(
            "look", [new Attachment(store.SaveDraft([1]), AttachmentKind.Image), new Attachment(copied, AttachmentKind.Image)]));
        var sent = MessageFormat.Parse(Assert.Single(launcher.Created[^1].Sent)).Attachments;
        Assert.True(File.Exists(sent[0].Path));
        Assert.Equal(copied, sent[1].Path);

        // Deleting waits for a running turn, on a clock that stands still here.
        launcher.Created[^1].Raise(new TurnCompleted(id!.Value, "success", false, "ok", 0.1m, 0.1m));
        await sessions.DeleteChatAsync(id.Value);
        await history.FlushAsync();

        Assert.False(File.Exists(sent[0].Path));
        Assert.True(File.Exists(copied));
        history.Dispose();
    }

    [Fact]
    [Trait("AC", "attachments.files-kept")]
    public void Discard_DeletesADraft_AndNothingElse()
    {
        var store = new AttachmentStore(_data.Path);
        var copied = _developer.Write("photo.png", [9]);
        var (one, two) = (store.SaveDraft([1]), store.SaveDraft([2]));
        Assert.NotEqual(one, two);

        store.Discard(one);
        store.Discard(copied);

        Assert.False(File.Exists(one));
        Assert.True(File.Exists(two));
        Assert.True(File.Exists(copied));
    }

    [Fact]
    [Trait("AC", "attachments.files-kept")]
    public void AStart_ClearsTheDraftsOfTheLastRun_AndNoSentPicture()
    {
        var store = new AttachmentStore(_data.Path);
        var draft = store.SaveDraft([1]);
        var kept = PictureOf(store.Keep(Guid.NewGuid(), Message(draft)));

        var next = new AttachmentStore(_data.Path);
        next.ClearDrafts();
        next.ClearDrafts();

        Assert.False(File.Exists(draft));
        Assert.True(File.Exists(kept));
    }
}
