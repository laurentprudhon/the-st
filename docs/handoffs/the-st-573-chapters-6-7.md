# #573 — chapters 6–7: closing state (executed and landed)

> **Executed and closed 2026-12-27** on `the-st` `origin/main` `9a5eb94e` (the brief had been
> written on `13fda083`; #565 the guide builder and #571 the figure kit landed in between, so
> §0's precondition passed; #575 landed mid-sitting and the branch was rebased on it). The
> guide work is `the-st-software` `542bb0a` (branch `573-chapters-6-7`), PR **#29** merged as
> `772ebce` (`Merge #573: Chapters 6–7: the boot flow and the screen, with four figures`), plus
> `7b2e496` (PR **#32**) merged as `cfc5b00` (`Merge #573: the flip_screen excerpt restored to
> the code's bchg.b`) — the merged `main` is `cfc5b00`. Ticket **#573** (map #549, handle D5)
> is done; the record is `the-st-573-after-chapters-6-7.md`.
>
> **#573 is over.** Chapter 6 is one state machine from the first instruction to the high-score
> table; chapter 7 opens with the bitplane picture and states the flip/wait rhythm the code and
> a measured run both show. Four figures are declared as the kit's fences and rendered:
> 6·1 the screen flow, 7·1 a pixel, a plane, a colour, 7·2 the map byte's pipeline, 7·3 a frame,
> a flip, a fade. The other chapter tickets — **#572** (4–5, 15) and **#574** (8–9) — are still
> open with their briefs on `main`; **#576** (v2 excerpts) and **#577** (closing sweep) follow.

## Next ticket

Not a new brief from this sitting: **#572** and **#574** are already filed with briefs on
`main` (`the-st-572-chapters-4-5-15.md`, `the-st-574-chapters-8-9.md`). What this sitting
settles for them:

- **The figure kit's tight spots** (both proven on 6·1 and 7·3): a label on a wire between two
  same-row adjacent blocks has ~60 px (≈ 8 characters) — longer labels must sit on a vertical
  corridor or a row gap. Same-column edges spanning more than one row and adjacent-column edges
  spanning more than one row route along a corridor whose label lands on a middle row's block;
  multi-column edges (|Δcol| ≥ 2) and diagonals (|Δcol| = |Δrow| = 1) fit any label. A label
  over 17 characters wraps to two lines and cannot share a 56 px row gap with a second label:
  keep two opposite wires' labels one line each. A ~2 000-trial search over the grid cells with
  that rule as the cost found a legal 14-state layout in seconds.
- **A measured timing claim is worth taking**: `analysis-cli keys` with the S4 schedule and a
  `--peek`/`--peek-diff` over a per-pass variable gave chapter 7 its two-frame pass in one run
  (record § "the measured claim"); the instrument and the numbers live in the record, the
  chapter carries the book's own measured sentence.
- **Read every excerpt back against the parent** by extracting the ```c blocks and diffing;
  the only diff may be the comment word the brief names (this sitting slipped a `.b` in a
  provenance comment and needed PR #32).
- **#574's residue from this sitting**: `08-the-levels.md` line 90 ("within 2 of his") and
  line 18 ("the length of the text") still contradict the code and the declaration
  (`check_level_exit` accepts `0 ≤ player row − exit row ≤ 2`; `LevelDef +0x0E` is
  `banner_first`, the six-glyph briefing banner). The declaration comment on `struct Exit`
  `+0x02` ("within 2 of it") is worth one word at the same time.

## 1. What the tree hands you (re-taken on `cfc5b00`)

| chapter | lines | figures | ```c blocks | *(measured)* | state |
|---|---|---|---|---|---|
| `06-boot-and-screens.md` | 366 | 1 (6·1, `blocks`/`edges`/`layout` flow, 14 states, 22 edges) | 2 | 1 (kept) | rewritten as one state machine; every forward use introduced at first use; the exit row test and the `banner_first` comment corrected; the flip/wait pace points to chapter 7 |
| `07-graphics.md` | 323 | 3 (7·1 `bits`, 7·2 7-block map, 7·3 `grid`/`signals` 160 ms / 5 lanes) | 3 | 1 (new: the two-frame pass) | bitplane picture first; macro tile before the map; the flip/wait rhythm corrected to two vertical blanks and measured |

- The guide: 17 markdown files, 2 984 lines; `guide build` **2 700 407 bytes**, sha256
  `113d9c4fb6e4dab4f02a5efbcada8a807e209da6ac90fd94b87edf57f3cd1a15`, 7 figures, clean;
  `guide check` clean (0 failures, 127 hrefs all in-page or the one SNDH download, 126 anchors,
  132 ids, 61 srcs, 62 data URIs, 2 palettes of 32 chips, 7 svgs, 0 banned tokens over 22
  rules); `check-citations` (four projects, store, ledger) 17 / 219 / 0 / 403 / **0
  unresolved**; banned-token grep 0; chapter 7's three excerpts byte-identical to `97c41c6`,
  chapter 6's two differ only in the `banner_first` comment word.
- The two READMEs quote 2 984 lines; `revivals/rick-dangerous/README.md` quotes the rebuilt
  page's size/sha (`2 700 407 bytes`, `113d9c4f…`), the checker's 403 mentions and 7 figures.
- `the-st` sources unchanged (`d0bb9834…`); the kit and `banned-tokens.txt` untouched; `img/`
  65, `audio/` 35, `levels.json` sha256 `6e65d07a…7047`.

## 2. Residue (not #573's)

- **#572** (chapters 4–5, 15) and **#574** (chapters 8–9, including the two sentences above).
- **#570** external art, **#562** the book's sound players, **#566–#568** the interactive map,
  overlays and GIFs, **#576** the v2 excerpts, **#577** the closing sweep — later map #549
  tickets, each with its own scope.
- The S4 start schedule omits nothing for this run; `keys --floppy` on the owner's disk was
  the instrument (not committed; the record names the schedule and the numbers).
