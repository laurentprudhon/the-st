# #498 after-record — Rick Dangerous sitting 7 (S7): the campaign screen

> **Landing.** Docs-only branch `498-rick-dangerous-s7` cut from `origin/main`
> **`73dc7ebd`** (the #496 S6 landing; sources identical to `7ba0288c`): one docs commit (this
> record, the closing brief `the-st-498-rick-dangerous-s7.md`, the closing campaign brief
> `the-st-477-rick-dangerous.md`, `design/game-revival.md`, `.hermes/skills/the-st-game-revival/`
> with its profile copy and the `.hermes/skills/README.md` row). PR **#500**, merged as
> `Merge #498: …`; **#477 closed with the graded table** (below) and #498 closed by the PR.
> `src/TheST.Machine` untouched; **docs-only: `scripts/validate.sh` is not owed and not run**
> (sources proven unmoved by the `ls-tree` hash below); no bless owed (no machine change).
>
> The campaign's own product is the record of a screen: every row of `design/game-revival.md` §2,
> §3, §5, §6 and §7, of the skill's four references, of the profile copy and of the README row was
> read against the tree, the project and the tickets; what was stale was corrected in place.

## The screen's table

| row | checked | verdict |
|---|---|---|
| design header | the sitting list vs the six records and the S6 record's landing | corrected: sitting 7 added (docs-only above `73dc7ebd`), the "Next: #498" program line replaced by the closing state (campaign closed; the five follow-on tickets named) |
| design §1 rules | the project's directories on disk | corrected: there is no top-level `disks/`; the copy is `project/disks/05a43357dff2f9ab.st` (each `init`'d project has its own) |
| design §2 pipeline (13 rows) | every command, member and witness vs the tree (`VolumeWriter`, `StWriter`, `Rebuild.cs`, `Volume.LogicalImage`/`ClusterBytes`/`ClusterOffset`, `check-rebuild` 39 `ok`, the `validate.sh` row) | all 13 rows live; row 1 corrected (`disks/` path), row 13 extended (11 markdown files + the self-contained HTML edition, `process.md` §4.6) |
| design §3 map (S1–S7) | each slice's record file, its witness and its witness's tree | S1–S6 records exist and match; S6 row notes the HTML edition; **S7 row → landed 2026-12-22**, #477 closed |
| design §4.7 | S6's measurements (files, checker counts, pause peeks, store revisions, corrected formats) | numbers re-taken: 11 markdown files / 1 451 lines, 1 659 / 517 / 83 / 0 unresolved, store 181, CLI 12 410 921 instructions; **added** the HTML edition bullet (built after S6 landed), **fixed** the result's filename (`s6-pause.json.frames.csv`, not `s6-pause.frames.csv`) |
| design §5 register (14 rows) | each row's state against the tree and the tickets' states (`gh api … .state`) | unchanged in substance: the four S5 rows landed (#478 closed), **#479, #485, #486, #487, #490 open** (no row dropped, no ticket closed); the guide's checker row says "11 markdown files", re-run in S7; the process row's ticket #477 closed; header state line adds `above 73dc7ebd` |
| design §6 formats | the guide's corrections vs `formats.md` and the guide | consistent; the guide pointer notes the HTML edition |
| design §7 reading list | every path and section it names | **a stale pointer removed**: `design/analysis-toolchain.md` has no §1.4 (the address classes it named are the checker's rule in the skill); the real sections (§4.3, §5, §6, §7, §9, §10–§11) named; the S3 brief added; the S6 pause files' names fixed; the record and brief of S7 added |
| skill `SKILL.md` | intro, rules, 13 pipeline steps, 30 trap rows, references | S7 closing paragraph; step 13 adds the HTML edition and points at `formats.md` §5.7 (was §5.6); the "documents are file-tool work" rule and the HTML-build trap row were in the profile copy only — now in both; the closing sitting files no successor |
| `references/process.md` | §0 paths, §1 intake, §4.1 seeds, §4.5 guide, §4.6 | `disks/` path fixed (three places); §4.1's "`0xFFFF` sentinel at the head" and its 25-pointer sentence corrected to S6's 74-entry table (no sentinel); **§4.6 (the HTML edition) was absent from the repo copy** — added from the profile copy with the S7 rebuild note |
| `references/formats.md` | §5.3 level records, §5.4 handler table, §5.7 | **§5.3 still said "the 4 `level_defs`"** — corrected to the five records (four levels + epilogue at `0x3D15E`), epilogue reuses sub-screen 0; §5.7 header notes the HTML edition |
| `references/tooling-gaps.md` | state header, the guide-checker row, the workarounds | S7 state; "11 markdown files" + the HTML edition; the checker's counts re-run in S7 |
| `references/witnesses.md` | the S6 rows, the S7 section | S6's worktree named; **S7 section added** (the readings below, the corrected lines, the witnessing split) |
| `.hermes/skills/README.md` row | the row's words vs the skill's content | the guide + its self-contained HTML edition added |
| the profile copy `/opt/data/skills/the-st-game-revival/` | `diff -rq` before and after | the profile copy was ahead (HTML §4.6, the file-tool rule, the HTML trap row); reconciled by editing the repo copy and copying it over: **`diff -rq` clean** |
| the guide, outside `the-st` | its two stale counts against the store | `README.md` "180 names, 180 accepted" → **181**; `10-open-questions.md` §10.4 the same (after the `spawn_records` addition, 181); the HTML rebuilt (606 140 B, 17 embedded previews); the citation checker still 0 unresolved over the same 1 659 / 517 / 83 |

## What was corrected, and where

1. **`design/game-revival.md`** — header (S7 + closing state), §1 and §2 row 1 (the image lives in
   `project/disks/…`, no top-level `disks/`), §2 row 13 (markdown + HTML), §3 S7 row landed, §4.7
   (HTML bullet; `s6-pause.json.frames.csv`), §5 (state line, 11 markdown files, #477 closed), §6
   (HTML edition pointer), §7 (the `§1.4` pointer removed; S3 brief added; S7 record and brief;
   the pause files named exactly).
2. **`.hermes/skills/the-st-game-revival/SKILL.md`** — S7 closing paragraph and the residue named
   by ticket; step 1 and the project paths (`project/disks/`); the closing sitting files no
   successor; step 13 (HTML, `formats.md` §5.7); the file-tool rule; the HTML-build trap row;
   the references bullet (§4.6).
3. **`references/process.md`** — §0 (no top-level `disks/`; `analysis/` and `guide/` listed), §1
   intake, §4.1 (74-entry table, no `0xFFFF` sentinel, 25 unique targets), §4.5 (11 markdown
   files + HTML), **new §4.6** (the HTML edition: the build, the decode of the previews, the
   `n * 0x22` palette scaling, the `#<digits>` H1 hazard, the Download button, the localhost
   verification, and the S7 180→181 rebuild), §5 (guide/HTML), §6 (deliverables: the last sitting
   files none).
4. **`references/formats.md`** — §5.3 (five level records), §5.7 header (HTML edition; the
   checker reads the 11 markdown files).
5. **`references/tooling-gaps.md`** — S7 state; the checker row (11 markdown files); the guide
   workaround (HTML edition).
6. **`references/witnesses.md`** — the S7 section (below), S6 worktree named, the pause files'
   names.
7. **`.hermes/skills/README.md`** — the game-revival row names the guide and its HTML edition.
8. **The guide (outside `the-st`)** — `README.md` and `10-open-questions.md` §10.4: the store
   count 180 → 181 (two places; both statements described a pre-`spawn_records` state as the
   final one, against the store's own lint of 181); the HTML edition rebuilt from the corrected
   markdown (606 140 B; `<h1>` count 11 = hero + 10 chapters; no id repeats; no `loading="lazy"`).
   Line count unchanged (1 451) and the citation counts unchanged (1 659 / 517 / 83 / 0).

## Traps that were real

1. **The profile copy was ahead of the repo copy — and the repo copy's `process.md` lacked §4.6
   altogether.** The HTML edition was built after S6 landed; the profile skill and the HTML file
   were edited but the repo copy of the skill was not. `diff -rq` at the start showed two files
   differing; the screen merged them into the repo copy (the deliverable) and then copied it
   over the profile copy.
2. **A filename written as `name.json(.frames.csv)` reads as `name.frames.csv`.** The real file
   is `results/s6-pause.json.frames.csv` (the result's own name plus `.frames.csv`); the S6
   record, the design doc and two references had the abbreviated form. Corrected in the S7
   copies; the S6 record is left as landed.
3. **`§1.4 (address classes)` was a pointer to a section that does not exist** in
   `design/analysis-toolchain.md` (its §1 has no subsections; `§1.4` appears only in a
   `check-trace-diff` row meaning the RAM address classes). A reading list's pointer is a claim:
   grep the target before quoting it.
4. **Two S6 corrections had not reached the skill's older sections**: `formats.md` §5.3 still
   said "the 4 `level_defs`" and `process.md` §4.1 still said the handler table has a `0xFFFF`
   sentinel at its head. S6 fixed §5.4/§5.7 and the design doc; the screen swept the rest.
5. **The `disks/` path.** "the project's `disks/`" was in the design §1/§2 and the skill three
   times; on disk there is only `project/disks/` and the `work/*/disks/` of the `init`'d
   projects. Stated once, correctly.
6. **The guide's store count was 180 in two places** (README and `10-open-questions.md` §10.4)
   while the store lint and the same README's §Provenance both say 181 — S6's `spawn_records`
   addition landed after those sentences were drafted. A rebuild of the HTML then surfaced the
   second occurrence; editing the text within the same line count kept the record's 1 451 true.
7. **A guide edit that adds a backticked address or symbol moves the checker's counts.** A first
   draft of the §10.4 fix added `0x39DD0` and a symbol: tokens 1 660, mentions 84. The
   corrected edit changes numbers only and the counts stay 1 659 / 517 / 83 / 0.

## The bar (docs-only; `scripts/validate.sh` not owed, not run)

- **Sources unmoved**: `git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` =
  `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b` on `73dc7ebd` (the base)
  **and** on the docs commit (re-taken); `git diff --stat 73dc7ebd HEAD -- src/TheST.Machine`
  empty; no bless owed.
- **The eight quick readings**, fresh `498-rick-dangerous-s7` worktree of `73dc7ebd`, Debug
  harness: `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`,
  `check-assets 54`, `check-probe 42`, `check-trace-diff 18`, `check-rebuild 39` `ok` — the
  brief's eight expected counts, re-taken.
- **Four projects' `./verify`** (`analysis/s7-verify.json`): `project/` (1 function),
  `work/rickdat-project/` (2), `work/unpacked-project/` (1), `work/body-project/` (132
  functions, 226 120 B) — all `equal: true`.
- **Store lint** (`analysis/s7-session-lint.json`): 181 names, 181 accepted, `clean: true`,
  `flagged: []`.
- **The guide's citation checker** (`analysis/s7-guide-citations.txt`): address tokens 1 659,
  name+address pairs 517, symbol mentions 83, **unresolved 0** over the 11 markdown files; the
  HTML edition 606 140 B, 11 `<h1>`, 17 embedded previews, no duplicate id.
- **The two skill copies**: `diff -rq .hermes/skills/the-st-game-revival/ /opt/data/skills/the-st-game-revival/`
  clean after the mirroring.
- Machine readings unmoved (no machine change): corpus `317 500 / 317 500`; folds (Debug
  `boot --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… /
  fd8dcfd0…` desktop 891; wake chains `404ac1b1…` (7 134 899) / `166b6399…` (218 858);
  `G8_BUDGET` 11.50, `G8_SLACK` 0.6.

## The five follow-on tickets — the campaign's residue, and its owners

None is closed or dropped by S7: each owns a piece of the campaign's residue that is tooling
(code) rather than prose, which is why the screen leaves them to their owners.

| ticket | what it owns (what closes it) | what the tree has today | why S7 does not absorb it |
|---|---|---|---|
| **#479** | `analysis-cli depack` (the Medway Boys / Zippy decoder) + `check-depack` + a `validate.sh` row: a tree-only unpack of a packed title, with a literal-fixture witness | the format written down (`formats.md` §1: backwards bit stream, `outlen` at `text_end-4`, the token table, the loader's placement); a re-implementation outside the repo (`work/depack-rick.py`, proved against RAM at frames 1200/1600, 0 diffs); no in-tree decoder, verb or check | a new CLI verb and harness check are analysis-layer code; a docs-only sitting must not land them |
| **#485** | `assets tile` for the 8-px row-interleaved plane-byte layout: PNG round trip of `font_8x8` (256 × 32 B, `0xCC0A`) and `tiles_level_a/b` (`0xEC0A`/`0x10C0A`) | the layout documented (`formats.md` §5.2: 8 rows × 4 plane bytes, index `byte<<5`); raw slices in `work/body-project/assets/raw/`; S3's decode is scratch-verified only | the decoder is `TheST.Emulator.Analysis` code (#478-style change) |
| **#486** | `assets sprite` for the unmasked 4-plane longword-row frames: PNG round trip / sprite-set decode of the 256 entity frames (`0x1DBDA..0x32BDA`, 336 B each) | the shape documented (`formats.md` §5.4: 32 px × 21 rows, 16 B/row, mask implied); raw slice; no decoder | same — a code ticket |
| **#487** | the PSG tracker decode and a real SNDH player: the extracted engine plays a song (tables compared with a PSG capture) | `assets sndh` wraps the 8 070-byte engine and round-trips (`identical: true`); the timer vector is absolute, `sound_play` takes a channel-table index and a replay flag, tempo is MFP Timer A; the tables are in `formats.md` §5.5 | the player and tracker decode are code; the container round trip is not playability |
| **#490** | raw IKBD injection on a floppy boot + a `keys`-shaped ACIA ledger with reading-PC attribution + a check row: the in-tree instrument; its live runs owe `enter_high_score`'s flow, the level-select screen's navigation and the epilogue (level record 5) | S4/S6 measured on a scratch driver outside the-st (`work/s4-injector/`: `Controllers.Press/Release`, `Controllers.Stick`, `MachineDebugger`; `scripts/s6-pause.json` + results); `keys` boots a ROM only, `probe` has no injection, `boot --type` is gated on the desktop | a verb/option and a harness check are analysis-layer code; #490 is unassigned and open (its body carries the witness row) |

## The campaign's closing statement

**#477 is closed by S7.** Rick Dangerous — the first full title — went from the owner's
`05a43357dff2f9ab.st` to a reversible-C project, a byte-identical rebuilt disk and a cited
mechanics guide in seven sittings, all landed on 2026-12-21/22, docs-only wherever the deliverable
was a document and code only where a ticket owned it (S5, #478):

| slice | what landed | record | witness |
|---|---|---|---|
| S1 | the unpack and the process kernel | `the-st-477-after-s1-the-unpack.md` | `RICK.DAT` at base `0x0157D4`; depacker re-implemented, decoded text == RAM at frames 1200/1600, 0 diffs; `.stx` disposition recorded (protection, not bypassed) |
| S2 | the body's reversible-C project at scale + the naming pass | `the-st-480-after-s2-reversible-c.md` | 226 120 B image, 31 seeds, 129 recovered / 132 placed functions, `./verify` `equal: true`; store 163 names, lint clean |
| S3 | the assets: screens, palettes, font/tilesets, maps, frames, sound | `the-st-483-after-s3-assets.md` | four `assets screen` PNG round trips + `assets sndh` container round trip `identical: true`; #485/#486/#487 filed for the three shapes the verbs cannot express |
| S4 | the inputs: the key map on the live title | `the-st-488-after-s4-inputs.md` | the ACIA ledger (4 reading PCs, 48 bytes); each control attributed to its read site byte/bit; #490 filed for the in-tree instrument |
| S5 | the rebuild (#478) | `the-st-478-after-s5-the-rebuild.md` | two chained `rebuild` runs reproduce `05a43357…f580`; `check-rebuild` 39 `ok`; the rebuilt image boots the title with the original's probe/boot counters |
| S6 | the guide (#496) | `the-st-496-after-s6-the-guide.md` | 11 markdown files (1 451 lines) cited into the reversible C, **0 unresolved** over 1 659 address tokens / 517 name+address pairs / 83 symbol mentions; the P-pause `0x3DB1A` measurement; store 181 names, lint clean |
| S7 | the campaign screen (#498) | this record | the screen's table above; sources identical (`70a38d3d…`), eight readings, four `./verify`, store lint 181, checker 0 unresolved; **#477 closed** |

The guide lives outside `the-st` at `/opt/data/the-st-analysis/rick-dangerous/guide/` — 11
markdown files + its self-contained HTML edition `rick-dangerous-guide.html`; the project at
`/opt/data/the-st-analysis/rick-dangerous/` (`project/`, `work/`, `analysis/`, `guide/`, and the
image copy in `project/disks/`), never in the repository. `the-st` carries the tooling, the
process (`design/game-revival.md`), the skill (`.hermes/skills/the-st-game-revival/`), the
records and the briefs. The five follow-on tickets above own what the campaign left to build.

**What a next campaign on another title starts from**: `design/game-revival.md` §2's 13-step
pipeline (each step with its command, its witness and the format it pins), the skill (the rules,
the traps, the formats) and the six-to-seven-sitting campaign shape — unpack and process kernel,
reversible C at scale and naming, assets, inputs, rebuild, guide, screen. A new title's sitting
1 reads §2 as its program, files its missing tooling the same turn, and never lets the owner's
image or derived game code into the repository.
