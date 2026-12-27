# #565 — `guide build` and `guide check`: the after-record

> **Executed and landed 2026-12-27** on `origin/main` `b51235ef` merged into the branch in `0f26d934`
> (the branch was cut at `e5dce9c0`, 31 commits behind at the merge — #562–#638, including #569's
> standalone book and #624's `sr.<bit>` notation), host `7aecd6e9d21c`. Ticket **#565**, one sitting,
> **PR #642**, merged as `1825cc34`. Slices: `23293913` (code: the markdown-subset renderer, the manifest, the builder, the
> checker, `check-guide`, `scripts/guide-check.sh`, the README beside the builder, the design rows),
> `cd762a2a` (`guide check <page.html>` reads the `banned-tokens.txt` beside the page — the silent
> pass — and its row: `check-guide` 33 → 34), `0f26d934` (the merge with `origin/main`), `2d7ec1b3`
> (the docs commit: this record, the brief as the closing state, the #564 brief's count),
> `1dc90396` (a second `Merge origin/main` after the gate: #603, #634, #636 and #571's brief —
> disjoint files; `check-guide` 34 and `guide check` re-run clean on it, `check-geometry` PASS).
> `the-st-software` `0f103ae` on `main`: `revivals/rick-dangerous/guide/guide.json` and the rebuilt
> `revivals/rick-dangerous/guide/rick-dangerous-guide.html` of the #569 standalone markdown (its
> merge `d8bcdbf`, the guide slices `b949ddc`; #624's `68a920d` on top of `0f103ae` touches the
> projects only).

**Done is met.** `analysis-cli guide build <guide-dir>` and `guide check <guide-dir|page.html>` exist
in the tree, with no new dependency; the 16 `href="….md"` links the page carried are gone (all links
in-page or the one download); `guide check` runs clean on the rebuilt page with the banned list
present and fails on each of its rules in the fixtures; `check-guide` is a row of `scripts/validate.sh`;
the gate is PASS on the graded tree.

## Witnesses

