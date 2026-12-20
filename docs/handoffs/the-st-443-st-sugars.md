# #443 — S8: the Atari ST standard library, part 2 — closing state

**Executed and closed on 2026-12-20 by the session that ran the previous revision of this file.**
Code at `8628e425` (the sugar registry, the compiler lowering, the decompiler matcher, the census,
the #442 annotations in the statement comments, three reversible-C fixes the real-world sweep
exposed, and the owner's ruling that sugars are the decompiler default, disabled by a parameter),
witness at `8628e425` (`check-reversec` section 8); the docs commit carries this closing state and
the after-record. The first landing was merged as `470882a3` (PR #462, code `73e1fc0f`, witness
`ebde0529`); base `2c983f76` (merge of #442). The after-record is
`docs/handoffs/the-st-443-after-st-sugars.md`. Ticket #443 is closed by the merge of `470882a3`.

## §1 — what the tree hands you

| mechanism | the tree today at `8628e425` |
|---|---|
| **The sugar registry (`Analysis/ReverseC/SugarRegistry.cs`)** | **626 entries** keyed by the #442 rows, no second store. **OS calls** (510 fixed + 72 refused): every pushed-selector trap row (GEMDOS/BIOS/XBIOS, 102 rows) has five stack-adjust variants — base (`addq.l` N 1..8 / `lea N(sp),sp` above), `_addaw` (`addq.l` / `adda.w`), `_addal` (`addq.l` / `adda.l`), `_addqw` (`addq.w` / `lea`), `_noadj` (no adjust: the frame's epilogue restores sp); `TrapRow.StackArguments` carries the structured argument widths built by the same `Stack` helper as the human `Arguments` text. The 72 AES/VDI rows are named refusals (arguments in the AESPB/VDIPB block, varying per call). **Machine idioms** (44 = 11 x 4 address encodings): `psg_select`, `psg_write`, `palette_set`, `palette_add`, `shifter_mode`, `shifter_mode_clr`, `mfp_enable`, `mfp_enable_bset`, `mfp_ack`, `mfp_ack_bclr`, `vector_install`; each registered base `abs.w`, `_l` 24-bit `abs.l` ($00FFxxxx), `_l28` 28-bit `abs.l` ($0FFFxxxx), `_l32` 32-bit `abs.l` ($FFFFxxxx). |
| **The fixed lowering (`Lowerer.LowerSugarCall`)** | Each entry lowers through `InstructionEncoder` (one statement per instruction, no peephole): arguments right-to-left with `move.{w,l} expr,-(sp)`, `pea(address)` (PEA) or `clr()` (CLR.{w,l}) pinning the push instruction; `move.w #selector,-(sp)`; `trap #n`; the variant's stack adjust; the chip idioms in their address encoding. A refused row, a missing/mistyped argument, an out-of-range constant (PSG register 0..15, palette index 0..15, mode 0..3, MFP source 0..15), a non-vector slot or a malformed `pea()`/`clr()` wrapper is a **named compile error at the statement's line**. |
| **The decompiler matcher (`Decompiler.TryMatchSugar`)** | Emits a sugar only when lowering the candidate through the same compiler reproduces the consumed instructions **word for word**; OS calls rebuild each argument expression from its push (`Pea` -> `pea(...)`, `Clr` -> `clr()`, else the operand) and accept the variant whose bytes match (base first, then `_addaw`/`_addal`/`_addqw`/`_noadj`). A label or function entry inside the span refuses the match. Raw statements keep tier 1/2 and append the #442 **listing annotations** (trap contract, hardware value decode, subscription sentence) to their comment — a site no sugar matches still reads its semantics. |
| **The default** | **Sugars are on by default** (owner's ruling, 2026-12-20): `Decompiler.Decompile(bytes, base)` and `RoundTrip.Verify(bytes, base)` emit the tier-3 catalogue sugars the bytes match; `emitSugars: false` keeps them raw (tier 3 = 0, statements annotated). CLI: `decompile <prg> [--no-sugars]` and `init <dir> ... [--no-sugars]`. |
| **The census** | `Census.Tier3` counts the tier-3 instructions, `SugarClasses` reports per class (`OsCall`, `MachineIdiom`) the sugar statements and the instructions they cover, `FamilyCensus.Tier3` partitions by family; all printed by the CLI. |
| **The witness** | `check-reversec` section 8 (`CheckReverseC.cs`): **PASS 68 `  ok  `** (48 at the base; 20 new rows). Its fixture: 70 instructions, 35 sugar statements (8 OS calls with `pea()`/`clr()` pushes and the five stack adjusts, 27 chip idioms across the four address encodings) plus 6 raw instructions; the default equals explicit `emitSugars: true`; `emitSugars: false` and CLI `--no-sugars` give tier 3 = 0 with raw statements; emission on round-trips byte-identically; thirteen named compile errors at their lines. `check-st-calls` stays 45. |
| **Design** | `design/analysis-toolchain.md` §5.2 (the catalogue sugars' tiers and variants), §5.3 (annotations, matcher, the default switch), §7.1 (the CLI flag), §9 (the new row), §10 (the measured breadth and the settled default). |

## §2 — the residue that is not this ticket's

- **The default is settled** — sugars are on by default (owner's ruling, 2026-12-20, commit
  `8628e425`); disable with `emitSugars: false` or the CLI's `--no-sugars`.
- **#460** — reversible C on real ST binaries: 12 of 33 PRGs still fail the round trip (block-start
  trap #13/#14 inline-selector misread, numeric branch targets, absflag images, relocated pointers
  beyond the image, RICK.DAT relocation stream). The two compiler bugs the sweep exposed
  (`RelocationSlots` inline immediates; the relocation range excluding BSS) were fixed in
  `73e1fc0f`.
- **#461** — catalogue gaps seen in the wild (GEMDOS $10/$11/$13/$16/$20, XBIOS 11/255) and the
  packed-Pea call shapes (`pea $(sel<<16|word)`, `pea $((w0<<16)|w1); move.w #sel,-(sp)`).
- **#447 (S9, EmuTOS in reversible C)** — unblocked; #456 (CFG pointer seeds) stays small and
  independent.

## Next ticket

**#447 (S9)** — the metal in reversible C; no brief filed yet. Do not re-derive the sugar
registry: it is data in `SugarRegistry` keyed by the `Annotations` tables, and `check-reversec`
section 8 is its contract.

## §3 — the bar this ticket held

`dotnet build` Debug/Release 0 warnings 0 errors; `check-layers.sh` 16; `check-disasm` PASS 50;
`check-volume` PASS 60; `check-reversec` PASS **68** (48 at the base); `check-st-calls` PASS 45;
`check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` 23 / 39 / 21 / 38
PASS; `src/TheST.Machine` hash
`3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` and
`git diff --stat 2c983f76 HEAD -- src/TheST.Machine` empty. Analysis only: full `validate.sh` and
`cpu-shape-check.sh` not owed while `src/TheST.Machine` does not move.

## §4 — traps that turned out to be real

1. **Real compilers vary the call site, not only the call**: pushes (`move.*`, `pea`, `clr`),
   cleanup (`addq.l`/`lea`, `adda.w`, `adda.l`, `addq.w`, none) and hardware address encodings
   (`abs.w`, `$00FFxxxx`, `$0FFFxxxx`, `$FFFFxxxx`) all occur in the same 33-binary corpus. A
   variant is a named fixed lowering; the byte-exact matcher decides each site; the rest stays
   raw and annotated.
2. **`pea()` and `clr()` as argument expressions** let one sugar name have one lowering with no
   value heuristics: the argument syntax pins the push instruction.
3. **`Lowerer.RelocationSlots` must not count inline immediates** (`Moveq`/`Addq`/`Subq` pack the
   immediate in the opcode word); an `Addq`/`Subq` to `abs.l` memory overflowed the words array.
4. **The compiler's relocation range includes BSS**: pointers whose loaded value lies in
   `[execStart + Tsize + Dsize, + Bsize)` are relocatable longs too.
5. **A pushed-selector call may push a long, a cleared word or any move to `-(sp)`**; the
   `PushesWordSelector` heuristic must recognise those before deciding that the word after a
   trap #13/#14 is an inline selector. A trap at a block start still needs the #460 fix.
6. **Build the harness project explicitly**: `dotnet build TheST.sln` does not rebuild
   `tools/validation-harness`, so a stale harness binary reports the previous check's verdicts.

## §5 — reading list

`docs/handoffs/the-st-443-after-st-sugars.md` for the commits, the witnesses, the real-world
sweep and the findings; `SugarRegistry.cs`, `Lowerer.cs` (`LowerSugarCall`, `LowerOsCall`),
`Decompiler.cs` (`TryMatchSugar`), `TrapTable.cs` (`StackArguments`),
`tools/validation-harness/CheckReverseC.cs` section 8; `design/analysis-toolchain.md` §5.2,
§5.3, §9, §10.
