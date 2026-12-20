# #442 — S7: the Atari ST standard library, part 1 — the after-record

**Record written 2026-12-20 on the owner's host (WSL) by the session that executed
`docs/handoffs/the-st-442-st-library.md`.** Base `2c8ae0c5` (merge of #457; docs only above
`d4d1d927`, sources unchanged); code at `eec52f70` (the catalogue, the annotator, the CLI verb)
and `beb45796` (check-st-calls, `Program.cs`, `scripts/validate.sh`); the docs commit carries
this record, the closing brief and the #443 successor brief. Ticket #442 is closed by the merge
that lands this branch.

## Commits, by slice

- **`eec52f70` — the catalogue as data in `TheST.Emulator.Analysis.Annotations`, its annotator
  sites and the `library` CLI verb.** No new store:
  - `TrapRow` gains `Signature`, `Arguments`, `Result`, `Clobbers`, `Provenance`; four
    `TrapConvention` rows (trap 1 GEMDOS, 2 AES/VDI, 13 BIOS, 14 XBIOS) carry selector
    location, stack/block argument order, result channel, clobbers and provenance. Every one
    of the 170 pre-existing rows is filled from the vendored EmuTOS 1.4 source
    (`include/bdosbind.h`, `biosbind.h`, `xbiosbind.h`, `aesdefs.h`, `aes/gemsuper.c`,
    `aes/gsx2.c`, `vdi/vdi_*.c`; `bdos/bdosmain.c funcs[]`'s `wparms` words as the word-count
    check). The table is **174 rows**: GEMDOS 43, BIOS 12, XBIOS 47, AES 54 (52 calls + entry
    rows 200/201), VDI 18 (17 calls + entry 115).
  - `HardwareRegisterRow` gains `Family`, `Direction`, `Fields`, `Source`, `Reset`,
    `Provenance`; the table grows **19 → 89 rows** (shifter 16, PSG 3, FDC/DMA 6, MFP 25 =
    family + 24 registers, blitter 17, STE DMA sound 15, ACIAs 4, port block 1, RTC absent 1,
    SCU 1), beside the **16-row PSG register table**, the **16 MFP sources** (channel bit,
    registers, line, producer, enable, ack, vector, slot) and the **24-row MFP register
    table**. `Find` now returns the narrowest row (a register beats its family range).
    `DecodeValue` decodes the constant-written field meaning (PSG register, palette word,
    shifter mode, sync, line width, MFP GPIP/AER/DDR/IER/IPR/ISR/IMR/VR/timers/USART, DMA mode
    word, ACIA control, blitter HOP/LOP/control).
  - `LowMemoryRow` gains `Family`, `Source`, `Enable`, `Ack`, `Handler`, `Provenance`, and
    `LowMemoryMap.HandlerConvention` is data. The three generic MFP rows are replaced by **16
    MFP source vector rows** at the default VR base `$40`; the VBL/HBL autovectors, exception
    and TRAP rows, `_nvbls` (8 slots) and `_vblqueue` (pointer, supervisor `rte`) carry their
    semantics: **79 rows (52 vectors, 27 sysvars)**.
  - `Annotator`: the trap detail carries signature, arguments, result (names unchanged, so
    `check-disasm`'s strings did not move); a constant write to a hardware register carries the
    value-field meaning, and an MFP enable or a vector install carries `subscribes handler at
    $XXXXXX to source Y`; an ISR write names the sources it acknowledges; a trap #2 `d0.w`
    outside {115, 200, 201} stays unknown.
  - `Cli`: `library [calls|registers|vectors] [--family <F>]` in the same envelope, stable key
    order, no host paths; existing verbs' shapes unchanged.
- **`beb45796` — `check-st-calls`.** `tools/validation-harness/CheckStCalls.cs` (literal C#
  fixtures), `Program.cs` dispatch, a `scripts/validate.sh` row after `check-disasm`. The
  check prints **45 `  ok  ` rows** and `check-st-calls PASS`. It covers the three trap shapes
  and the unknown-site rule, six constant hardware writes (PSG select valid and out-of-range,
  palette, mode, IERB enable, ISRB ack, VBL install), the census, the table counts and the CLI
  verb (byte-stable, counts, family filter, unknown section exits 1).
- **this docs commit** — `design/analysis-toolchain.md` §7.1 (`library` verb), §9
  (`check-st-calls` row), §10 (the #442 breadth bullet rewritten as the measured state),
  `docs/handoffs/the-st-442-st-library.md` rewritten as the closing state,
  `docs/handoffs/the-st-443-st-sugars.md` the successor brief, and this record.

## The witnesses, before and after

| witness | base `2c8ae0c5` | tip `beb45796`, clean tree |
|---|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` | 16 `   ok ` |
| `check-disasm` | PASS — 50 ` ok ` | PASS — 50 ` ok ` (names and count unmoved) |
| `check-volume` | PASS — 60 ` ok ` | PASS — 60 ` ok ` |
| `check-reversec` | PASS — 48 ` ok ` | PASS — 48 ` ok ` |
| `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` | 23 / 39 / 21 / 38 `   ok ` | 23 / 39 / 21 / 38 `   ok `, all PASS |
| `check-st-calls` | absent | **PASS — 45 `  ok  `** (new) |
| `src/TheST.Machine` | `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` | same; `git diff --stat 2c8ae0c5 HEAD -- src/TheST.Machine` empty |

The sharpest proof is two-sided: the new check went red first — 9 failing rows on its first
full run (trap #2 fixture opcodes and the table counts), then 1 failing row in the census while
its flat-stream helper was missing — and green at 45 `  ok  ` on the committed tree; and the
machine hash is the base's with an empty diff, which is the analysis-only ruling's proof.

Readings were taken on the clean tree at `beb45796` with `docs/` stashed (`git status
--porcelain` empty). The full `scripts/validate.sh` gate and `scripts/cpu-shape-check.sh` were
**not** run: by the owner's ruling they are not owed while `src/TheST.Machine` does not move.

## What the session found beside the ticket, each with its disposition

- **The brief's trap #2 calling convention was refuted by the vendored EmuTOS source — fixed in
  `eec52f70`.** The brief and the table's comment said AES/VDI carry the function code in
  `d0.w`. The source says the trap #2 entry opcode is `d0.w` = 200 or 201 (AES) or 115 `$73`
  (VDI), and the function code is `control[0]` / `contrl[0]` of the parameter block in `d1.l`
  (`aes/gemdosif.S` `_aestrap` compares `d0` to `#0xC8`/`#0xC9`; `aes/gemsuper.c` `super()`
  cases 200/201, `crysbind()` switches on the opcode; `aes/gsx2.c` `moveq #0x73,d0`;
  `desk/gembind.c` `gem()` sets opcode 200 and `d1` = the GEMBLK). The corrections: `TrapRow`
  remarks and the table's comment rewritten; three entry rows added (AES 200, 201; VDI 115);
  `Annotator` resolves trap #2 only on {115, 200, 201} and reports any other `d0.w` unknown
  ("a function code is not an entry opcode"); `TrapTable.Find(trap, family, selector)` added
  because AES and VDI share the trap #2 selector space (AES 17 `appl_yield` and VDI 17
  `vsl_color` collide in the two-argument lookup). `design/analysis-toolchain.md` §10 records
  the reading.