| witness | before | after |
|---|---|---|
| `check-guide` (new row, `scripts/validate.sh`) | — | **34 `  ok  `**, 0 FAIL; literal fixtures: a three-file guide with one of everything, its PNG/MP3/SNDH and a manifest |
| `scripts/validate.sh` | — | **PASS** on `0f26d934`, `runs/20261227T132717Z`: 3 149 `   ok  ` rows, **0 FAIL**; G8 11.45 ms of 20.03 (budget 11.50); `assets` 113 assertions; `citations` 15 |
| `guide check` on the committed page (`63d6e250…`, 2 602 212 B) | 121 hrefs, 104 anchors, 16 failures — all `href-off-page` (the README's `.md` links) | — |
| `guide check` on the rebuilt page (`48169b71…`, 2 613 772 B) | — | **clean**: 126 hrefs (125 anchors, all resolving; 1 `data:` download), 118 ids, 61 srcs, 62 data URIs decoded, 2 palettes / 32 chips, 0 collapsed lists, 0 directives left, **22 banned rules read, 0 tokens** |
| `check-citations` on the guide (four projects, store, ledger) | 219 tokens / 0 unresolved | 17 files, 219 address tokens, 0 pairs, 332 mentions, **0 unresolved** |
| `src/TheST.Machine` | — | empty diff (`git diff origin/main..HEAD --stat -- src/TheST.Machine`) |
| one manual browser open (http://127.0.0.1, local file served) | — | 58 images decoded (`naturalWidth > 0`), 3 `<audio>` with `data:` srcs, 32 chips, 126 links none off-page, the sidebar filter narrows 17 items to 2 on "sound"; the only resource request is the browser's own `favicon.ico` |

## The sharpest proof: the port is faithful

Rebuilding the markdown of `the-st-software` `53f98cc` — the tree the committed 2026-12-22 page was
built from — with the new builder gives a page that differs from the committed one **only** in:

1. the 16 README links, `.md` → `#manual` / `#ch-01` … (the ticket's defect);
2. the intro's three h2s now listed under *Intro* in the sidebar (the old builder left them out);
3. the two palette grids keep their `id` (`pal-default`, `pal-alt`) — the old builder dropped it
   (the fill is byte-identical: `$600` → `#cc0000`, `$555` → `#aaaaaa`, 16 chips each);
4. the sidebar's line count (2 269 → 2 312) and the date line, and the script's download name
   (from the manifest);
5. a newline between `</section>` and the next `<section>`.

Everything else — the stylesheet, the script, the hero, the footer, every heading id, every
paragraph, table, list, code block and code-span class, every image and audio data URI — is
identical. That is the whole markdown subset the book uses, ported without a dependency.

## What moved beside the ticket

- **The page's own numbers were stale.** The committed page's sidebar read *16 files · 2 269 lines*
  against 2 312 lines in its own markdown. The builder computes it from the files (2 484 lines at
  the rebuilt page).
- **The palette words** are the body image's `u16 palettes[32] @ 0x3FA8E` as 9-bit `0RGB` words
  (the #563 brief): `palette-default` = `0000 0600 0533 0743 0111 0025 0036 0120 0231 0210 0420 0630
  0222 0333 0444 0555`, `palette-alt` = `0000 0222 0444 0555 0000 0222 0333 0111 0333 0111 0222 0333
  0222 0333 0444 0555`; the chip's 8-bit component is the 3-bit value doubled into both nibbles
  (6 → `cc`), the label is the 3-digit `$rgb`.
- **`guide check <page.html>` skipped the banned list** — only the directory form read
  `banned-tokens.txt`, so a page named by its path passed what the directory failed (`cd762a2a`).
- **#569 landed mid-sitting** (the standalone book: the markdown rewritten, `banned-tokens.txt`
  added, 41 lines / 22 patterns). The page was rebuilt on that text and the chrome in `guide.json`
  reworded to match (no *the-st*, no "Rendered …" line — the list banns `Rendered 20`).
- **#624 landed mid-sitting** (`@ sr.c`, the flag declarations dropped): the guide's
  `check-citations` failed against the software tree's pre-#624 `decl/declarations.c`
  (`u8 n; …`), and passed once the software's own `68a920d` was pulled. Inherited, not this ticket's.

## Traps that turned out to be real

1. **`Cli.Run`'s global `--out`** swallowed `guide build --out <page>`: the page went to the guide
   directory and the JSON payload to the named file. `guide` now owns its `--out` like `extract`
   and `depack` do.
2. **`Analysis/Guide/GuideCli.cs` already existed** (the #517 verbs): writing the new verbs to that
   path replaced `check-citations`/`excerpt`. The new verbs live in `GuideBuildCli.cs`.
3. **Python-Markdown escaped `"` as `&quot;` inside code** — the fidelity diff found it; the ported
   renderer does the same, and plain prose keeps its quotes.
4. **`pkill -f '<pattern>'` in the same command line kills the shell** that runs it — bracket the
   pattern's first character.
5. **The shared `/opt/data/the-st-software` clone is behind** — `scripts/guide-check.sh` reads the
   guide from whichever checkout it finds (`ST_SOFTWARE`), and the shared one still shows the old
   page's 16 failures until pulled. The rebuilt page is on that repo's `main`.
6. **The host restarted mid-gate** (the 11:05 run died at G1 after 39 minutes); the run relaunched
   on an idle box, `runs/20261227T132717Z`, is the one quoted.

## The bar as it now stands (stamped)

`runs/20261227T132717Z` — PASS on `0f26d934` (tree == commit): G1–G9, G4, G5, G6, G8 11.45 ms,
witness, host layer; `assets` 113, `citations` 15, `guide` 34. `src/TheST.Machine` unmoved.

## Residue, not this ticket's

- **The book's later tickets** consume the hook set (`::audio{src=…}`, `::name{k=v}` → `data-*`, raw
  `<audio>` / `dl-file` — `src/TheST.Emulator/Analysis/Guide/README.md`): #566 the interactive maps,
  #567 the overlays, #568 the GIF writer, #562 the players at every mention, and #564 the stitched
  maps that #566 draws. Whoever edits a chapter rebuilds the page
  (`analysis-cli guide build <guide-dir>`, commit the page beside its markdown) and runs
  `scripts/guide-check.sh`.
- **The check has no browser**: no headless browser is on the host, so `guide check` decodes the
  data URIs structurally (PNG/GIF/JPEG/WEBP signature, MP3 `ID3` or frame sync, WAV, gzip or `SNDH`
  magic) and its `decode` row says so; one manual open is the witness it cannot take.
