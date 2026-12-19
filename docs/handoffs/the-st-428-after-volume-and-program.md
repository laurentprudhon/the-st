# #428 — after-record: the volume and the program: FAT12, PRG relocations, the annotated disassembly and the CFG

Written 2026-12-19 on the owner's host (WSL), off `origin/main` at `40ff08c0` (after #434 and #436).
Branch `428-volume-and-program`; two commits before this record: `852021c4` (S3's code and
witnesses), `142afa66` (merge of `origin/main`); this record and `the-st-429-reversible-c.md` are
the docs commit.

## What landed

- `852021c4` — **S3**: `TheST.Emulator.Analysis` with the FAT12 volume (`Volume`: chains,
  subdirectories, extraction, boot/BPB report, `VolumeDiagnostic` rows), the big-endian program
  reader (`PrgFile`: header, slices, DRI symbols, the `1`-byte relocation rule, `ApplyRelocations`),
  the annotated disassembly (`InstructionReader`/`InstructionEncoder`, `Annotator`, `TrapTable`,
  `HardwareRegisters`, `LowMemoryMap`, `SymbolTable`), the recursive CFG (`ControlFlow`:
  functions/blocks/edges/jump tables/strings/coverage) and the six-verb `tools/analysis-cli`
  (`survey`, `files`, `extract`, `prg`, `disasm`, `cfg`) in `TheST.sln`. Witnesses:
  `tools/validation-harness/CheckVolume.cs` (60 `ok` rows) and `CheckDisasm.cs` (50 `ok` rows),
  dispatched from `Program.cs` and wired as two rows of `scripts/validate.sh` after the #427
  debugger row.
- `142afa66` — merge of `origin/main` (`40ff08c0`), bringing #436 (the CPU view contracts moved to
  `CoreView.cs`; the dissection bench builds again) and #434 (the SCU's stale burst cursor) into the
  tree the gate and shape check graded.

## The two checks can fail

Both new checks were proven to fail before the final run by mutating their own fixtures and
restoring them: `check-volume` printed 2 `FAIL` rows when the expected boot checksum was changed
from `$1234` to `$1235`; `check-disasm` printed 3 `FAIL` rows when the expected `move.l` text was
changed to `#\$00123457`.

## Witnesses

| witness | before (parent `c31d4bdb` / `40ff08c0`) | on `142afa66` (clean tree) |
|---|---|---|
| `dotnet build TheST.sln -c Debug` | green | **0 warnings, 0 errors** |
| `dotnet build TheST.sln -c Release` | green | **0 warnings, 0 errors** |
| `check-loader` | 120 `   ok ` | **120 `   ok `** |
| `check-debugger` | 36 `  ok  ` | **36 `  ok  `** |
| `check-machine-api` | 33 `  ok  ` | **33 `  ok  `** |
| `scripts/check-layers.sh` | 16 `   ok ` | **16 `   ok `** — Host → Emulator → Machine, no edge up |
| `check-volume` | did not exist | **PASS, 60 `  ok  ` rows** |
| `check-disasm` | did not exist | **PASS, 50 `  ok  ` rows** |
| `scripts/validate.sh` | #427 last gate `runs/20261219T190039Z` G8 7.15 ms | **PASS, `runs/20261219T232029Z`** — G8 **7.35 ms** of 20.03 (budget 7.50, desktop 6.73), n 1329, **38 572.2 pops a frame**; boot desktop **939**; G1/G2 6 255 506 digest words identical; G5/G6/G9 and both chip witnesses green |
| folds (`cpu-shape-check.sh`) | `6b42ff6e… / 859b4816…`, desktop 939 | **same**, 38 572.2 pops a frame |
| mono fold | `bba91c42… / 1bcfebfc…`, desktop 929 | **same**, 8 374 555 instructions, 41 207.8 pops a frame |
| `cpu-shape-check.sh 40ff08c0` | — | **PASS, all five verdicts** (`runs/20261219T234333Z/shape`): corpus 317 500 / 317 500 state and exact-clock; G8 parent 7.57 / 7.47 / 7.41 vs child 7.35 / 7.31 / 7.37 ms, median **−0.08 ms** on the desktop window (390 vs 390 frames a side), pops 38 572.2 both; interface cpu-surface frozen, comment-states 0, gen.py Sync+Folded Release build ok |

The first full gate run (`runs/20261219T215105Z`) read G8 7.58 ms while sibling #434's gate ran on
the same box; a later attempt (`runs/20261219T225939Z`) failed G9/G2 because the worktree's
accumulated `run.digest`/`run.stream` files filled the disk at 20 GB. Both runs' bulk files were
removed; the stamped clean run above is the record's gate.

## Questions settled (the issue's two)

