# #460 — Reversible C on real ST binaries — the after-record

**Record written 2026-12-20 on the owner's host (WSL) by the session that executed
`docs/handoffs/the-st-460-real-prg-roundtrip.md`.** Base `419e3717` (merge of #464, the brief's own
landing; readings re-taken there: `check-layers` 16, `check-disasm` 50, `check-volume` 60,
`check-reversec` 68, `check-st-calls` 45, sweep 21/33). Code: `d4797c3c` (A1), `b675e468` (A2–A5),
`354424ff` (A4 cleanup), `f29b730f` (A4 comments); PR #465. The docs commit carries this record, the
closing state of the brief, the design paragraphs and the successor brief
(`docs/handoffs/the-st-447-s9-the-metal.md`). Ticket #460 is closed by the merge of PR #465.

The brief asked for A1–A5 against 12 of 33 failing PRGs. All five landed, and the 33-binary sweep is
**33 of 33 byte-identical** with `emitSugars: false` and `true`.

## Commits, by slice

- **`d4797c3c` — A1: the trap #13/#14 selector is a pushed word.**
  - Convention settled from the oracle: `roms/emutos-1.4/emutos-src-1.4.tar.gz` →
    `bios/vectors.S` `biosxbios` pops the selector after the exception frame (`move.w (sp)+,d0`);
    `include/{bdos,bios,xbios}bind.h` push it (`move.w %op,-(sp)`). No inline selector exists.
  - `InstructionReader.ReadInstruction`: the trap case is one word, `trap #n`, whatever the previous
    instruction is; `Instruction.InlineSelector` removed from the model, `InstructionEncoder` and
    `Annotator.SelectorFor` (pushed-selector lookup only). `Lowerer` `trap(vector)` takes one
    argument ("the selector is a pushed word, not a trap argument"); the Decompiler renders
    `trap(0x0N)`.
  - `TrapTable.cs`: the BIOS comment "selector word at sp+0 (inline after the trap)" → pushed word.
  - `CheckDisasm.cs`: the sample's BIOS/XBIOS calls are `move.w #$0002,-(sp); trap #13` and
    `move.w #$0014,-(sp); trap #14` (19 listing rows; addresses renumbered); `CliSection` 17 → 19
    rows; annotation rows read the pushed selector. `CheckStCalls.cs`: the two inline fixtures and
    their `FixtureSites` entries use `move.w #sel,-(sp)`.
  - `CheckReverseC.cs` section 9 (A1, 4 rows): block-start `4E4E 4E5E 4E75` round-trips as
    `trap(0x0E); unlk(a6); rts();` with no `0x4E5E` selector; `pea $00010002; trap #13` →
    BIOS Bconstat; `pea $00020007; move.w #3,-(sp); trap #13` → BIOS Bconout.
  - After this slice alone the sweep was still 21/33: UNITERM's trap overlap was gone and the block
    failed next on an A2-class overlap at 0x39B9C.
- **`b675e468` — A2–A5: the decompiler's instruction closure and the compiler's relocation-slot rule.**
  - `Decompiler`: `GateSeeds(seeds, image, execStart)` — a seed is code only when its bounded trial
    decode ends at a terminator **and** no other seed lies strictly inside one of the trial's
    instructions (the misalignment test); `Reachable(cfg, execStart, execEnd, codeSeeds,
    dataTargets, relocationSlots)` — the closure from the entry and the code seeds over the CFG's
    decodes (fall-through, branch, call, jump-table edges), never entering a data target, never
    starting inside a relocation slot (`prg.Fixups`, 4 bytes each), never overlapping a placed
    instruction (`Overlaps`); the `DataPointerTargets` run cut is gone; `functionEntries` and the
    jump-table targets are filtered to kept instructions.
  - `Lowerer`/`Compiler`: `LowerEnv.RelocationSlots` (`manifest.Relocations`, offsets from TEXT's
    start); `Emit` and `WriteScalar` relocate a longword iff its TEXT-relative offset is in that set
    (stored = value − `ImageStart`, fixup added) and write any other slot as-is; the relocation
    stream is always `RelocationStream.Encode(fixupsSorted)` (the 4-byte `00000000` for an empty
    list, absflag PRGs included); the absflag refusal stays for a non-empty fixup list.
  - `CheckReverseC.cs` section 9 (A2–A5, 12 rows): misaligned pointer (`nop+asr+add\0` + the routine
    it swallows), numeric-target `bcc.w` whose extension word is a branch target, rejected data
    seed's branch chain, relocation slot (branch into the pointer's low word), absflag PRG, fixup
    past the loaded image, in-image absolute constant with an empty stream.
