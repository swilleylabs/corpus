using Corpus.Core.Links;

namespace Corpus.Core.Tests;

public class WikiLinkParserTests
{
    [Fact]
    public void Parse_PlainLink()
    {
        var link = Assert.Single(WikiLinkParser.Parse("See [[event-sourcing]] for background."));

        Assert.Equal(new WikiLink("[[event-sourcing]]", "event-sourcing", null, null), link);
    }

    [Fact]
    public void Parse_AnchorAndLabel()
    {
        var links = WikiLinkParser.Parse("[[orleans-streams#ordering]] and [[event-sourcing|ES]] and [[a#b|c]]");

        Assert.Equal(
        [
            new WikiLink("[[orleans-streams#ordering]]", "orleans-streams", "ordering", null),
            new WikiLink("[[event-sourcing|ES]]", "event-sourcing", null, "ES"),
            new WikiLink("[[a#b|c]]", "a", "b", "c")
        ], links);
    }

    [Fact]
    public void Parse_TrimsWhitespace()
    {
        var link = Assert.Single(WikiLinkParser.Parse("[[ Event Sourcing ]]"));

        Assert.Equal("Event Sourcing", link.Target);
    }

    [Fact]
    public void Parse_IgnoresFencedCodeBlocks()
    {
        const string markdown = "before [[one]]\n\n```md\n[[inside-backticks]]\n```\n\n~~~\n[[inside-tildes]]\n~~~\n\nafter [[two]]";

        var targets = WikiLinkParser.Parse(markdown).Select(l => l.Target);

        Assert.Equal(["one", "two"], targets);
    }

    [Fact]
    public void Parse_IgnoresInlineCode()
    {
        var targets = WikiLinkParser.Parse("Write `[[like-this]]` to link to [[real]].").Select(l => l.Target);

        Assert.Equal(["real"], targets);
    }

    [Fact]
    public void Parse_SkipsSameNoteAnchorsAndEmptyTargets()
    {
        Assert.Empty(WikiLinkParser.Parse("Jump to [[#details]] or [[]] or [[ ]]."));
    }

    [Fact]
    public void Parse_RemovesExactRepeats_KeepsDifferentForms()
    {
        var raw = WikiLinkParser.Parse("[[a]] [[a]] [[a#x]] [[a]]").Select(l => l.Raw);

        Assert.Equal(["[[a]]", "[[a#x]]"], raw);
    }

    [Fact]
    public void Parse_EmptyBody_ReturnsNothing()
    {
        Assert.Empty(WikiLinkParser.Parse(null));
        Assert.Empty(WikiLinkParser.Parse("   "));
    }
}
