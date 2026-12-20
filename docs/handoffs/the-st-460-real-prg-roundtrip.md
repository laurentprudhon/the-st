# #460 — Reversible C on real ST binaries — closing state

**Executed and closed on 2026-12-20 by the session that ran the previous revision of this file.**
Base `419e3717` (merge of #464, the brief's own landing). Code: `d4797c3c` (A1), `b675e468` (A2–A5),
`354424ff` (A4 cleanup: the value-range plumbing the slot rule replaced); PR #465. The docs commit
carries this closing state, the after-record (`docs/handoffs/the-st-460-after-real-prg-roundtrip.md`),
the design paragraphs (`design/analysis-toolchain.md` §5.3, §10) and the successor brief
(`docs/handoffs/the-st-447-s9-the-metal.md`). Ticket #460 is closed by the merge of PR #465.

All five asks landed. The 33-PRG real-world sweep is **33 of 33 byte-identical**
`compile(decompile(bytes)) == bytes` with `emitSugars: false` and `true` (was 21 of 33, the same 12
failures).

## §1 — what the tree hands you

| mechanism | the tree today at `354424ff` |
|---|---|
| **The trap #13/#14 convention (A1)** | The selector is a pushed word: EmuTOS `bios/vectors.S` `biosxbios` pops it (`move.w (sp)+,d0`), `include/{bdos,bios,xbios}bind.h` push it. `InstructionReader` decodes trap #13/#14 as **one word** — the word after the trap opcode is the next instruction at a block start as anywhere else (`4E4E 4E5E` = `trap #14; unlk a6`). `Instruction.InlineSelector` is gone; `InstructionEncoder` emits one word; `Annotator.SelectorFor` reads only the previous instruction's pushed selector (`InstructionReader.PushesWordSelector`/`PushedSelector`: `move.w #sel,-(sp)`, `pea $sel0000xxxx`, `clr.w -(sp)` → 0); `Lowerer` accepts `trap(vector)` only. Listing text `trap #13`, statement `trap(0x0D);`. |
| **The code/data gate and the instruction closure (A2)** | `Decompiler.GateSeeds(seeds, image, execStart)`: a relocated pointer names code only when a bounded trial decode from it ends at a terminator **and** no other relocated pointer lies strictly inside one of that decode's instructions (the misalignment test — a string's bytes swallowing the next routine's first word); every other seed is a data target. `Decompiler.Reachable(cfg, execStart, execEnd, codeSeeds, dataTargets, relocationSlots)`: the closure from the entry and the code seeds over the CFG's decodes (fall-through, branch, call, jump-table edges), never entering a data target, never starting an instruction inside a relocation slot (`prg.Fixups` 4-byte spans), never overlapping an instruction already placed (`Overlaps`). **Statements cover TEXT+DATA once each**; a decode reachable only through a rejected seed is data. `dataTargets` no longer cuts runs; `DataPointerTargets` is gone. |
| **The compiler's relocation-slot rule (A3–A5)** | `LowerEnv.RelocationSlots` = `manifest.Relocations` (the original PRG's offsets from TEXT's start). `Lowerer.Emit` and `Compiler.WriteScalar` relocate a longword **iff** its TEXT-relative offset is in that set (stored = value − `ImageStart`, fixup added); a longword at any other slot is written as-is, even when its value names an address in the image. The value-range test and its plumbing (`LowerEnv.ImageEnd`, `execEnd` parameters) are gone. absflag PRGs carry `Relocations` empty → stored absolute values, no fixup; the relocation stream is always `RelocationStream.Encode(fixups)` — the 4-byte `00000000` for an empty list, absflag PRGs included (RICK.DAT). |
| **The witnesses** | `check-reversec` **PASS 84 `  ok  `** (68 at the base; section 9 is the sweep's shapes as literal PRGs, 16 new rows: block-start trap #14 + two packed-Pea forms; a misaligned string pointer; a numeric-target `bcc.w` overlapping the next statement; a data seed's branch chain; a relocation slot; an absflag PRG; a fixup past the loaded image; an in-image absolute constant with an empty stream). Against the pre-fix library **13 of the 16 fail**. `check-disasm` 50 (rows moved to the pushed-selector sample: 19 listing rows), `check-st-calls` 45 (inline-selector fixtures → pushed-selector), `check-volume` 60, `check-layers` 16, seam checks 23 / 39 / 21 / 38. |
| **The sweep** | 33 PRGs from `hatari/tests/**`, `neost/gemdos/**`, `neost/disks/PDATS295.msa`, `steemsse-V4.2.0_R10/steem/doc/`, RICK.DAT — **33/33 equal** both modes; 72 634 statements (was 74 834; 2 200 mis-decoded data statements left the census); emission on: tier 1 34 181, tier 2 36 715, tier 3 1 738, OS calls 387 / 1 675, idioms 63 / 63, raw traps 202. Scratch probe: `/opt/data/cache/scratch-460/coverage` (repointed to this worktree; the 443 probe is untouched). |
| **Design** | `design/analysis-toolchain.md` §5.3 (the Decompiler's code/data gate and pushed-selector trap; the Compiler's slot rule and empty stream), §10 (the measured breadth at 33/33). |

## §2 — the residue that is not this ticket's

- **#461** — catalogue gaps from the same sweep: GEMDOS `$20` (31 raw sites), `$10`/`$11`/`$13`/`$16`,
  XBIOS 11/255 missing `TrapTable` rows; packed-Pea call shapes (`pea $(sel<<16|word)`; a long push
  plus `move.w #sel,-(sp)`) still raw (`raw trap statements 202` at `354424ff`). The packed-Pea
  **forms** round-trip (CheckReverseC section 9) and annotate by the pushed long's high word; what is
  missing is a sugar entry for them.
- **#456** — `analysis-cli cfg` still seeds its function list from every relocation target
  (`ControlFlow.RelocatedSeeds` unchanged); the **decompiler** gates the seeds itself now
  (`GateSeeds`), so `cfg` and `decompile` still disagree on which relocated pointers are functions.
- **#447 (S9)** — the next slice; brief filed: `docs/handoffs/the-st-447-s9-the-metal.md`.
- **#450 / #451** — the S5 sound residues (DMA sound capture; PSG register/envelope anchors), untouched.

## Next ticket

**#447 (S9)** — the metal in reversible C: EmuTOS decompiled, named from its own symbols, verified
byte-identical and shipped for stepping. Brief: `docs/handoffs/the-st-447-s9-the-metal.md`.
**Small alternative:** #461 (or #456). **The owner picks between them.**

## §3 — the bar this ticket held

Readings at `354424ff` on a clean tree, `TMPDIR=/opt/data/cache/scratch-460`: `dotnet build TheST.sln`
Debug/Release 0 warnings 0 errors; `dotnet build tools/validation-harness -c Debug` 0/0;
`check-layers.sh` 16; `check-disasm` PASS 50; `check-volume` PASS 60; `check-reversec` PASS **84**;
`check-st-calls` PASS 45; `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post`
23 / 39 / 21 / 38 PASS; `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` =
`3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99`,
`git diff --stat 419e3717 HEAD -- src/TheST.Machine` empty. Analysis only: full `validate.sh` and
`cpu-shape-check.sh` not owed while `src/TheST.Machine` does not move.

## §4 — traps that turned out to be real

1. **The trial-decode gate must test alignment against the other seeds.** A string's bytes can
   trial-decode to a terminator *by sailing into the routine after it*; the tell is another seed
   lying strictly inside one of its decoded instructions (cyccheck `nop+asr+add\0` → `bcc.w`
   swallowing the routine's `0x7002`). A seed boundary inside a decode is **not** a crossing
   (keytest 0x101CE falls into 0x101FA) — only strictly inside.
2. **A rejected seed must not leak decodes.** The old cut removed the run from the data target onward;
   the branch targets *inside* a data decode still became leaders and decoded code out of a table
   (int_test 0x103E6, keytest 0x1168C, DISK_IMG 0x187CC). Keeping only the closure from the entry and
   the code seeds removes them all.
3. **A relocation slot is not an instruction start.** The low word of a relocated pointer inside the
   table (`0x7002`/`0x4E75`/`0xEA`) decodes canonically; a branch into it (cyccheck 0x101DA →
   0x10214) must not be taken — an instruction whose start lies inside a fixup longword's 4 bytes is
   refused, and the slot stays one `u32` declaration.
4. **The value range cannot decide a relocation, in both directions.** CUBE3D's relocated pointer past
   `execStart+Tsize+Dsize+Bsize`; CURLY's in-image absolute constant with an empty stream. The
   manifest's `Relocations` (offsets from TEXT start) is the rule; the compiler adds a fixup iff the
   longword sits at a slot in that set.
5. **`RelocationStream.Encode([])` is `00000000` (4 bytes)** and the absflag PRGs carry it too
   (RICK.DAT, CHUCHU, HALLUCIN); an absflag PRG with no fixups needs no special stream branch.
6. **Trap #13/#14's inline selector is not a TOS convention** — EmuTOS `biosxbios` pops the selector
   from the stack; `CheckDisasm`/`CheckStCalls`' inline-selector fixtures were a #442 assumption and
   moved to the pushed form (counts unmoved: 50 / 45).
7. **`dotnet build TheST.sln` does not rebuild `tools/validation-harness`** — build the harness
   project explicitly before counting rows.

## §5 — reading list

`docs/handoffs/the-st-460-after-real-prg-roundtrip.md` (commits, witnesses, findings, what remains);
`docs/handoffs/the-st-447-s9-the-metal.md` (the successor); `src/TheST.Emulator/Analysis/ReverseC/`
(`Decompiler.GateSeeds`/`Reachable`/`Overlaps`, `Lowerer.LowerEnv.RelocationSlots`/`Emit`,
`Compiler.CompileCore`/`WriteScalar`); `Disassembly/InstructionReader.cs` (the trap case);
`tools/validation-harness/CheckReverseC.cs` section 9; `design/analysis-toolchain.md` §5.3, §10.