- **`354424ff` — A4 cleanup.** `LowerEnv.ImageEnd` and the `execEnd` parameters of
  `SerializeData`/`WriteInit`/`WriteScalar` were read only by the value-range test; removed.
- **`f29b730f` — A4 comments.** The `Compiler`/`Project`/`Lowerer` class docs and the decompiled
  declarations' header comment still stated the value-range rule and the inline selector; rewritten
  to the slot set and the pushed word. `CheckReverseC`'s section-1 description "the relocation
  derived from the value" → "the long sits at an original relocation slot".
- **the docs commit** — `design/analysis-toolchain.md` §5.3 (the code/data gate and the slot rule),
  §10 (the 33/33 paragraph); `docs/handoffs/the-st-460-real-prg-roundtrip.md` rewritten as the
  closing state; this record; `docs/handoffs/the-st-447-s9-the-metal.md` (the successor brief).

## The witnesses, before and after

| witness | base `419e3717` | tip `f29b730f`, clean tree |
|---|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `dotnet build tools/validation-harness -c Debug` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` | 16 `   ok ` |
| `check-disasm` | PASS — 50 `  ok  ` | PASS — 50 `  ok  ` (sample rows rewritten, count unmoved) |
| `check-volume` | PASS — 60 `  ok  ` | PASS — 60 `  ok  ` |
| `check-st-calls` | PASS — 45 `  ok  ` | PASS — 45 `  ok  ` (fixtures rewritten, count unmoved) |
| `check-reversec` | PASS — 68 `  ok  ` | PASS — **84 `  ok  `** (+16, section 9) |
| `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` | 23 / 39 / 21 / 38 `   ok ` | 23 / 39 / 21 / 38 `   ok ` |
| the 33-PRG sweep, `emitSugars: false` | 21/33 equal, 74 834 statements | **33/33 equal**, 72 634 statements (tier 1 35 069, tier 2 37 565) |
| the 33-PRG sweep, `emitSugars: true` | 21/33 equal, 74 834 (35 734 / 37 358 / 1 742), OS calls 388 / 1 679, idioms 63 / 63, raw traps 206 | **33/33 equal**, 72 634 (34 181 / 36 715 / 1 738), OS calls 387 / 1 675, idioms 63 / 63, raw traps 202 |
| `src/TheST.Machine` | `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` | same hash; `git diff --stat 419e3717 HEAD -- src/TheST.Machine` empty |

The sharpest proof is two-sided. **First**, section 9's rows were run against the pre-fix library
(`git stash push -- src/`, rebuild the harness, `check-reversec`): **71 `  ok  ` / 13 FAIL** — the
compile refusals and mismatches were the sweep's own failures (the trap-14 misread
`trap(0x0E, 0x4E5E)`, `statement 'd0l = 2;' overlaps statement 'bcc_w(0x0001702C);'`, `statement
'd0b |= 1;' overlaps statement '*(u32*)(--sp) = 1;'`, the absflag refusal, `expected 41F9 0001 0000,
actual 41F9 0002 001C`, `expected 20BC 0001 0020, actual 20BC 0000 0004`); the three that passed on
both trees are the packed-Pea forms, which are the pushed-selector path's assertion. **Second**, on
the branch all 16 hold and the sweep moved 21 → 33 with the machine hash the base's and an empty
diff.

The full `scripts/validate.sh` gate and `scripts/cpu-shape-check.sh` were **not** run: analysis only,
`src/TheST.Machine` does not move (hash and empty diff above), so no bless is owed.

## What the session found beside the ticket, each with its disposition

- **The `TrapTable.cs` BIOS comment claimed an inline selector** ("selector word at sp+0 (inline
  after the trap)") — contradicted the EmuTOS pop: **fixed in `d4797c3c`.**
- **`CheckDisasm`'s sample and `CliSection` were built around the inline selector** (rows 17,
  addresses after offset 26) — moved to the pushed-selector sample (19 rows): **fixed in
  `d4797c3c`**; counts unchanged (50 / 45).
- **Stale class docs after the slot rule** (`Compiler`, `Project`, `Lowerer`, the decompiled
  declarations' comment, a CheckReverseC description string): **fixed in `f29b730f`.**
- **`docs/handoffs/the-st-443-st-sugars.md` §4 trap 5** ends "A trap at a block start still needs
  the #460 fix" — now done; left as written (it is #443's closing record, not a program).
- **`ControlFlow.RelocatedSeeds` is unchanged** — `analysis-cli cfg` still lists every relocation
  target as a function while the decompiler gates the seeds itself (`GateSeeds`). That is **#456**'s
  scope (open); the decompiler no longer relies on it.
- **Packed-Pea call shapes** (`pea $(sel<<16|word); trap #13`, `pea $((w0<<16)|w1); move.w #sel,-(sp);
  trap #13`) now round-trip and annotate by the pushed long's high word; a tier-3 sugar for them is
  **#461**'s (open).
