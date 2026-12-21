# #477 — Rick Dangerous, sitting 1 (S1) — the after-record

**Record written 2026-12-21 by the session that executed S1 from
`docs/handoffs/the-st-477-rick-dangerous.md`.** Base **`0d98cd1e`** (the #467 after-record). The S1
brief was written on `c2602eb1` and #467 landed in between, moving `src/TheST.Machine`, `tools/` and
`tests/`; the brief's §4 bar figures (`654642d0… / 7288a4c4…` desktop 1124, mono
`309aa22f… / 3ce6c8c7…` desktop 894, wake chains `8b1fabdb…` / `7cc4be79…`) were therefore stale —
every reading below was re-taken on `0d98cd1e` and the S2 brief carries these figures instead.

**Landed docs-only, one docs commit on branch `477-rick-dangerous` off `0d98cd1e`** (PR #481): no
source file moved — `design/game-revival.md`; `.hermes/skills/the-st-game-revival/` (`SKILL.md` +
`references/{process,formats,tooling-gaps,witnesses}.md`); the README row; all 11 `the-st-*` skills
mirrored from the profile into `.hermes/skills/`; the S1 brief rewritten as the closing state
(`the-st-477-rick-dangerous.md`); the successor brief `the-st-480-rick-dangerous-s2.md`; the #431
record correction; this record. No code landed, so the full gate was not owed and not run (below).

## What landed, per ask (A1–A4)

| ask | what |
|---|---|
| **A1** — the two-image disposition | the target `05a43357dff2f9ab.st` confirmed (sha256 `05a43357…f580`, 368 640 B, 80×1×9×512, boot checksum `$6EB0`, 4 files, 0 diagnostics). The `.stx`'s garbage volume is **the protection, not a `Volume`/STX defect**: every descriptor payload is returned as the file stores it (survey boot bytes = track 0 sector 1 descriptor payload byte-for-byte; root garbage = descriptor payload at logical offset 5632), the file has no FAT12 signature, and its boot sector is the copylock's loader (`Getbpb`/`Rwabs` reads logical sectors 482/484/486/488 = track 48 sectors 3..10 two at a time to `_membot`; track 48 sector 3 starts `60 00 00 88`). Protection recorded, not bypassed; no ticket filed. Disposition in `design/game-revival.md` §4.1 and the skill's `references/formats.md` §2 |
| **A2** — the unpack | `RICK.DAT` loads at **`0x0157D4`** (text `0x0157F0`; #431's `0x015BD4` was `$400` high; base page `0x0156F0` has `p_tbase = 0x0157F0`). The Medway Boys / Zippy packer reversed from the 552-byte loader and documented (`formats.md` §1); re-implemented file-only at `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`. Output `rick-unpacked.prg`: 227 278 B, sha256 `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`, a standard GEMDOS PRG (`601A`, tlen `0x377AE` = 227 246, dlen/blen/slen 0, empty relocation stream `00000000`); load base `0x0157D4`, text `0x0157F0..0x04CF9E`; **decoded text == RAM at `0x0157F0` at frames 1200 and 1600, 0 diffs**. `init`/`decompile --base 0x157d4`: 1 function `sub_000157F0`, 19 instructions, 16 statements (tier 1/2/3 = 3/11/5), 72 code bytes of 227 246, unknown 227 174 (`0x015838..0x04CF9E`, reason `decodes but is not reached from the entry or a seed`); `compile --verify` `equal: true` (header 28/28, text 227 246/227 246, data 0/0, reloc 4/4; rebuilt sha = `3401459f…`). The packed `RICK.DAT` itself round-trips at `--base 0x157d4` too (177 instructions, 4 functions, 552 code bytes, 99 178 payload bytes as data; `equal: true`; rebuilt sha = `f5d3676b…`). Strings located: `THE MEDWAY BOYS` `0x0158C8`, `Present` `0x01594A`, `RICK DANGEROUS+` `0x01599A`, `Cracked, Packed and Trained by` `0x015A11`, `>>>   ZIPPY   <<<` `0x015A58`, `Press 'T' for Trainer` `0x015ABD`, `Greetings to :` `0x015B34`; entry's `Cconws` text `0x015864`. The body S2 must bring into C: entry `0x0157F0` → `Cconws`/`Crawcin` (`'t'` = `0x74` → `d7`) → 100-byte stub `0x015838` copied to `0x00077F00` → copies `0xDCD2` longwords from `0x015C5A` to `0x0000CB04` (trainer patches `0x6606` at `0x03E204`, `0x03E130`, `0x03E3D8`) → `jmp $0000CC04` |
| **A3** — the process kernel | `design/game-revival.md` (pipeline: 13 steps, each command/witness/format; the S1 measurements table; missing-tooling register; campaign map). `.hermes/skills/the-st-game-revival/` — `SKILL.md` + `references/process.md`, `formats.md`, `tooling-gaps.md`, `witnesses.md`; `.hermes/skills/README.md` rows and refresh block; profile copy `/opt/data/skills/the-st-game-revival/` identical (`diff -rq` empty). All `the-st-*` skills mirrored: 11 dirs in `.hermes/skills/`, profile vs repo `diff -rq` empty |
| **A4** — the filings | **#478** — the rebuild: FAT12 volume writer, `.st` encoder, `rebuild` verb, `check-rebuild`, `validate.sh` row (S5; body carries the measured read-only members and the packed-`RICK.DAT` round trip). **#479** — `analysis-cli depack` (the Medway decoder in the tree) + `check-depack` + `validate.sh` row (S1 residue). **#480** — the S2 sitting ticket, brief `docs/handoffs/the-st-480-rick-dangerous-s2.md` committed beside this record. All three claimed (`--add-assignee @me`). The unpacked-image project-kind ticket was **not** filed: S1 did not need it — the unpacked image carries its own GEMDOS PRG header and `init`/`decompile` take it directly |

## Witnesses (S1; base `0d98cd1e` = docs commit's source tree)

| witness | reading |
|---|---|
| quick readings (fresh worktree, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok` — same counts as the brief expected |
| corpus (`cpu-tests --corpus mame`) | `317,500 / 317,500 passed, 0 failed`, 127 opcode files, 1 389 374 bus cycles |
| folds (`boot --frames 1400`, Debug) | colour digest `90dd15a9…` / stream `d9c67e7d…`, desktop 1121, 68 221.3 pops/frame, 58 631 007 batches; mono (`--monitor mono`) digest `f51dbedf…` / stream `fd8dcfd0…`, desktop 891, 66 575.3 pops/frame, 53 357 076 batches — mono exits 1 with G5/G6 red against the colour catalogue and G8 not measured in Debug (inherited) |
| wake chains | `check-scu-trace` boot chain 7 134 899 wakes, sha256 `404ac1b1…`; `check-mfp-trace` boot chain 218 858 wakes, sha256 `166b6399…` (scripted goldens `1a9f8e70…` / `4a096172…`) |
| source tree (sha256 of `git ls-tree -r <rev> -- src tools tests '*.sln'`) | `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc` on `0d98cd1e` and on the docs commit; `git diff --stat 0d98cd1e HEAD -- src/TheST.Machine` empty |
| probe (`--frames 2600 --ram-at 800,1200,…,2600 --no-digest`) | 17 s; `pc e13ca2`, 12 731 312 instructions; screen at `0x0F8000` 1 080 non-zero bytes at frame 800 → 7 180 from frame 1200 to 2600 (sha `b5a3c52c59cf…` stable) |
| unpack (the sharpest proof) | `depack-rick.py RICK.DAT` → 227 278 B, sha256 `3401459f…`; decoded text (227 246 B) == RAM at `0x0157F0` at frames 1200 and 1600, **0 diffs** |
| decompile / verify (unpacked) | 1 function, 19 instructions, 16 statements (3/11/5), 72 code bytes / 227 246, unknown 227 174 (`0x015838..0x04CF9E`); `compile --verify` `equal: true`, rebuilt sha = `3401459f…` |
| packed `RICK.DAT` round trip | 177 instructions, 4 functions, 552 code bytes, 99 178 payload bytes as data; `compile --verify` `equal: true`, rebuilt sha = `f5d3676b…` |
| `.stx` boot (`boot --floppy …stx --frames 800`) | never reaches the desktop; pc `$E13CA2`, 30 disk commands, 28 interrupts, 0 dropouts, fdc track 54, exit 2 |
| `.stx` reader check | logical 800-sector descriptor-payload concatenation 409 600 B, sha256 `2234febff9ceb60e6749dc2054810c7c413afb715e3e735959d2f11da196dcb0`; survey boot bytes == track 0 sector 1 payload; root diag entry cluster 994/size 113 514 815 == payload entry 2 |
| `the-st-*` mirror | 11 skills in `.hermes/skills/`; each vs its profile source `diff -rq` empty |

**The sharpest proof** is the byte-for-byte comparison of the re-implemented depacker's output text
with the machine's own RAM (227 246 B, 0 diffs at frames 1200 and 1600). `compile --verify`
`equal: true` on `rick-unpacked.prg` is the second witness — a round trip passes a wrong decode too.

## The bar as it stands

- **Docs-only landing**: the compiled-source tree sha256 is `b67dd0fb…` on both `0d98cd1e` and the
  docs commit (compiled sources byte-identical); `git diff --stat 0d98cd1e HEAD -- src/TheST.Machine`
  empty. `scripts/validate.sh` and `scripts/cpu-shape-check.sh` were **not** run — the brief's bar
  owed them only if code landed, and no code landed; the quick readings and the machine's own
  readings above were re-taken directly on `0d98cd1e` and match the script's constants.
- **The brief's §4 figures were superseded by #467** and re-taken here: `scripts/cpu-shape-check.sh`
  on the tip reads `EXPECT_DIGEST=90dd15a9`, `EXPECT_STREAM=d9c67e7d`, `EXPECT_DESKTOP=1121`,
  `EXPECT_MONO_DIGEST=f51dbedf`, `EXPECT_MONO_STREAM=fd8dcfd0`, `EXPECT_MONO_DESKTOP=891`,
  `G8_SLACK=0.6`, `G8_BUDGET=11.50`; the wake goldens are `404ac1b1…` (7 134 899 wakes, SCU) and
  `166b6399…` (218 858, MFP). The colour and mono boots above match those constants; **no bless is
  owed** (analysis only).
- **Record of the commit**: one docs commit off `0d98cd1e` on branch `477-rick-dangerous`, pushed and
  merged as `Merge #477: …` (PR #481); this record is that commit (the base sha and the source hash
  are the proof it moved no source).
- **Left open** (with tickets): S2 #480 (next sitting, brief committed), #479 `depack` verb, #478 the
  rebuild, S3/S4/S6/S7 named in #477.

## Findings beside the ticket, with disposition

1. **#431's `RICK.DAT` base was `$400` high** (`0x015BD4` vs the RAM reading `0x0157D4`; entry
   `0x015BF0` vs `0x0157F0`; stub source `0x015D3E` vs `0x01593E`), and the phase-3 read to
   `$0159D4` is `RICK.DAT[0x200:0x400]` (not `AUTO\RICK.PRG`'s load). Fixed in the analysis record
   (`analysis/s1-unpack.md`), `design/game-revival.md`, the skill (`formats.md`, `process.md`), the
   S2 brief's traps, and a correction block in `docs/handoffs/the-st-431-after-agent-kit.md`. The S1
   brief's trap also said `$200` — corrected (`$400`).
2. **The substub runs at `0x0FFF00`** (`Physbase() + 0x7F00` = 0x0F8000 + 0x7F00, last 256 B of
   1 MiB), not `$0FFFF00`; fixed in skill/design/briefs. Its copy source is `0x01593E`, 49 bytes.
3. **The unpacked image needs no wrapper**: it is a GEMDOS PRG (`601A`) — the brief's A4.2 condition
   was false, no project-kind ticket filed (design register says **not needed**).
4. **The depacker format is written down** (skill `formats.md` §1) and re-implemented file-only; the
   in-tree decoder + witness filed **#479**.
5. **The rebuild tooling** filed **#478** with the measured state (read-only `Volume`, no `.st`
   writer, no `rebuild` verb) and the fact that packed `RICK.DAT` round-trips as a PRG (payload as
   data) — the byte-identical rebuild needs no packer.
6. **All `the-st-*` skills are mirrored in `.hermes/skills/`** (11, `diff -rq` empty) and the README's
   refresh block now lists all of them with the real profile path (`/opt/data/skills`, categories
   flattened into the repo).
7. **Next sitting filed and claimed in the same turn**: #480 (S2) with its brief
   `docs/handoffs/the-st-480-rick-dangerous-s2.md`; #478/#479 also assigned.
8. Not a ticket: the `.stx` disposition (protection, documented); the missing-tooling entry
   "unpacked-image project kind" (not needed).

## Traps that were real

1. **The base hint in the phase map is not the base**: phase-5 DMA destination `$015BD4` is
   `base + 0x400`; the RAM file-offset delta is the reading (`0x0157D4`). The brief said `$200` — it
   is `$400`.
2. **`Physbase() + 0x7F00` is `0x0FFF00`** on this 1 MiB machine (0x0F8000 + 0x7F00), not
   `$0FFFF00`; the stub's 49 bytes sit at the last 256 bytes of 1 MiB. Its copy source is `0x01593E`.
3. **The screen is TOS console text**: the entry's `Cconws(0x015864)` paints the cracktro with ESC
   sequences and the `*`-bordered text; the machine then parks in `Crawcin` at pc `$E13CA2` — not a
   hang, not a bitmap asset.
4. **The unpacked image carries its own PRG header** (`601A`, empty relocation stream): `init`
   `--prg rick-unpacked.prg --base 0x157d4` works directly; no synthetic wrapper, no project kind.
5. **`./verify` needs `ANALYSIS_CLI`**: the generated script execs `${ANALYSIS_CLI:-analysis-cli}`;
   the CLI is not on PATH — set it to the worktree's Release binary.
6. **The depacker's `d5` XOR accumulator is dead** (written three times, read never): a
   re-implementation that ignores it reproduces RAM byte-for-byte; do not "repair" it.
7. **The brief's bar constants were stale**: `c2602eb1`→`0d98cd1e` landed #467 (CPU/SCU), so the
   folds, wake chains and G8 constants moved before the sitting began; re-take them from
   `scripts/cpu-shape-check.sh` on the tip, never from an older brief.
8. **A mirror is a full replacement**: `rm -rf <target> && cp -a <profile>/<skill> <target>`; the
   README block does that for all 11. (A `rm -f "$R" -rf` flag order deleted the whole directory in
   this session; restored from git before the commit — the tree never carried the loss.)

## The commits

- This docs commit on branch `477-rick-dangerous` off `0d98cd1e` (the only commit of the landing):
  `design/game-revival.md`, `.hermes/skills/the-st-game-revival/` (5 files),
  `.hermes/skills/README.md`, the mirrored `the-st-*` skills (11 directories),
  `docs/handoffs/the-st-477-rick-dangerous.md` (closing state),
  `docs/handoffs/the-st-477-after-s1-the-unpack.md` (this record),
  `docs/handoffs/the-st-480-rick-dangerous-s2.md`,
  `docs/handoffs/the-st-431-after-agent-kit.md` (correction block).
- PR #481, merged as a merge commit (`Merge #477: …`); the branch head is the landed tip after the
  merge commit.
