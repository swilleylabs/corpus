using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Corpus.Core.Health;
using Corpus.Core.IO;
using Corpus.Core.Links;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Corpus.Core.Site;

/// <summary>What `corpus site` wrote. Paths are absolute.</summary>
public sealed record SiteResult(
    string OutputPath,
    string IndexPage,
    int NotePageCount,
    int TagPageCount,
    IReadOnlyList<string> MissingNotes);

/// <summary>
/// Renders the corpus as static HTML pages for reading: one page per note with resolved
/// [[links]], backlinks, and related notes, plus an index, tag pages, and a health page.
/// Reads notes and the index; writes only inside the output folder, updating it in place.
/// The same corpus always produces the same files.
/// </summary>
public sealed partial class SiteGenerator(IFileSystem fileSystem, ICorpusEngine engine, IMarkdownParser markdownParser)
{
    public const string SiteDirName = "site";
    private const int RelatedCount = 5;
    private const int RecentCount = 10;

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Use<WikiLinkExtension>()
        .Build();

    public static string OutputPath(IFileSystem fileSystem, CorpusPathFindResult corpus) =>
        fileSystem.PathCombine(corpus.CorpusDir.Path, SiteDirName);

    public static string IndexPagePath(IFileSystem fileSystem, CorpusPathFindResult corpus) =>
        fileSystem.PathCombine(OutputPath(fileSystem, corpus), "index.html");

    public SiteResult Generate(CorpusPathFindResult corpus, LinkGraph graph, HealthReport health)
    {
        var output = OutputPath(fileSystem, corpus);
        fileSystem.CreateDirectory(output);

        var (notes, missing) = LoadNotes(corpus, graph);
        var site = new SiteContext(graph, notes, new LinkResolver(graph.Notes));

        var tags = notes
            .SelectMany(n => n.Tags.Select(t => (Tag: t, Note: n)))
            .GroupBy(x => LinkResolver.NormalizeName(x.Tag))
            .Where(g => g.Key.Length > 0)
            .Select(g => new TagGroup(g.Key, g.Select(x => x.Tag).Distinct().Order(StringComparer.Ordinal).ToList(),
                g.Select(x => x.Note).Distinct().OrderBy(n => n.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(n => n.Path, StringComparer.OrdinalIgnoreCase).ToList()))
            .OrderBy(t => t.Slug, StringComparer.Ordinal)
            .ToList();

        // Pages are updated in place, not by emptying the folder first, so a browser
        // refreshing while `corpus watch --site` rebuilds never finds a page missing.
        var pages = notes.Select(n => n.PagePath)
            .Concat(tags.Select(t => TagPagePath(t.Slug)))
            .Concat([$"{SitePaths.TagsDir}/index.html", "health.html", "index.html", "style.css"]);
        RemoveStaleFiles(output, pages);

        foreach (var note in notes)
            Write(output, note.PagePath, NotePage(corpus, site, note));

        foreach (var tag in tags)
            Write(output, TagPagePath(tag.Slug), TagPage(tag));
        Write(output, $"{SitePaths.TagsDir}/index.html", TagsIndexPage(tags));
        Write(output, "health.html", HealthPage(site, health, missing));
        Write(output, "index.html", IndexPage(site, tags, health));
        Write(output, "style.css", Stylesheet);

        return new SiteResult(
            output,
            IndexPagePath(fileSystem, corpus),
            notes.Count,
            tags.Count,
            missing);
    }

    // ---- Loading -----------------------------------------------------------------------

    private sealed record SiteNote(
        string Path,
        string Title,
        bool HasTitle,
        string PagePath,
        MarkdownDocument Document,
        IReadOnlyDictionary<string, string> HeadingIds,
        IReadOnlyList<string> Tags,
        DateTime? CreatedAt,
        DateTime LastWriteUtc);

    private sealed record TagGroup(string Slug, IReadOnlyList<string> Names, IReadOnlyList<SiteNote> Notes);

    private sealed record SiteContext(LinkGraph Graph, IReadOnlyList<SiteNote> Notes, LinkResolver Resolver)
    {
        private readonly Dictionary<string, SiteNote> _byPath =
            Notes.ToDictionary(n => n.Path, StringComparer.OrdinalIgnoreCase);

        public SiteNote? Find(string path) => _byPath.GetValueOrDefault(LinkGraph.NormalizePath(path));
    }

    private (List<SiteNote> Notes, List<string> Missing) LoadNotes(CorpusPathFindResult corpus, LinkGraph graph)
    {
        var notes = new List<SiteNote>();
        var missing = new List<string>();

        foreach (var graphNote in graph.Notes)
        {
            var fullPath = fileSystem.PathCombine(corpus.Root, graphNote.Path);
            if (!fileSystem.FileExists(fullPath))
            {
                missing.Add(graphNote.Path);
                continue;
            }

            var content = new CorpusDocumentContent(fileSystem.ReadAllText(fullPath), markdownParser);
            var markdown = content.FrontMatter is null ? content.Value : content.MarkdownBody;
            var document = Markdown.Parse(markdown, Pipeline);

            notes.Add(new SiteNote(
                graphNote.Path,
                graphNote.Title,
                content.HasTitle,
                SitePaths.NotePage(graphNote.Path),
                document,
                HeadingIds(document),
                (content.FrontMatter?.Tags ?? [])
                    .Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct().ToList(),
                content.FrontMatter?.CreatedAt,
                fileSystem.GetLastWriteTimeUtc(fullPath)));
        }

        return (notes, missing);
    }

    /// <summary>The ids Markdig gave each heading, keyed by the heading text as links name it.</summary>
    private static Dictionary<string, string> HeadingIds(MarkdownDocument document)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            var id = heading.GetAttributes().Id;
            var text = heading.Inline is null ? "" : InlineText(heading.Inline);
            var key = LinkResolver.NormalizeName(text);
            if (id is not null && key.Length > 0)
                ids.TryAdd(key, id);
        }

