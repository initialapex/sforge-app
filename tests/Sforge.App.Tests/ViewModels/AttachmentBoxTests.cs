using System.IO;
using Sforge.App.Core.Messages;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Pasting into the message box, the cards above the text, and sending them (message-box-design).</summary>
public sealed class AttachmentBoxTests
{
    private static BoxHarness Open(bool needsText = false, bool pictureFolderFails = false)
    {
        var h = new BoxHarness(needsText, pictureFolderFails);
        h.Box.Show("a");
        return h;
    }

    // ---------- attachments.paste ----------

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void APicture_BecomesACardWithItsSize_AndAFileOfTheApp()
    {
        using var h = Open();
        h.Type("看這裡");

        Assert.True(h.PastePicture(1920, 1080));

        var card = Assert.Single(h.Box.Attachments);
        Assert.Equal(("貼上的圖片 1", "1920 × 1080", AttachmentKind.Image), (card.Name, card.Detail, card.Attachment.Kind));
        Assert.True(File.Exists(card.Attachment.Path));
        Assert.Equal("看這裡", h.Box.Text);
        h.PastePicture();
        Assert.Equal(["貼上的圖片 1", "貼上的圖片 2"], h.Names);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void CopiedFilesAndFolders_KeepTheirPaths_AndEachIsThereOnce()
    {
        using var h = Open();

        Assert.True(h.PasteFiles(@"D:\logs\app.log", @"D:\photos\Shot.PNG", @"D:\logs\"));
        h.PasteFiles(@"d:\LOGS\app.log", @"D:\other\app.log");

        Assert.Equal(
            [
                new Attachment(@"D:\logs\app.log", AttachmentKind.File),
                new Attachment(@"D:\photos\Shot.PNG", AttachmentKind.Image),
                new Attachment(@"D:\logs", AttachmentKind.Folder),
                new Attachment(@"D:\other\app.log", AttachmentKind.File),
            ],
            h.Box.Attachments.Select(a => a.Attachment));
        Assert.Equal(["app.log", "Shot.PNG", "logs", "app.log"], h.Names);
        Assert.NotEqual(h.Box.Attachments[0].Detail, h.Box.Attachments[3].Detail);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void TextOnTheClipboard_IsLeftToTheTextBox_AlsoWithAPictureBesideIt()
    {
        using var h = Open();
        h.Clipboard.Content = new ClipboardContent { HasText = true, Image = new ClipboardImage([1], 10, 10) };

        Assert.False(h.Box.Paste());
        Assert.Empty(h.Box.Attachments);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void WhatCannotBePasted_SaysWhy_AndTheRestStays()
    {
        using var h = Open();
        h.PasteFiles(@"D:\a.txt");
        h.Type("hi");

        h.Clipboard.Content = null;
        Assert.True(h.Box.Paste());
        Assert.Equal("沒有貼上：剪貼簿目前無法使用，請再按一次 Ctrl+V。", h.Box.AttachmentError);

        h.Clipboard.Content = new ClipboardContent { HasFilesWithoutPath = true };
        Assert.True(h.Box.Paste());
        Assert.Equal("沒有貼上：這些檔案還沒有存到電腦。請先存檔，再複製貼上。", h.Box.AttachmentError);
        Assert.Equal(("hi", 1), (h.Box.Text, h.Box.Attachments.Count));

        h.PasteFiles(@"D:\b.txt");
        Assert.Null(h.Box.AttachmentError);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void APictureThatCannotBeSaved_SaysWhy()
    {
        using var h = Open(pictureFolderFails: true);

        Assert.True(h.PastePicture());

        Assert.Empty(h.Box.Attachments);
        Assert.StartsWith("沒有貼上：圖片無法存檔（", h.Box.AttachmentError, StringComparison.Ordinal);
    }

    // ---------- attachments.edit ----------

    [Fact]
    [Trait("AC", "attachments.edit")]
    public void Removing_GivesTheFocusToTheNextCard_ThenToTheText()
    {
        using var h = Open();
        h.PasteFiles(@"D:\a.txt", @"D:\b.txt", @"D:\c.txt");
        var (a, b, c) = (h.Box.Attachments[0], h.Box.Attachments[1], h.Box.Attachments[2]);

        Assert.Same(b, h.Box.Remove(a));
        Assert.Same(b, h.Box.Remove(c));
        Assert.Null(h.Box.Remove(b));
        Assert.Empty(h.Box.Attachments);
    }

    [Fact]
    [Trait("AC", "attachments.edit")]
    public void ARemovedPicture_TakesItsFileAlong()
    {
        using var h = Open();
        h.PastePicture();
        var path = h.Box.Attachments[0].Attachment.Path;

        h.Box.Remove(h.Box.Attachments[0]);

        Assert.False(File.Exists(path));
    }

    [Fact]
    [Trait("AC", "attachments.edit")]
    public void FiveCards_ShowTheirNumber_AndCanGoAtOnce()
    {
        using var h = Open();
        h.PasteFiles(@"D:\1", @"D:\2", @"D:\3", @"D:\4");
        Assert.Null(h.Box.CountText);

        h.PasteFiles(@"D:\5");
        Assert.Equal("5 個附件", h.Box.CountText);

        h.Box.RemoveAllCommand.Execute(null);
        Assert.Empty(h.Box.Attachments);
        Assert.Null(h.Box.CountText);
    }

    [Fact]
    [Trait("AC", "attachments.edit")]
    public void EachConversation_KeepsItsAttachments_AlsoWithoutText()
    {
        using var h = Open();
        h.PastePicture();
        h.Box.Show("b");
        Assert.Empty(h.Box.Attachments);
        Assert.True(h.Box.HasDraft("a"));
        Assert.False(h.Box.HasDraft("b"));

        h.Box.Show("a");
        var path = Assert.Single(h.Box.Attachments).Attachment.Path;

        h.Box.Drop("a");
        Assert.False(h.Box.HasDraft("a"));
        Assert.False(File.Exists(path));
    }

    // ---------- attachments.send ----------

    [Fact]
    [Trait("AC", "attachments.send")]
    public async Task Sending_GivesTheTextAndTheAttachments_AndEmptiesTheBox()
    {
        using var h = Open();
        h.PasteFiles(@"D:\a.txt");
        h.PastePicture();
        h.Type("看一下");
        Attachment[] attached = [.. h.Box.Attachments.Select(a => a.Attachment)];

        await h.Box.SendCommand.ExecuteAsync(null);

        var (key, message, _) = Assert.Single(h.Sent);
        Assert.Equal("a", key);
        var parsed = MessageFormat.Parse(message);
        Assert.Equal("看一下", parsed.Text);
        Assert.Equal(attached, parsed.Attachments);
        Assert.Equal((string.Empty, 0), (h.Box.Text, h.Box.Attachments.Count));
        Assert.False(h.Box.HasDraft("a"));
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public async Task ASendThatFailed_KeepsTextAndAttachments_AndThePicture()
    {
        using var h = Open();
        h.PastePicture();
        h.Type("hi");
        h.Result = new MessageSendResult(false);

        await h.Box.SendCommand.ExecuteAsync(null);

        Assert.Equal("hi", h.Box.Text);
        Assert.True(File.Exists(Assert.Single(h.Box.Attachments).Attachment.Path));
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public void AttachmentsAlone_CanBeSent_ButNotWhereTextIsNeeded()
    {
        using var chat = Open();
        using var home = Open(needsText: true);
        Assert.False(chat.Box.SendCommand.CanExecute(null));

        chat.PasteFiles(@"D:\a.txt");
        home.PasteFiles(@"D:\a.txt");

        Assert.True(chat.Box.SendCommand.CanExecute(null));
        Assert.False(home.Box.SendCommand.CanExecute(null));
        home.Type("x");
        Assert.True(home.Box.SendCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public async Task AFileThatIsGone_StopsTheSend_UntilItIsRemoved()
    {
        using var h = Open();
        h.PasteFiles(@"D:\a.txt", @"D:\b.txt");
        h.Type("hi");
        h.Files.Fake.Files.Remove(@"D:\a.txt");

        await h.Box.SendCommand.ExecuteAsync(null);

        Assert.Empty(h.Sent);
        Assert.Equal("沒有送出：找不到 1 個附件。", h.Box.AttachmentError);
        Assert.Equal([true, false], h.Box.Attachments.Select(a => a.IsMissing));

        await h.Box.RemoveMissingAndSendCommand.ExecuteAsync(null);

        Assert.Equal([new Attachment(@"D:\b.txt", AttachmentKind.File)], MessageFormat.Parse(Assert.Single(h.Sent).Message).Attachments);
        Assert.Null(h.Box.AttachmentError);
    }

    [Fact]
    [Trait("AC", "attachments.send")]
    public async Task WhatIsPastedWhileSending_StaysForTheNextMessage()
    {
        using var h = Open();
        h.PasteFiles(@"D:\a.txt");
        h.Gate = new TaskCompletionSource<MessageSendResult>();
        var sending = h.Box.SendCommand.ExecuteAsync(null);

        h.PasteFiles(@"D:\b.txt");
        h.Gate.SetResult(new MessageSendResult(true));
        await sending;

        Assert.Equal(["b.txt"], h.Names);
    }
}
