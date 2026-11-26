using Corpus.Core.Site;
using Markdig;
using Markdig.Renderers;

namespace Corpus.Core.Tests;

public class SitePathsTests
{
    [Theory]
    [InlineData("a.md", "notes/a.html")]
    [InlineData("work/Retry Policy.md", "notes/work/Retry Policy.html")]
    [InlineData("work/deep/x.MD", "notes/work/deep/x.html")]
    public void NotePage(string notePath, string expected) => Assert.Equal(expected, SitePaths.NotePage(notePath));

    [Theory]
    [InlineData("index.html", "notes/a.html", "notes/a.html")]
    [InlineData("notes/a.html", "notes/b.html", "b.html")]
    [InlineData("notes/work/a.html", "notes/b.html", "../b.html")]
    [InlineData("notes/a.html", "notes/work/Retry Policy.html", "work/Retry%20Policy.html")]
    [InlineData("notes/work/a.html", "index.html", "../../index.html")]
    [InlineData("tags/x.html", "notes/home/index.html", "../notes/home/index.html")]
    [InlineData("notes/work/a.html", "notes/work/a.html", "a.html")]
    public void Href(string from, string to, string expected) => Assert.Equal(expected, SitePaths.Href(from, to));

    [Theory]
    [InlineData("notes/a.html", "a.md", "../../../a.md")]
    [InlineData("notes/work/a.html", "work/img/My Diagram.png", "../../../../work/img/My%20Diagram.png")]
    [InlineData("notes/a.html", "../outside.png", "../../../../outside.png")]
    public void HrefToCorpusFile(string from, string path, string expected) =>
        Assert.Equal(expected, SitePaths.HrefToCorpusFile(from, path));

    [Theory]
    [InlineData("work", "img/a.png", "work/img/a.png")]
    [InlineData("work", "../other.md", "other.md")]
    [InlineData("work", "./b.md", "work/b.md")]
    [InlineData("", "../up.md", "../up.md")]
    public void Combine(string folder, string relative, string expected) =>
        Assert.Equal(expected, SitePaths.Combine(folder, relative));
}

public class WikiLinkMarkdownTests
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().Use<WikiLinkExtension>().Build();

    /// <summary>Renders markdown, resolving every wiki link to "target.html" and recording what was asked.</summary>
    private static (string Html, List<WikiLinkInline> Links) Render(string markdown)
    {
        var links = new List<WikiLinkInline>();
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        WikiLinkExtension.AddRenderer(renderer, link =>
        {
            links.Add(link);
            return link.Target == "missing"
                ? new WikiLinkRendering(null, "wikilink broken", "nope")
                : new WikiLinkRendering($"{link.Target}.html", "wikilink", null);
        });
        renderer.Render(Markdig.Markdown.Parse(markdown, Pipeline));
        return (writer.ToString(), links);
    }

    [Fact]
    public void Parses_TargetAnchorAndLabel()
    {
        var (_, links) = Render("See [[event-sourcing#ordering|ES ordering]] and [[a]].");

        Assert.Equal(("event-sourcing", "ordering", "ES ordering"), (links[0].Target, links[0].Anchor, links[0].Label));
        Assert.Equal(("a", (string?)null, (string?)null), (links[1].Target, links[1].Anchor, links[1].Label));
        Assert.Equal("[[event-sourcing#ordering|ES ordering]]", links[0].Raw);
    }

    [Fact]
    public void Renders_LinksWithLabelOrTargetText()
    {
        var (html, _) = Render("[[a|Label]] [[b]] [[c#Part]] [[missing]]");

        Assert.Contains("<a class=\"wikilink\" href=\"a.html\">Label</a>", html);
        Assert.Contains("<a class=\"wikilink\" href=\"b.html\">b</a>", html);
        Assert.Contains(">c › Part</a>", html);
        Assert.Contains("<span class=\"wikilink broken\" title=\"nope\">missing</span>", html);
    }

    [Fact]
    public void LeavesCodeAlone()
    {
        var (html, links) = Render("Inline `[[x]]`.\n\n```\n[[y]]\n```\n");

        Assert.Empty(links);
        Assert.Contains("[[x]]", html);
        Assert.Contains("[[y]]", html);
    }

    [Theory]
    [InlineData("[[]]")]
    [InlineData("[[a")]
    [InlineData("[[a]")]
    [InlineData("[[a\nb]]")]
    [InlineData("[[a [b]]")]
    public void NotWikiLinks_StayAsText(string markdown)
    {
        Assert.Empty(Render(markdown).Links);
    }

    [Fact]
    public void SameNoteAnchor_HasEmptyTarget()
    {
        var link = Assert.Single(Render("[[#Snapshots|below]]").Links);

        Assert.Equal(("", "Snapshots", "below"), (link.Target, link.Anchor, link.Label));
    }

    [Fact]
    public void EscapesTextInHtml()
    {
        var (html, _) = Render("[[a|<b>bold</b>]]");

        Assert.Contains("&lt;b&gt;bold&lt;/b&gt;", html);
    }

    [Fact]
    public void OrdinaryMarkdownLinksStillWork()
    {
        var (html, links) = Render("[text](page.md) and [[a]]");

        Assert.Contains("<a href=\"page.md\">text</a>", html);
        Assert.Single(links);
    }
}
