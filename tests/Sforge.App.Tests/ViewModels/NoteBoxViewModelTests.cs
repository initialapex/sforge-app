using System.IO;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The note box: Enter saves and closes, Esc keeps a draft, a failed write keeps the box open.</summary>
public class NoteBoxViewModelTests
{
    private readonly FakeNoteSubmitter _notes = new();
    private int _closes;

    private NoteBoxViewModel Create()
    {
        var box = new NoteBoxViewModel(_notes, new Localizer(AppLocale.TraditionalChinese));
        box.CloseRequested += (_, _) => _closes++;
        return box;
    }

    // ---- note-box.enter ----

    [Fact]
    [Trait("AC", "note-box.enter")]
    public void Enter_SubmitsTheTextOnce_EmptiesTheBox_AndCloses()
    {
        var box = Create();
        box.Text = "買牛奶";

        box.SubmitCommand.Execute(null);

        Assert.Equal(["買牛奶"], _notes.Submitted);
        Assert.Equal(string.Empty, box.Text);
        Assert.Equal(1, _closes);
        Assert.Null(box.ErrorText);
    }

    [Fact]
    [Trait("AC", "note-box.enter")]
    public void Enter_OnlySpacesAndLineBreaks_SubmitsNothing_AndCloses()
    {
        var box = Create();
        box.Text = "  \r\n \n\t ";

        box.SubmitCommand.Execute(null);

        Assert.Empty(_notes.Submitted);
        Assert.Equal(1, _closes);
    }

    // ---- note-box.draft ----

    [Fact]
    [Trait("AC", "note-box.draft")]
    public void EscOrFocusLost_Closes_SubmitsNothing_AndKeepsTheText()
    {
        var box = Create();
        box.Text = "半句";

        box.DismissCommand.Execute(null);

        Assert.Equal(1, _closes);
        Assert.Empty(_notes.Submitted);
        Assert.Equal("半句", box.Text);
    }

    [Fact]
    [Trait("AC", "note-box.draft")]
    public void Draft_IsStillThereForTheNextEnter()
    {
        var box = Create();
        box.Text = "半句";
        box.DismissCommand.Execute(null);

        box.Text += "話";
        box.SubmitCommand.Execute(null);

        Assert.Equal(["半句話"], _notes.Submitted);
    }

    // ---- note-box.save-failed ----

    [Fact]
    [Trait("AC", "note-box.save-failed")]
    public void WriteFails_TheBoxStaysOpen_TheTextStays_AndTheReasonShows()
    {
        _notes.Error = new IOException("disk full");
        var box = Create();
        box.Text = "x";

        box.SubmitCommand.Execute(null);

        Assert.Equal(0, _closes);
        Assert.Equal("x", box.Text);
        Assert.Equal("沒有存成功：disk full。文字還在，再按 Enter 試一次。", box.ErrorText);
    }

    [Fact]
    [Trait("AC", "note-box.save-failed")]
    public void WriteFailsThenWorks_TheErrorGoes()
    {
        _notes.Error = new UnauthorizedAccessException("access denied");
        var box = Create();
        box.Text = "x";
        box.SubmitCommand.Execute(null);

        _notes.Error = null;
        box.SubmitCommand.Execute(null);

        Assert.Equal(["x"], _notes.Submitted);
        Assert.Null(box.ErrorText);
        Assert.Equal(1, _closes);
    }
}
