# #460 — Reversible C on real ST binaries: 12 of 33 PRGs still fail the round trip

**Session brief, written 2026-12-20 on the owner's host (WSL) by the session that landed #443's
default ruling, after #463 merged.** Readings re-taken on **`a7261e1d`** (code `8628e425`, witness
`8d4be95e`; the merge of #463, which sits on the #443 merge `470882a3`). Ticket **#460** is open
and unblocked: #443 (the catalogue sugars, the sweep and its three fixes) has landed. Siblings:
**#461** (catalogue gaps and packed-Pea call shapes, found by the same sweep) is open and
independent; **#447** (S9, EmuTOS in reversible C) is unblocked but hits these same round-trip
shapes on a 256 KB image; **#456** (the CFG's relocated-pointer seeds) is small and independent.

**Next ticket:** #460. **Small alternative:** #461 (or #456). **The owner picks between them.**

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 460-real-roundtrip /opt/data/the-st-wt/460-real-roundtrip origin/main
cd /opt/data/the-st-wt/460-real-roundtrip

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-460
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release
dotnet build tools/validation-harness -c Debug   # the solution build does not rebuild the harness

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh | grep -c '   ok '    # 16
$H check-disasm   | grep -c '^  ok  '              # 50
$H check-volume   | grep -c '^  ok  '              # 60
$H check-reversec | grep -c '^  ok  '              # 68
$H check-st-calls | grep -c '^  ok  '              # 45
$H check-reversec | tail -1                        # check-reversec PASS
$H check-st-calls | tail -1                        # check-st-calls PASS
```

The block was run end to end on `a7261e1d` in a throwaway worktree and removed; the numbers were
re-taken there. Re-take them on the tip you cut your worktree from.

## §1 — what the tree hands you

| what | the tree today on `a7261e1d` |
|---|---|
| **The reversible C (landed #429, #443)** | `Analysis/ReverseC/`: `Model.cs`, `Parser.cs`, `LoweringTable.cs`, `Lowerer.cs`, `Decompiler.cs`, `Compiler.cs`, `Project.cs`, `RoundTrip.cs`, `SugarRegistry.cs`. Tier-3 catalogue sugars are **626 entries** keyed by the #442 rows (`SugarRegistry.cs`): 510 pushed-selector call variants (102 rows x five stack adjusts), 72 AES/VDI refusals, 44 machine idioms (11 x four address encodings base `abs.w`, `_l` $00FFxxxx, `_l28` $0FFFxxxx, `_l32` $FFFFxxxx). `Decompiler.Decompile(bytes, base)` and `RoundTrip.Verify(bytes, base)` default `emitSugars: true` (owner's ruling, `8628e425`); `emitSugars: false` or CLI `decompile`/`init --no-sugars` keeps raw statements (tier 3 = 0). Raw statements carry the #442 annotations in their comments. CLI `decompile <prg> [--base <addr>] [--no-sugars]`, `compile --verify <project>`. |
| **Three fixes #443 landed in passing** | `Lowerer.RelocationSlots` no longer counts `Moveq`/`Addq`/`Subq` immediates as extension words; `Compiler`'s relocation/fixup range includes BSS (`execStart + Tsize + Dsize + Bsize`); `InstructionReader.PushesWordSelector`/`PushedSelector` recognise Pea, Clr to sp and any move to sp as pushed-selector calls (selector = word immediate, high word of a packed long push, or 0 for `clr.w`). These took the sweep 8 -> 21 byte-identical PRGs; a red on those 21 means you broke one. |
| **The witnesses (green now)** | `tools/validation-harness/CheckReverseC.cs`: **68 `  ok  `** — section 8 is the catalogue sugars' witness (70-instruction fixture, default == explicit `emitSugars: true`, `--no-sugars` tier 3 = 0, round trip), and the totality sweep of all 45 815 non-illegal first words; `CheckStCalls.cs`: **45 `  ok  `** (three trap shapes: pushed selector, inline selector, trap #2 entry); `CheckDisasm.cs`: **50 `  ok  `** (has inline-selector `trap #13 $0002` / `trap #14 $0014` rows). |
| **The sweep, its corpus and its tool** | 33 PRGs parsed from the tree's `hatari/tests/**`, `neost/gemdos/**`, `neost/disks/PDATS295.msa` (UNITERM, UNIEDIT, KEYEDIT, EZGEM, 20ATO20C), `steemsse-V4.2.0_R10/steem/doc/` and rick-dangerous RICK.DAT (from `/opt/data/the-st-analysis/rick-dangerous/project/disks/05a43357dff2f9ab.st!RICK.DAT`), decompiled at base `0x00010000`: **74 834 instructions** in the decompiler's CFG. **21/33 are byte-identical** `compile(decompile(bytes)) == bytes`; the **same 12 fail with `emitSugars: false` and `true`**. Scratch probe: `/opt/data/cache/scratch/443-coverage/Program.cs` (+ `out.txt` with both failure sets); its `coverage.csproj` references `/opt/data/the-st-wt/443-st-sugars/src/TheST.Emulator/TheST.Emulator.csproj` — repoint it to your worktree or re-derive; it is a scratch measurement, not a gate. |

