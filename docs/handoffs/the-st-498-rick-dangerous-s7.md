# #498 — Rick Dangerous sitting 7 (S7): the campaign screen — executed and closed (#477 closed)

> **Closing state — executed 2026-12-22, docs-only above `73dc7ebd`** (the #496 S6 landing;
> sources identical to `7ba0288c`: `git ls-tree -r origin/main -- src tools tests '*.sln' |
> sha256sum` = `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b` on the base and on
> the docs commit, so `scripts/validate.sh` was **not owed and not run**). One docs commit on
> branch `498-rick-dangerous-s7`, PR **#500**, merged as `Merge #498: …`; **#477 closed with the
> graded table** (posted as a comment on the closed issue and read back), #498 closed by the PR.
>
> **What the sitting was**: the last slice of the #477 campaign — re-read `design/game-revival.md`,
> the skill `.hermes/skills/the-st-game-revival/` (repo copy and profile copy) and the
> `.hermes/skills/README.md` row against what S1–S6 landed, correct every stale sentence, path,
> pointer and count **in place** (no addenda), write the closing record, rewrite the campaign
> brief to its closing state and close #477 with the graded table. Docs only in `the-st`: no
> source, no new tool, `src/TheST.Machine` untouched, no game data in the repo.
>
> **The record**: `docs/handoffs/the-st-498-after-s7-campaign-screen.md` (the screen's
> `row | checked | verdict` table, what was corrected and where, the traps that were real, the
> bar, the five follow-on tickets' standing, the campaign's closing statement). The campaign
> brief is `docs/handoffs/the-st-477-rick-dangerous.md`, now its closing state.

## What the screen found stale (all corrected in place)

| where | was | is |
|---|---|---|
| design §1, §2 row 1; SKILL.md rules and step 1; process.md §0, §1 | "the project's `disks/`" | the image lives in a project's own `disks/` — `project/disks/05a43357dff2f9ab.st`; no top-level `disks/` |
| design §2 row 13; §3 S6 row; §4.7; §5; §6; §7; SKILL.md step 13; process.md §4.5 | guide = 11 files | 11 markdown files (1 451 lines) + its self-contained HTML edition `rick-dangerous-guide.html` (606 140 B), the two together 12 files; the checker reads the 11 markdown files |
| design §4.7, §7; witnesses.md; SKILL.md (S6 section) | `results/s6-pause.json(.frames.csv)` | `results/s6-pause.json` + `results/s6-pause.json.frames.csv` |
| design §7 | `design/analysis-toolchain.md` §1.4 (address classes) | no such section: the pointer removed; the real sections named (§4.3, §5, §6, §7, §9, §10–§11) |
| formats.md §5.3 | "Reached from the 4 `level_defs`" | the **five** level records (four levels + the `LONDON` epilogue at `0x3D15E`), the epilogue reuses sub-screen 0 |
| process.md §4.1 | entity dispatch table "`0xFFFF` sentinel at the head" | 74 longword entries — types 24–73 share `0x3ED48`, 74 is `level_script_step 0x3D442`, no sentinel; the 25 seeds are the unique targets |
| SKILL.md step 13 | "its shape in `formats.md` §5.6" | `formats.md` §5.7 (the S6 corrections) |
| process.md (repo copy) | no §4.6; no file-tool rule; no HTML trap row (they were in the **profile copy only**) | §4.6 (the HTML edition: build, preview decode, `n * 0x22` palette scaling, the `#<digits>` H1 hazard, the Download button, localhost verification, the S7 rebuild note), the file-tool rule, the HTML trap row — repo copy and profile copy `diff -rq` clean |
| design §6, §7; formats.md §5.7; tooling-gaps.md; README row | no mention of the HTML edition | named |
| the guide (outside `the-st`): `README.md`, `10-open-questions.md` §10.4 | store "180 names, 180 accepted" (two places) | 181 (the store's own lint, and the same README's Provenance); the HTML rebuilt from the corrected markdown, same line count (1 451), same checker counts |
| process.md §6; SKILL.md rules | "the next sitting's ticket is filed and assigned" | the campaign's last sitting files none — it closes the campaign ticket with the graded table and recites the follow-ons |
| design header, §3 S7 row, §5 state line; SKILL.md intro | "Next: #498 (S7, the campaign screen)" | the campaign closed; S7 landed 2026-12-22; the five follow-ons named; #477 closed |

