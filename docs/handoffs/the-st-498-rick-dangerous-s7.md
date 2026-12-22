# #498 — Rick Dangerous sitting 7 (S7): the campaign screen — re-read design/skill against what S1–S6 did, close #477

> **Brief for the last slice of the #477 campaign — S7.** Written 2026-12-21 on
> `origin/main` at the S6 landing (S6 is docs-only: its commit sits above `7ba0288c`, the #478
> S5 landing; sources identical to `7ba0288c`). The six sittings landed on 2026-12-21: the
> unpack (S1, `docs/handoffs/the-st-477-after-s1-the-unpack.md`), the body's reversible-C
> project (S2, `the-st-480-after-s2-reversible-c.md`), the assets (S3,
> `the-st-483-after-s3-assets.md`), the inputs (S4, `the-st-488-after-s4-inputs.md`), the
> rebuild (S5, `the-st-478-after-s5-the-rebuild.md`) and the guide (S6,
> `the-st-496-after-s6-the-guide.md`; the guide itself is outside the-st under
> `/opt/data/the-st-analysis/rick-dangerous/guide/`). **This sitting takes the campaign
> screen only**: re-read `design/game-revival.md` and the skill
> `.hermes/skills/the-st-game-revival/` (plus its profile copy and the README row) against
> what the sessions actually did, correct every stale sentence in place, write the closing
> record, rewrite the campaign brief to its closing state and close **#477** with the graded
> table. S7 lands docs only (no source, no new tool). The parallel alternatives are **#490**
> (raw IKBD injection on a floppy boot), **#479** (`depack`) and **#485/#486/#487** (the S3
> asset decoders).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-498; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 498-rick-dangerous-s7 /opt/data/the-st-wt/498-rick-dangerous-s7 origin/main
cd /opt/data/the-st-wt/498-rick-dangerous-s7
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff check-rebuild; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected readings (re-taken on `7ba0288c` plus the S6 docs commit; sources identical):

```
check-volume       64 ok
check-disasm       50 ok
check-reversec     102 ok
check-st-calls     48 ok
check-assets       54 ok
check-probe        42 ok
check-trace-diff   18 ok
check-rebuild      39 ok
```

`check-probe` ~25 s; the others are sub-second. **S7 lands docs only**, so `scripts/validate.sh`
is not owed: say so in the record and prove the sources did not move
(`git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` on both sides; the S6
landing measured `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b`). The
campaign's rules (`design/game-revival.md` §1, skill `the-st-game-revival`):
`src/TheST.Machine` untouched; the owner's images and derived game code never enter `the-st`;
no circumvention; the process is the deliverable.

## 1. What the tree and the project hand you (measured on `7ba0288c` + S6)

