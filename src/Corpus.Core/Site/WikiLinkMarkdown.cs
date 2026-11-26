using System.Net;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Renderers.Html.Inlines;
using Markdig.Syntax.Inlines;

namespace Corpus.Core.Site;

/// <summary>A [[target#anchor|label]] link in rendered markdown. Never created inside code.</summary>
public sealed class WikiLinkInline : LeafInline
{
    public required string Raw { get; init; }
    public required string Target { get; init; }
    public string? Anchor { get; init; }
    public string? Label { get; init; }
}

/// <summary>How one wiki link should render: a link, or a marked-up unresolved link.</summary>
public sealed record WikiLinkRendering(string? Href, string CssClass, string? Title);

/// <summary>Parses [[...]] with the same rules as <see cref="Links.WikiLinkParser"/>.</summary>
public sealed class WikiLinkInlineParser : InlineParser
{
    public WikiLinkInlineParser() => OpeningCharacters = ['['];

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        if (slice.PeekCharExtra(1) != '[')
            return false;

        var text = slice.Text;
        var start = slice.Start + 2;
        var end = -1;
        // StringSlice.End is inclusive: the slice's last character is text[slice.End].
        for (var i = start; i <= slice.End; i++)
        {
            var c = text[i];
            if (c is '\n' or '\r' or '[')
                return false;
            if (c == ']')
            {
                if (i + 1 > slice.End || text[i + 1] != ']')
                    return false;
                end = i;
                break;
            }
        }

        if (end < 0)
            return false;

        var inner = text[start..end];
        var pipe = inner.IndexOf('|');
        var label = pipe >= 0 ? inner[(pipe + 1)..].Trim() : null;
        var targetPart = pipe >= 0 ? inner[..pipe] : inner;
        var hash = targetPart.IndexOf('#');
        var target = (hash >= 0 ? targetPart[..hash] : targetPart).Trim();
        var anchor = hash >= 0 ? targetPart[(hash + 1)..].Trim() : null;

        if (target.Length == 0 && string.IsNullOrEmpty(anchor))
            return false;

        processor.Inline = new WikiLinkInline
        {
            Raw = text[slice.Start..(end + 2)],
            Target = target,
            Anchor = string.IsNullOrEmpty(anchor) ? null : anchor,
            Label = string.IsNullOrEmpty(label) ? null : label
        };
        slice.Start = end + 2;
        return true;
    }
}

public sealed class WikiLinkHtmlRenderer(Func<WikiLinkInline, WikiLinkRendering> resolve)
    : HtmlObjectRenderer<WikiLinkInline>
{
    protected override void Write(HtmlRenderer renderer, WikiLinkInline link)
    {
        var rendering = resolve(link);
        var text = WebUtility.HtmlEncode(link.Label ?? DefaultText(link));
        var title = rendering.Title is null ? "" : $" title=\"{WebUtility.HtmlEncode(rendering.Title)}\"";

        if (rendering.Href is null)
        {
            renderer.Write($"<span class=\"{rendering.CssClass}\"{title}>{text}</span>");
            return;
        }

        renderer.Write($"<a class=\"{rendering.CssClass}\" href=\"{WebUtility.HtmlEncode(rendering.Href)}\"{title}>{text}</a>");
    }

    private static string DefaultText(WikiLinkInline link) =>
        link.Target.Length == 0 ? link.Anchor! : link.Anchor is null ? link.Target : $"{link.Target} › {link.Anchor}";
}

/// <summary>Adds [[wiki link]] parsing to a pipeline. Rendering is set up per page, see <see cref="AddRenderer"/>.</summary>
public sealed class WikiLinkExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.InlineParsers.Contains<WikiLinkInlineParser>())
            pipeline.InlineParsers.InsertBefore<LinkInlineParser>(new WikiLinkInlineParser());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    /// <summary>Renders wiki links on this page, using the page's own resolver.</summary>
    public static void AddRenderer(HtmlRenderer renderer, Func<WikiLinkInline, WikiLinkRendering> resolve) =>
        renderer.ObjectRenderers.InsertBefore<LinkInlineRenderer>(new WikiLinkHtmlRenderer(resolve));
}
