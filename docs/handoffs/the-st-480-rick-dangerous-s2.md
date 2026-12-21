# #480 — Rick Dangerous sitting 2 (S2): the game's reversible-C project(s) at scale

> **Brief for the next sitting of the #477 campaign — slice S2.** Written 2026-12-21 on
> `origin/main` **`c3c413a7`** (the #477 S1 landing; sources identical to `0d98cd1e` — `src/TheST.Machine`,
> `tools/`, `tests/` are byte-identical, tree sha256 `b67dd0fb…` on both). The quick readings below were
> re-taken on `c3c413a7`; the S1 measurements are the S1 sitting's record
> `docs/handoffs/the-st-477-after-s1-the-unpack.md` and its measurement record
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md`.
>
> **This sitting takes slice S2 only** (#477 body): the game's reversible-C project(s) at scale.
> Slices S3–S7 are the next tickets; the sitting that lands a slice files the next ticket and its
> brief, and writes down what it learned — the process is the deliverable.

## The ticket and the alternative

**#480 — Rick Dangerous sitting 2 (S2): the game's reversible-C project(s) at scale** — this file is
its brief (the ticket body carries the same hand-off). **The parallel alternatives** are **#478** (the
rebuild: FAT12 volume writer, `.st` encoder, `rebuild` verb, `check-rebuild` — S5) and **#479**
(`analysis-cli depack` + `check-depack` — S1 residue), both independent analysis-layer tickets that do
not depend on S2. **The owner schedules** (one sitting takes one slice); a second session running
while #480 runs takes #478 or #479, never a second slug for S2. The sitting that lands a slice files
the next ticket and its brief and claims it (`gh issue edit <n> --add-assignee @me`).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-480; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 480-rick-dangerous-s2 /opt/data/the-st-wt/480-rick-dangerous-s2 origin/main
cd /opt/data/the-st-wt/480-rick-dangerous-s2
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected readings (trailing numbers are the counts re-taken on `0d98cd1e`):

```
check-volume       64 ok
check-disasm       50 ok
check-reversec     102 ok
check-st-calls     48 ok
check-assets       54 ok
check-probe        42 ok
check-trace-diff   18 ok
```

`check-input-map` (boots EmuTOS, minutes) is not a quick reading; `check-probe` ~25 s; the other
six are sub-second.

**The rules this campaign runs on** (`design/game-revival.md` §1, the skill `the-st-game-revival`):

- **Analysis and instrumentation only.** `src/TheST.Machine` stays untouched in every sitting of
  #477 (`git diff --stat <base> HEAD -- src/TheST.Machine` empty). A machine defect found on the way
  is its own ticket, never fixed here.
- **The owner's images and the derived game code never enter `the-st`.** The project lives outside
  the repository (`/opt/data/the-st-analysis/rick-dangerous/`; its `disks/` holds the image copy,
  its `work/` the unpacked image). `the-st` carries the tooling, the process, the records and the
  briefs.
- **No circumvention.** Protection is recorded as a fact, never defeated.
- **The process is the deliverable.** Every sitting updates `design/game-revival.md`, the skill
  `.hermes/skills/the-st-game-revival/`, files the missing tooling it hit, writes its record and
  the next ticket + brief.

## 1. What the tree hands you (measured in S1 on `0d98cd1e`; sources identical at `c3c413a7`)

**The unpacked game image** (outside the repo; `rick-unpacked.prg`):

| fact | value |
|---|---|
| file | `/opt/data/the-st-analysis/rick-dangerous/work/rick-unpacked.prg` |
| size / sha256 | 227 278 B / `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7` |
| header | GEMDOS PRG `601A`, tlen `0x377AE` (227 246), dlen 0, blen 0, slen 0, flags 0, absflag 0, empty reloc stream `00000000` (4 B) |
| load base / text | **`0x0157D4`** / `0x0157F0 .. 0x04CF9E` (the loader's slide-down target; the unpacked output before the slide was `0x015AF0 .. 0x04D2BE`) |
| how it was decoded | `work/depack-rick.py` (the Medway packer re-implemented from the loader; format in the skill's `references/formats.md`); decoded text == RAM at `0x0157F0` on frames 1200 and 1600, **0 diffs** |
| `init`/`decompile` at base `0x157d4` | 1 function `sub_000157F0`, 19 instructions, 16 statements (tier 1/2/3 = 3/11/5), 72 code bytes of 227 246, unknown 227 174 (`0x015838..0x04CF9E`, reason `decodes but is not reached from the entry or a seed`); `compile --verify` `equal: true` (`work/unpacked-project`, `analysis/verify-unpacked.json`) |
| the entry (`0x0157F0`, 72 B) | `Cconws` the cracktro text at `0x015864` (`1B 66 1B 45 …` — TOS console text, not a bitmap); `Crawcin`; `cmp.b #$74` (`'t'`) → trainer flag in `d7`; copies the 100-byte stub from `0x015838` to `0x00077F00`; `jmp $00077F00` |
| the stub (`0x015838..`, 100 B) | `move.l (a2)+,(a3)+` copying `d1 = 0xDCD2` longwords (226 120 B) from **`0x015C5A`** to **`0x0000CB04`**; `tst.l d7` → when trainer: `move.w #$6606` at `0x03E204`, `0x03E130`, `0x03E3D8`; `jmp $0000CC04` |
| the game body | the block at `0x015C5A..0x04CFA2` (226 120 B), copied verbatim to run at **base `0x00CB04`**; its first bytes `00 00 CB 04 00 07 80 00 00 00 CC 04 00 03 82 38 00 04 4E 3C …` (a pointer table: `0x0000CB04`, `0x00078000` [512 K screen base], `0x0000CC04` [entry = block + `0x100`], …) |
| strings (unpacked image) | `THE MEDWAY BOYS` `0x0158C8`, `Present` `0x01594A`, `RICK DANGEROUS+` `0x01599A`, `Cracked, Packed and Trained by` `0x015A11`, `>>>   ZIPPY   <<<` `0x015A58`, `Press 'T' for Trainer` `0x015ABD`, `Greetings to :` `0x015B34` |
| packed `RICK.DAT` round trip | 177 instructions, 4 functions, 552 code bytes, 99 178 payload bytes as data; `compile --verify` `equal: true`, rebuilt sha256 `f5d3676b…` = the file's (`work/rickdat-project`) |
| the `#431` project | `/opt/data/the-st-analysis/rick-dangerous/project` (`RICK.PRG`, 19 statements, verify equal) + its session store `.../analysis/session.json` (6 names, 0 flagged) |
| probe dumps | `work/probe/ram-{800,1200,1600,1800,2000,2400,2600}.bin` — at frames ≥1200 the machine sits in `Crawcin` (pc `$E13CA2`), the screen shows the cracktro (7 180 non-zero bytes at `0x0F8000`), and no copy to `0x77F00`/`0xCB04` has happened |

