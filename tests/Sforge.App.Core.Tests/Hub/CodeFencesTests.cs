using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

public sealed class CodeFencesTests
{
    // One letter for each line: none, open, code, close.
    [Theory]
    [InlineData("a\n```sh\nb\n```\nc", "NOCLN")]
    [InlineData("````\n```\n````\na", "OCLN")]
    [InlineData("~~~\n```\n~~~ x\n~~~~", "OCCL")]
    [InlineData("- ```\n  a\n  ```\n> ~~~\n> b\n> ~~~", "OCLOCL")]
    [InlineData("```a```\nb", "NN")]
    [InlineData("```\na", "OC")]
    public void Scan_SaysWhatEachLineIs(string markdown, string parts) => Assert.Equal(
        parts, string.Concat(CodeFences.Scan(markdown.Split('\n')).Select(l => l.Part switch
        {
            CodePart.Open => 'O',
            CodePart.Code => 'C',
            CodePart.Close => 'L',
            _ => 'N',
        })));

    [Fact]
    public void Scan_GivesTheOpeningMarkToEachLineOfTheBlock() =>
        Assert.Equal([null, "~~~~", "~~~~", "~~~~", null], CodeFences.Scan(["a", "- ~~~~sh", "~~~", "~~~~~", "b"]).Select(l => l.Mark));
}
