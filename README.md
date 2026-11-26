# Corpus

**Corpus** is a local-first knowledge system that treats your markdown files as a **corpus**, not a wiki or note-taking app.

You write notes in your editor.
Corpus derives intelligence from them.

No cloud.
No lock-in.
No new text editor.

---

## What Corpus Is

Corpus is a tool for people who already write things down, but struggle to **find what matters later**.

It provides:

* Fast, ranked search over your notes, forgiving of word forms and typos
* Link-aware relevance (what’s central vs incidental)
* Links, backlinks, and related notes
* Your notes as web pages to browse, generated from the same files
* Deterministic, rebuildable indexes
* A read-only [MCP](https://modelcontextprotocol.io) server, so AI clients like Claude Code can search and read your notes
* A clear separation between *writing* and *understanding*

Corpus assumes:

* Files are the source of truth
* Intelligence is derived, not stored
* You may delete all indexes and rebuild everything at any time

---

## What Corpus Is Not

Corpus is **not**:

* A note-taking app
* A replacement for your editor
* A second-brain or productivity system
* A collaborative wiki
* A plugin platform

If you want an all-in-one editor with live graph views, themes, and plugins, tools like Obsidian already do that well.

Corpus is for people who want something **simpler, stricter, and more durable**.

---

## Core Principles

* **Local-first**
  Corpus never sends your notes anywhere. It calls no AI model and makes no network calls. If you connect an AI client through `corpus mcp`, only that client reads your notes, and only the notes it asks for.

* **Files over databases**
  Markdown files are the source of truth. All derived data can be rebuilt.

* **CLI-first**
  The CLI defines behavior. Everything else (the MCP server, the HTML pages) is built on the same core.

* **Deterministic behavior**
  The same corpus and query produce the same results.

* **Opinionated defaults**
  Fewer knobs. Fewer surprises.

---

## Basic Workflow

1. Write notes in your editor (VS Code, Neovim, etc.)
2. Use simple wiki-style links: `[[event-sourcing]]`
3. Index the corpus
4. Search and navigate by relevance and links
5. Open the right file directly in your editor

Corpus never replaces your writing tools.
It augments them.

---

## Getting Started

> ⚠️ Corpus is under active development.

Corpus installs as a [.NET tool](https://learn.microsoft.com/dotnet/core/tools/global-tools) that adds the `corpus` command. You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

**From source:**

```bash
git clone https://github.com/swilleylabs/corpus.git
cd corpus
scripts/install.sh
```

On Windows, run `pwsh scripts/install.ps1`. Run the script again to upgrade.

**From NuGet**, once a release has been published there:

```bash
dotnet tool install --global SwilleyLabs.Corpus
```

Upgrade with `dotnet tool update --global SwilleyLabs.Corpus` and remove with `dotnet tool uninstall --global SwilleyLabs.Corpus`.

Check it worked:

```bash
corpus --version
```

If `corpus` isn't found, add `~/.dotnet/tools` to your `PATH`. If it says *You must install .NET to run this application* and you installed .NET with Homebrew, add `export DOTNET_ROOT="$(brew --prefix dotnet)/libexec"` to your shell profile. The install script checks both and tells you what to add.

### Example

```bash
cd ~/knowledge
corpus init

corpus new "Event Sourcing"
corpus new "Use Event Hub"

corpus index

corpus search "event sourcing"
corpus open 1

corpus backlinks event-sourcing
corpus related event-sourcing
```

`corpus init` sets up the current folder. `corpus help` lists every command. `corpus open` opens a result in the editor named by `default_editor` in `.corpus/config.toml` (`code` by default).

---

## Commands

| Command | What it does |
|---|---|
| `corpus init` | Make the current folder a corpus (creates `.corpus/`) |
| `corpus new ["Title"]` | Create a note in the current folder, named after its title, and add it to search. Links and backlinks update on the next `corpus index` |
| `corpus index [--force]` | Index new and changed notes, remove deleted ones, and rebuild the link graph. `--force` rebuilds everything |
| `corpus search "query" [--explain]` | Top 5 matches. `--explain` shows how each score was calculated |
| `corpus open <n>` | Open result `n` from the last list in your editor |
| `corpus links <note \| n>` | A note's outgoing links, with broken and ambiguous ones flagged |
| `corpus backlinks <note \| n>` | Notes that link to a note |
| `corpus related <note \| n>` | Notes whose wording is most similar to a note |
| `corpus watch [--limit <n>]` | Keep the index and link graph up to date as notes change. Never modifies notes |
| `corpus doctor` | Check for problems (stale index, broken or ambiguous links, untitled notes, editor setup) and say how to fix each. Exits 1 if it finds any |
| `corpus stats` | Overview: notes, words, tags, links, orphans, most-linked notes, and index status |
| `corpus site [--open]` | Render your notes as web pages in `.corpus/site/` to browse. `--open` opens them in your browser |
| `corpus mcp [--root <folder>]` | Run the read-only MCP server over stdio |

`<note>` can be a path, filename, title, or alias, matched the same way as `[[links]]`. A number picks from the last list printed by `search`, `links`, `backlinks`, or `related`, so `corpus open <n>` works after any of them.

---

## Notes and Links

A note is any `.md` file under the corpus folder, except in `.corpus/` and `.git/`. Its title is its first `# Heading`.

### Front matter

The first time `corpus index` sees a note without front matter, it adds some:

```yaml
---
permanentId: 9da88e3e-b056-4061-a2cf-bf77976b92be
type: default
tags: []
pinned: false
createdAt: 2026-11-25T15:36:14-06:00
extra: {}
---
```

Apart from creating notes with `corpus new`, this is the only time Corpus writes to your notes. `corpus watch` never does this, so it can't change a file while you're editing it; it indexes the note as it is, and the next `corpus index` adds the front matter. You can also add:

* `tags: [architecture, Event Sourcing]` to make notes findable by tag
* `aliases: [ES]` to give a note other names that links and commands can use

### Links

Corpus supports wiki-style links:

```md
See [[event-sourcing]] for background.
Related: [[orleans-streams#ordering]]
Short label: [[event-sourcing|ES]]
```

Links inside code blocks and inline code are ignored.

Links are resolved deterministically. The first rule with a match wins:

1. Stable note ID (`permanentId`)
2. Alias
3. Path (`[[work/index]]`) or filename (`[[event-sourcing]]` matches `Event Sourcing.md`)
4. Title

Names match loosely: case, spaces, dashes, and underscores don't matter. If more than one note matches under the winning rule, the link is **ambiguous**: Corpus lists every candidate and never picks one for you. If nothing matches, the link is **broken**. `corpus index` reports both.

The link graph is rebuilt from every note on each `corpus index`, so adding a note can fix a broken link in a note that didn't change.

---

## Search and Ranking

Search is keyword-based and runs entirely on your machine:

* **Word forms:** `events` finds notes that say `event`, and `replaying` finds `replay`. Notes with your exact words still rank higher.
* **Titles, headings, and tags count extra.** Section headings (`##` and below) and tags are searchable on their own.
* **Typos:** when nothing matches, Corpus shows close spellings instead (`orleens` finds Orleans) and says so.
* **Query syntax:** quoted phrases, `AND` / `OR`, and field prefixes `Title:`, `Headings:`, `Tags:`, and `Body:` (capitalized, e.g. `Title:orleans`).

Results are ranked by:

* **Text relevance**
* **Link authority:** notes that many other notes link to rank a little higher among similar matches

```
score = text score × (1 + 0.3 × ln(1 + backlinks))
```

Backlinks count distinct linking notes and only reorder notes that already match, so a strong text match still wins. To see how each score was calculated, add `--explain`:

```bash
corpus search "projections" --explain
# [1] Read Models  (0.14 · 5 backlinks)
#     text 0.09 × links 1.54 (5 backlinks) = 0.14
```

`corpus related <note>` finds notes that share a note's distinctive words, whether or not they link to it.

The goal is simple:

> *Find the note you meant.*

---

## Browsing Your Notes

`corpus site` turns your notes into a set of web pages for reading in a browser:

```bash
corpus site --open
```

* **A page per note**, with `[[links]]` that work (including `[[note#heading]]`), plus the notes that link to it, related notes, and its tags
* **An index page** with every note by folder, your tags, the most-linked notes, and what changed recently
* **Tag pages** and a **health page** listing broken and ambiguous links, untitled notes, and orphans

Broken and ambiguous links are marked in red; hover one to see why. Images and other files your notes link to load from where they are.

The pages are plain HTML files in `.corpus/site/`, opened straight from disk with no server, in light or dark mode to match your system. They're for your own reading, so notes render as written, raw HTML included. `corpus site` only reads your notes and the index; run it again after `corpus index` to refresh the pages.

---

## Using Corpus with Claude Code

`corpus mcp` runs a local, read-only MCP server, so Claude Code and Claude Desktop can search and read your notes:

```bash
claude mcp add --scope user corpus -- corpus mcp --root ~/knowledge
```

MCP clients don't always load your shell profile. If the server doesn't start, use the full path to the command, and with Homebrew .NET pass `DOTNET_ROOT` too:

```bash
claude mcp add --scope user --env DOTNET_ROOT="$(brew --prefix dotnet)/libexec" corpus -- ~/.dotnet/tools/corpus mcp --root ~/knowledge
```

Its tools never write anything: `search`, `read_note`, `links`, `backlinks`, `related_notes`, `list_notes`, and `corpus_info` (link health and whether the index is out of date). They read the existing index, so keep it current: run `corpus watch` alongside the server, or `corpus index` after editing.

The [Corpus plugin for Claude Code](plugins/corpus/README.md) adds skills on top of it:

* `/corpus:ask` answers questions from your notes, citing them
* `/corpus:suggest-links` finds `[[links]]` a note is missing
* `/corpus:capture` saves part of a conversation as a new, linked note
* `/corpus:health` reports broken links, orphan notes, and a stale index

---

## What Corpus Stores

Everything Corpus derives lives in `.corpus/` and can be deleted and rebuilt with `corpus index --force`:

| Path | Contents |
|---|---|
| `.corpus/config.toml` | Settings (`default_editor`). Safe to edit |
| `.corpus/index/` | The search index, `graph.json` (the link graph), and `format.txt` (index version) |
| `.corpus/cache/` | The last result list, for `corpus open <n>` |

When a new version of Corpus changes the index format, `corpus index` rebuilds it automatically.

---

## Why Corpus Exists

Most note tools optimize for **writing**.

Corpus optimizes for:

* Recall after weeks or months
* Re-entering a problem you already solved
* Understanding what’s central vs peripheral
* Reducing knowledge loss over time

It treats personal knowledge as **infrastructure**, not content.

---

## Roadmap (High-Level)

Done:

* Core CLI (`init`, `new`, `index`, `search`, `open`)
* Fast incremental indexing
* Deleted and renamed notes drop out of search on the next index
* `corpus watch` re-indexes as you edit
* Health checks and an overview in the CLI (`doctor`, `stats`)
* Installable as a .NET tool (`corpus` command)
* Browse your notes as web pages (`corpus site`)
* Link graph with backlinks, broken and ambiguous link reporting
* Search that handles word forms and typos
* Deterministic ranking with explainability
* Related notes
* Read-only MCP server and Claude Code plugin

Next:

* Note type and recency in ranking
* Refresh the web pages while `corpus watch` runs
* Remove the unused GUI projects (`Corpus.MAUI`, `Corpus.WebUI`), now that `corpus site` covers browsing

---

## Development

```bash
dotnet build src/Corpus.Cli
dotnet test tests/Corpus.Core.Tests
dotnet test tests/Corpus.Cli.Tests
dotnet test tests/Corpus.Engine.Lucene.Tests
dotnet test tests/Corpus.Mcp.Tests
```

Build and test these projects rather than the whole solution: the solution also contains GUI projects that need the .NET MAUI workloads.

To use the Corpus libraries from your own code, see [`examples/FileBasedApp`](examples/FileBasedApp/README.md): a single C# file that searches a corpus and follows its links.

**Releasing:** publishing a GitHub release runs the tests, then publishes the libraries and the `corpus` tool to NuGet at the release tag's version, and attaches the tool package to the release. Tags look like `v1.1.0`. NuGet already has 1.0.0, so use a higher version.

---

## Philosophy

Corpus is built on a simple idea:

> **Notes are inert.
> Knowledge emerges only when indexed, linked, and queried.**

---

## License

Corpus is released under the [MIT License](LICENSE).

---

### Final note (important)

Corpus is intentionally opinionated.

If you want infinite customization, this may frustrate you.
If you want something that still works years later, it may not.

That tradeoff is deliberate.
