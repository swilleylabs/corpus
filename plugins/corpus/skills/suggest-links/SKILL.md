---
name: suggest-links
description: Suggests [[wiki links]] a Corpus note is missing, by finding related notes it doesn't link to yet, and adds the ones the user approves. Use when the user asks what a note should link to, wants to connect a note to the rest of their notes, or asks to find related notes for a note.
argument-hint: "[note]"
allowed-tools: mcp__corpus__search mcp__corpus__read_note mcp__corpus__links mcp__corpus__backlinks mcp__corpus__related_notes mcp__corpus__corpus_info
---

# Suggest links for a note

Find notes that the given note should link to but doesn't, using the `corpus` MCP server's tools. The note: $ARGUMENTS

If no note was named, ask which one. Notes can be named by path, filename, title, or alias. If the name matches several notes, show the candidates and ask.

## Find candidates

1. `read_note` the note and `links` to see what it already links to, including broken and ambiguous links.
2. `related_notes` for notes with similar wording.
3. Pick the note's 3-5 main concepts and `search` each one. Concepts the note mentions but doesn't explain are the best link targets.
4. `read_note` each promising candidate. Only suggest a link when the target genuinely helps a reader of this note: it defines a term used here, records a decision this note depends on, or covers the same topic from another angle. Shared vocabulary alone isn't enough.

Skip notes already linked, the note itself, and anything you'd have to stretch to justify.

## Present suggestions

For each suggestion (best first, usually 3-7), give:

- the link to add, written the way the note would use it, e.g. `[[event-sourcing]]`, using the target's filename without `.md`; when a filename matches more than one note, use its folder path, e.g. `[[work/index]]`
- where it fits: the sentence or section in this note it belongs in
- one line on why, citing what the target note covers

Also point out existing broken or ambiguous links in the note and the likely fix.

## Apply only what the user approves

Don't edit anything until the user picks which suggestions to apply. Then edit only this note: insert each link at the spot you proposed, in the note's existing style, without rewording surrounding text or touching front matter. After editing, tell the user to run `corpus index` so links, backlinks, and search pick up the change.
