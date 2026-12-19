# #427 — S2 after-record: the debugger's views and the sector-read ledger

Written 2026-12-19 on the owner's host (WSL), off `origin/main` at `0aaa7952` (the #424 closing
handoff; `0e9dcaf9`, the #434 brief, landed while this branch ran and changes docs only). Branch
`427-debugger-views`; two commits before this record:

- `ec8e924e` — **the owner's ruling applied**: every debugger-only field/method on a chip class is
  in a partial `Chip.Debug.cs`. The nine `*.View.cs` partials became `*.Debug.cs` (Acia6850,
  Blitter, Controllers, Disk, Floppy, Sound, TimersAndEvents, Video, M68000),
  `SystemControlUnit.View.cs` and `SystemControlUnit.Debug.cs` merged into
  `SystemControlUnit.Debug.cs` (interfaces + `ReadSystemWord`), and the base chip's
  `EngineIndex` moved from `Chip.cs` to `Chip.Debug.cs` (`Chip` is now partial).
- `b848656c` — **S2**: `TheST.Emulator.Debugger` (`MachineDebugger`, `CpuView`, `MemoryView`,
  `DiskView`, `InputView`, `VideoView`, `InstructionText`), `DiskDrive.Debug.cs` (IDriveView.View /
  Track), `Machine.Debug.cs` (MachineView.ReadByte/ReadWord), `CheckDebugger.cs` (36 assertions),
  the `validate.sh` row, and `design/analysis-toolchain.md` §4.1's as-landed block.

## The owner's ruling, applied

> "all the fields and methods you add on chips classes only for the debugger should be separated
> in a partial class Chip.Debug.cs"

`ec8e924e` moves the #426 chip views and the #427 chip reads behind the new naming; no behaviour
moves (renames, one property moved, merged partial). `Chip.Debug.cs`, `DiskDrive.Debug.cs`,
`SystemControlUnit.Debug.cs` and `Machine.Debug.cs` are the debugger-only surfaces; the
`view`-named interfaces stay in `ChipView.cs` / `MachineView.cs`, and the `*.Debug.cs` partial
files implement them.

## Questions settled (the issue's two)

1. **Which views and their names.** Five types in `TheST.Emulator.Debugger`, all reading only
   `MachineView`: `CpuView` (registers, PC/SR, `NextInstruction` from `InstructionText`, stack
   walk), `MemoryView` (dump, word/long/ASCII, search, cell history, base page, screen),
   `DiskView` (FDC/drive state, `SectorLedger`, `Sectors`/`Sector` facts beside the bytes),
   `InputView` (ACIA received bytes with instant/reading PC, vector installs), `VideoView`
   (committed frame when supplied, palette latches, live Shifter state, planar decode).
   `MachineDebugger` owns the five views and the observation loop (`RunTo`, `StopWhen`,
   `ClearLedgers`).
2. **The ledger row and phase map.** One row is
   `SectorReadRow(Instant, Track, Side, Sector, DmaAddress, Pc, Drive = -1, Command = 0,
   Multiple = false)`; `SectorLedger.Phases` groups consecutive rows by issuing PC and contiguous
   DMA range into `PhaseRow(Phase, Pc, Drive, DmaStart, DmaEnd, Tracks, Sides, Sectors,
   FirstInstant, LastInstant, Reads)`. Rows are captured at the read's boundary through a
   `BreakCondition` (the machine's rings carry no PC); the machine gains no record.

## What landed

- **Observation loop** (`MachineDebugger.cs`): `RunTo(long endInstant)` installs its own
  `BreakCondition`, drains the bus/FDC/ACIA records and the vector-write watches at each pause,
  resumes and repeats; the caller's previous `BreakWhen` is restored in `finally`. `StopWhen`
  stops with `Engine.Paused == true` so the caller can read the live views, `Resume()` and call
  `RunTo` again.
- **DiskView**: `DiskView.State`/`Fdc`/`Drive(i)` reads `IDiskView`/`IFloppyView`/`IDriveView`;
  the ledger's row shape above; phases; `SectorFacts` (present, 512 bytes, protection summary,
  track length) from `DiskDrive.Debug.cs`/`TrackMap`.
- **InputView**: received ACIA bytes with their reading PCs (`$FFFC02` data-register reads on the
  bus log) and vector installs at `$118`, `$70`, `$454`, `$456` (memory-write watches).
- **MemoryView**: `BasePage` fields corrected to the GEMDOS PD offsets (`p_lowtpa` 0,
  `p_hitpa` 4, `p_tbase` 8, `p_tlen` 12, `p_dbase` 16, `p_dlen` 20, `p_bbase` 24, `p_blen` 28,
  `p_xdta` 32, `p_parent` 36, `p_flags` 40, `p_env` 44) — the first draft had the `p_xx` names
  shifted at `p_bbase` and `p_xdta`; the witness now checks `p_xdta == base + $80`.
- **VideoView**: palette latches (`Palette(i)`, `Palettes`, `Colours`), mode/raster/live state,
  `CommittedFrame` when the caller supplies it, and `DecodePlanar` at `_v_bas_ad` (`$44E`).
- **InstructionText**: the debugger's own formatter over the machine's decoder; the reader now
  starts after the opcode word (the first draft read the opcode word back as an immediate).
