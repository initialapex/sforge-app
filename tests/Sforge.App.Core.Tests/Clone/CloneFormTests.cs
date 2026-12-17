using Sforge.App.Core.Clone;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Clone;

public class CloneFormTests
{
    [Theory]
    [Trait("AC", "clone.form")]
    [InlineData("meter-fw", CloneNameProblem.None)]
    [InlineData("my repo", CloneNameProblem.None)]
    [InlineData("", CloneNameProblem.Empty)]
    [InlineData("   ", CloneNameProblem.Empty)]
    [InlineData("a:b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a/b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a\\b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a*b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a?b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a\"b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a<b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a>b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a|b", CloneNameProblem.InvalidCharacter)]
    [InlineData("a\tb", CloneNameProblem.InvalidCharacter)]
    [InlineData("CON", CloneNameProblem.Reserved)]
    [InlineData("nul", CloneNameProblem.Reserved)]
    [InlineData("COM1", CloneNameProblem.Reserved)]
    [InlineData("lpt9.txt", CloneNameProblem.Reserved)]
    [InlineData("console", CloneNameProblem.None)]
    [InlineData("x.", CloneNameProblem.TrailingDotOrSpace)]
    [InlineData("x ", CloneNameProblem.TrailingDotOrSpace)]
    public void CheckName(string name, CloneNameProblem expected) => Assert.Equal(expected, CloneForm.CheckName(name));

    [Theory]
    [Trait("AC", "clone.form")]
    [InlineData(@"C:\Work", "x", @"C:\Work\x")]
    [InlineData(@"C:\Work\", "x", @"C:\Work\x")]
    [InlineData(@"C:\Work\\", "x", @"C:\Work\x")]
    [InlineData("C:/Work/", "x", @"C:/Work\x")]
    public void Destination_JoinsParentAndName(string parent, string name, string expected) =>
        Assert.Equal(expected, CloneForm.Destination(parent, name));

    [Fact]
    [Trait("AC", "clone.flow")]
    public void Settings_KeepTheLastParent_InCloneJson()
    {
        var files = new FakeFileSystem();
        var settings = new CloneSettings(@"C:\data", files);

        Assert.Null(settings.LoadLastParent());
        settings.SaveLastParent(@"D:\src");

        Assert.Equal(@"C:\data\clone.json", settings.FilePath);
        Assert.True(files.FileExists(@"C:\data\clone.json"));
        Assert.Equal(@"D:\src", new CloneSettings(@"C:\data", files).LoadLastParent());
    }

    [Theory]
    [Trait("AC", "clone.flow")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("")]
    public void Settings_UnreadableFile_HasNoParent(string text)
    {
        var files = new FakeFileSystem();
        files.Files[@"C:\data\clone.json"] = text;

        Assert.Null(new CloneSettings(@"C:\data", files).LoadLastParent());
    }
}