- **The scratch probe** `/opt/data/cache/scratch-460/coverage` is a copy of the #443 probe repointed
  to this worktree (`/opt/data/cache/scratch/443-coverage` untouched); `out-base.txt`, `out-3.txt`
  etc. are the sweep runs quoted above. Not a gate, not committed.
- **The EmuTOS 256 KB image's link base is `0x00e00000`, not `0xFC0000`** (`.sym` `__text` at
  `0x00e00000`, `startup.o` `0x00e00000`, `_main` `0x00e00030`; `emutos.ld` `ROM_ORIGIN 0x00e00000`
  for the non-192K build; the image's first word `602E` is `bra.s` to `_main`). The #447 brief
  carries the correction.

## Traps, for the next session

1. **The trial-decode gate needs the alignment test, not only the terminator test.** A string can
   trial-decode to `rts` by sailing into the next routine; what betrayed it was another relocated
   pointer lying *strictly inside* one of its decoded instructions (cyccheck `nop+asr+add\0` → the
   `bcc.w` at 0x1028 swallowing the routine's `0x7002`). A seed that falls on an instruction
   **boundary** inside the decode is not a misalignment (keytest 0x101CE walks into 0x101FA).
2. **Cutting runs at data targets is not enough**: branch targets *inside* a rejected seed's decode
   still become leaders and decode code out of a table (int_test 0x103E6, keytest 0x1168C, DISK_IMG
   0x187CC). Keeping only the closure from the entry and the code seeds removes them; the 2 200
   statements that left the census were those data decodes.
3. **A relocation slot has no instruction at its start or inside its 4 bytes.** The pointer's low
   word decodes canonically (`0x7002`, `0x4E75`, `0x00EA` → `btst`) and a garbage branch reaches it
   (cyccheck 0x101DA → 0x10214); refuse the start and the slot renders as one `u32` again. An
   instruction that *began before* the slot (an `abs.l` operand) is of course fine — policy is
   "start address inside the slot", not "covers".
4. **The value range fails in both directions on real PRGs** (CUBE3D relocates past
   `execStart+Tsize+Dsize+Bsize`; CURLY stores an in-image constant with an empty stream). The
   manifest's relocation offsets from TEXT's start are the rule; `RelocationStream.Encode([])` is
   the 4-byte `00000000` the absflag PRGs carry too (RICK.DAT).
5. **`InstructionReader.Read(..., previous)` still takes the predecessor** (the annotator and the
   trial decode pass it) but the reader no longer uses it for the trap; do not re-add a heuristic
   that consumes a word after trap #13/#14.
6. **`dotnet build TheST.sln` does not rebuild `tools/validation-harness`** — build the harness
   project explicitly before quoting a count (the sweep probe rebuilds against the Emulator project,
   not the harness).
7. **A stale check row can pass on a wrong premise**: section 9's packed-Pea rows pass on the pre-fix
   library too; when proving a row can fail, say which rows did.

## The bar as it now stands

Readings at `f29b730f` on a clean tree, `TMPDIR=/opt/data/cache/scratch-460`: build Debug/Release
0 warnings 0 errors; harness Debug 0/0; `check-layers.sh` 16; `check-disasm` PASS 50; `check-volume`
PASS 60; `check-reversec` PASS 84; `check-st-calls` PASS 45; `check-seam` / `check-seam-debug` /
`check-boot-image` / `check-input-post` 23 / 39 / 21 / 38 PASS; `src/TheST.Machine` hash
`3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99`, empty diff from `419e3717`;
sweep 33/33 both modes. Analysis only: `validate.sh` and `cpu-shape-check.sh` not owed.

## What remains

- **#461** — the catalogue rows for the selectors the sweep still reports raw (`GEMDOS $20` 31 sites,
  `$10`/`$11`/`$13`/`$16`, `XBIOS 11`/`255`; `raw trap statements 202`) and a sugar for the
  packed-Pea call shapes.
- **#456** — `cfg`'s relocated-pointer functions vs the decompiler's gate.
- **#447 (S9)** — the metal in reversible C; brief filed this session
  (`docs/handoffs/the-st-447-s9-the-metal.md`).
- **#450 / #451** — the S5 sound residues, untouched.
