# #480 — Rick Dangerous sitting 2 (S2) — the after-record

**Record written 2026-12-21 by the session that executed S2 from
`docs/handoffs/the-st-480-rick-dangerous-s2.md`.** Base **`dfe5d75a`** (the S2 brief re-taken on
`c3c413a7`); sources identical to `0d98cd1e` (compiled-source tree sha256
`b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc` on all three). The brief's
quick readings were re-taken on the fresh worktree build before any edit and matched its expected
counts; the machine's own readings are unmoved because the compiled sources are byte-identical to
`0d98cd1e`'s (the tree hash above), so no boot was needed and no bless is owed.

**Landed docs-only, one docs commit on branch `480-rick-dangerous-s2` off `dfe5d75a`** (PR
#484): `design/game-revival.md` (§4.3 and the register/format rows), the skill
`.hermes/skills/the-st-game-revival/` (`references/process.md`, `references/witnesses.md`; profile
copy mirrored, `diff -rq` empty), the successor brief `docs/handoffs/the-st-483-rick-dangerous-s3.md`
and this record. No source, tool or test file moved: `git diff --stat dfe5d75a HEAD -- src/TheST.Machine`
empty; the compiled-source tree sha256 equals `b67dd0fb…`; `scripts/validate.sh` was not owed and
not run (docs-only, analysis-only).

## What landed, per ask (1–3)

| ask | what |
|---|---|
| **1 — the game's reversible-C project at scale** | The body block at `0x015C5A..0x04CFA2` (226 120 B, sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`, cut from `rick-unpacked.prg` at file offset 0x486) is the game the stub copies `0xDCD2` longwords to `0x00CB04`; its first 0x100 bytes are a header/pointer table (self `0xCB04`, screen `0x78000`, entry `0xCC04`, `0x38238`, `0x44E3C`), entry `0x00CC04` = `jmp $0003F816`. **Targeting settled**: `init work/body-project --rom work/body-015C5A.bin --base 0x00cb04 --symbols work/body-seeds3.sym` — the block is a flat memory image, the `rom` manifest shape fits it, the game entry is a `T` symbol seed (the manifest `entry` records the image base `0x00CB04`, a recorded deviation). **31 seeds**: entry `0x00CC04`, the 25 unique pointers of the entity handler table `0x3C6CC` (loaded at `0x3CC5E`), the 4 callbacks built by `lea a2` + `jsr (a2)` (`0x3DA68`, `0x3DAA2`, `0x3EC20`, `0x3EC32`), and `0x3C850` (unreferenced routine, `movem` prologue/rts). Census: **4 565 instructions, 4 563 statements, 129 recovered functions (132 placed in `./verify`), code 17 640 B, data 208 480 B (CFG unknown 208 443 B), tiers 1/2/3 = 1 516 / 3 034 / 15** (1 OsCall over 3 instructions — GEMDOS Super at `0x3F816` — and 12 MachineIdiom statements), 31/31 symbols resolved. `./verify`: **`equal: true`** on the whole 226 120 B image, rebuilt sha256 = `e4afba32…`, **132 functions all equal**. Named with evidence: session store `05a43357dff2f9ab.json` gained **157 body names** (93 function, 35 data, 29 variable; 163 total with #431's six), `session --store /opt/data/the-st-analysis/store --lint` → **163 names, 163 accepted, clean true, 0 flagged**. C project: 93 functions + 11 `d_` blobs (whose extent is the named object) renamed in `decl/declarations.c` + `src/statements.c`; `./verify` re-run `equal: true` |
| **2 — the naming workflow** | `design/game-revival.md` §4.3 (body targeting, seeds, census, naming counts, C/store split) + §5 register row (entry-seed deviation, not needed) + §6 body-block format line. Skill `the-st-game-revival/` `references/process.md` §0 paths, §4.1 targeting the body (commands, seed discovery/gate, counts, deviation), §5 naming at scale (store schema/evidence/kinds, merge/lint, applying renames, blob-extent rule); `references/witnesses.md` new S2 witness table + sharpest proof. Profile copy identical |
| **3 — the record, the next ticket and brief** | this record; **#483** filed (Rick Dangerous sitting 3 — the assets) and claimed (`--add-assignee @me`); brief `docs/handoffs/the-st-483-rick-dangerous-s3.md` committed beside it (asset anchors, commands, bar, traps, reading list) |

