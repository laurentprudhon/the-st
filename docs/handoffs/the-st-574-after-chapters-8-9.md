# #574 — chapters 8–9: the after-record

> **Landed 2026-12-27** on `the-st` `origin/main` `64cd90de` (the worktree was cut on `5a800f0f`;
> #572's, #573's and #575's docs commits landed above it in the same window, sources unchanged). The brief
> had been written on `13fda083`; #565 the guide builder and #571 the figure kit had landed, so
> §0's precondition passed. #575, #573 and #572 landed on `the-st-software` `main` mid-sitting and
> the branch was rebased on each in turn — its final base is `0e3ca5b`. The guide work is
> `the-st-software` commit `9c6a928` (branch `574-chapters-8-9`), PR **#31**, merged as
> **`f539092`** (`Merge #574: Chapters 8–9: the levels and the cast, with diagrams and overlay
> links`); the merge tree equals `9c6a928`'s tree and the merged `main` is `f539092`. Ticket
> **#574** (map #549, handle D6) is done; the closing brief is
> `the-st-574-chapters-8-9.md`.

Chapters 8 and 9 were rewritten for progression — every record introduced before any of its
fields is used, every table naming the declaration's own fields, offsets and sizes one for one
with the drawings — and given five figures declared as the figure kit's fenced tables and
rendered by `analysis-cli guide build` as inline SVG (no file in `img/`, no hand-drawn SVG):
8·1 the records of a level (`records`: LevelDef 20 B, SubScreen 14 B, Exit 10 B, SpawnRecord
6 B), 8·2 the exit test (`blocks`/`edges`/`layout` flow, 9 blocks, 9 labelled wires, the
next-entry back-edge), 8·3 the collision test (`blocks`/`edges`/`layout` flow, 12 blocks, 11
wires), 9·1 the entity record (`records`: Entity 76 B, 37 fields), 9·2 one frame and a motion
script (`grid`/`signals`: 326 frames, 5 lanes). Every claim, the two images, the five code
excerpts and the labels were kept; `banned-tokens.txt` and the figure kit were not edited;
`the-st` sources are unchanged.

Three sentences open the later tickets' attach points in the chapter's own voice (no widget,
no directive invented): chapter 8's maps section for the stitched map and for the enemies/items
layer, chapter 8's collision section for the mask layer, chapter 9's patrol walk cycle and
frame-list paragraph for the GIFs; each anchor was commented on #566, #567 and #568 with its
heading and line at `f539092`.

## commits

- `the-st-software` `9c6a928` — `guide: chapters 8–9 rewritten for progression, with five figures (#574)`:
  chapters 8 and 9, the rebuilt `rick-dangerous-guide.html`, the two README line counts (17
  files, 3 437 lines merged), `project/body/decl/declarations.c` (`Exit +0x02` comment, comment
  only).
- `the-st-software` PR **#31** merged as **`f539092`** — `Merge #574: Chapters 8–9: the levels
  and the cast, with diagrams and overlay links`; the merge tree equals `9c6a928`'s tree.
- `the-st` docs commit on `origin/main` — this record, the brief rewritten as the closing state;
  ticket #574 closed with the graded table; comments on #566, #567 and #568 with the anchors;
  ticket **#650** filed (the figure kit's records header overlap, found here).

## Witnesses

| witness | before (`the-st-software` `752ea77`, branch base) | after (merged tree `f539092`) |
|---|---|---|
| `guide build` | 2 613 772 B, sha256 `48169b71…` (17 files, 2 556 lines, 0 figures, clean; #571's reading) | **2 810 386 B**, sha256 `a44e8d8fc393621761aa5d903e0b9b127c2f0c3fa9c935cef9a31dffa2633e0a`; **16 figures** (these 5 + 11 from #572/#573/#575), 0 issues, clean |
| `guide check` | clean, 0 svgs, 0 failures (no figure existed) | clean, **0 failures**: 128 hrefs (127 anchors, 1 data download), 145 ids, 61 srcs, 62 data URIs, **16 svgs**, 22 banned rules / 0 tokens |
| `check-citations` (4 projects, store, ledger) | 17 guide files, 219 address tokens, 0 pairs, 332 mentions, **0 unresolved**, clean | 17 guide files, 275 address tokens, 0 pairs, 449 mentions, **0 unresolved**, clean |
| banned-token grep over `guide/*.md` | **0** | **0** |
| guide `wc -l` | 17 files, 2 556 lines | 17 files, **3 437 lines** |
| figures read back from the render | — | 8·1 four records (20/14/10/6 B) and their field tables; 8·2 nine blocks, nine labelled wires including the back-edge; 8·3 twelve blocks, eleven wires; 9·1 76 B, ruler `+00`..`+48`, 37 fields; 9·2 326 frames, five lanes — each read from the page's inline SVG at 1:1 |
| offsets against `declarations.c` | — | LevelDef 7/20, SubScreen 4/14, Exit 4/10, SpawnRecord 5/6, Entity 37/76 — field names, order, offsets and sizes equal (script compared the `records` fences with `struct` blocks) |
| `analysis-cli compile --verify project/body` | — | `"equal":true`, `originalBytes` 226120 = `rebuiltBytes` 226120 (comment-only edit) |
| `the-st` source content address (`git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum`) | `d0bb9834…` | `d0bb9834…` (unchanged) |

**The sharpest proof** is the pair the ticket exists for: the five figures read back from their
render against the declared rows, and those rows — the field names, order, offsets and sizes —
checked equal to `project/body/decl/declarations.c` for all five structs (including `Entity`'s
37 fields). Beside it: the two sentence corrections came out of the same reading, the exit test
accepts `0 ≤ (y >> 3) + scroll_x − exit->x ≤ 2` (never above the entry's row), and `LevelDef
+0x0E` is `banner_first`, not a length.

## What moved beside the ticket

- **`project/body/decl/declarations.c`** — `Exit +0x02`'s comment corrected from "within 2 of
  it" to the comparison the code makes (comment only; `compile --verify` `equal: true`).
- **Both READMEs** — the line count moved 2 556 → 2 830 (this sitting, on #575's tree) →
  3 022 (#573) → 3 258 (#572) → **3 437** (merged); the committed line quotes the merged count.
- **Ticket #650 filed** — *guide figure kit: a records header's name collides with its byte
  total for long record names*: `SpawnRecord` (11 chars) overlaps its `6 B` total in the kit's
  `GuideFigureSpans.cs` header (`Name.Length * 7.6`), a the-st tooling fix, not the guide's —
  fixed and landed in `fa7c9943` (the-st PR #651), the page rebuilt in `e691da0c`.
- **#572's docs sitting landed** (`bfc38ff4`/`64cd90de`) in the same window; its brief is a
  closing state now.
- **The sibling chapter's two defects** (`06-boot-and-screens.md` ±2 rows and `mission text
  length`) were corrected by #573 on `main` in the same window (now lines 219 and 330 of that
  chapter); nothing was edited here and nothing is left to file.

## Traps that turned out to be real

1. **The sibling chapter tickets land mid-sitting, and each one moves the page and the README
   counts.** #575 landed first, then #573, then #572; after each the PR read
   `UNMERGEABLE`/`dirty` on `README.md`, `revivals/rick-dangerous/README.md` and
   `rick-dangerous-guide.html`. The repair is mechanical: `git rebase origin/main`, resolve the
   two README lines with a fresh `cat guide/*.md | wc -l`, `guide build` again (once the
   rebase's auto-merge of the HTML was already byte-identical to the rebuild — but only the
   rebuild proves it), re-take the witnesses, amend, force-push, merge. Check `origin/main`
   immediately before the merge call: a landing between the fetch and the call is a third case.
2. **The kit's `records` header overlaps a long record name and its total** (`SpawnRecord6 B`),
   filed as #650. The fixture's `Exit` (4 chars) cannot show it; a guide that names the record
   as its declaration does sees it.
3. **Two different line counts are true**: the page's sidebar prints the builder's own count
   (16 files / 3 365 lines on `f539092`) because it counts the titled chapters, while the
   READMEs quote `cat guide/*.md | wc -l` = 17 files / 3 437 lines (with `README.md`). Quote the
   one you mean.
4. **The kit's geometry audit is fatal, so design figures in a scratch guide first.** A
   one-chapter fixture with `guide.json` builds in under a second; the five figures here needed
   no second pass because the flow layouts stayed at 4–5 columns with short wire labels. A label
   between adjacent same-row blocks has ~60 px (about 8 characters); the back-edge's label
   lands in the row gap and needs to be short ("next entry").
5. **A 1-frame pitch-1 strobe draws as a solid high lane.** "One update pass a frame" over 326
   frames is 326 one-frame pulses, which is a constant high line — read it as "passes every
   frame", not as a waveform with 326 visible edges; the note names the loop's steps.
6. **A named browser session on a free port, and the figure isolated in `body`.** The default
   browser session and common ports were busy with siblings; `Emulation.setDeviceMetricsOverride`
   + `document.body.innerHTML = figure.outerHTML` (the page's `<style>` stays in `<head>`) read
   each figure 1:1, and `scrollTo({behavior:'instant'})` was needed because the guide's
   stylesheet uses `scroll-behavior: smooth`.

## The bar as it now stands (merged `the-st-software` `f539092`)

`guide build` 2 810 386 B, sha256 `a44e8d8f…`, 16 figures, 0 issues; `guide check` clean (0
failures, 16 svgs, 128 hrefs, 145 ids, 22 banned rules / 0 tokens); `check-citations` 17 / 275 /
0 / 449 / 0 unresolved; banned grep 0; guide 17 files / 3 437 lines; `the-st` sources
`d0bb9834…` unchanged; `img/` 65, `audio/` 35; `levels.json` sha256 `6e65d07a…7047`; the kit
and `banned-tokens.txt` untouched. No machine gate was run (guide and docs only).

## Residue, not #574's

- **#566** (C4, interactive maps) — unblocked by this landing; anchor: chapter 8 `## The maps`,
  lines 104–107 at `f539092`.
- **#567** (C5, overlays) — blocked by #566; anchors: chapter 8 `## The maps` lines 109–111
  (objects layer) and `## Tiles that block, tiles that kill` lines 333–334 (mask overlay).
- **#568** (C6, GIFs) — anchors: chapter 9 `## The patrol enemies (types 4–15)` lines 194–195,
  and `## The scripted entity and the frame lists` lines 311–312.
- **#570** (D2, external art) — unblocked once #572's docs sitting lands.
- **#562** (B2, the sound players), **#576** (E1, the v2 excerpts, blocked by #562), **#577**
  (E2, the closing sweep).
