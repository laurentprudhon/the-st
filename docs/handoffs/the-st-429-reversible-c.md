# #429 — the reversible C: the language, the decompiler, the compiler and the round-trip gate

**Session brief, written 2026-12-19 on the owner's host (WSL) after #428 S3 landed.** Readings taken
on `142afa66` (the merge of S3 with `origin/main` at `40ff08c0`; `40ff08c0` carried #434 and #436).
Ticket **#429** is open, unblocked, and the frontier — S4 of #425; S1 #426, S2 #427 and S3 #428
have landed. The parallel alternative is S5 **#430** (assets and inputs, unblocked by #427), and the
owner picks. The S3 record is `docs/handoffs/the-st-428-after-volume-and-program.md`.

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 429-reversible-c /opt/data/the-st-wt/429-reversible-c origin/main
cd /opt/data/the-st-wt/429-reversible-c

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-429
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-loader | grep -c '   ok '      # 120
$H check-debugger | grep -c '^  ok  '   # 36
$H check-machine-api | grep -c '^  ok  ' # 33
$H check-volume | grep -c '^  ok  '     # 60
$H check-disasm | grep -c '^  ok  '     # 50
bash scripts/check-layers.sh | grep -c '   ok ' # 16
```

`src/TheST.Emulator/Analysis/ReverseC` does not exist yet, and `check-reversec` does not exist yet;
the existing `tools/analysis-cli` carries S3's six verbs and no `decompile`/`compile` verb. The
numbers in §0 were taken on `142afa66` and match the record's table.

## §1 — what the tree hands you

| the tree today | where |
|---|---|
| **`M68000.Decode` is the one decoder**: `Decoded(Family, Line, Size, Mode, Register, SourceMode, SourceRegister, Condition)`, `TryDecode(ushort, out Decoded)`, 78 families; `tests/680x0/decode-golden.txt` has 65 536 rows and `check-decode-golden` / the `validate.sh` row grade it. | `src/TheST.Machine/Cpu/M68000.Decode.cs`, `tests/680x0/decode-golden.txt` |
| **S3's analysis surface is landed**: `Analysis/Volume.cs` (FAT12 volume, boot report, extraction); `Analysis/PrgFile.cs` (`PrgFile.Parse`, `PrgVerdict`, `Header`, `Text`/`Data`/`Symbols`/`RelocationStream`, `Symbols`, `Fixups`, `ApplyRelocations(loadBase, image?)`, `EntryAddress(base) = base + 28`); `Analysis/Disassembly/{Instruction,InstructionReader,InstructionEncoder,Annotator,ControlFlow,Disassembly}.cs`; `Analysis/Annotations/{TrapTable,HardwareRegisters,VectorTable,SymbolTable}.cs`; `Analysis/JsonOut.cs`; `Analysis/Cli.cs`. | `src/TheST.Emulator/Analysis/` |
| **The listing model and encoder are S3's vocabulary**: `Instruction` (Address, Words, Family, Size, Operands, Text, Condition, TrapVector, InlineSelector, BranchWord, Target, RegisterMask, MovemToRegs, Annotations), `Operand` (Kind, Register, Displacement, Index facts, Value, EffectiveAddress, Size), `InstructionEncoder.Encode(Instruction) -> EncodeResult(Words, Refusal)`. It encodes the sample forms and refuses unsupported forms by name; S4 extends it data-driven by family/size/EA (do not add a compiler-specific switch in the emitter). | `src/TheST.Emulator/Analysis/Disassembly/{Instruction.cs,InstructionEncoder.cs}` |
| **CFG recovery is landed**: `ControlFlow.Build(image|prg, ...)` returns `Cfg` with `Instructions`, `Blocks`, `Edges`, `Functions` (entry, blocks, annotations, strings, callees), `JumpTables`, `Coverage`; blocks are maximal straight-line runs, calls seed functions, jump tables resolve `bra`/long-pointer tables, coverage is bytes code/data/unknown (sum == image bytes). | `src/TheST.Emulator/Analysis/Disassembly/ControlFlow.cs` |
| **The console has S3's six verbs and the one-object envelope**: `tools/analysis-cli/analysis-cli.csproj` (net11.0 Exe, project reference to `TheST.Emulator` only, no package, in `TheST.sln`), `Program.cs` is one line calling `TheST.Emulator.Analysis.Cli.Run(args, Console.Out)`. `Cli.Run(string[] args, TextWriter stdout)` is callable in-process; verbs `survey`, `files`, `extract`, `prg`, `disasm`, `cfg`; envelope `{"ok":true,…}` / `{"ok":false,"error":"…","where":"…"}`, exit 0/1, stable key order, no timestamps/absolute host paths. | `tools/analysis-cli/`, `src/TheST.Emulator/Analysis/Cli.cs` |
| **Witnesses and gate rows**: `CheckVolume.cs` (60 rows) and `CheckDisasm.cs` (50 rows) in `tools/validation-harness/`, dispatched from `Program.cs` beside `check-debugger`; `scripts/validate.sh` rows after the #427 debugger row. Both checks build literal fixtures and were proven red on mutated fixtures. | `tools/validation-harness/`, `scripts/validate.sh` |
| **EmuTOS symbols**: `roms/emutos-1.4/etos256uk.sym` (1 695 data lines) and `etos256uk.src` (1 705 lines; 10 header lines), `_v_bas_ad` at `$44E`; `SymbolTable.Load(symText, srcText?)` / `LoadFile`, duplicate names at one address kept. | `roms/emutos-1.4/`, `Analysis/Annotations/SymbolTable.cs` |
| **No reversible-C code exists**: no `ReverseC` directory, no `decompile`/`compile` CLI verbs, no `check-reversec`; the PRG reader and the encoder are the only vocabulary. | `grep -ri 'reversec\|decompile' src tools` finds only the design doc |

## §2 — the ticket's two questions, settled

### Q1 — the lowering rules of the three tiers

Write the lowering table **from `M68000.Decode.Family`, one row per opcode family**, so
the compiler's inverse is total over the 65 536 first words: for each family, the tier-1 operator
forms (same-size register/memory/immediate shapes with fixed lowering), tier-2 mnemonic intrinsics
(`cmp_w(a,b)`, `tst_w`, `bne_s`, `jmp_abs_l`, `movem_l_to`, `scc_eq`, `trap`, …) and the few tier-3
sugars (`if`/`while`/`do`/`for` with exactly one branch lowering). `M68000.Family` has 78 members;
the S3 encoder covers the sample forms — extend it by family/size/EA, not by a fixture-only switch.
Emit one statement per instruction; no constant folding, dead-code removal, loop normalisation or
expression merging in either direction. The decompiler emits a sugar only when the bytes are exactly
its lowering; the round trip decides every choice. Keep the table as data in the library (a row per
family and a census over the sample), not as comments.

### Q2 — the project manifest

The manifest carries the original PRG's `loadBase`, the header fields (`tsize`, `dsize`, `bsize`,
`ssize`, `flags`, `absflag`), the entry (`base + 28`) and the relocation set. The compiler derives
the relocation set deterministically from the declaration's absolute references (addresses in
operands or data words), ordered by position; the manifest's original `base` and header fields are
copied into the rebuilt PRG. The round-trip gate compares TEXT, DATA, the relocation stream and the
header fields, and reports the first differing statement and address.

## §3 — the ticket's asks, in order

Put the library under `src/TheST.Emulator/Analysis/ReverseC/` (namespace
`TheST.Emulator.Analysis.ReverseC`); no new package, net11.0; `TheST.Emulator` still references only
the Machine; the CLI still references the Emulator only.

### A1 — the language and its parser

Own small parser (no package): fixed-width types `u8/u16/u32/s8/s16/s32`, `T*`, `bool`, packed
`struct Name { … }` (alignment 1, declaration order, layout checked), `const`/`#define`, the machine
objects declared in generated `machine.h` (`d0l`…, `d0w`…, `d0b`…, `a0`…`a6`, `sp`, `n/z/v/c/x`),
top-level placement `@ address` on declarations/functions, labels at addresses. Names and types are
free: renaming a function, naming struct fields, typing a variable, adding comments must not change
bytes. Parse errors name the file/line/declaration.

### A2 — the decompiler (bytes → C)

From `PrgFile`/`ControlFlow` over the relocated image: one statement per instruction (canonical form
per encoding; tier 1 where its lowering is the same bytes, otherwise a tier-2 intrinsic), labels at
branch targets, functions at recovered entries, relocations applied, names from a session store when
one exists else address names (`sub_12345`, `L_1234`, `d_1234`). Emit declarations + statements +
manifest; no instruction is silently dropped and no placeholder is emitted.

### A3 — the compiler (C → bytes)

Two passes: layout (`@` declarations at addresses, functions/labels at their offsets) then lowering
(each statement to its instruction bytes via the S3-compatible encoder, each absolute reference to a
relocation entry ordered by position). Output: PRG image (TEXT + DATA + relocation stream + header
from the manifest). A declaration whose layout/type contradicts an operand size is a compile error at
the declaration; an unknown statement is a named compile error at its line.

### A4 — the round-trip gate and report

`compile(decompile(bytes)) == bytes` per segment (TEXT, DATA, relocation stream, header fields) and
after renames/types/comments. Report function by function, first mismatch with address, source line,
expected and actual words. Expose the report as a value the harness and CLI both read.

### A5 — the two CLI verbs and `check-reversec`

Add `decompile <prg>` and `compile --verify <project>` to `Cli` (same envelope, `--out` works), and a
new **`check-reversec`** harness check (`tools/validation-harness/CheckReverseC.cs`, dispatched in
`Program.cs`) with a literal fixture PRG built in C#:
1. bytes → C → bytes equal (TEXT, DATA, relocations, header fields);
2. renaming/typing declarations (fields, structs, functions) recompiles to the same bytes;
3. a deliberately wrong statement is reported at its address with the expected/actual words;
4. every instruction family of the sample is covered by an operator form or an intrinsic, and the
   count of each tier is printed (a census, not a hidden assertion);
5. CLI `decompile` and `compile --verify` stable across two runs and no absolute host path.

Add the `check-reversec` row to `scripts/validate.sh` after the #428 disasm row with its own printed
`ok` count (two-space style `  ok  ` if `CheckReverseC` prints like `CheckDisasm`).

## §4 — the bar to reproduce

| witness | reading on `142afa66` |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors; `analysis-cli` in the solution |
| `check-loader` | 120 `   ok ` |
| `check-debugger` | 36 `  ok  ` |
| `check-machine-api` | 33 `  ok  ` |
| `check-volume` | 60 `  ok  ` |
| `check-disasm` | 50 `  ok  ` |
| `scripts/check-layers.sh` | 16 `   ok `, Host → Emulator → Machine, no edge up |
| `scripts/validate.sh` | **PASS** on `142afa66`, clean tree, `runs/20261219T232029Z` — G8 7.35 ms of 20.03 (budget 7.50, desktop 6.73), n 1329, 38 572.2 pops/frame, boot desktop 939, G1/G2 6 255 506 words identical |
| `scripts/cpu-shape-check.sh 40ff08c0` | **PASS** all five verdicts, `runs/20261219T234333Z/shape`: corpus 317 500 / 317 500 both columns; folds `6b42ff6e…/859b4816…` desktop 939; mono `bba91c42…/1bcfebfc…` desktop 929; G8 median −0.08 ms on the desktop window (pops 38 572.2 both); interface PASS |
| `check-reversec` | new PASS, rows = its own printed `ok` count |

S4 is analysis-only: `TheST.Machine` must not move, the folds/desktop and corpus must come back
identical, and no bless is owed. Use the gate alone on a clean committed tree with its own `TMPDIR`;
clean `run.digest`/`run.stream` before a gate so `/opt/data` does not fill (the host has other
sessions' worktrees).

## §5 — traps

1. **The decoder is `M68000.Decode`; do not write a second decoder and do not widen `M68000`'s public
   surface** (`cpu-surface` / `check-decode-golden` pin it). The decompiler reads its `Family`/`Size`
   and S3's reader/encoder vocabulary.
2. **Use S3's `InstructionEncoder` as the lowering target** and extend it family/size/EA-driven. A
   compiler that emits only sample bytes is not the ticket; a refusal must stay a named refusal.
3. **No package, net11.0, Emulator references Machine only, CLI references Emulator only** — the
   layer rules and the two build rows (Debug/Release) grade it.
4. **PRG facts are S3's**: header is 5 longs at 2/6/10/14/18, `flags` unsigned long at 22,
   `absflag` word at 26 (not the brief's old "22/24"); relocation offsets are file offsets, `1` is
   a 254-byte skip with no fixup, the first 4-byte offset is the first fixup; `1` is not a fixup.
5. **The listing/envelope rule**: one JSON object on stdout, stable key order, no timestamps or
   absolute host paths; a release-mode/CLI error is `{"ok":false,"error":"…","where":"…"}` and exit 1.
6. **`--out` belongs to the envelope except for `extract --out <dir>`** (S3 fixed this once); keep
   the same rule for the new verbs.
7. **Bit-for-bit round trip includes the header fields and relocation set**, not only TEXT; the
   decompiled project's manifest carries them and the compiler reads them back.
8. **Fresh worktree has no `roms/` or vendor tree** — the §0 copy/fetch is what makes `boot` and the
   comments checks able to run; run it first.

## §6 — reading list

- **#429** (this ticket's question/deliver/witness), **#425** (S1–S6 map).
- **`design/analysis-toolchain.md` §5** (the reversible C: contract, language, tiers, compiler; the
  issue calls it §6 — the heading in the doc is §5), **§7.1** (CLI verbs and envelope), **§9**
  (`check-reversec`), **§11** (slices).
- **`research/st-disk-image-analysis.md` §5.2–5.6** (relocation before listing, annotation anchors,
  naming evidence, round-trip and shift test), §3.4 (PRG header/relocation table).
- **S3 surface**: `src/TheST.Emulator/Analysis/{PrgFile.cs,Volume.cs}`, `Analysis/Disassembly/`
  (`Instruction.cs`, `InstructionReader.cs`, `InstructionEncoder.cs`, `ControlFlow.cs`,
  `Disassembly.cs`), `Analysis/Annotations/SymbolTable.cs`, `Analysis/Cli.cs`,
  `tools/validation-harness/CheckDisasm.cs`, `CheckVolume.cs`; record
  `docs/handoffs/the-st-428-after-volume-and-program.md`.
- **Decoder/corpus**: `src/TheST.Machine/Cpu/M68000.Decode.cs`, `tests/680x0/decode-golden.txt`,
  `scripts/validate.sh` (the decode-golden row), `design/cpu-silicon.md` §6 for the bar.
- **After landing**: write the after-record per the `the-st-handoffs` skill; the next slice is
  **S5 #430** (assets) or **S6 #431** depending on the owner/map; check whether a sibling filed a
  brief first.