## Witnesses (S2; base `dfe5d75a`, source tree = `0d98cd1e`'s)

| witness | reading |
|---|---|
| quick readings (fresh worktree, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok` — same counts as the brief expected |
| body block (`work/body-015C5A.bin`) | 226 120 B, sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`; file offset 0x486 of `rick-unpacked.prg`, source address `0x015C5A` |
| **sharpest proof** — `compile --verify` | `equal: true`, image 226 120 / 226 120, `firstDifference: -1`, rebuilt sha256 `e4afba32…` = the block's; 132 placed functions all equal (before and after the renames) |
| decompile census (`--symbols work/body-seeds3.sym`) | 4 565 instructions, 4 563 statements, 129 recovered functions, code 17 640 B, data 208 480 B, unknown 208 443 B, tiers 1/2/3 = 1 516 / 3 034 / 15, 31/31 symbols resolved, sugar classes OsCall 1/3 + MachineIdiom 12/12 |
| seed list | 31 `T` rows: `00CC04`, `03D442 03DA54 03DA8E 03DC32 03E646 03E694 03EBF8 03EC0C 03ECCE 03ECD6 03ECDE 03ECE6 03ED48 03EF88 03EFAA 03EFCC 03EFDE 03F000 03F022 03F034 03F056 03F078 03F08A 03F0AC 03F0CE`, `03DA68 03DAA2 03EC20 03EC32`, `03C850` |
| session store lint | `05a43357dff2f9ab.json`: 163 names (94 function, 35 data, 29 variable, 3 trap, 1 struct, 1 label) = 163 accepted, `clean: true`, 0 flagged; S2 added 157 (93/35/29); the 6 loader names kept |
| project renames + verify | 93 functions + 11 `d_` blobs renamed in both C files; `./verify` re-run: `equal: true`, rebuilt sha256 unchanged `e4afba32…` |
| source tree | `git diff --stat dfe5d75a HEAD -- src/TheST.Machine` empty; `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` = `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc` (same on `dfe5d75a`, `0d98cd1e`, `c3c413a7`) |
| quick checks not run | `scripts/validate.sh` and `scripts/cpu-shape-check.sh` not run — the brief owes them only if code lands, and no code landed; machine readings stand because the compiled sources are byte-identical to `0d98cd1e`'s (tree hash) |

**The sharpest proof** is the whole-block round trip: `compile --verify` rebuilt the 226 120-byte
image byte-identically with all 132 placed functions equal after the renames — a wrong seed, name
or type would move a statement's bytes and be reported at its address.

## Findings beside the ticket, with disposition

1. **The `rom` manifest records `entry = loadBase` (`0x00CB04`), not the real entry `0x00CC04`.**
   Not a defect for this title: the entry is a `T` seed and `game_entry` is the first placed
   function. Recorded as a deviation in `design/game-revival.md` §4.3/§5 and the skill; no ticket
   filed (no `--entry` needed).
2. **Pointer scans need the storage-site and code-range filters.** The trial gate alone accepted
   `0xCB84`/`0xCC00` (zero bytes decoding as `ori.b #0,d0`), data ASCII (`0x3B444` etc.) and
   operand immediates (`0x3AED8` inside `bset.b #7,$3AED8`, `0x3E048` inside a move). The settled
   filter (storage site outside decoded instruction bytes, target inside `0x367DA..0x3FB72`, gate
   trial decode) left exactly the 31 seeds. Documented in `references/process.md` §4.1 and the
   traps; no ticket (tooling already sufficient).
3. **Four real entries are not table data**: `lea a2, fn` + `jsr (a2)` at `0x3DA68`, `0x3DAA2`,
   `0x3EC20`, `0x3EC32` — found in the statements; documented in the skill; no ticket.
4. **`0x3C850` is unreferenced code** (movem prologue/rts, entity dirty-flag clear) seeded from the
   trial gate; documented in the skill; no ticket.
5. **Naming pass at scale**: 157 names (93 function, 35 data, 29 variable) with body-fact
   evidence; 163 total, lint clean. `design/game-revival.md` §4.3, `process.md` §5 and
   `witnesses.md` updated. The C renames 93 functions and 11 `d_` blobs; names inside larger blobs
   stay literals until a retype pass (recorded).
6. **Next sitting #483 (S3 assets)** filed and claimed in the same turn, with its brief
   `docs/handoffs/the-st-483-rick-dangerous-s3.md` committed beside this record. #478/#479 remain
   the parallel alternatives.

## Traps that were real

1. **The body is not a PRG and does not start at its entry**: base `0x00CB04` is the header/pointer
   table; the entry `0x00CC04` (`jmp $0003F816`) is block+0x100 and must be a symbol seed with
   `init --rom --base 0x00cb04 --symbols …`; the manifest `entry` field reads the image base.
2. **A pointer into the code range is not always a function**: data tables point at variables
   (`0x3B1B8..` zeros), and code operand immediates can hold code-looking values. Filter storage
   sites to non-instruction bytes and the target range to `0x367DA..0x3FB72`, then apply the trial
   gate; seeds must be re-gated against the kept set (otherwise a seed inside another's instruction
   slips through).
3. **`--rom` symbols seed the entry but the CFG also seeds calls**: the reachable closure from the
   31 seeds found 129 functions (132 placed with jump-table entries), including functions not in
   the seed list; reusing `work/body-seeds3.sym` reproduces it byte-for-byte.
4. **`d_` blob extent**: the 0x00CC0A blob is 170 960 B of font plus graphics, not just the 4 KB
   font; only whole-blob identities were renamed. Renaming is free but verify after every edit.
5. **Session lint is strict about evidence**: an empty or `-` evidence, non-hex address, duplicate
   address with another name, or kind outside the closed set flags and exits 1; 163/163 clean.
6. **The quick readings are the brief's, not the tree's**: matched `64/50/102/48/54/42/18` on the
   fresh build; no code landed so `validate.sh` not run, and the compiled-source tree hash proves
   the machine readings are unchanged.

## The bar as it stands

- **Docs-only landing**: `src/TheST.Machine` diff empty; compiled-source tree sha256 `b67dd0fb…`
  on `dfe5d75a` and the docs commit; quick readings above re-taken on the fresh Debug build;
  `scripts/validate.sh` not run (no code); **no bless owed**.
- **Project side outside `the-st`**: `/opt/data/the-st-analysis/rick-dangerous/` (`work/`,
  `analysis/s2-reversible-c.md`, `analysis/s2-*.json`) and `/opt/data/the-st-analysis/store/`
  (session store) — not in the repo; the owner's image never committed.
- **Record of the commit**: one docs commit off `dfe5d75a` on branch `480-rick-dangerous-s2`,
  pushed and merged as `Merge #480: …` (PR #484); the branch head is the landed tip
  after the merge commit.
- **Left open** (with tickets): **#483** S3 assets (next sitting, brief committed and claimed);
  #478 (the rebuild, S5), #479 (`depack` verb, S1 residue); S4/S6/S7 named in #477; #477 campaign
  stays open.

## The commits

- One docs commit on branch `480-rick-dangerous-s2` off `dfe5d75a`: `design/game-revival.md`,
  `.hermes/skills/the-st-game-revival/references/{process,witnesses}.md`,
  `docs/handoffs/the-st-480-after-s2-reversible-c.md`,
  `docs/handoffs/the-st-483-rick-dangerous-s3.md`; nothing under `src/`, `tools/`, `tests/`.
- PR #484, merged as a merge commit `Merge #480: Rick Dangerous sitting 2 (S2) — the
  game's reversible-C project at scale`.
