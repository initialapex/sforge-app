namespace Sforge.App.Core.Tests;

/// <summary>Where the quick notes are kept (notes.folder).</summary>
public class AppOptionsNotesTests
{
    private const string Profile = @"C:\Users\dev";

    [Fact]
    [Trait("AC", "notes.folder")]
    public void NotesFolder_NoDataDir_IsTheUsersSforgeNotesFolder()
    {
        var options = AppOptions.Parse([], Profile);

        Assert.Equal(@"C:\Users\dev\.sforge\notes", options.NotesFolder);
    }

    [Fact]
    [Trait("AC", "notes.folder")]
    public void NotesFolder_WithDataDir_IsNotesUnderIt()
    {
        var options = AppOptions.Parse(["--data-dir", @"D:\run\data"], Profile);

        Assert.Equal(@"D:\run\data\notes", options.NotesFolder);
    }
}
