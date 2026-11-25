---
name: health
description: Checks the health of the user's Corpus notes - broken and ambiguous [[links]], orphan notes with no links in or out, and whether the search index is out of date - and suggests fixes. Use when the user asks to check, tidy, audit, or clean up their notes or links, or asks why a link or search result is wrong.
allowed-tools: mcp__corpus__corpus_info mcp__corpus__search mcp__corpus__read_note mcp__corpus__links mcp__corpus__backlinks mcp__corpus__related_notes
---

# Check corpus health

Report on the state of the user's Corpus using the `corpus` MCP server's tools, and suggest fixes. This is a report: don't edit notes unless the user then asks for specific fixes.

## Gather

Call `corpus_info`. It returns counts plus the lists themselves (capped at `listLimit`; the counts are exact):

- `index`: whether the index matches the notes on disk. If `upToDate` is false, the rest of the report may be stale, so say that first.
- `linkProblems`: broken links (no matching note) and ambiguous links (several matching notes, with `candidates`).
- `orphans`: notes with no resolved links in or out.

## Work out fixes

- **Broken link:** `search` for the target's words. If a note clearly matches (a renamed file, a typo, a different word form), suggest the corrected link. If nothing matches, it may be a note the user meant to write; say so.
- **Ambiguous link:** suggest the folder-qualified form of the most likely candidate, e.g. `[[work/index]]`, judged from the linking note's content (`read_note` it if needed).
- **Orphan:** `related_notes` and a `search` on its main topic to suggest one or two notes it should link to or be linked from. Some notes are fine on their own (a scratch list, a log); don't push links onto those.

Investigate up to about 10 items of each kind. If there are more, report the counts and offer to continue.

## Report

Start with a short summary line, e.g. "48 notes, 120 links: 3 broken, 1 ambiguous, 5 orphans. Index is up to date." Then, grouped by kind, each item with its note path, the problem, and the suggested fix. Put fixes you're confident about first.

End with the next step: run `corpus index` if the index is stale, and offer to apply the confident fixes (only to the notes listed, only the link text) or to run the `suggest-links` skill on a specific orphan.
