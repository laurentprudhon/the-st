# #575 — chapters 10–12: closing state (executed and landed)

> **Executed and closed 2026-12-27** on `the-st` `origin/main` `5a800f0f` (the brief had been
> written on `13fda083`; #565 and #571 landed in between, so §0's precondition passed). The
> guide work is `the-st-software` `b767aec` (branch `575-chapters-10-12`), PR **#28**, merged as
> `97c41c6` (`Merge #575: Chapters 10–12: the player, the score and the input, with figures`).
> Ticket **#575** (map #549, handle D7) is done; the record is
> `the-st-575-after-chapters-10-12.md`. The numbers below were re-taken on `5a800f0f` and the
> merged tree (`97c41c6` = `b767aec`'s tree; `the-st-software` `main`).
>
> **#575 is over.** Chapters 10, 11 and 12 have their progression rewrite and their three
> figures: 10·1 `player_update_handler`'s state machine, 11·1 the bonus countdown's timing
> graph, 12·1 the input path. The three other chapter tickets — **#572** (4–5, 15), **#573**
> (6–7), **#574** (8–9) — are still open with their briefs on `main`; the figure kit is now
> proven on a flow/state diagram, a timing graph and a block flow.

## Next ticket

Not a new brief from this sitting: **#572, #573 and #574** are already filed with briefs on
`main` (`the-st-572-chapters-4-5-15.md`, `the-st-573-chapters-6-7.md`,
`the-st-574-chapters-8-9.md`). What 10·1, 11·1 and 12·1 now answer for them: the kit's
`blocks` + `edges` + `layout` with `kind = flow` draws a cyclic machine (nine states, fifteen
edges in a 4 × 3 grid, back-edges through the corridors), `grid` + `signals` draws a frame
timeline at `step` resolution with `pitch`/`count` strobes, and each figure is read back from
its inline SVG. One trap for them: a label on an edge between two adjacent blocks has about
60 px of width (≈ 8 characters) — a longer label must sit on a horizontal corridor segment or
the build fails `figure-geometry`. After the chapters: **#576** (the v2 excerpts) and **#577**
(the closing sweep); #570, #562 and #566–#568 are the other open map tickets.

## 1. What the tree hands you (re-taken on `97c41c6`)

| chapter | lines | figures | ```c blocks | *(measured)* | state |
|---|---|---|---|---|---|
| `10-the-player.md` | 263 | 1 (10·1, `blocks`/`edges`/`layout` flow, 9 states, 15 edges) | 2 | 1 | rewritten for progression; the frame order reads as the state machine; tile-mask bits point to chapter 8 |
| `11-score-lives-highscores.md` | 179 | 1 (11·1, `grid`/`signals`, 5 000 frames, step 5, major 500, 2 lanes) | 2 | 0 | BCD then arithmetic, callers table before the countdown, countdown arithmetic spelled out |
| `12-input.md` | 207 | 1 (12·1, `blocks`/`edges`/`layout` flow, 12 blocks, 11 edges) | 1 | 2 | IKBD → ACIA → MFP (`$118`) before the handler; readers table with the input path |

- The guide: 17 markdown files, 2 748 lines; `guide build` 2 653 957 bytes, sha256
  `0887f604628f402e7a55614f7e651b93d5e21592c69df7313bfef53c495be857`, 3 figures; `guide check`
  clean (0 failures, 127 hrefs all in-page or the one SNDH download, 126 anchors, 127 ids, 61
  srcs, 62 data URIs, 2 palettes of 32 chips, 3 svgs, 0 banned tokens over 22 rules);
  `check-citations` (four projects, store, ledger) 17 / 219 / 0 / 379 / **0 unresolved**;
  banned-token grep 0; the five code excerpts byte-identical to before the ticket.
- The two READMEs quote 2 748 lines; `revivals/rick-dangerous/README.md` quotes the rebuilt
  page's size/sha and the checker's 379 mentions.
- `the-st` sources unchanged (`d0bb9834…` on `5a800f0f`); the kit and `banned-tokens.txt`
  untouched; `img/` 65, `audio/` 35, `levels.json` sha256 `6e65d07a…7047` unchanged.

## 2. Residue (not #575's)

- **#572, #573, #574** — the other twelve chapters and their figures (briefs on `main`; same
  kit, same guide checklist).
- **#570** external art, **#562** the book's sound players, **#566–#568** the interactive map,
  overlays and GIFs, **#576** the v2 excerpts, **#577** the closing sweep — later map #549
  tickets, each with its own scope.
- The `measured` label in chapter 12 and the one in chapter 10 are kept as they were; no new
  measurement was taken in this sitting.