| fact | value |
|---|---|
| the guide (S6's product, outside the-st) | `/opt/data/the-st-analysis/rick-dangerous/guide/` — `README.md` + `01-boot-and-memory-map.md`, `02-main-loop-and-screen-flow.md`, `03-level-and-map-formats.md`, `04-entities.md`, `05-scoring-timer-lives-highscores.md`, `06-input-and-cheats.md`, `07-sound-and-music.md`, `08-graphics.md`, `09-copy-protection.md`, `10-open-questions.md` (11 files); its citation checker `work/guide-citations.py` prints address tokens 1 659, name+address pairs 517, symbol mentions 83, unresolved 0 (`analysis/s6-guide-citations.txt`) |
| S6's measurements | `analysis/s6-verify.json` (`equal: true`, 132 functions), `analysis/s6-session-lint.json` (181 names, clean), `work/s4-injector/scripts/s6-pause.json` + `results/s6-pause.json(.frames.csv)` (the pending death request `0x3DB1A` behind the P pause; the Esc-during-"fall" mechanism) |
| the store | `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` — 181 names: `level_complete_flag` revised to `player_type_word` at `0x3C33A`, `score_state`'s "name lengths" evidence corrected, `spawn_records` `0x39DD0` added; `--lint` clean |
| S6's corrections to the old picture | the level list has a **5th record** at `0x3D15E` (epilogue `LONDON`, text `0x3D900`); the dispatch table `0x3C6CC` has **74 entries** (24–73 share `0x3ED48`, 74 = `level_script_step`; no `0xFFFF` sentinel); HUD counters `0x3CF16` bullets / `0x3CF18` dynamite / `0x3CF1A` lives drawn as glyph runs `0x0A`/`0x0B`/`0x0C`; `POOKY999` at name entry sets the select-screen enable `0x3B4B0`; `0x3B4C0` skips the select screen unless `0x3B4B0` **and** `0x3B4AE` are non-zero | 
| the open tooling tickets | **#490** (raw IKBD injection + `keys`-shaped ledger — the in-tree instrument S4/S6 ran scratch), **#479** (`depack` + `check-depack`), **#485/#486/#487** (8-px row-interleaved tiles, unmasked longword sprite frames, PSG tracker decode + real SNDH player) — all still open and assigned as filed |
| the four projects (outside the-st) | `project/`, `work/rickdat-project/`, `work/unpacked-project/`, `work/body-project/` — all `./verify` `equal: true` on this tree (S6 re-took all four) |
| the docs to screen | `design/game-revival.md` (426 lines: header, §1 rules, §2 pipeline 13 rows, §3 map, §4.1–§4.6 measurements, §5 register 9 rows, §6 formats, §7 reading list); `.hermes/skills/the-st-game-revival/SKILL.md` + `references/{process,formats,tooling-gaps,witnesses}.md`; `/opt/data/skills/the-st-game-revival/` (profile copy); `README.md` row |

## 2. This sitting's ask — S7 (#477 body, the campaign screen)

1. **The screen** — walk the process docs row by row against S1–S6 and correct every stale
   sentence **in place** (no addenda, per the handoff rules):
   - `design/game-revival.md`: the header's sitting list (add S6); §2 pipeline row 13 (the guide
     — landed, with its shape: 11 files, citation checker 0 unresolved); §3 map (S6 landed,
     S7 = #498); a new §4.7 for S6's measurements (the guide's files, the S6 driver run, the
     store edits, the corrections: 5th level record, 74-entry table, HUD counters, `POOKY999`,
     `0x3DB1A` pending-death); §5 register (the follow-on tickets #479/#485/#486/#487/#490
     still open — no row silently dropped; the guide's own tool is a scratch script, not a
     row); §6 formats (the guide's pointer; the S6-corrected facts); §7 reading list (the
     record, the brief, the guide path);
   - the skill `.hermes/skills/the-st-game-revival/` (repo copy) and its profile copy
     `/opt/data/skills/the-st-game-revival/`: reconcile first (`diff -rq`), edit the repo
     copy, copy over, confirm clean — SKILL.md's S6 paragraph and §"The pipeline" step 13
     (the guide: its citation rule — every claim a function + address, a declaration, or a
     data-vocabulary name + address, and the scratch checker that must print 0 unresolved; the
     static-vs-measured marking; the S4 driver re-run pattern), `references/formats.md`
     (the S6 corrections: 5th level record at `0x3D15E`, 74-entry handler table with the
     `0x3ED48` filler + type 74 `level_script_step`, the three HUD counters, the `POOKY999`
     select flag, `0x3DB1A`), `references/witnesses.md` (the S6 rows: the guide, the citation
     summary, the `s6-pause` peeks, the four `./verify` results, `70a38d3d…`), `references/
     process.md` (the guide step's procedure and the S4-driver-with-peeks recipe).
   - the README row (if it names the campaign state, bring it to the closing state).
2. **The residue's disposition** — name each of **#479**, **#485**, **#486**, **#487**,
   **#490** as the follow-on that owns its piece of the campaign's residue (what each closes,
   what the tree has today, why S7 does not absorb it). Do not close them; do not drop them.
3. **The closing record** — `docs/handoffs/the-st-498-after-s7-campaign-screen.md`: the screen's
   `row | checked | verdict` table (design §2/§3/§5/§6, the four skill references, the
   profile copy), what was corrected and where, the traps that were real, the bar (docs-only:
   the `ls-tree` hash equal on base and docs commit, the eight quick readings re-taken on the
   fresh worktree, the four `./verify` `equal: true`, the guide's citation checker 0
   unresolved, the store lint clean; `scripts/validate.sh` not owed), the standing of the
   five follow-on tickets, and the campaign's closing statement.
4. **The closing briefs** — rewrite `docs/handoffs/the-st-477-rick-dangerous.md` to the
   campaign's closing state (what landed per slice with its record and witness; the guide's
   path; the follow-on tickets and what each owns; what a next campaign on another title
   starts from) and rewrite this file (`the-st-498-rick-dangerous-s7.md`) as its closing
   state.