1. **The volume reader's rules.** Endianness is two islands: the BPB/FAT12/directory reader is DOS
   little-endian (`DiskImageLoader.DecodeBpb` is used, never re-read), and `PrgFile` is the separate
   big-endian reader (header, DRI symbols, relocation longwords and instruction words). FAT12 chains
   end at `$FF8`–`$FFF`, `$FF7` is `BadCluster`, `$000`/`$001`/out-of-range links are broken,
   cycles/truncations/depth limits are named `VolumeDiagnostic` rows, and the first FAT copy is
   walked while the second is compared and reported (`FatCopiesAgree`/`FatCopyMismatchOffset`).
2. **The annotation model.** `TrapTable`, `HardwareRegisters`, `LowMemoryMap` and `SymbolTable` live
   in `TheST.Emulator.Analysis.Annotations` (Emulator data, never Machine knowledge), with XBIOS
   selectors stored as decimal and formatted hex only at output. The annotator reads each site's own
   shape: GEMDOS's pushed word before `trap #1`, AES/VDI's `d0.w` assignment before `trap #2`,
   BIOS/XBIOS's inline selector word after `trap #13/#14` (and the pushed-word shape too — see
   below). The listing prints concrete addresses and symbol/trap/hardware/vector anchors, never
   `<label>`.

## Findings beside the ticket

- **The PRG header's `absflag` is at offset 26, not 24.** The brief's `22/24` would read the high
  half of the unsigned long `flags` (offsets 22–25) as `absflag`, so a file with flags `0x00000001`
  would look absolute. `PrgFile` follows EmuTOS's `PGMHDR01`: five longs at 2/6/10/14/18, `flags`
  (unsigned long) at 22, `absflag` (word) at 26 — asserted by `check-volume`'s header row.
- **BIOS/XBIOS selectors are pushed before `trap #13/#14` in EmuTOS's own bindings**
  (`include/biosbind.h`, `include/xbiosbind.h`: `move.w op,-(sp); trap #13/#14`), while the brief
  describes them as the inline word after the trap. S3 follows the ticket's inline-selector witness
  and also accepts the pushed-word shape; the witness uses inline as specified, and the reading is
  recorded here for the next session.
- **The inherited red on `cpu-shape-check`'s interface row** was #436 (`tools/cpu-dissection` did
  not link `ChipView.cs`/`MachineView.cs`); it was fixed in `b2eb31bd` and is green on the merged
  tree. No new ticket was needed.
- No machine path moved: `src/TheST.Machine` is untouched by S3's commit; the shape check's folds,
  mono fold, corpus and G8 agree with the blessed constants.

## Traps that were real

1. **A branch target discovered after a block was already decoded split a block silently.** The
   first CFG builder built blocks in one pass and lost the `rts` block at `$1000E` (a `bra` target
   discovered after the `$1000C` block had consumed it) — 7 blocks instead of 8. The builder now
   decodes reachable instructions and leaders first, then cuts maximal straight-line blocks.
2. **`ExtractAll` combined the full relative path with a directory that was already nested**
   (`AUTO/DATA/AUTO/DATA/NEST.TXT`); the nested writer now joins `File.Name` under its current
   directory and records the normalized relative path.
3. **The generic `--out` option collided with `extract --out <dir>`**; the CLI strips the global
   payload `--out` only for the non-`extract` verbs.
4. **The `1`-byte relocation rule and the initial offset.** The first 4-byte offset is the first
   fixup; `1` advances 254 bytes with no fixup (and does not validate until a later fixup lands);
   the fixture's run of `1`s asserts the independent fixup count and the absence of the invented
   `+254` offset.
5. **Disk hygiene on the shared host.** Two gate attempts were spent on a sibling's G8 contention
   and on a full `/opt/data` from accumulated run artefacts; the clean gate ran alone after
   `find runs -type f \( -name run.digest -o -name run.stream -o -name run.batches -o -name run.tail \) -delete`.

## The bar as it now stands

- Debug and Release builds: **0 warnings, 0 errors**; the `analysis-cli` project is in `TheST.sln`.
- New checks green with their own counts: **`check-volume` 60**, **`check-disasm` 50**; existing
  rows unchanged: **loader 120, debugger 36, machine-api 33, layers 16**.
- Full gate: **PASS** on `142afa66`, clean tree, `runs/20261219T232029Z` (`G8 7.35 ms` of 20.03,
  desktop 6.73, n 1329, 38 572.2 pops/frame, boot desktop 939).
- `scripts/cpu-shape-check.sh 40ff08c0`: **PASS**, all five verdicts
  (`runs/20261219T234333Z/shape`); folds `6b42ff6e… / 859b4816…` desktop 939 and mono
  `bba91c42… / 1bcfebfc…` desktop 929 unchanged; corpus 317 500 both columns.

## Next

**S4 #429 — the reversible C: the language, the decompiler, the compiler and the round-trip gate.**
The successor brief is `docs/handoffs/the-st-429-reversible-c.md` (written here; no sibling had
filed one at landing time). #430/#431 remain on the #425 map; #434 is closed by its own record.
