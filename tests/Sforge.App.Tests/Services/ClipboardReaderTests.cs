using System.Windows;
using Sforge.App.Services.Ui;

namespace Sforge.App.Tests.Services;

/// <summary>What Ctrl+V finds while another program holds the clipboard. The clipboard of this computer is not touched.</summary>
public sealed class ClipboardReaderTests
{
    private static readonly string[] Copied = [@"C:\logs\app.log"];

    private static DataObject Files() => new(DataFormats.FileDrop, Copied);

    [Theory]
    [Trait("AC", "attachments.paste")]
    [InlineData("UnicodeText")]
    [InlineData("FileDrop")]
    [InlineData("Bitmap")]
    [InlineData("PNG")]
    public void ContentThatIsNamedButNotThere_IsRefused_AfterAWait(string format)
    {
        var waits = 0;

        Assert.Null(ClipboardReader.Read(() => new Held(format), () => 3, () => waits++));
        Assert.InRange(waits, 1, 20);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void ContentWithoutNames_IsRefused_NotEmpty()
    {
        var waits = 0;

        Assert.Null(ClipboardReader.Read(() => new DataObject(), () => 3, () => waits++));
        Assert.InRange(waits, 1, 20);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void FilesThatAreFreeAgain_AreRead()
    {
        var isHeld = true;

        var content = ClipboardReader.Read(() => isHeld ? new Held(DataFormats.FileDrop) : Files(), () => 3, () => isHeld = false);

        Assert.Equal(Copied, content?.Paths);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void TextThatIsFreeAgain_IsLeftToTheTextBox()
    {
        var isHeld = true;

        var content = ClipboardReader.Read(
            () => isHeld ? new Held(DataFormats.UnicodeText) : new DataObject(DataFormats.UnicodeText, "text"), () => 3, () => isHeld = false);

        Assert.True(content?.HasText);
    }

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void AnUnknownFormat_IsNothingToPaste_WithoutWaiting()
    {
        var content = ClipboardReader.Read(() => new Held("Other"), () => 1, () => Assert.Fail("It waited."));

        Assert.NotNull(content);
        Assert.False(content.HasText);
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

    /// <summary>What WPF gives for content that was read before, while another program holds the clipboard: the name without the content.</summary>
    private sealed class Held(string named) : IDataObject
    {
        public string[] GetFormats() => [named];

        public string[] GetFormats(bool autoConvert) => GetFormats();

        public bool GetDataPresent(string format) => format == named;

        public bool GetDataPresent(string format, bool autoConvert) => GetDataPresent(format);

        public bool GetDataPresent(Type format) => false;

        public object? GetData(string format) => null;

        public object? GetData(string format, bool autoConvert) => null;

        public object? GetData(Type format) => null;

        public void SetData(object data) => throw new NotSupportedException();

        public void SetData(string format, object data) => throw new NotSupportedException();

        public void SetData(string format, object data, bool autoConvert) => throw new NotSupportedException();

        public void SetData(Type format, object data) => throw new NotSupportedException();
    }
}