## The readings on `73dc7ebd` + the docs commit (the bar)

- **Sources unmoved**: `ls-tree` hash `70a38d3d…` equal on the base `73dc7ebd` and the docs
  commit; `git diff --stat 73dc7ebd HEAD -- src/TheST.Machine` empty; no bless owed.
- **Eight quick readings** on a fresh `498-rick-dangerous-s7` worktree, Debug harness:
  `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`,
  `check-assets 54`, `check-probe 42`, `check-trace-diff 18`, `check-rebuild 39` `ok`.
- **Four projects' `./verify`** `equal: true` (`analysis/s7-verify.json`): `project/` (1 function),
  `work/rickdat-project/` (2), `work/unpacked-project/` (1), `work/body-project/` (132 functions,
  226 120 B).
- **The store** `--lint` (`analysis/s7-session-lint.json`): 181 names, 181 accepted,
  `clean: true`.
- **The citation checker** (`analysis/s7-guide-citations.txt`): address tokens 1 659,
  name+address pairs 517, symbol mentions 83, **unresolved 0**.
- **The two skill copies** `diff -rq` clean; the guide's HTML edition 606 140 B, 11 `<h1>`,
  17 embedded previews, no duplicate id.
- Machine readings unmoved (no machine change): corpus `317 500 / 317 500`; folds colour
  `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… / fd8dcfd0…` desktop 891; wake chains
  `404ac1b1…` (7 134 899) / `166b6399…` (218 858); `G8_BUDGET` 11.50, `G8_SLACK` 0.6.

## The residue after #477 — the five follow-on tickets (open; S7 closed none, dropped none)

| ticket | owns | what the tree has today | state |
|---|---|---|---|
| **#479** | `analysis-cli depack` (the Medway packer decoder) + `check-depack` + a `validate.sh` row | the format (`formats.md` §1) and `work/depack-rick.py` outside the repo, proved against RAM | open, assigned |
| **#485** | `assets tile`: 8-px row-interleaved plane-byte layout (PNG round trip of `font_8x8` `0xCC0A` and `tiles_level_a/b` `0xEC0A`/`0x10C0A`) | the layout (`formats.md` §5.2) and raw slices in `work/body-project/assets/raw/` | open, assigned |
| **#486** | `assets sprite`: unmasked 4-plane longword-row frames (256 × 336 B, `0x1DBDA..0x32BDA`) | the shape (`formats.md` §5.4) and a raw slice | open, assigned |
| **#487** | the PSG tracker decode and a real SNDH player (tables compared with a PSG capture) | `assets sndh` wraps the 8 070-byte engine and round-trips `identical: true`; the tables in `formats.md` §5.5 | open, assigned |
| **#490** | raw IKBD injection on a floppy boot + the `keys`-shaped ACIA ledger + a check row; its live runs owe `enter_high_score`, the level-select screen and the epilogue | S4/S6 measured on the scratch driver outside the-st (`work/s4-injector/`) | open, unassigned (filed by S4) |

Each closes a piece of tooling (code) the campaign named and the tree does not yet have — which
is why S7, a docs-only sitting, did not absorb it. No next sitting is filed: the campaign is
closed; the next ticket for a new title is a fresh campaign, and it starts from
`design/game-revival.md` §2 and the skill (see the campaign brief's "What a next campaign on
another title starts from").

## Reading list (for a reader picking this up)

- `docs/handoffs/the-st-498-after-s7-campaign-screen.md` — the screen's record.
- `docs/handoffs/the-st-477-rick-dangerous.md` — the closed campaign (per-slice table, products,
  residue, what a next campaign starts from).
- `design/game-revival.md` §1–§7; skill `.hermes/skills/the-st-game-revival/` (`SKILL.md` +
  `references/{process,formats,tooling-gaps,witnesses}.md`) and its profile copy.
- The guide `/opt/data/the-st-analysis/rick-dangerous/guide/` (11 markdown + the HTML edition);
  `analysis/s6-*`, `analysis/s7-*`, `work/guide-citations.py`.
- The open follow-on tickets **#479**, **#485**, **#486**, **#487**, **#490** (their bodies).