5. **Close #477** — after the merge, post the graded table (per slice: landed, record,
   witness; the guide's path and its citation count; the follow-on tickets) as a comment and
   close the ticket: `gh api repos/laurentprudhon/the-st/issues/477 -X PATCH -f state=closed`.
   The PR body's `Closes #477` may close it at merge; then post the table as a comment on
   the closed issue and verify it landed.
6. **Deliverable shape**: docs only in `the-st` (design, skill ×2, README row, records,
   briefs). No game data in the repo; `src/TheST.Machine` untouched.

## 3. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty.
- Docs-only landing: `git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` equal
  on the base (`7ba0288c` + S6 commit) and the docs commit (`70a38d3d…` as S6 measured); the
  eight quick readings re-taken on the fresh worktree (counts above); `scripts/validate.sh`
  not owed/not run — say so.
- Both skill copies `diff -rq` clean after the mirroring; four projects' `./verify`
  `equal: true`; the guide's `work/guide-citations.py` prints `unresolved: 0` over its count;
  the store `session --lint` clean.
- Machine readings unmoved (no machine change): corpus `317 500 / 317 500`; folds (Debug
  `boot --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… /
  fd8dcfd0…` desktop 891; wake chains `404ac1b1…` (7 134 899) / `166b6399…` (218 858);
  `G8_BUDGET` 11.50, `G8_SLACK` 0.6 — **no bless is owed**.
- Commit messages through `-F <file>`, never `-m` with backticks; check `git show --stat HEAD`
  after every commit; the record and briefs in one docs commit; the merge through the REST
  merge payload with `commit_title`; #477 closed with the graded table; the next free ticket
  numbers are not assumed (`gh api --method POST` returns them).

## 4. Traps

1. **Two skill copies, one authority**: reconcile both ways first (`diff -rq`); edit the repo
   copy, copy it over the profile copy, confirm `diff -rq` clean.
2. **A docs screen is a verification pass, not a re-numbering**: grep every `file:line`,
   member name, count and ticket number the docs cite against the tree and the tickets'
   states (`gh api repos/<owner>/<repo>/issues/<n> --jq '.state, .title'`) before quoting.
3. **The guide's S6 corrections are the authority for formats**: 5th level record `0x3D15E`,
   74-entry table, counters `0x3CF16`/`0x3CF18`/`0x3CF1A`, `POOKY999` → `0x3B4B0`,
   `0x3DB1A` pending death. A doc sentence that contradicts them is stale, fix it in place.
4. **The `the-st-496-rick-dangerous-s7` vs `-s7` numbering**: this brief is `#498`; file names
   use the number the issue API returned (§`the-st-498-rick-dangerous-s7.md`). The S6 ticket's
   body had a drafting leftover (`the-st-492-...`); S6 used the brief's `496` name — do not
   propagate `492`.
5. **Closing #477**: a PR body carrying `Closes #477` closes it at merge; then the comment
   must still be posted to the closed issue and verified (`gh api repos/.../issues/477/comments
   --jq '.[-1].body'`). `gh issue comment` takes no `--jq` — read it back with the API.
6. **A sibling writes `origin/main` too**: `git fetch` before writing and again immediately
   before pushing; a rejected docs push is usually a sibling's copy of the same file.
7. **Every count is from its own run**; the quick readings are the check's own `grep -c '^  ok  '`.

## 5. Reading list

- **#477** body (the campaign, D5/D6); **#498** body (this ticket); the six records
  `the-st-477-after-s1-the-unpack.md`, `the-st-480-after-s2-reversible-c.md`,
  `the-st-483-after-s3-assets.md`, `the-st-488-after-s4-inputs.md`,
  `the-st-478-after-s5-the-rebuild.md`, `the-st-496-after-s6-the-guide.md`.
- `design/game-revival.md` §1–§7; skill `.hermes/skills/the-st-game-revival/` SKILL.md +
  `references/{process,formats,tooling-gaps,witnesses}.md`; the guide
  `/opt/data/the-st-analysis/rick-dangerous/guide/` (§1–§10) and `analysis/s6-*.json`.
- The open follow-on tickets **#479**, **#485**, **#486**, **#487**, **#490** (their bodies and
  last comments).
