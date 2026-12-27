using System.Windows;
using Sforge.App.Services.Ui;

namespace Sforge.App.Tests.Services;

/// <summary>What Ctrl+V finds while another program holds the clipboard. The clipboard of this computer is not touched.</summary>
public sealed class ClipboardReaderTests
{
    private static readonly string[] Copied = [@"C:\logs\app.log"];

    private static DataObject Files() => new(DataFormats.FileDrop, Copied);

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void ContentThatCannotBeSeen_IsRefused_NotEmpty()
    {
        // Windows gives an object without formats for content that was read before, while another program holds the clipboard.
        var waits = 0;

        Assert.Null(ClipboardReader.Read(() => new DataObject(), () => 3, () => waits++));
        Assert.InRange(waits, 1, 20);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void ContentThatIsFreeAgain_IsRead()
    {
        var isHeld = true;

        var content = ClipboardReader.Read(() => isHeld ? new DataObject() : Files(), () => 3, () => isHeld = false);

        Assert.Equal(Copied, content?.Paths);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void FilesThatAreNamedButCannotBeRead_AreRefused()
    {
        // The other program took the clipboard between the names of the formats and the content.
        var named = new DataObject(DataFormats.FileDrop, 0);

        Assert.Null(ClipboardReader.Read(() => named, () => 3, () => Assert.Fail("It waited.")));
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void AnEmptyClipboard_IsEmpty_WithoutWaiting()
    {
        var content = ClipboardReader.Read(() => new DataObject(), () => 0, () => Assert.Fail("It waited."));

        Assert.NotNull(content);
        Assert.False(content.HasText);
        Assert.Empty(content.Paths);
        Assert.Null(content.Image);
    }
}
