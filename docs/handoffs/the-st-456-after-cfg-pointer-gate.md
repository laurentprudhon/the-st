# #456 — the CFG's relocated-pointer seeds read the one code/data gate — the after-record

**Record written 2026-12-20 by the session that executed #456 at the owner's word ("handle #456
here").** Base `a47d4558` (the #447 merge); code commits `cd8cc2f3` (the shared gate) and
`f9cb02a5` (the witness). Analysis-only: `src/TheST.Machine` untouched (`git diff --stat
a47d4558 HEAD -- src/TheST.Machine` empty). No brief was filed for #456 — the owner picked it
directly from the closing state of #447.

## The bug as measured and as fixed

`analysis-cli cfg` seeded a function from every relocation target (`ControlFlow.RelocatedSeeds`)
while `Decompiler.Decompile` gated the same pointers with the bounded trial decode (#460): on the
owner's `AUTO/RICK.PRG` (198 bytes, base `0x1C000`) `cfg` reported **5 functions** and `code 92 /
unknown 106`, while `decompile` placed **one** 19-statement function `sub_0001C01C` and the data
blob `u8 d_0001C066[88]`. The four extra "functions" were the message blob's pointers, whose
bytes decoded as instructions under the linear walk.

Now the gate lives once in `ControlFlow`:

- `ControlFlow.RelocatedPointerTargets(prg, relocated, loadBase)` returns the accepted code
  pointers and the rejected data targets. It runs `RelocatedSeeds`, cuts the executable image
  (TEXT + DATA at its loaded address — **not** the header, symbols or relocation stream the file
  carries after it) and calls `GatePointerSeeds`.
- `GatePointerSeeds` / `TrialDecodesToTerminator` moved from `Decompiler` into `ControlFlow`
  unchanged: bounded (≤1024 steps) canonical trial decode to a terminator (`rts`/`rte`/`rtr`/
  `jmp`/`bra`), refusing a seed strictly inside another seed's instruction (the misalignment
  test).
- `ControlFlow.Build(PrgFile…)` seeds `BuildCore` with the accepted code pointers only (plus the
  caller's `extraSeeds`, which are not pointer-derived).
- `Decompiler.Decompile` calls the same method: the accepted list seeds the CFG and the
  closure (`Reachable`); `dataTargets` still fence the closure. Its output and census are
  unchanged — the decompiler's judgement was not touched.
- `Cli.BuildCfg`'s PRG branch calls the shared gate too and its duplicate `RelocatedSeeds` copy
  is deleted, so the `cfg` verb agrees with `decompile`.
- The ROM path is untouched: a ROM has no relocation stream, and its symbol/`T` and vector seeds
  are not gated (a stub can carry non-68000 words such as the `movec`).

## The witness, before and after

`check-volume` section 10 (new literal fixture in `CheckVolume.cs`, no committed binary): a
RICK-shaped PRG — TEXT 42 bytes with a single `4E75` (`rts`) entry at `0x1001C` and the message
blob at `0x1001E`, DATA 16 bytes holding four pointers relocated to `0x1001E`, `0x1002A`,
`0x10034`, `0x1003C` (offsets 2, 14, 24, 32; fixups 42, 46, 50, 54).

| reading | before `cd8cc2f3` (the base `a47d4558` binary, measured by stashing the patch) | after `f9cb02a5` |
|---|---|---|
| CFG functions | `0001001C`, `0001001E`, `0001002A`, `00010034` (**4**) | `0001001C` (**1**) |
| CFG coverage (CLI, full 94-byte file) | code 14, data 0, unknown 80 | **code 2, data 0, unknown 92**; range `0001001E/64` "decodes but is not reached from the entry or a seed" |
| decompiler placed functions | one `void sub_0001001C` (census functions 1) | same one; blob `u8 d_0001001E[40] @ 0x0001001E` |
| CFG function list == decompiler placed functions | no (4 vs 1) | **yes** (1 vs 1) |
| CLI `cfg --base 0x10000` | 4 functions, code 14 / unknown 80 | 1 function `0001001C`, code 2 / unknown 92 |

The four witness rows: the function-list equality (CFG one entry, decompiler one placed function,
one block); the decompiler keeps the blob one placed data piece and places none of the four
targets; the coverage row and the unknown range's reason; the CLI `cfg` envelope agrees.

## The witnesses on the branch (`f9cb02a5`)

| witness | base `a47d4558` | branch `f9cb02a5` |
|---|---|---|
| Debug / Release / harness builds | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` | 16 `   ok ` |
| `check-disasm` | PASS — 50 `  ok  ` | PASS — 50 `  ok  ` |
| `check-volume` | PASS — 60 `  ok  ` | PASS — **64 `  ok  `** (+4 rows, section 10) |
| `check-reversec` | PASS — 94 `  ok  ` | PASS — 94 `  ok  ` (the PRG gate fixtures unchanged) |
| `check-st-calls` | PASS — 45 `  ok  ` | PASS — 45 `  ok  ` |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 `   ok ` | 18 / 18 `   ok ` (the ROM path is not gated) |
| `src/TheST.Machine` | `3bc61959…05b99` | unchanged (`git diff --stat a47d4558 HEAD -- src/TheST.Machine` empty) |

`scripts/validate.sh` was not run end to end (analysis-only bar: Machine unmoved). The PRG
fixup rule and relocation treatment are untouched; the existing `check-volume` sections 7–9 and
`check-reversec` section 9 (the #460 PRG shapes) stay green, so the decompiler's output did not
move.

## Findings and traps

1. **The gate's trial image is TEXT + DATA alone.** The first cut ran `GatePointerSeeds` on
   `relocated.Bytes` (the whole file: header + TEXT + DATA + symbols + relocation stream) at
   `loadBase`: a pointer near the end of DATA could trial-decode into the symbol table or stream
   bytes and change a verdict the decompiler previously gave against the executable image
   (`execStart = loadBase + 28`, length `ExecutableLength`). `RelocatedPointerTargets` now cuts
   the executable image and uses `execStart`, making the shared gate bit-for-bit the decompiler's
   old one.
2. **The CFG still reports the whole file's bytes.** `cfg` on a PRG keeps `totalBytes` = the file
   (the 28-byte header is unknown, listed as "decodes but is not reached from the entry or a
   seed"); the decompiler reports TEXT+DATA only (`dataBytes` = executable complement). The
   witness states both numbers so they are not confused.
3. **Rejected pointers are unknown in the CFG, not data.** The CFG does not know a data blob's
   extent from one pointer, so the bytes stay unknown with the reason "decodes but is not
   reached from the entry or a seed" rather than inventing a data length. List them, don't hide
   them.
4. **ROM seeds are not relocation pointers.** The ROM path's symbol `T` rows and
   vector-discovered handlers never go through this gate (no relocation stream; a stub's `movec`
   fails a trial decode by design).
5. **Test the regression, not only the fix.** The witness fixture was run against the base
   binary (stashed patch) first: 4 functions / code 14 / unknown 80; then after: 1 / 2 / 92. A
   fixture that passes both sides proves nothing.

## What is left

- **#461** — catalogue rows for selectors real code uses (GEMDOS `$20`, `$10`, `$11`, `$13`,
  `$16`; XBIOS 11, 255) and packed-Pea BIOS/XBIOS call shapes. Open, independent; the owner
  has not scheduled it. Expect it to move #447's pinned census (tier-3 473, 87 OS-call
  statements / 428 instructions) and re-take those numbers.
- **#441** — reversible assembly project, deferred candidate.
- **The licence question is settled** — the EmuTOS reversible C stays under GPL v2; nothing
  held.
