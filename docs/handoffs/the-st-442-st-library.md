# #442 — S7: the Atari ST standard library, part 1 — the call and register catalogue

**Session brief, written 2026-12-20 on the owner's host (WSL) by #431's closing session, after S6
landed** (merge `d4d1d927`, PR #455; record `docs/handoffs/the-st-431-after-agent-kit.md`). Readings
taken on **`d4d1d927`** (the merge; sources below). Ticket **#442** is open, unblocked: S1–S6 have
landed. Siblings: **#443** (S8, the tier-3 sugars with one fixed lowering) waits on this ticket;
**#447** (S9, the metal in reversible C) was waiting on S6 and is now unblocked — it consumes this
catalogue; **#456** (`analysis-cli cfg` seeds functions from relocated pointers the decompiler's
gate rejects) is small, independent and analysis-only; **#441** is deferred by the owner; **#452**'s
remainder is a sibling session's branch (`452-3d-flicker`).

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 442-st-library /opt/data/the-st-wt/442-st-library origin/main
cd /opt/data/the-st-wt/442-st-library

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-442
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh | grep -c '   ok '   # 16
$H check-disasm   | grep -c ' ok '                 # 50
$H check-volume   | grep -c ' ok '                 # 60
$H check-reversec | grep -c ' ok '                 # 48
$H check-disasm   | tail -1                        # disasm PASS — the annotated disassembly, the encoder and the CFG witness
```

The numbers were taken on `d4d1d927`; re-take them on the tip you cut the worktree from. The
catalogue has no CLI verb and no check yet: `tools/analysis-cli` has 13 verbs (`survey`, `files`,
`extract`, `prg`, `disasm`, `cfg`, `decompile`, `compile`, `assets`, `keys`, `run`, `session`,
`init`) and none prints the tables; `check-st-calls` (or `check-tos-calls`) does not exist.

## §1 — what the tree hands you

| the ticket's bullet | the tree today on `d4d1d927` |
|---|---|
| **Half A — TOS call rows per vector and selector** | `Analysis/Annotations/TrapTable.cs`: `public sealed record TrapRow(int Trap, int Selector, string Family, string Name, string Notes)`; **170 rows** (GEMDOS 43, BIOS 12, XBIOS 47, AES 52, VDI 16); `Find(int trap, int selector)` and `FamilyName(int trap)`. The row has a name and prose notes only — **no signature, argument locations, return location, clobbered registers, nor the register conventions as data** |
| **Half B — the machine's registers** | `Analysis/Annotations/HardwareRegisters.cs`: `public sealed record HardwareRegisterRow(uint Start, uint End, string Name, int WidthBits, string Notes)`; **19 rows** (shifter base/mode/line-width/palette/STE shadow; PSG select/data; DMA data/control/address; **one** catch-all `$FFFA00–$FFFA3F` MFP row; IKBD + MIDI ACIA control/data) — ranges, names and a provenance note (`[175]`, `[149]`), **no direction, no value-field semantics, no vector/source link, no per-register MFP/PSG/FDC detail** |
| **The low-memory table** | `Analysis/Annotations/VectorTable.cs` holds `public sealed record LowMemoryRow(uint Address, string Name, bool IsVector, string Notes)` and `LowMemoryMap` (`Find`, `NamesAt`): **23 vector rows** (plus a 16-row loop over `$080` TRAP #n vectors), **27 TOS sysvars** `$400–$45E` (`_v_bas_ad`, `_nvbls`, `_vblqueue`, `_etv_*`, …). No subscription state (source → enable → ack → vector) and no handler convention |
| **Symbols** | `Analysis/Annotations/SymbolTable.cs` (DRI symbols / `.sym` resolution) — used by the annotator for operand names |
| **The annotator's sites** | `Analysis/Disassembly/Annotator.cs`: a trap site resolves through `SelectorFor(instruction, previous, trap)` (inline selector for trap #13/#14, pushed word before trap #1: `InstructionReader.PushesWordSelector`, `d0.w` for trap #2) → `TrapTable.Find` → annotation `"{family} {row.Name}"` with the row's notes; no resolved selector → `"{family} selector {X}"` and a bare `"{family} trap"`. An address operand resolves via `AnnotateAddress`: symbol first, then `HardwareRegisters.Find(address)` (name only), then `LowMemoryMap.Find` — **a write to a register has no value-field annotation and a vector install / MFP enable has no subscription annotation** |
| **The consumer checks** | `tools/validation-harness/CheckDisasm.cs` §3 asserts exact annotation strings on its fixture (`"GEMDOS Fread"`, `"BIOS Bconin"`, `"XBIOS Scrdmp"` (inline decimal 20), `"PSG"`, `"PSG data"`, palette, `_v_bas_ad`, `.src` file:line/source); `check-volume` and `check-reversec` print disasm/decompile payloads |
| **The CLI** | `Analysis/Cli.cs` — one-object JSON envelope (`ok`, `verb`, payload), exit 0/1, `--out <file>`, stable key order, no host paths; verbs in §0. **No `calls`/`library` verb** |
| **The machine's chip sources (provenance for Half B)** | `src/TheST.Machine/Chips/`: `Video.cs` (shifter), `Sound.cs` + `Ym2149` (PSG), `Floppy.cs`/`Disk.cs`/`DiskDrive.cs` (FDC/DMA `$FF8600–`), `Acia6850.cs` (IKBD `$FFFC00/02` and MIDI `$FFFC04/06`), `TimersAndEvents.cs` (MFP timers/events), `GpipPins.cs`, `Blitter.cs`, `SystemControlUnit.Sound.cs` (STE DMA sound/microwire), `Controllers.cs` (IKBD), `MachineView.cs`/`ChipView.cs` (the read-only surface). `design/` has the per-chip facts (`design/disk-path.md`, `design/timers-and-events.md`, `design/system-control-unit.md`, `design/video.md`, `design/input-path.md`, `design/sound-path.md`, `design/blitter.md`); vendor `research/` has the studies |
| **The TOS oracle (provenance for Half A)** | `roms/emutos-1.4/emutos-src-1.4.tar.gz` (the vendored EmuTOS 1.4 source; `etos256uk.src`/`.sym` beside it) — the selector tables, argument contracts and register use come from there or the TOS Compendium; **not from memory** |
| **The skills** | `the-st-analysis-toolchain` (the analysis code's shape, the envelope, the evidence rule), `the-st-68000-core` (`references/decode-*.md`), `the-st-handoffs` (this brief's rules) |
| **The layering rule** | `TheST.Host → TheST.Emulator → TheST.Machine`; the analysis may read `TheST.Machine` types from `TheST.Emulator`, but the seam's payloads carry no `TheST.Machine` type across (`scripts/check-layers.sh`, 16 rows); `TheST.Machine` must not move (analysis-only ticket, proven by hash — §3) |

## §2 — the asks, in the order to take them

The ticket's two halves are one vocabulary: the **catalogue as data** in
`TheST.Emulator.Analysis.Annotations`, extending the four tables — **not a new store** — then the
annotator's sites read it, then one CLI verb prints it, then a witness check grades site → row.

### B1 — the rows (the vocabulary)

- **`TrapRow`** gains: C signature, where each argument is carried (pushed word/long order for
  GEMDOS/BIOS/XBIOS; `d0.w` opcode and the register block for AES/VDI), where the result lands
  (`d0`, flags, an address), clobbered registers; and the register conventions the OS and its
  callers share (`d0` result/selector, `a7` stack order, `a6` frame) as data. Fill the **whole**
  existing 170-row set; a row whose contract cannot be sourced stays unannotated and is reported
  unknown, never filled by guess.
- **`HardwareRegisterRow`** gains: direction (read/write/both), the **value-field semantics**
  (bit names where the chip defines them: shifter mode/width words and the `$0RGB` vs STE 12-bit
  palette layout; PSG register index → meaning and fields (channel period/level/noise/mixer bits/
  envelope/IO); MFP `$FFFA01–$FFFA2F` split per register (GPDR/DDR, IERA/B, IPRA/B, ISRA/B,
  IMRA/B, VR, TACR/…/TADR, UCR/USR/UDR) with each bit named by its interrupt source (timer A–D,
  keyboard/MIDI ACIA, FDC, Blitter/DMA, RTC, VBL); FDC/DMA `$FF8600–$FF8600F` command/status bits
  and DMA direction/mode; IKBD/MIDI ACIA control/status/data and the IKBD command set where the
  tree carries it; STE DMA sound/microwire `$FF8900–$FF899F`; blitter `$FF8A00–`; RTC `$FFFC21`;
  whatever `src/TheST.Machine/Chips` actually exposes — its register decode is the authority for
  what exists), reset value if documented, the **vector/source link** for the interrupt side, and
  **provenance** (the chip implementation file/symbol or the source the fact comes from).
- **The vector table** (`LowMemoryMap`/`VectorTable.cs`) gains: which vector is which (trap #n,
  timer, VBL, IKBD, …), the subscription state — source → IER enable bit → ISR ack (or MFP IACK) →
  vector number, priority order — the VBL queue (`$454`/`$456`, `_nvbls` slots), IKBD `$118`,
  timers `$100+`, and the handler convention (`rte`, scratch registers).
- The 19-row hardware table grows to cover the register families the chip sources expose; the
  rows that exist today stay (their provenance notes are already there).

### B2 — the sites (the annotator)

- A trap site resolves to its row **with the argument locations** (the annotation's detail carries
  the C signature and where the arguments sit; the name stays `"{family} {row.Name}"` so
  `CheckDisasm`'s existing strings stay green — see trap 5).
- A hardware access resolves to the register name **and**, when the written/compared operand is a
  constant, to its field meanings (e.g. `move.b #$12,$FF8800` → PSG select `$12` = channel A
  period fine / envelope shape … as the register table defines it; a palette write; a shifter mode
  write; an MFP `IER` enable; an `ISR` ack).