**Why the closure stops, and the shape S2 must settle**: the entry jumps to the absolute
`$00077F00`; the block at `0x015C5A` is not reached from the entry and the PRG has no relocations,
so the decompiler leaves 227 174 bytes unknown. The game body is the block at `0x015C5A` (working
base `0x00CB04`, entry `0x00CC04`); the sitting settles how to bring it into a project: a project
over the `0x015C5A` block at base `0x00CB04` (the block's bytes are the text the stub copies; its
absolute literals already name `0xCB04`-based addresses; its first `0x100` bytes are the pointer
table, entry at block + `0x100`), a RAM dump after a key press (the probe has no `--type` option —
the staged body would have to arrive through the input path or a `boot --type` run), or a decompiler
seed option — one call, recorded as a deviation/trap.

## 2. This sitting's ask — S2 (#480 body)

1. The game's **reversible-C project(s)** at scale: the decompiled title named with evidence (the
   session store `session --lint` clean at scale), every function equal under `compile --verify`.
2. The **naming workflow** written down: update `.hermes/skills/the-st-game-revival/`
   (`references/process.md`, `witnesses.md`) and `design/game-revival.md` with what S2 measured
   (how the body was targeted, how the names were evidenced, the store's document shape, the
   counts).
3. The sitting's record (`docs/handoffs/the-st-480-after-s2-reversible-c.md`, one docs commit) and
   the next ticket + brief filed and claimed (`gh issue edit <n> --add-assignee @me`).

The witness the brief must hit (from #477's slice table): **project(s) at scale — functions and
statements verified equal under `compile --verify`, `session --lint` clean, the naming rules in the
skill.**

## 3. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty. If only
  docs and the skill land, the compiled-source tree sha256
  (`git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum`) equals `0d98cd1e`'s (same tree as
  `c3c413a7`: `b67dd0fb…`).
- If code lands in the-st (a seed option in the analysis layer, a check row): both solution builds
  0/0 and the harness project's own build 0/0, `scripts/check-layers.sh` PASS (16 `   ok`), the
  affected checks green with their own printed counts, `scripts/validate.sh` PASS with a stamp taken
  on the clean committed tree (`TMPDIR` own; no sibling harness running; G8 is the box's reading —
  quote the series and the parent alone). A check's `ok` count is a property of its source: quote
  the run after its last edit.