- **VDI selectors 17 and 18 were misnamed in the tree — fixed in `eec52f70`.** `vdi/vdi_defs.h`
  lists 17 = `vsl_color`, 18 = `vsm_type`, 33 = `vsin_mode`. The table had 17 `vsl_height`, 18
  `vsin_mode`. Corrected 17/18 in place and added 33 `vsin_mode`: 170 → 174 rows.
- **The MFP vector map's generic rows were inaccurate — replaced in `eec52f70`.** Per
  `design/timers-and-events.md` §4, source 8 Timer B is vector 72 (`$120`), source 5 Timer C is
  `$114`, source 4 Timer D `$110`, source 13 Timer A `$134`, source 6 keyboard/MIDI ACIA `$118`,
  source 15 SINT `$13C`; the old `$120 "Timers A–D vectors"` row and the `$100` family row are
  replaced by all 16 source rows (default VR base `$40`, EmuTOS `mfp_init` writes VR = `$48`).
- **Two hardware rows contradicted the machine's own decode — fixed in `eec52f70`.**
  `$FF8205` is the STE video address counter high (base low is `$FF820D`, #341), and
  `$FF8260–$FF827F` is mode/scroll/void-zero, not a shadow palette (the 12-bit palette is the
  `$FF8240–$FF825E` latches masked to `$0FFF`, #350 decision 5, #387). The brief's "STE shadow
  palette (`$FF8260–$FF827F`)" is not what the 1040STE exposes; the table and design §10 say
  so.
- **The brief's PSG example value `$12` is outside the PSG's 16 registers (`$00–$0F`) — kept as
  an unknown-value fixture.** `move.b #$12,$FF8800` resolves to `PSG register select` and the
  decode reports `$12` unknown; a valid `#$0E` fixture decodes to R14 port A data
  (`design/sound-path.md` §3.2). No row was invented for `$12`.
- **The RTC (`$FFFC21`) is absent on the 1040STE**: `SystemControlUnit.AccessIo` faults
  `$FFFC21–$FFFC3F`; the catalogue row carries direction `none (bus fault)` and its provenance,
  not invented register fields.
- No new ticket was needed: every correction sat in this ticket's two tables or the design
  doc. The brief's traps 1, 2, 4, 5, 6, 7, 8 held; trap 3 was the refuted convention.

## Traps, for the next session

1. **A brief's calling-convention sentence is a claim about the vendored OS, and EmuTOS refutes
   here on trap #2.** Read `aes/gemdosif.S` / `aes/gemsuper.c` / `aes/gsx2.c` before quoting a
   TOS convention; same for the chip rows — the implementation (`src/TheST.Machine/Chips`)
   outranks a table written before the chip landed (#341, #350, #387 had already moved those
   addresses).
2. **`TrapTable.Find(trap, selector)` is ambiguous for trap #2** (AES and VDI function codes
   overlap). Use `Find(trap, family, selector)`; a trap #2 `d0.w` outside {115, 200, 201} is
   not a row lookup.
3. **In C# `ImmutableArray<T>.Count` is the LINQ method group; `.Length` is the property.** In
   an interpolated string wrap a ternary in parentheses (`{(cond ? a : b)}`) and hoist a
   predicate lambda to a local count before interpolating; `Sequence(params ushort[][])` and a
   flat word stream are not the same helper (a trap needs its predecessor instruction decoded
   with `address += instruction.Length`).
4. **The check's printed `ok` count is the source's, not the last run's**: 45 at `beb45796`;
   re-run `check-st-calls` after any edit to `CheckStCalls.cs` before quoting the count in any
   document.
5. **`library registers --family MFP` returns 25 rows** (the family range row `$FFFA00–$FFFA3F`
   plus 24 registers); the MFP has 24 defined odd register addresses (`$01–$2F`), not 25.

## The bar as it now stands

Taken on the clean tree at `beb45796` (docs stashed, `git status --porcelain` empty):

```
bash scripts/check-layers.sh | grep -c '   ok '        -> 16
$H check-disasm    | grep -c '^  ok  '                 -> 50   (PASS)
$H check-volume    | grep -c '^  ok  '                 -> 60   (PASS)
$H check-reversec  | grep -c '^  ok  '                 -> 48   (PASS)
$H check-st-calls  | grep -c '^  ok  '                 -> 45   (PASS, new row in validate.sh)
$H check-seam / check-seam-debug / check-boot-image / check-input-post
                                                       -> 23 / 39 / 21 / 38 (all PASS)
dotnet build TheST.sln -c Debug / -c Release           -> 0 warnings, 0 errors
git ls-tree -r HEAD -- src/TheST.Machine | sha256sum   -> 3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99 (the base's)
git diff --stat 2c8ae0c5 HEAD -- src/TheST.Machine     -> empty
```

Reading commands were run with `DOTNET_ROOT=/opt/data/.dotnet`, `.dotnet` on `PATH`,
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, `TMPDIR=/opt/data/cache/scratch-442`.

## What remains

- **#443 (S8, the tier-3 sugars)** — unblocked by this ticket; the successor brief is
  `docs/handoffs/the-st-443-st-sugars.md`. It keys its sugar registry on the catalogue rows
  landed here; the owner's open call is whether the decompiler emits the sugars by default.
- **#447 (S9, EmuTOS in reversible C)** — unblocked since S6 landed; the catalogue is a
  readability helper for its comments/annotations, not a blocker. No brief filed by this
  session.
- **#456 (the CFG's relocated-pointer seeds vs the decompiler's data gate)** — small,
  independent, analysis-only; a parallel alternative to #443.
- **No residue of #442.** The rows whose semantics the tree does not define carry that state in
  their fields (USART sources 9–12 and SCR/UCR/RSR/TSR/UDR as stubs, the port block as an
  empty port's idle image, the RTC as bus-faulting and absent) rather than a guess.
