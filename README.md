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

* Fast, ranked search over your notes
* Link-aware relevance (what’s central vs incidental)
* Backlinks and dependency insight
* Deterministic, rebuildable indexes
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
  Your notes never leave your machine.

* **Files over databases**
  Markdown files are the source of truth. All derived data can be rebuilt.

* **CLI-first, GUI-supported**
  The CLI defines behavior. The GUI exists for orientation and insight, not editing.

* **Deterministic behavior**
  The same corpus and query produce the same results.

* **Opinionated defaults**
  Fewer knobs. Fewer surprises.

---

## Basic Workflow

1. Write notes in your editor (VS Code, Neovim, etc.)
2. Use simple wiki-style links: `[[event-sourcing]]`
3. Index the corpus
4. Search and navigate by relevance
5. Open the right file directly in your editor

Corpus never replaces your writing tools.
It augments them.

---

## Example

```bash
corpus init ~/knowledge
cd ~/knowledge

corpus new concept event-sourcing
corpus new adr "use event hub"

corpus index

corpus search "event sourcing"
corpus open 1
```

Search results are ranked using:

* Text relevance
* Link authority (backlinks)
* Note type
* Recency
* Local usage signals (optional)

To see how each result's score was calculated, add `--explain`:

```bash
corpus search "projections" --explain
# [1] Read Models  (0.14 · 5 backlinks)
#     text 0.09 × links 1.54 (5 backlinks) = 0.14
```

The goal is simple:

> *Find the note you meant.*

---

## Links and Structure

Corpus supports wiki-style links:

```md
See [[event-sourcing]] for background.
Related: [[orleans-streams#ordering]]
```

Links are resolved deterministically using:

* Stable note IDs
* Aliases
* Filenames
* Titles

Internally, all links are stored as a graph, enabling:

* Backlinks
* Canonical notes
* Orphan detection
* Better search ranking

Broken and ambiguous links are reported explicitly.

---

## The GUI

Corpus includes an optional, **read-only GUI**.

The GUI is used to:

* Browse the corpus
* Inspect backlinks and dependencies
* Understand why notes rank the way they do
* Identify broken or missing links
* See the overall shape of your knowledge

The GUI does **not** edit notes.

Editing belongs in your editor.

---

## Using Corpus with Claude Code

`corpus mcp` runs a local, read-only [MCP](https://modelcontextprotocol.io) server, so Claude Code and Claude Desktop can search and read your notes. Corpus itself calls no model and makes no network calls.

The [Corpus plugin for Claude Code](plugins/corpus/README.md) adds skills on top of it:

* `/corpus:ask` answers questions from your notes, citing them
* `/corpus:suggest-links` finds `[[links]]` a note is missing
* `/corpus:capture` saves part of a conversation as a new, linked note
* `/corpus:health` reports broken links, orphan notes, and a stale index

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

## Installation

> ⚠️ Corpus is currently under active development.

Installation instructions will be added once the CLI stabilizes.

---

## Roadmap (High-Level)

* Core CLI (`init`, `new`, `index`, `search`, `open`)
* Fast incremental indexing
* Deterministic ranking with explainability
* Health checks (`doctor`, `stats`)
* Optional GUI
* Paid engine with enhanced relevance, performance, and guarantees

---

## Paid vs Free

Corpus is built using an **open-core** model.

* The file format and core concepts are open
* A basic engine is available for free
* A paid engine provides:

    * Better ranking and relevance
    * Faster incremental indexing
    * Migration and compatibility guarantees
    * Long-term maintenance

Your notes remain yours in all cases.

---

## Philosophy

Corpus is built on a simple idea:

> **Notes are inert.
> Knowledge emerges only when indexed, linked, and queried.**

---

## License

TBD

---

### Final note (important)

Corpus is intentionally opinionated.

If you want infinite customization, this may frustrate you.
If you want something that still works years later, it may not.

That tradeoff is deliberate.