- A vector install or an MFP enable write is annotated as **"subscribes handler at `$XXXXXX` to
  source Y"** (the write's address → the row's source/vector link).

### B3 — the CLI verb

- `analysis-cli library [calls|registers|vectors] [--family <F>]` (or `calls` as the ticket allows)
  printing the rows — same envelope (`ok`, `verb`, payload), stable key order, no host paths; the
  existing verbs' shapes unchanged.

### B4 — the witness `check-st-calls`

- A new harness check (`tools/validation-harness/CheckStCalls.cs`, `Program.cs` dispatch, a
  `scripts/validate.sh` row), over literal fixture sites: the three trap shapes (pushed selector
  before `trap #1`, inline selector after `trap #13/#14` including decimal 20 for XBIOS, `d0.w`
  before `trap #2`), a hardware write by name (`move.b #$12,$FF8800` → PSG select; a `move.w` into
  a palette register; a shifter mode write; an MFP IER enable; an ISR ack; a vector install) →
  the row by name **and** the field meanings; a census printing how many rows each chip/vector
  carries and how many sites stay unknown. Own printed `ok` count.

## §3 — the bar to reproduce

| witness | reading on `d4d1d927` |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` |
| `check-disasm` | PASS — 50 ` ok ` (its §3 annotation rows may move only if you deliberately reword them: quote both counts) |
| `check-volume` | PASS — 60 ` ok ` |
| `check-reversec` | PASS — 48 ` ok ` |
| `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` | 23 / 39 / 21 / 38 `   ok `, stay green |
| `check-st-calls` | **new PASS**, rows = its own printed `ok` count |
| `src/TheST.Machine` | unchanged: `git ls-tree -r HEAD -- src/TheST.Machine \| sha256sum` = `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` (the base's), `git diff --stat <base> HEAD -- src/TheST.Machine` empty |

Analysis only: by the owner's ruling the full `scripts/validate.sh` gate and the shape check are
not owed while `src/TheST.Machine` does not move; prove it by the hash and the non-Analysis diff.

## §4 — traps

1. **One vocabulary, not a new store.** Extend `TrapRow`/`HardwareRegisterRow`/`LowMemoryRow` (add
   members; keep the existing constructors' uses in the tables compiling) and the existing lookup
   methods; do not add a parallel table, and do not let the annotator hold a second list of
   facts. `check-layers.sh` and the seam rule still hold: the catalogue is Analysis data; a
   `TheST.Machine` **type** in a seam payload is a failure.
2. **A row without a proven semantics stays absent and is reported unknown.** No invented names or
   bits (the evidence rule `design/analysis-toolchain.md` §5.6 / the study's §5). Provenance for
   Half A: `roms/emutos-1.4/emutos-src-1.4.tar.gz` (the vendored EmuTOS source) or the TOS
   Compendium; for Half B: the chip's own implementation under `src/TheST.Machine/Chips` (and
   `design/`) — name the file/symbol in the row's provenance field.
3. **The selector conventions are three different shapes.** GEMDOS/trap #1, BIOS/#13, XBIOS/#14:
   selector pushed as a word before the trap (trap #1, and #13/#14 may use an inline word after
   the trap opcode — `Instruction.InlineSelector`) — XBIOS selectors are **decimal** in TOS
   references (the trap's `$0014` is 20); AES/VDI (trap #2) carries the opcode in `d0.w`.
   `Annotator.SelectorFor` is the one place that resolves them — do not duplicate the rule in the
   catalogue or the check.
4. **Arguments are a contract, not a guess.** GEMDOS/BIOS/XBIOS arguments arrive on the stack as
   words/longs in a fixed order (the caller's `move`/`pea` sequence before the trap); AES/VDI pass
   block pointers in registers — read the contract from the vendored EmuTOS source's own entry
   point and record it, never from recall. Make the locations a data field and annotate the site with what the row says, never with a
   pattern inferred from the fixture alone.
5. **`check-disasm`'s annotation strings are exact.** §3 asserts `"GEMDOS Fread"`, `"BIOS Bconin"`,
   `"XBIOS Scrdmp"`, `"PSG"`, `"PSG data"`, palette, `_v_bas_ad`. Put the new facts (signature,
   argument locations, field meanings) in the annotation's **detail** or a second annotation; if a
   name must change, update the check's row in the same commit and quote both counts (before/after)
   in the record.
6. **The site census is the point.** A listing of unknowns is as valuable as the hits: print how
   many sites resolved per family/register and how many remain unknown — the `check-st-calls`
   census the ticket asks for — so the next ticket (#443) knows which idioms have a row.
7. **Machine untouched.** No `src/TheST.Machine` change, no `research/vendor` change; prove by the
   hash in §3 and the `git diff --stat <base> HEAD -- src/TheST.Machine` empty line.
8. **The envelope.** The new verb follows `Cli.Run`'s one-object shape, `--out <file>`, exit
   0/1, no host paths; the check scans payloads for absolute paths like `check-seam-debug` does.

## §5 — reading list

- **#442** (the body's two halves and the witness list), **#425** (map), **#443** (the consumer: the
  sugars), **#447** (the consumer: EmuTOS in reversible C), **#456** (the CFG pointer seeds, if
  your fixtures use `cfg`).
- **`design/analysis-toolchain.md`** §5.3 (the reversible C's naming), §6 (assets and the hardware
  registers), §7.1 (the verb envelope), §7.4 (the process); **`design/`** per-chip facts:
  `disk-path.md`, `timers-and-events.md`, `system-control-unit.md`, `video.md`, `input-path.md`,
  `sound-path.md`, `blitter.md`.
- **The annotations**: `src/TheST.Emulator/Analysis/Annotations/{TrapTable,HardwareRegisters,VectorTable,SymbolTable}.cs`,
  `Analysis/Disassembly/Annotator.cs`, `InstructionReader.PushesWordSelector`, `Instruction.InlineSelector`.
- **The witnesses**: `tools/validation-harness/CheckDisasm.cs` (§3 annotation rows),
  `CheckVolume.cs`, `CheckSeamDebug.cs` (the envelope/path row pattern), `Program.cs`, `scripts/validate.sh`.
- **The chip sources** for provenance: `src/TheST.Machine/Chips/{Video,Sound,Ym2149Volume,Floppy,Disk,Acia6850,TimersAndEvents,GpipPins,Blitter,Controllers,SystemControlUnit.Sound}.cs`,
  `design/`'s chip sections; the vendored EmuTOS 1.4 source `roms/emutos-1.4/emutos-src-1.4.tar.gz`.
- **The skills**: `the-st-analysis-toolchain` (the analysis shape and the envelope), `the-st-68000-core`
  (decode families, `Annotator`'s selector shapes), `the-st-handoffs` (the landing rules).