### The 12 failures (line numbers are `statements.c` under `emitSugars: true`; anchor on the address)

| # | binary | failure |
|---|---|---|
| 1 | `neost/disks/PDATS295.msa!UNITERM.PRG` | `compile statements.c:4031: statement 'unlk(a6);' overlaps statement 'trap(0x0E, 0x4E5E);' at address 0x000139F2` — the CFG block starts at the trap #14; `0x4E5E` is the `unlk a6` opcode and was eaten as an inline selector (`trap #14 $4E5E`). |
| 2 | `hatari/tests/cpu/int_test.tos` | `compile statements.c:353: statement 'bcc_s(0x0001044E);' overlaps statement '*(u16*)(--a1) |= 0x6464;' at address 0x000103E8` — numeric branch target, statement length/layout overlap. |
| 3 | `hatari/tests/cycles/cyccheck.prg` | `compile statements.c:109: statement 'd0l = 2;' overlaps statement 'bcc_w(0x0001714C);' at address 0x0001014A` — word branch with a numeric target. |
| 4 | `hatari/tests/keymap/keytest.prg` | `compile statements.c:1996: statement 'move_l(*(u32*)(a5 + 0x2D2D), *(u32*)(--a6));' overlaps statement 'move_l(...same...);' at address 0x0001168C` — the same statement at one address twice. |
| 5 | `neost/gemdos/DEMOS/CUBE3D.TOS` | `text at 0001002A: expected 49F9 0001 6318, actual 49F9 0002 6334` — `lea(0x00026334, a4);` (`lea $00026334,a4` at 0x1002A, a relocated long): the loaded value `0x26334` lies past `execStart+Tsize+Dsize+Bsize` (`0x22c40`), so the compiler stored the absolute value instead of the offset `0x16318` + fixup. |
| 6 | `neost/gemdos/DEMOS/CURLY/CURLY.TOS` | `text at 00010036: expected 20BC 0004 1678, actual 20BC 0003 165C` — the opposite direction: the PRG's relocation stream is empty (`fixups 0`, header `absflag 0`), `*(u32*)a0 = 0x00041678;` is an absolute constant inside the image; the compiler created a relocation and stored `0x3165C` (= `0x41678 - execStart`). |
| 7 | `neost/gemdos/DEMOS/HALLUCIN/HALLUCIN.TOS` | `compile statements.c: absflag is nonzero (no relocation stream) but the code has absolute references into the image` — an absflag PRG. |
| 8 | `neost/gemdos/CHUCHU_L/CHUCHU.TOS` | same absflag refusal (the gemdos copy; the disk copy is #9). |
| 9 | `neost/disks/CHUCHU_L/CHUCHU.TOS` | same absflag refusal. |
| 10 | `neost/disks/PDATS295.msa!EZGEM/EZGEM.TOS` | `compile statements.c:4204: statement 'd2b |= 0x63;' overlaps statement 'd0b |= 2;' at address 0x000139C2` — overlap, same class as #2. |
| 11 | `steemsse-V4.2.0_R10/steem/doc/DISK_IMG.PRG` | `compile statements.c:8106: statement 'bne_s(L_000187EE);' overlaps statement 'a0 = *(u32*)(sp + 0x6620);' at address 0x000187CC` — branch statement overlaps the next statement. |
| 12 | `../../the-st-analysis/rick-dangerous/project/disks/05a43357dff2f9ab.st!RICK.DAT` | `relocations at : expected 00, actual` — relocation segment mismatch with no text `first`; the PRG's relocation stream (data fixups) differs from the derived one. |

(From `/opt/data/cache/scratch/443-coverage/out.txt`, `emitSugars=True`; the `emitSugars=False`
failure set is identical with statements.c line numbers shifted by the emitted sugar statements.)

## §2 — the asks, in the order to take them

Each ask is one mechanism with a **literal witness**: a C# fixture of words (or a PRG built from
literal words in the check), never a committed binary. Add the witness row in
`tools/validation-harness/CheckReverseC.cs` (round-trip section or a new numbered section) before
or with the fix; name the check's new count and patch every doc quoting it.

