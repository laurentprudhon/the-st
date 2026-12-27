# #569 — the book standalone: the closing state

> **Executed and landed 2026-12-27** in `the-st-software`: PR #27 merged as `d8bcdbf` (base
> `6e76ec6`), slices `b949ddc` (the guide's 17 markdown files and `guide/banned-tokens.txt`) and
> `ee79fce` (the two README line counts). Record:
> `docs/handoffs/the-st-569-after-book-standalone.md`. Ticket **#569** (map #549) closed on that
> merge; the brief below is rewritten as the closing state for the tickets that rebase on the
> standalone book.

## The tree now (the-st-software `d8bcdbf`)

| what | reading |
|---|---|
| the guide | 17 markdown files, **2 556** lines (`revivals/rick-dangerous/guide/`) |
| the meta census grep (§1's patterns) | **0** lines (17 before: 16 real + 1 false positive) |
| the gate's input | `guide/banned-tokens.txt` — 22 POSIX-ERE patterns, `#` comments; `guide check` (#565) reads it when present |
| `check-citations`, four projects (`body`, `unpacked`, `rickdat`, `rickprg`) + store + keys ledger | **0 unresolved**, 17 files, 219 address tokens, 332 mentions, `clean: true` |
| the HTML edition | **unchanged** — 2 602 212 B, sha256 `63d6e250…`, 16 `.md` hrefs, stale against the markdown and carrying 34 banned-token hits (the builder is #565) |
| `the-st` sources | unchanged |

The book is a standalone artefact: no `the-st`, ticket number, sitting, campaign, owner,
workspace path, scratch tool or dated line; the two known images of the game replace the
"campaign's starting point"; the tracker decode and the 29 rendered clips are stated as fact in
chapters 13 and 15 (the SNDH wrapper itself is still not played as a file).

## Residue that is not #569's

| piece | owner | state |
|---|---|---|
| the builder, `guide build` / `guide check`, and the HTML rebuild that drops the 16 `.md` hrefs | **#565** | open, brief on `main`; worktrees for a sibling session exist |
| level scene data (screens, exits, spawns, collision masks, animation lists) | **#563** | open, brief on `main`; worktrees exist |
| audio players at each mention, chapter 13 | **#562** | open, blocked by #565 |
| external art and a credits appendix (the README names no credits section until it lands) | **#570** | open |
| stitched maps, interactive maps, overlays, animations | #564, #566, #567, #568 | open, blocked by #563 / #565 / #574 |
| chapter rewrites | #572–#575 | open, no brief yet; they can now rebase on the standalone text |

## Next ticket

**#565** — the builder (brief `the-st-565-guide-builder.md`), or **#563** (brief
`the-st-563-level-scenes.md`) if a sibling is already in #565's worktrees; #572–#575 need briefs
written before they can be taken.
