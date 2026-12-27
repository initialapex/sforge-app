using System.IO;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A sent message in the conversation: its text, its marked files, its attachments, and what a click opens.</summary>
public sealed class SentMessageViewTests : IDisposable
{
    private const string File = @"C:\work\repo\docs\palette.md";

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly RecordingFileOpener _pictures = new();
    private readonly RecordingLocator _located = new();
    private readonly FakeWebBridge _web = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sforge-sent-" + Guid.NewGuid().ToString("N"));
    private readonly ChatPanelViewModel _panel;

    public SentMessageViewTests()
    {
        _theme.Start();
        Directory.CreateDirectory(_folder);
        _panel = new ChatPanelViewModel(
            _theme, new Localizer(AppLocale.TraditionalChinese), _h.Hub, _h.Conversations, _h.Sessions, _h.Links, _h.Time, sent: new SentFiles(_pictures, _located));
        _panel.Attach(_web);
        _web.Receive(new ReadyMessage());
        _web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
    }

    public void Dispose()
    {
        _theme.Dispose();
        _h.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private string Picture(bool isThere = true)
    {
        var path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".png");
        if (isThere)
        {
            System.IO.File.WriteAllBytes(path, [1]);
        }

        return path;
    }

    private EntryView Sent(string text, params string[] paths)
    {
        _h.Open(SA, A);
        _h.Say(SA, MessageFormat.Compose(text, [.. paths.Select(p => new Attachment(p, SentMessage.IsPicture(p) ? AttachmentKind.Image : AttachmentKind.File))]));
        _panel.Show(A);
        return Assert.Single(_web.Posted.OfType<ConversationMessage>().Last().Entries);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void TheAttachments_AreBelowTheText_AndACopyGivesTheWholeMessage()
    {
        var picture = Picture();

        var entry = Sent("look", picture, File);

        Assert.Equal("look", entry.Text);
        Assert.Equal(MessageFormat.Compose("look", [new(picture, AttachmentKind.Image), new(File, AttachmentKind.File)]), entry.Whole);
        Assert.Equal(
            [("貼上的圖片 1", true, false), ("palette.md", false, false)],
            entry.Attachments!.Select(a => (a.Name, a.IsPicture, a.IsMissing)));
        Assert.Equal(@"…\repo\docs", entry.Attachments![1].Folder);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void APictureThatIsGone_SaysSo()
    {
        var entry = Sent("look", Picture(isThere: false));

        Assert.True(Assert.Single(entry.Attachments!).IsMissing);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void AClick_OpensAPicture_AndOnlyShowsAFile()
    {
        var picture = Picture();
        var entry = Sent("look", picture, File);

        _web.Receive(new OpenSentMessage(entry.Attachments![0].Part));
        _web.Receive(new OpenSentMessage(entry.Attachments[1].Part));

        Assert.Equal([picture], _pictures.Opened);
        Assert.Equal([File], _located.Shown);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void AFileThatClaimsToBeAPicture_IsNeverOpenedNorServed()
    {
        const string Program = @"C:\work\repo\setup.exe";
        var entry = Sent("look\n[image: " + Program + "]");
        var part = Assert.Single(entry.Attachments!).Part;

        _web.Receive(new OpenSentMessage(part));

        Assert.Empty(_pictures.Opened);
        Assert.Equal([Program], _located.Shown);
        Assert.Null(_panel.PictureOf(part));
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void ThePage_GetsOnlyThePicturesOfTheShownConversation()
    {
        var picture = Picture();
        var part = Sent("look", picture, File).Attachments!.Select(a => a.Part).ToArray();

        Assert.Equal(picture, _panel.PictureOf(part[0]));
        Assert.Null(_panel.PictureOf(part[1]));
        Assert.Null(_panel.PictureOf(picture));
        Assert.Null(_panel.PictureOf(new SentPart(SA, 99, SentPartKind.Attachment, 0).ToString()));
        Assert.Null(_panel.PictureOf(new SentPart(SB, 0, SentPartKind.Attachment, 0).ToString()));

        _panel.Show(B);
        Assert.Null(_panel.PictureOf(part[0]));
        _web.Receive(new OpenSentMessage(part[0]));
        Assert.Empty(_pictures.Opened);
    }

    [Fact]
    [Trait("AC", "mention.send")]
    public void AMarkedFile_IsShort_AndAClickShowsIt()
    {
        var worktree = _h.Hub.State.Workspaces.Single(w => w.Id == A).Path!;

        var entry = Sent("看 @\"src/a.cs\" 和 @\"" + worktree + "\\b c.cs\"。");

        Assert.Equal("看 @src/a.cs 和 @\"b c.cs\"。", entry.Text);
        Assert.Equal(["@src/a.cs", "@\"b c.cs\""], entry.Mentions!.Select(m => entry.Text.Substring(m.Start, m.Length)));

        _web.Receive(new OpenSentMessage(entry.Mentions![1].Part));
        Assert.Equal([worktree + @"\b c.cs"], _located.Shown);
        Assert.Empty(_pictures.Opened);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void AChatOfAttachmentsOnly_IsNamedAfterTheFirst()
    {
        var id = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(id, null, "chat-1", Now) { IsChat = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(id, MessageFormat.Compose(string.Empty, [new(File, AttachmentKind.File), new(Picture(), AttachmentKind.Image)]), Now));
        var chats = new ChatsViewModel(_h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time);

        Assert.Equal("palette.md", Assert.Single(chats.Rows, r => r.SessionId == id).Title);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void AFailedFirstMessage_IsFound_AlthoughItsPictureWasMoved()
    {
        var name = Guid.NewGuid().ToString("N") + ".png";
        var id = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(id, null, "chat-1", Now) { IsChat = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(id, "look\n[image: C:\\data\\sessions\\s\\attachments\\" + name + "]", Now));
        _h.Hub.Apply(new AgentSessionEnded(id, false, -1, "no claude", Now));

        Assert.Equal(id, Failed("look\n[image: C:\\data\\attachments\\" + name + "]"));
        Assert.Null(Failed("look"));
        Assert.Null(Failed("look\n[image: C:\\data\\attachments\\" + Guid.NewGuid().ToString("N") + ".png]"));

        Guid? Failed(string written) => ChatsViewModel.FailedStart(_h.Hub.State, Repo, [], written)?.SessionId;
    }

    private sealed class RecordingLocator : IFileLocator
    {
        public List<string> Shown { get; } = [];

        public void Show(string path) => Shown.Add(path);
    }
}