        return ids;
    }

    private static string InlineText(ContainerInline inline) =>
        string.Concat(inline.Descendants<LeafInline>().Select(l => l switch
        {
            LiteralInline literal => literal.Content.ToString(),
            CodeInline code => code.Content,
            _ => ""
        }));

    // ---- Note pages --------------------------------------------------------------------

    private string NotePage(CorpusPathFindResult corpus, SiteContext site, SiteNote note)
    {
        RewriteRelativeLinks(site, note);

        var body = new StringBuilder();
        body.Append("<div class=\"note-layout\"><article class=\"note\">");
        if (!note.HasTitle)
            body.Append($"<h1 class=\"untitled\">{H(note.Path)}</h1>");
        body.Append(RenderMarkdown(site, note));
        body.Append("</article><aside class=\"note-meta\">");

        var backlinks = site.Graph.Backlinks(note.Path)
            .GroupBy(l => l.Source, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Note: site.Find(g.Key), Path: g.Key, Raw: g.Select(l => l.Raw).ToList()))
            .OrderBy(b => b.Note?.Title ?? b.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        body.Append("<section><h2>Linked from</h2>");
        if (backlinks.Count == 0)
            body.Append("<p class=\"muted\">No notes link here yet.</p>");
        else
        {
            body.Append("<ul class=\"link-list\">");
            foreach (var backlink in backlinks)
            {
                body.Append("<li>").Append(NoteLink(note.PagePath, backlink.Note, backlink.Path));
                foreach (var raw in backlink.Raw)
                    body.Append($" <code>{H(raw)}</code>");
                body.Append("</li>");
            }
            body.Append("</ul>");
        }
        body.Append("</section>");

        var related = engine.Related(note.Path, RelatedCount, corpus.IndexDir.Path)
            .Select(h => (Note: site.Find(h.Path), h.Path))
            .Where(r => r.Note is not null)
            .ToList();
        body.Append("<section><h2>Related</h2>");
        if (related.Count == 0)
            body.Append("<p class=\"muted\">No similar notes yet.</p>");
        else
            body.Append("<ul class=\"link-list\">")
                .AppendJoin("", related.Select(r => $"<li>{NoteLink(note.PagePath, r.Note, r.Path)}</li>"))
                .Append("</ul>");
        body.Append("</section>");

        if (note.Tags.Count > 0)
        {
            body.Append("<section><h2>Tags</h2><p class=\"tags\">");
            foreach (var tag in note.Tags)
                body.Append(TagChip(note.PagePath, tag));
            body.Append("</p></section>");
        }

        body.Append("<section><h2>Source</h2><p>")
            .Append($"<a href=\"{H(SitePaths.HrefToCorpusFile(note.PagePath, note.Path))}\">{H(note.Path)}</a>");
        if (note.CreatedAt is { } created)
            body.Append($"<br><span class=\"muted\">Created {created.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</span>");
        body.Append("</p></section></aside></div>");

        return Page(note.PagePath, note.Title, body.ToString());
    }

    private static string RenderMarkdown(SiteContext site, SiteNote note)
    {
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        WikiLinkExtension.AddRenderer(renderer, link => ResolveWikiLink(site, note, link));
        renderer.Render(note.Document);
        writer.Flush();
        return writer.ToString();
    }

    private static WikiLinkRendering ResolveWikiLink(SiteContext site, SiteNote from, WikiLinkInline link)
    {
        // [[#heading]] links within the same note.
        if (link.Target.Length == 0)
            return WithAnchor(from, from, link.Anchor, "#");

        var resolution = site.Resolver.Resolve(link.Target);
        switch (resolution.Status)
        {
            case LinkStatus.Broken:
                return new WikiLinkRendering(null, "wikilink broken", $"No note matches \"{link.Target}\"");
            case LinkStatus.Ambiguous:
                return new WikiLinkRendering(null, "wikilink ambiguous",
                    $"Matches more than one note: {string.Join(", ", resolution.Candidates)}");
        }

        var target = site.Find(resolution.Path!);
        if (target is null)
            return new WikiLinkRendering(null, "wikilink broken", $"{resolution.Path} was deleted since the last `corpus index`");

        return WithAnchor(from, target, link.Anchor, SitePaths.Href(from.PagePath, target.PagePath));
    }

    private static WikiLinkRendering WithAnchor(SiteNote from, SiteNote target, string? anchor, string href)
    {
        if (anchor is null)
            return new WikiLinkRendering(href, "wikilink", null);

        if (target.HeadingIds.TryGetValue(LinkResolver.NormalizeName(anchor), out var id))
            return new WikiLinkRendering(href == "#" ? $"#{id}" : $"{href}#{id}", "wikilink", null);

        // The note exists but the heading doesn't: link to the note, and say so.
        return new WikiLinkRendering(href == "#" ? null : href, "wikilink missing-heading",
            $"No heading \"{anchor}\" in {target.Title}");
    }

    /// <summary>
    /// Ordinary markdown links and images are written relative to the note's own folder.
    /// Point links to other notes at their pages, and everything else back at the corpus files.
    /// </summary>
    private static void RewriteRelativeLinks(SiteContext site, SiteNote note)
    {
        foreach (var link in note.Document.Descendants<LinkInline>())
        {
            var url = link.Url;
            if (string.IsNullOrEmpty(url) || url.StartsWith('#') || url.StartsWith('/') || HasScheme().IsMatch(url))
                continue;

            var suffixAt = url.IndexOfAny(['#', '?']);
            var suffix = suffixAt >= 0 ? url[suffixAt..] : "";
            var path = SitePaths.Combine(SitePaths.NoteFolder(note.Path), Uri.UnescapeDataString(suffixAt >= 0 ? url[..suffixAt] : url));

            var target = !link.IsImage && path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? site.Find(path) : null;
            link.Url = target is not null
                ? SitePaths.Href(note.PagePath, target.PagePath) + suffix
                : SitePaths.HrefToCorpusFile(note.PagePath, path) + suffix;
        }
    }

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9+.-]*:")]
    private static partial Regex HasScheme();

    // ---- Index, tags, health ----------------------------------------------------------

    private string IndexPage(SiteContext site, IReadOnlyList<TagGroup> tags, HealthReport health)
    {
        const string page = "index.html";
        var body = new StringBuilder();

        body.Append("<h1>Your notes</h1>")
            .Append($"<p class=\"summary\">{Count(site.Notes.Count, "note")} · {Count(health.ResolvedLinkCount, "link")} · {Count(tags.Count, "tag")}");
        var problems = health.BrokenLinks.Count + health.AmbiguousLinks.Count;
        if (problems > 0)
            body.Append($" · <a href=\"health.html\">{Count(problems, "link problem")}</a>");
        body.Append("</p>");

        body.Append("<div class=\"columns\">");

        body.Append("<section><h2>Most linked</h2>");
        if (health.MostLinked.Count == 0)
            body.Append("<p class=\"muted\">Nothing links to anything yet.</p>");
        else
            body.Append("<ol class=\"link-list\">")
                .AppendJoin("", health.MostLinked.Select(m =>
                    $"<li>{NoteLink(page, site.Find(m.Path), m.Path)} <span class=\"muted\">{Count(m.BacklinkCount, "backlink")}</span></li>"))
                .Append("</ol>");
        body.Append("</section>");

        var recent = site.Notes
            .OrderByDescending(n => n.LastWriteUtc)
            .ThenBy(n => n.Path, StringComparer.OrdinalIgnoreCase)
            .Take(RecentCount);
        body.Append("<section><h2>Recently changed</h2><ul class=\"link-list\">")
            .AppendJoin("", recent.Select(n =>
                $"<li>{NoteLink(page, n, n.Path)} <span class=\"muted\">{n.LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</span></li>"))
            .Append("</ul></section>");

        body.Append("</div>");

        if (tags.Count > 0)
        {
            body.Append("<section><h2>Tags</h2><p class=\"tags\">");
            foreach (var tag in tags)
                body.Append($"<a class=\"tag\" href=\"{H(SitePaths.Href(page, TagPagePath(tag.Slug)))}\">{H(tag.Names[0])} <span>{tag.Notes.Count}</span></a>");
            body.Append("</p></section>");
        }

        body.Append("<section><h2>All notes</h2>");
        foreach (var folder in site.Notes.GroupBy(n => SitePaths.NoteFolder(n.Path)).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            body.Append($"<h3 class=\"folder\">{(folder.Key.Length == 0 ? "Top level" : H(folder.Key + "/"))}</h3><ul class=\"link-list\">");
            foreach (var note in folder.OrderBy(n => n.Title, StringComparer.OrdinalIgnoreCase).ThenBy(n => n.Path, StringComparer.OrdinalIgnoreCase))
                body.Append($"<li>{NoteLink(page, note, note.Path)} <span class=\"muted\">{H(note.Path)}</span></li>");
            body.Append("</ul>");
        }
        body.Append("</section>");

        return Page(page, "Your notes", body.ToString());
    }

    private static string TagPagePath(string slug) => $"{SitePaths.TagsDir}/{slug}.html";

    private string TagsIndexPage(IReadOnlyList<TagGroup> tags)
    {
        var page = $"{SitePaths.TagsDir}/index.html";
        var body = new StringBuilder("<h1>Tags</h1>");
        if (tags.Count == 0)
            body.Append("<p class=\"muted\">No notes have tags yet. Add <code>tags: [one, two]</code> to a note's front matter.</p>");
        else
            body.Append("<ul class=\"link-list\">")
                .AppendJoin("", tags.Select(t =>
                    $"<li><a href=\"{H(SitePaths.Href(page, TagPagePath(t.Slug)))}\">{H(string.Join(", ", t.Names))}</a> <span class=\"muted\">{Count(t.Notes.Count, "note")}</span></li>"))
                .Append("</ul>");

        return Page(page, "Tags", body.ToString());
    }

    private string TagPage(TagGroup tag)
    {
        var page = TagPagePath(tag.Slug);
        var title = string.Join(", ", tag.Names);
        var body = new StringBuilder($"<h1>Tagged “{H(title)}”</h1><p class=\"summary\">{Count(tag.Notes.Count, "note")}</p><ul class=\"link-list\">");
        foreach (var note in tag.Notes)
            body.Append($"<li>{NoteLink(page, note, note.Path)} <span class=\"muted\">{H(note.Path)}</span></li>");
        body.Append("</ul>");

        return Page(page, $"Tag: {title}", body.ToString());
    }

    private string HealthPage(SiteContext site, HealthReport health, IReadOnlyList<string> missing)
    {
        const string page = "health.html";
        var body = new StringBuilder("<h1>Health</h1>");
        var index = health.Index;

        body.Append(index.UpToDate
            ? "<p class=\"ok\">The index is up to date.</p>"
            : $"<p class=\"warn\">The index is out of date: {Count(index.Changed.Count + index.NotIndexed.Count + index.MissingFromDisk.Count, "note")} changed since the last index. " +
              "Run <code>corpus index</code>, or leave <code>corpus watch</code> running, then <code>corpus site</code> again.</p>");

        Section(body, "Broken links", "No broken links.",
            health.BrokenLinks.Select(l => $"{NoteLink(page, site.Find(l.Source), l.Source)} <code>{H(l.Raw)}</code>").ToList());
        Section(body, "Ambiguous links", "No ambiguous links.",
            health.AmbiguousLinks.Select(l =>
                $"{NoteLink(page, site.Find(l.Source), l.Source)} <code>{H(l.Raw)}</code> matches " +
                string.Join(", ", l.Candidates.Select(c => NoteLink(page, site.Find(c), c)))).ToList());
        Section(body, "Notes without a # title", "Every note has a title.",
            (health.Notes?.Untitled ?? []).Select(p => NoteLink(page, site.Find(p), p)).ToList());
        Section(body, "Orphans (no links in or out)", "Every note links or is linked.",
            health.Orphans.Select(p => NoteLink(page, site.Find(p), p)).ToList());

        if (index.NotIndexed.Count > 0)
            Section(body, "Not indexed yet (no page)", "", index.NotIndexed.Select(p => H(p)).ToList());
        if (missing.Count > 0)
            Section(body, "Deleted since the last index", "", missing.Select(p => H(p)).ToList());

        return Page(page, "Health", body.ToString());
    }

    private static void Section(StringBuilder body, string heading, string emptyText, IReadOnlyList<string> itemsHtml)
    {
        body.Append($"<section><h2>{H(heading)} <span class=\"muted\">{itemsHtml.Count}</span></h2>");
        if (itemsHtml.Count == 0)
            body.Append($"<p class=\"muted\">{H(emptyText)}</p>");
        else
            body.Append("<ul class=\"link-list\">").AppendJoin("", itemsHtml.Select(i => $"<li>{i}</li>")).Append("</ul>");
        body.Append("</section>");
    }

    // ---- Shared -----------------------------------------------------------------------

    // Untitled notes are all called "Untitled", so name them by path instead.
    private static string NoteLink(string fromPage, SiteNote? note, string path) =>
        note is null
            ? $"<span class=\"muted\">{H(path)}</span>"
            : $"<a href=\"{H(SitePaths.Href(fromPage, note.PagePath))}\">{H(note.HasTitle ? note.Title : note.Path)}</a>";

    private static string TagChip(string fromPage, string tag) =>
        $"<a class=\"tag\" href=\"{H(SitePaths.Href(fromPage, TagPagePath(LinkResolver.NormalizeName(tag))))}\">{H(tag)}</a>";

    private static string Page(string pagePath, string title, string body)
    {
        string Link(string to) => H(SitePaths.Href(pagePath, to));

        return $"""
            <!doctype html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{H(title)} · Corpus</title>
            <link rel="stylesheet" href="{Link("style.css")}">
            </head>
            <body>
            <header class="site-header">
            <a class="brand" href="{Link("index.html")}">Corpus</a>
            <nav><a href="{Link("index.html")}">Notes</a><a href="{Link($"{SitePaths.TagsDir}/index.html")}">Tags</a><a href="{Link("health.html")}">Health</a></nav>
            </header>
            <main>
            {body}
            </main>
            </body>
            </html>

            """;
    }

    private void Write(string output, string pagePath, string html)
    {
        var fullPath = fileSystem.PathCombine([output, .. pagePath.Split('/')]);
        var folder = Path.GetDirectoryName(fullPath);
        if (folder is not null)
            fileSystem.CreateDirectory(folder);
        // Atomic, so a page being read is never half-written.
        fileSystem.WriteAllTextAtomic(fullPath, html);
    }

    /// <summary>
    /// Deletes every file in the output folder that isn't one of <paramref name="pages"/>
    /// (pages of deleted notes and tags), then any folders left empty. Names are compared
    /// exactly, so a note renamed only in case gets a page with its new name.
    /// </summary>
    private void RemoveStaleFiles(string output, IEnumerable<string> pages)
    {
        var keep = pages.Select(p => fileSystem.PathCombine([output, .. p.Split('/')])).ToHashSet(StringComparer.Ordinal);
        var stale = fileSystem.EnumerateFiles(output, "*", SearchOption.AllDirectories)
            .Where(f => !keep.Contains(f))
            .ToList();

        foreach (var file in stale)
            fileSystem.DeleteFile(file);

        foreach (var file in stale)
        {
            for (var folder = Path.GetDirectoryName(file);
                 folder is not null && folder.Length > output.Length && fileSystem.DirectoryExists(folder) &&
                 !fileSystem.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any();
                 folder = Path.GetDirectoryName(folder))
            {
                fileSystem.DeleteDirectory(folder, recursive: true);
            }
        }
    }

    private static string H(string text) => WebUtility.HtmlEncode(text);

    private static string Count(int n, string noun) =>
        $"{n.ToString("N0", CultureInfo.InvariantCulture)} {noun}{(n == 1 ? "" : "s")}";

    private const string Stylesheet = """
        :root {
          --bg: #fbfaf8; --fg: #1d1d1f; --muted: #6b6b70; --line: #e4e1dc; --card: #ffffff;
          --accent: #2f5fd0; --broken: #c0392b; --warn-bg: #fff4e0; --ok-bg: #e9f6ec;
          color-scheme: light dark;
        }
        @media (prefers-color-scheme: dark) {
          :root {
            --bg: #161618; --fg: #e8e6e3; --muted: #9a9aa0; --line: #2e2e32; --card: #1e1e21;
            --accent: #7ea2ff; --broken: #ff7a6b; --warn-bg: #3a2e15; --ok-bg: #18301f;
          }
        }
        * { box-sizing: border-box; }
        body { margin: 0; background: var(--bg); color: var(--fg);
          font: 16px/1.6 -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Helvetica, Arial, sans-serif; }
        a { color: var(--accent); text-decoration: none; }
        a:hover { text-decoration: underline; }
        .site-header { display: flex; align-items: baseline; gap: 2rem; padding: .9rem 1.5rem;
          border-bottom: 1px solid var(--line); background: var(--card); position: sticky; top: 0; }
        .brand { font-weight: 700; color: var(--fg); letter-spacing: .02em; }
        .site-header nav a { margin-right: 1.25rem; color: var(--muted); }
        main { max-width: 72rem; margin: 0 auto; padding: 1.5rem; }
        h1, h2, h3 { line-height: 1.25; }
        h1, h2, h3, h4, h5, h6, [id] { scroll-margin-top: 4.5rem; } /* clear the sticky header */
        h2 { font-size: 1.05rem; margin: 1.75rem 0 .5rem; }
        .note-meta h2 { font-size: .8rem; text-transform: uppercase; letter-spacing: .06em; color: var(--muted); margin-top: 1.5rem; }
        .note-layout { display: grid; grid-template-columns: minmax(0, 1fr) 17rem; gap: 2.5rem; align-items: start; }
        @media (max-width: 52rem) { .note-layout { grid-template-columns: 1fr; } }
        .note { background: var(--card); border: 1px solid var(--line); border-radius: 10px; padding: .5rem 2rem 1.5rem; }
        .note img { max-width: 100%; }
        .note pre { background: var(--bg); border: 1px solid var(--line); border-radius: 6px; padding: .75rem 1rem; overflow-x: auto; }
        .note code, .link-list code { font-size: .9em; }
        .note table { border-collapse: collapse; }
        .note th, .note td { border: 1px solid var(--line); padding: .3rem .6rem; }
        .note blockquote { margin-left: 0; padding-left: 1rem; border-left: 3px solid var(--line); color: var(--muted); }
        .untitled { color: var(--muted); font-style: italic; }
        .wikilink { border-bottom: 1px dotted var(--accent); }
        .wikilink:hover { text-decoration: none; border-bottom-style: solid; }
        .wikilink.broken, .wikilink.ambiguous { color: var(--broken); border-bottom: 1px dashed var(--broken); cursor: help; }
        .wikilink.missing-heading { border-bottom-style: dashed; }
        .link-list { list-style: none; padding: 0; margin: 0; }
        .link-list li { padding: .2rem 0; }
        ol.link-list { list-style: decimal; padding-left: 1.4rem; }
        .muted { color: var(--muted); font-size: .9em; }
        .summary { color: var(--muted); }
        .tags { display: flex; flex-wrap: wrap; gap: .4rem; }
        .tag { display: inline-block; padding: .1rem .6rem; border: 1px solid var(--line); border-radius: 999px;
          background: var(--card); font-size: .85rem; }
        .tag span { color: var(--muted); margin-left: .2rem; }
        .columns { display: grid; grid-template-columns: repeat(auto-fit, minmax(18rem, 1fr)); gap: 0 2.5rem; }
        .folder { font-size: .95rem; color: var(--muted); margin: 1.25rem 0 .25rem; font-weight: 600; }
        .warn, .ok { padding: .6rem 1rem; border-radius: 8px; }
        .warn { background: var(--warn-bg); }
        .ok { background: var(--ok-bg); }

        """;
}