### A1 — the block-start trap #13/#14 and the inline-selector convention

- Fix failure #1 (`UNITERM 0x139F0 4E4E 4E5E`): a trap #13/#14 at a block start whose selector
  was pushed in a predecessor block must not read the following instruction word as an inline
  selector. `InstructionReader.PushesWordSelector` already accepts Pea/Clr/move-to-sp; the hole is
  when the reader has no contiguous previous instruction (branch target / block start).
- **The convention question must be settled first with the EmuTOS source**: `roms/emutos-1.4/emutos-src-1.4.tar.gz` ->
  `bios/vectors.S` `_biostrap`/`_xbiostrap`/`biosxbios` (the handler pops the selector from the
  stack with `move.w (sp)+,d0` after the exception frame is removed — there is no inline selector
  after the trap opcode). Packed-Pea callers put the selector in the high word of the pushed long
  (`PushedSelector` reads it). If the inline-selector decode is not a TOS convention, restrict the
  reader to the pushed-selector path; then **the inline-selector rows in `CheckDisasm.cs` (lines
  ~68-69, ~185-189, ~483-484) and `CheckStCalls.cs` (lines ~75-87, ~299-300) move with the
  convention** — quote both counts (50 / 45) and patch the docs quoting them in the same docs pass.
- Witness: literal words `4E4E 4E5E` at a block start (trap #14 followed by `unlk a6`), plus the
  packed-Pea forms (`pea $00010002; trap #13` and `pea $00020007; move.w #3,-(sp); trap #13`).

### A2 — the statement overlaps (int_test, cyccheck, keytest, EZGEM, DISK_IMG)

- Diagnose the common shape: numeric branch target vs label target (`bcc_s(0x0001044E);`,
  `bcc_w(0x0001714C);`), a statement placed at the same address twice (`keytest 0x1168C`,
  `EZGEM 0x139C2`), and a label-targeted branch overlapping the next statement (`DISK_IMG
  0x187CC`). The compiler's `Place` refuses overlapping coverage — the decompiler's layout pass
  (statement lengths per address) and its emission must agree for these targets.
- Take the cheapest first (`cyccheck`: `d0l = 2;` + `bcc_w(0x0001714C)` at `0x1014A`), then the
  duplicate-address pair and the label-target case.
- Witness: one literal word fixture per shape — a numeric-target `bcc_w` overlapping the previous
  statement, a duplicate statement address, a label-targeted branch followed by a statement at the
  same address — each `RoundTrip.Verify` equal and the statements covering distinct addresses.

### A3 — absflag PRGs (CHUCHU x2, HALLUCIN)

- `absflag = 1` means the program is loaded at an absolute address with **no** relocation stream;
  the decompiler applied the base (`0x1001C`) and rendered absolute references into the image, and
  the compiler then refuses them because there is no relocation stream to carry them. Decide from
  the PRG header and `Compiler`'s absflag rule how the decompiler spells an image address for an
  absflag PRG (keep the file's stored absolute form; no fixup), not by disabling the refusal for
  relocatable PRGs.
- Witness: literal PRG bytes with `absflag = 1`, no relocation stream, one `move.w #$1F40` or
  `lea $xxxx` into the image; `compile(decompile(bytes)) == bytes`.

### A4 — a relocated image address is not the same thing as an absolute constant (CUBE3D, CURLY)

- The decompiler renders a long operand as a number, and the compiler decides "this value is an
  image address, relocate it" from the range `value >= ImageStart && value < ImageEnd`. Both real
  binaries falsify the range rule, in opposite directions:
  - **CUBE3D** `0x1002A`: `lea(0x00026334, a4);` came from an original relocated long
    (`expected 49F9 0001 6318`); the loaded value `0x26334` is past the loaded image end
    `execStart+Tsize+Dsize+Bsize` (`0x22c40`), so the compiler stored it absolute and no fixup.
  - **CURLY** `0x10036`: `*(u32*)a0 = 0x00041678;` is an absolute constant stored in a PRG whose
    relocation stream is empty (`fixups 0`, header `absflag 0`); the value lies inside the image,
    so the compiler subtracted `execStart` (`0x0003165C`) and emitted a fixup the original never
    had.
- The fact "this long is relocated" has to travel from the decompiler to the compiler (a spelling
  in the statement or a manifest/fixup-set rule — the range test alone cannot decide it), and the
  round trip must stay equal for both directions.
- Witness: two literal PRGs — (a) a fixup whose loaded value is past `execStart+Tsize+Dsize+Bsize`,
  (b) an empty relocation stream with an in-image absolute long — each `compile(decompile(bytes))
  == bytes`, relocation streams equal. If the fix also covers A3, say so and keep one witness per
  direction.

### A5 — RICK.DAT's relocation stream

- `RICK.DAT` (the rick-dangerous PRG named `.DAT`) differs only in the **relocation segment**
  (`relocations at : expected 00, actual` — no `first` mismatch). Compare the original stream with
  the derived one (`RelocationStream` bytes, fixup offsets/duplicates/data ordering) and fix the
  encoder or the fixup ordering.
- Witness: literal PRG with data longword fixups whose derived stream matches the original bytes.

## §3 — the bar to reproduce

Readings on `a7261e1d`, clean tree (a throwaway worktree; docs stashed):

| witness | reading on `a7261e1d` |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors |
| `dotnet build tools/validation-harness -c Debug` | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` |
| `check-disasm` | PASS — 50 `  ok  ` |
| `check-volume` | PASS — 60 `  ok  ` |
| `check-reversec` | PASS — 68 `  ok  ` (may move by deliberate new rows: quote both counts) |
| `check-st-calls` | PASS — 45 `  ok  ` (may move if A1 moves the inline-selector row: quote both counts) |
| `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` | 23 / 39 / 21 / 38 `   ok `, stay green |
| `src/TheST.Machine` | unchanged: `git ls-tree -r HEAD -- src/TheST.Machine \| sha256sum` = `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99`, `git diff --stat a7261e1d HEAD -- src/TheST.Machine` empty |
| the 33-PRG sweep (diagnostic, not a gate) | 21/33 equal; the 12 above; same failure set with `emitSugars: false` and `true` |

Analysis only: by the owner's ruling the full `scripts/validate.sh` gate and the shape check are
not owed while `src/TheST.Machine` does not move; prove it by the hash and the non-Analysis diff.

## §4 — traps

1. **TOS/EmuTOS selector is on the stack** (`bios/vectors.S` `biosxbios`: `move.w (sp)+,d0`); a
   block-start trap #13/#14 must never consume the next instruction word. `CheckDisasm` and
   `CheckStCalls` currently carry inline-selector fixtures from #442 — settle the convention
   against EmuTOS and the real binaries, move the rows if the convention changes, quote both
   counts and patch every doc quoting the old count in the same docs pass.
2. **Sugars are the default since `8628e425`** (`emitSugars: true`; `false` / `--no-sugars`
   disables). Fix the round trip in the decompiler/compiler; the verdict must stay identical with
   emission on and off — never turn sugars off to make a binary pass.
3. **Two fixes from #443 look like these symptoms but are already in**: inline immediates in
   `RelocationSlots` and the BSS in the relocation range (21/33 now equal). A red on a passing
   binary means you broke one of them.
4. **`dotnet build TheST.sln` does not rebuild `tools/validation-harness`** — build the harness
   project explicitly, or the check runs the previous binary and repeats the last tree's counts.
5. **A brief's reading is not a gate**: `/opt/data/cache/scratch/443-coverage` is the host's
   scratch probe (its csproj references the #443 worktree — repoint it); its `out.txt` records
   both failure sets. The harness witnesses must be literal words in C#, never committed binaries
   (copyright, reproducibility).
6. **statement line numbers shift between `emitSugars` true and false** (sugar statements and
   annotations change the line count); anchor failures and checks on the address and the words,
   not on `statements.c` line numbers.
7. **Instrumentation never rides into a commit**; log scratch runs under
   `/opt/data/cache/scratch-460`, revert before the commit that keeps the finding.
8. **Machine untouched**: no `src/TheST.Machine` change, no `research/vendor` change; prove by
   the hash and the empty diff.

## §5 — reading list

- **#460** (the body and its examples), **#461** (catalogue gaps and packed-Pea call shapes from
  the same sweep), **#447** (S9, the next consumer — its 256 KB EmuTOS round trip needs these
  fixes), **#456** (CFG relocated-pointer seeds vs the data gate), **#443** (closing brief
  `docs/handoffs/the-st-443-st-sugars.md` and after-record `the-st-443-after-st-sugars.md`: the
  sweep, the variants and the three fixes), **#442** (the catalogue: `the-st-442-st-library.md`),
  **#429** (the reversible C).
- **`design/analysis-toolchain.md`** §5.2 (the language and tiers), §5.3 (decompiler, compiler,
  annotations and the sugar default), §5.4, §7.1 (the CLI verbs and `--no-sugars`), §9 (the
  witnesses), §10 (the measured breadth, the settled default).
- **The reversible C**: `src/TheST.Emulator/Analysis/ReverseC/{Model,Parser,LoweringTable,Lowerer,Decompiler,Compiler,Project,RoundTrip,SugarRegistry}.cs`
  — `Decompiler.Decompile` / `TryMatchSugar`, `Compiler.CompileCore` / `Place` / relocation range,
  `Lowerer.RelocationSlots`, `RoundTrip.Verify`, `Manifest` (`Hdr` fields incl. `AbsFlag`, `Bsize`,
  `Relocations`, `OriginalRelocations`).
- **Disassembly / annotations**: `src/TheST.Emulator/Analysis/Disassembly/{InstructionReader,Annotator,ControlFlow}.cs`
  (`InstructionReader.PushesWordSelector`/`PushedSelector`, the trap decode branch);
  `Analysis/Annotations/TrapTable.cs`.
- **The witnesses**: `tools/validation-harness/CheckReverseC.cs` (sections 1-8, the round-trip gate,
  the totality sweep, the sugar witness), `CheckStCalls.cs` and `CheckDisasm.cs` (the inline-selector
  fixtures).
- **The oracle**: `roms/emutos-1.4/emutos-src-1.4.tar.gz` — `bios/vectors.S` (`_biostrap`,
  `_xbiostrap`, `biosxbios`, selector pop) and `include/{bdosbind,biosbind,xbiosbind}.h`.
- **Scratch**: `/opt/data/cache/scratch/443-coverage/{Program.cs,coverage.csproj,out.txt}` (the
  33-PRG sweep), `/opt/data/cache/scratch/443-survey/` (the variant survey).
