# #442 — S7: the Atari ST standard library, part 1 — closing state

**Executed and closed on 2026-12-20 by the session that ran the previous revision of this file.**
Code at `eec52f70` (catalogue, annotator, CLI) and `beb45796` (check-st-calls, `Program.cs`,
`validate.sh`); readings re-taken on the clean tree at `beb45796` (docs stashed); base
`2c8ae0c5` (merge of #457, docs only above `d4d1d927`). The after-record is
`docs/handoffs/the-st-442-after-st-library.md`; the successor brief is
`docs/handoffs/the-st-443-st-sugars.md`. Ticket #442 is closed by the merge of this branch.

## §1 — what the tree hands you

The catalogue is data in `TheST.Emulator.Analysis.Annotations` (`library` CLI verb beside it):

| mechanism | the tree today at `beb45796` |
|---|---|
| **TOS calls (`TrapTable`)** | **174 rows**: GEMDOS 43, BIOS 12, XBIOS 47, AES 54 (52 calls + entry opcodes 200/201), VDI 18 (17 calls + entry opcode 115). Each row has `Notes`, `Signature`, `Arguments` (GEMDOS/BIOS/XBIOS: `sp+0: selector.w` then argument words/longs in declaration order; AES/VDI: `d0.w` entry + `d1.l` block, arrays named `AP_*`/`WM_*`/`contrl[]`/`intin[]`), `Result`, `Clobbers`, `Provenance` (EmuTOS 1.4 file/function). `TrapConvention` rows for traps 1, 2, 13, 14. `Find(trap, family, selector)` disambiguates AES vs VDI function codes (AES 17 `appl_yield` and VDI 17 `vsl_color` share the trap #2 selector space). |
| **Trap #2 convention** | `d0.w` is the entry opcode: **200/201 = AES, 115 (`$73`) = VDI**; the function code is `control[0]` of the AESPB / `contrl[0]` of the VDIPB in `d1.l` (`aes/gemdosif.S`, `aes/gemsuper.c`, `aes/gsx2.c`). `Annotator` resolves trap #2 only on those three opcodes; anything else stays unknown. |
| **Registers (`HardwareRegisters`)** | **89 rows** (shifter 16, PSG 3, FDC/DMA 6, MFP 25 = family + 24 registers, blitter 17, STE DMA sound 15, ACIAs 4, port block 1, RTC absent 1, SCU 1), each with `Family`, `Direction`, `Fields` (value-field semantics), `Source` (interrupt/vector link), `Reset`, `Provenance`. **16 PSG registers** (`PsgRegisters`), **16 MFP sources** (`MfpSources`: channel, registers, line, producer, enable, ack, vector, slot), **24 MFP registers** (`MfpRegisters`). `Find` returns the narrowest row; `DecodeValue(address, value)` returns the field meaning of a constant write; `MfpSourcesEnabled`/`MfpSourcesCleared` map an IER/IMR or IPR/ISR write to sources. |
| **Vectors (`LowMemoryMap`)** | **79 rows** (52 vectors, 27 sysvars), each with `Family`, `Source`, `Enable`, `Ack`, `Handler`, `Provenance`: 16 MFP source vectors at the default VR base `$40` (source n at `$100+4n`; Timer B `$120`, Timer C `$114`, Timer D `$110`, Timer A `$134`, keyboard/MIDI ACIA `$118`, FDC `$11C`, SINT `$13C`), VBL `$070` (SCU level 4 autovector), HBL `$068` (level 2), spurious `$060`, exception and TRAP vectors, `_nvbls` (8 slots), `_vblqueue` (long pointer to the handler array; supervisor `rte`), `_vblsem`; `LowMemoryMap.HandlerConvention`. |
| **Annotator sites** | trap detail = notes + signature + `args: …` + `-> result` (names unchanged: `check-disasm` is 50 ` ok `); constant hardware writes append the `DecodeValue` meaning; IER/IMR enable writes append `subscribes handler at $XXXXXX to source Y`; IPR/ISR zero bits append `clears pending …` / `acknowledges source N (…)`; a constant written into a vector slot appends `subscribes handler at $XXXXXX to source Y`. |
| **CLI** | `library [calls\|registers\|vectors] [--family <F>]` (envelope `ok`,`verb`,`section`,`family`,`count`,`rows`; `registers` also `psgRegisters`,`mfpSources`; `vectors` also `handlerConvention`). Existing verbs unchanged. |
| **Witness** | `check-st-calls` (`CheckStCalls.cs`, `Program.cs`, `validate.sh` row after `check-disasm`): **PASS, 45 `  ok  `**; census 13 fixture sites, 12 resolved, 1 unknown. |
| **Design** | `design/analysis-toolchain.md` §7.1 (`library` verb row), §9 (`check-st-calls` row), §10 (#442 breadth bullet = measured state). |

## §2 — the residue that is not this ticket's

- **#443 (S8, tier-3 sugars)** — the consumer this catalogue was built for; brief
  `the-st-443-st-sugars.md`. The owner's call there is whether the decompiler emits the sugars
  by default.
- **#447 (S9, EmuTOS in reversible C)** — unblocked since S6; the catalogue is a readability
  helper for annotations/comments, not a blocker.
- **#456 (CFG relocated-pointer seeds vs the decompiler's data gate)** — small, independent,
  analysis-only; parallel alternative.
- Rows whose semantics the tree does not define (USART sources 9–12, `SCR/UCR/RSR/TSR/UDR`
  stubs, port block idle image, RTC absent and bus-faulting) carry that state in their fields;
  no guess and no residue ticket.

## Next ticket

**#443 (S8)** — execute `docs/handoffs/the-st-443-st-sugars.md`. Do not re-derive the
catalogue: it is data in the three `Annotations` tables and readable through `analysis-cli
library`.

## §3 — the bar this ticket held

`dotnet build` Debug/Release 0 warnings 0 errors; `check-layers.sh` 16; `check-disasm` PASS 50;
`check-volume` PASS 60; `check-reversec` PASS 48; `check-seam` / `check-seam-debug` /
`check-boot-image` / `check-input-post` 23 / 39 / 21 / 38 PASS; `check-st-calls` PASS 45 (new);
`src/TheST.Machine` hash `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99`
and `git diff --stat 2c8ae0c5 HEAD -- src/TheST.Machine` empty. Analysis only: full
`validate.sh` and `cpu-shape-check.sh` not owed while `src/TheST.Machine` does not move.

## §4 — traps that turned out to be real

1. **A brief's TOS calling-convention sentence can be refuted by the vendored EmuTOS source**:
   trap #2's `d0.w` is the entry opcode (200/201 AES, 115 VDI), not the function code.
2. **`Find(trap, selector)` is ambiguous for trap #2**; use `Find(trap, family, selector)`.
3. **C#**: `ImmutableArray<T>.Count` is the LINQ method group (`.Length` is the property); a
   ternary inside `$"…"` needs parentheses; a flat word-stream fixture needs its own decode loop
   (`address += instruction.Length`) so a trap sees its predecessor.
4. **The check's ok count is the source's**: 45 at `beb45796`.
5. **`library registers --family MFP` is 25 rows** (family range + 24 registers).

## §5 — reading list (unchanged)

`docs/handoffs/the-st-442-after-st-library.md` for the witnesses and the corrections;
`src/TheST.Emulator/Analysis/Annotations/{TrapTable,HardwareRegisters,VectorTable}.cs` and
`Annotator.cs`; `tools/validation-harness/CheckStCalls.cs`; `design/analysis-toolchain.md`
§7.1, §9, §10.
