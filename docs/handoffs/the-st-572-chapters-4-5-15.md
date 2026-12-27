# #572 — chapters 4–5 and 15: the machine, the memory map and the boot chain

> **Executed and closed 2026-12-27** — PR #30 merged as `0e3ca5b`, host `7aecd6e9d21c`. The record
> is **`the-st-572-after-chapters-4-5-15.md`** (the witnesses, the four figures read back, the
> traps, the bar). This file is kept as the closing state of the door: what the tree hands you,
> and what is still open beside the ticket.
>
> The numbers below were re-taken on `the-st` `origin/main` `9a5eb94e` with the guide at
> `the-st-software` `f539092` (`#572`'s own landing is `0e3ca5b`; `#573`, `#574` and `#575` landed
> either side of it).

## Next ticket

All four chapter tickets are now on `main` (**#572** chapters 4–5 and 15, **#573** 6–7,
**#574** 8–9, **#575** 10–12), so the book has its 16 figures and what is left of the map (#549)
is the integration layer. Four tickets are takeable the moment a sitting picks one, and none of
them has a brief on `main` yet — the sitting that takes one writes its brief first:

| ticket | handle | why it is takeable now |
|---|---|---|
| #562 — the book's sound, a player at every mention, chapter 13 rewritten | B2 | #561 (the 29 clips), #565 (the builder), #569 (standalone), #574 and #575 are all on `main` |
| #566 — interactive maps in the book | C4 | #564 (stitched maps), #565, #569, #574 on `main` |
| #568 — animations as GIFs for every animation the book names | C6 | #563, #565, #569, #573, #574, #575 on `main` |
| #570 — external illustrations with credits | D2 | #569, #572, #573, #574, #575 on `main` |

`#576` (the C excerpts in the v2 notation) still waits on **#562** and on the N-passes; `#567`
still waits on **#566**; `#577` (the closing sweep) waits on all of them. `#562` comes first in
the map's own handle order.

## 1. What the tree hands you (re-taken on `9a5eb94e` / `f539092`)

| fact | value |
|---|---|
| the guide | `revivals/rick-dangerous/guide/`: 17 markdown files, **3 437 lines**, 16 declared figures, `img/` 65 files, `audio/` 35 |
| the built page | `rick-dangerous-guide.html`: 2 810 386 B, sha256 `a44e8d8f…`; equals a fresh `analysis-cli guide build` of the guide directory |
| `guide check` | clean: 0 failures, 128 hrefs all in-page or the one SNDH download, 0 external, 145 ids, 61 srcs, 62 data URIs, 22 banned rules, 0 tokens, **16 svgs** |
| `check-citations` (four projects, store, ledger) | 17 files, 275 address tokens, 0 pairs, **449** mentions, **0 unresolved**, `gaps: []` |
| banned-token grep over `guide/*.md` | 0 |
| `the-st` sources (`git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum`) | `d0bb9834…` (the campaign's own rule: nothing in it touches `src/TheST.Machine`) |
| the figure kit | `src/TheST.Emulator/Analysis/Guide/Figures/`, called from `GuideMarkdown.Render`; fence vocabulary in `src/TheST.Emulator/Analysis/Guide/README.md` § "Figures" |

What the four chapter tickets put in the guide, by chapter: **4** — 4·1 the machine (block map),
4·2 the game in memory, 4·3 the boot chain; **5** — 5·1 the body image's layout; **6/7** — 6·1
the screen flow, 7·1 a pixel and a colour, 7·2 map → tile → screen, 7·3 the frame, flip and fade;
**8/9** — 8·1 the records of a level, 8·2 the exit test, 8·3 the collision test, 9·1 the entity
record, 9·2 one frame and a motion script; **10–12** — 10·1 the player's states, 11·1 the bonus
countdown, 12·1 the input path.

Two facts about addresses the next sitting will need: the body image is 226 120 B from `0x00CB04`
and **ends at `$043E4C`** (not at the workspace's `0x063800` — the bytes between are one `hole`
band in 5·1), and an address outside the image must be written `$…` or `check-citations` reads it
as a gap.

## 2. Residue (not this ticket's)

- **The four takeable integration tickets above** (#562, #566, #568, #570) — each writes its own
  brief; the figure and audio hooks are in the builder's README (§ Directives, § Figures).
- **#567, #576, #577** — blocked as the table above says.
- **The README line counts move with every chapter landing** (`2 556` → `2 927` → `3 163` →
  `3 437` across #572–#575): each landing re-takes them, and the closing sweep #577 owns a last
  pass so the three READMEs agree with the guide's own file and line counts.
- **Chapter 15 carries no row for the one gap the map admits** — the 129 460 bytes between the
  body image's end and the workspace. It is named in chapter 5's caption; chapter 15's two lists
  grade claims and behaviour, not the map's extent. If a later sitting finds what lives there, it
  belongs in chapter 5's table, not in chapter 15.
- **The hardware table of chapter 5** was kept as a table (the brief's session call): 4·1 draws
  the shape of the space, the table keeps the register-level detail. Folding it into 4·1's
  details or making it a fifth plate is still open to a later sitting if a reader asks for it.
