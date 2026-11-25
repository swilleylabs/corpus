namespace Corpus.Core.Tests;

public class CorpusDocumentContentTests
{
    private static CorpusDocumentContent Content(string markdown) => new(markdown, new MarkdownParser());

    [Fact]
    public void ToSearchContent_RemovesTitleHeading_ButKeepsTitleWordsInBody()
    {
        var content = Content("# Orleans\n\nOrleans streams deliver events. Use Orleans for actors.");

        var text = content.ToSearchContent();

        Assert.DoesNotContain("<h1", text);
        Assert.Contains("Orleans streams deliver events.", text);
        Assert.Contains("Use Orleans for actors.", text);
        Assert.Equal("Orleans", content.GetTitle());
    }

    [Fact]
    public void ToSearchContent_OnlyFirstH1IsTheTitle()
    {
        var text = Content("# One\n\nBody\n\n# Two\n\nMore").ToSearchContent();

        Assert.DoesNotContain("One", text);
        Assert.Contains("Two", text);
    }

    [Fact]
    public void GetHeadings_SkipsTitleAndCodeBlocks()
    {
        var content = Content(
            "---\ntags: []\n---\n# Title\n\n## First `code` part\n\n```md\n## Not a heading\n```\n\n### Second\n\n#### \n");

        Assert.Equal(["First code part", "Second"], content.GetHeadings());
    }

    [Fact]
    public void GetHeadings_EmptyBody()
    {
        Assert.Empty(Content("").GetHeadings());
    }
}