- The machine's readings are unmoved against `0d98cd1e` (re-taken in S1): corpus
  `317 500 / 317 500`; folds (Debug `boot --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop
  1121, mono `f51dbedf… / fd8dcfd0…` desktop 891; wake chains `404ac1b1…` (7 134 899 wakes) /
  `166b6399…` (218 858 wakes); `G8_BUDGET` 11.50, `G8_SLACK` 0.6 — **no bless is owed** (analysis
  only).
- The project side stays outside `the-st`: extend `/opt/data/the-st-analysis/rick-dangerous/` —
  `disks/`, `work/` (unpacked image, probes, depacks), the reversible-C project(s), the analysis
  JSONs, the session store and the report stay out of the-st.
- Record: `docs/handoffs/the-st-480-after-s2-reversible-c.md`, with the witnesses table, the counts
  from the run (functions, statements, verified equal, lint clean), what was filed, the traps that
  were real. Commit messages through `-F <file>`, never `-m` with backticks; check
  `git show --stat HEAD` after every commit.

## 4. Traps

1. **The base is `0x0157D4`, not `0x015BD4`.** #431's decompile at `0x015BD4` is `$400` high (its
   entry `0x015BF0`, stub source `0x015D3E`, `jmp 0x015D3C` are really `0x0157F0`, `0x01593E`,
   `0x01593C`); the S1 brief's "$200" was wrong too. Settle a base from the RAM dump delta, not from
   the phase map (`RICK.DAT`'s phase-5 DMA destination `$015BD4` is `base + 0x400`).
2. **The stub runs at `$0FFF00`** (`Physbase()+0x7F00`, last 256 B of 1 MiB), not `$0FFFF00`; its
   copy source is `0x01593E`, 49 bytes.
3. **The unpacked image is already a GEMDOS PRG** (`601A` header, tlen 227 246, empty relocation
   stream). No synthetic wrapper, no unpacked-image project kind. `init`/`decompile` take it at
   `--base 0x157d4` directly; the generated `verify` needs `ANALYSIS_CLI=<worktree Release CLI>`.
4. **The entry's closure stops at `jmp $00077F00`** (absolute, no relocation seed). The body at
   `0x015C5A` is not reached; its first 0x100 bytes are a pointer table, entry `0x00CC04`. Do not
   read the block's first 16 bytes as code (`00 00 CB 04 …`).
5. **The "screen" is TOS console text** printed by the entry's `Cconws(0x015864)` — not a bitmap
   asset; the machine waits in `Crawcin` and never reaches the body without a key press (`'t'` or
   any byte sets `d7` only for `'t'` = `0x74`).
6. **Trainer patches**: with `d7 ≠ 0` the stub writes `0x6606` at `0x03E204`, `0x03E130`,
   `0x03E3D8` — three words the staged body then runs with. A decompile of the staged body must say
   which of the two word states it decoded (untouched block vs staged copy).
7. **The packed `RICK.DAT` round-trips as a PRG** (4 functions, payload as data) — a byte-identical
   rebuild does not need a packer (#478); do not re-derive the payload as code. The unpacked project
   is for understanding.
8. **Every check count and constant is from its own run**, never arithmetic; `grep -c '^  ok  '`,
   not `&&`-chained through `grep -c` (it exits 1 on zero); the brief's bar figures are re-taken on
   the tip (the S1 brief carried `c2602eb1` figures that #467 had already moved).
9. **Quick readings are cheap on purpose** — do not run `scripts/validate.sh` unless code lands;
   the boots (3 min each) only if you need to re-quote the bar.
10. **Owner images and derived game code never enter the-st** (`disks/`, `work/`, the project's C,
    the analysis JSONs belong to `/opt/data/the-st-analysis/rick-dangerous/`).
11. **A sibling writes `origin/main` too**: `git fetch` before writing the brief/record, again
    immediately before pushing; a rejected push of a docs commit is usually a sibling's copy of the
    same file — check, drop, and say which file is the authority.
12. **Keep the measured facts straight**: the base, the unpacked range, the stub's 49 bytes at
    `0x0FFF00`, the body's `0xDCD2` longwords and the string addresses in the skill's `formats.md`
    are S1's RAM readings; if a sitting re-measures them differently, correct the skill in place
    (revise, no append-only addendum).

## 5. Reading list

- **#477** body (the campaign map S1–S7) and `docs/handoffs/the-st-477-after-s1-the-unpack.md`
  (S1 record); `/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md` (the measurements
  with the commands).
- `design/game-revival.md` (the pipeline, what S1 measured, the missing-tooling register) and
  `.hermes/skills/the-st-game-revival/` (`SKILL.md`, `references/process.md`, `formats.md`,
  `tooling-gaps.md`, `witnesses.md`).
- `#431` — `docs/handoffs/the-st-431-after-agent-kit.md` and
  `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md` (the `RICK.PRG` project, the phase
  map — read with the `$400` base correction).
- `design/analysis-toolchain.md` §5 (the reversible C), §7.3 (project shape), §7.4 (process), §9
  (checks); the skills `the-st-disk-analysis` (naming with evidence, recipes, pitfalls) and
  `the-st-analysis-toolchain` (boundaries, envelopes, reversec rules).
- `#460` (real-PRG round trip), `#456` (the code/data seed gate), `#461` (catalogue sugars) — the
  reversible-C facts the body will hit.
- `#478` (the rebuild: volume writer, `.st` encoder, `rebuild` verb — S5) and `#479`
  (`analysis-cli depack` — S1 residue): independent tooling tickets that move no machine code; the
  parallel alternatives if a second session runs.