- **Witness** `check-debugger` (36 rows, Debug and Release): a literal 720 KB fixture disk (no
  vendored image): valid BPB/FAT12, empty root, boot sector checksum `$1234`, code at `$3E` issuing
  two Read Sector commands (`$80`) to DMA `$080000`/`$080200`. EmuTOS boots it to the desktop;
  the ledger's sectors/DMA match the boot sector's literal code and the destination bytes through
  `MemoryView.Dump` match the fixture; the phase map names both read sites; `DiskView.Sector`
  carries the bytes and "none" protection; the `_run` breakpoint installs the desktop base page
  (`p_lowtpa == address`, `p_hitpa` ends the TPA, `p_tbase == _ui_start`, `p_xdta == base + $80`,
  `Dump(base,256) == machine RAM` byte for byte, `Dump(base,4)` reads `p_lowtpa` back);
  `CpuView.NextInstruction` is the formatter's line; the input ledger carries TOS's own `$F1`
  boot reply and vector installs; the live views answer the machine.

## Witnesses

| witness | reading |
|---|---|
| `check-debugger` | **PASS, 36 `ok` rows** — ledger sectors 2/3 at DMA `$080000`/`$080200`, destination payloads match the fixture, desktop base page at `$0108D8` (`low $0108D8`, `hitpa $0F8000`, `tbase $E1EAA8`, `p_xdta $0108D8+$80`), `$F1` handshake byte, VBL/IKBD/VBL-queue installs (`$70`, `$118`, `$456`), 16 palette latches, planar decode at `_v_bas_ad` |
| `scripts/validate.sh` | **PASS**, run `runs/20261219T190039Z` on commit `b848656c` (clean tree). 16 layers assertions, `mem-history` 18, `machine-api` 33, `debugger` 36; G8 **7.15 ms** of 20.03 (budget 7.50, 6.42 on the desktop), n 1329, 38572.2 pops/frame (2.48 a bus cycle); boot desktop **939**; G1/G2 on EmuTOS's own trace 6 255 506 words identical; `scu-trace` and `mfp-trace` PASS. The host was shared with sibling sessions early in the gate; G8's row was green on the final run. |
| `scripts/check-layers.sh` | PASS — Host → Emulator → Machine, no edge up, no web stack below the Host |
| build | Debug and Release: 0 warnings, 0 errors (`b848656c`) |
| fold constants (Debug `boot --frames 1400`, `/opt/data/cache/scratch-427/fold.log`) | digest `6b42ff6e0f5851a1…`, stream `859b48161cebc5…`, desktop **939**, `pops_per_frame` **38572.2** — equal to `scripts/cpu-shape-check.sh`'s `EXPECT_*` (no fold blessing owed); Release boot also desktop 939, 38572.2 pops/frame; `check-machine-api`, `check-scu-trace`, `check-mfp-trace` pass |

## Traps that turned out real

1. **The fixture's FAT writes overwrite the payload.** Sector 2/3 are the FAT sectors; a
   destination comparison against a formula payload failed until it compared against the fixture's
   own sector bytes. The check now keeps `FixtureSector` as the authority.
2. **BPB fields are little-endian, the 68000's PRG header is big-endian.** The first fixture wrote
   the `$601A` header with the DOS little-endian helper; fixed with `WriteBe16/32` (then the AUTO
   program was dropped from the witness — the desktop's OS base page is the base-page witness).
3. **A 68000 `DBRA` displacement is relative to the extension word, not its end.** The boot
   sector's first delay spun into the middle of its own instructions (`$FFFC`/`$FFF4` became
   `$FFFE`/`$FFF6`); the delay then ran its two seconds and the second read landed.
4. **The base page's offsets are not the field names' order.** `p_bbase`/`p_blen` precede
   `p_xdta`; the first `BasePage` record read `p_blen` as `Dta` and `p_flags` as `Environment`.
   The witness checks the corrected offsets (`p_xdta == base + $80`).
5. **The instruction formatter's reader must start at the opcode's extension word.** Starting at
   the opcode read `move.w #$3F3C,-(sp)` for `3F 3C 00 00`; the reader now starts at index 1
   with the opcode in its word list.
6. **A desktop breakpoint at `_evnt_multi` is a PC range, not an exact word.** PC at a batch
   boundary has already fetched the extension word; `+0xE0` stays inside `_evnt_multi` (next
   symbol `_evnt_dclick` at `+0xF2`), whereas `+0x1000` caught AES `_shel_get` first.
7. **The owner's ruling and the gate are both required:** `ec8e924e` renames partials with no
   code behaviour; `b848656c` adds the views; the gate stamp names the second commit with a clean
   tree.

## Findings beside the ticket

- **Fixed in the branch**: the `BasePage` offsets and the formatter's opcode-word read (both
  found by the witness; no separate issue needed).
- **No new issue filed**: the fixture's boot-sector loader uses direct WD1772/DMA register writes
  rather than BIOS `Rwabs`; the ledger still witnesses the boot sector's own read commands and
  both destination bytes, and the record states the literal fixture design.
- **Not this ticket's**: #428 (S3, the volume/PRG/CFG) and #430/#431 are unblocked by #427; #434
  is the separate braindamage defect sitting (sibling session `434-scu-sound-wait`).

## Next

#427 closes; S3 **#428** is unblocked and independent of the machine-path #434 work; S5 **#430**
and S6 **#431** were blocked by #427 and are now unblocked. The frontier file on `origin/main`
(`docs/handoffs/the-st-434-scu-sound-wait.md`) names #434 as the owner's current braindamage
sitting; do not take it from this branch — it has its own session.
