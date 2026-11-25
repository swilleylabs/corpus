---
name: capture
description: Saves something from the current conversation as a new markdown note in the user's Corpus, linked to the existing notes it relates to. Use only when the user asks to save, capture, record, or write down something as a note, e.g. "save this as a note", "capture what we figured out", "add this decision to my notes".
argument-hint: "[what to capture]"
allowed-tools: mcp__corpus__search mcp__corpus__read_note mcp__corpus__list_notes mcp__corpus__corpus_info
---

# Capture a new note

Write one new note in the user's Corpus from this conversation. What to capture: $ARGUMENTS (if empty, use what the user just asked to save, and ask if that's unclear).

This creates exactly one new file. Never modify, rename, or delete existing notes here; if an existing note should change, suggest it instead.

## Gather

1. `corpus_info` for the corpus folder (`root`). If the tool isn't available, ask the user where their notes live rather than guessing.
2. `search` for the topic, so you don't duplicate a note that already exists. If a close match exists, show it and ask whether to add a new note anyway or have the user extend the existing one.
3. `search` for the main concepts in the content and `read_note` the strongest matches, to find real notes to link to. Only link to notes you've confirmed exist; a guessed link is a broken link.
4. `list_notes` to see how notes are organized (folders, filename style) and follow that convention.

## Write the note

- **Location:** under `root`, in the folder where similar notes live; the corpus root if there's no clear home.
- **Filename:** follow the corpus's existing style. If there's no clear style, use the title in kebab-case, e.g. `retry-policy.md`. Never overwrite an existing file; pick a more specific name instead.
- **Content:** a `# Title` heading first, since Corpus takes the title from it. Then a self-contained note: someone reading it months from now, without this conversation, should understand it. Lead with the conclusion or decision, then the reasoning, then details. Keep it to what was actually established in the conversation; don't pad it.
- **Links:** use `[[filename-without-extension]]` for the confirmed notes, placed where the concept comes up in the text, not as a list at the end.
- **Front matter:** leave it out unless the user gave tags or aliases. `corpus index` adds the rest. If needed:

  ```markdown
  ---
  tags: [architecture, messaging]
  ---
  # Retry policy
  ```

Show the user the path and the full note before writing it, and write it once they confirm (or right away if they already said exactly what to save and where).

## After writing

Tell the user the path, the notes it links to, and to run `corpus index` so the new note shows up in search and backlinks.
