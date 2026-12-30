# #729 — EmuTOS reversible C: the stack-pointer offset across a run's boundary (the handoff)

> **Brief for the next sitting.** Written 2026-12-29, after #724 landed. On `main` at `0d6eb3b6`
> (the #724 docs commit above the merge `21c4f350`). No worktree exists yet for this ticket:
> `cd /opt/data/the-st && git worktree add /opt/data/the-st-wt/729-stack-delta -b 729-stack-delta origin/main`
> (in the shared clone `/opt/data/the-st`, which has the tracked `roms/`). Ticket **#729**, open.
> The measurements behind this brief are in `/opt/data/cache/scratch-729/` (`census.py`,
> `group3.py`, `group4.py`, `group6.py`); the reason the blocks are raw is
> `docs/handoffs/the-st-724-after-stack-delta.md`; the residue #729 feeds into is
> `docs/handoffs/the-st-690-emutos-names-residue.md`.

## 1. the ticket and the small alternative

#724 made `SpDeltaFlow.Compute` carry the stack-pointer offset along a run's own edges — a branch
target inside the run and the fall-through — and stopped at the run's boundary: a block inside a
run whose only entries come from *another* run has no delta and its accesses stay raw
`(sp + 0x…)`. This ticket crosses the boundary.

The state on `0d6eb3b6`: 1 284 unframed runs and 136 framed ones (`LINK a6`, no sp delta by
design — and no raw sp access). Of the 1 284 unframed runs **3 076 statements have an unknown
delta**; of the artifact's 567 raw `(sp + 0x…)` accesses **62 sit in those statements** (the other
505 are in known-delta statements: offset below `sp + 4` or a computed adjuster within the run).
Named slots #724 lost to the boundary: `_ide_rw`'s `count @ sp + 10` and `need_byteswap @ sp + 18`,
`_gsx_xline`'s `ptscount @ sp + 4`, `_ata_identify`'s `dev @ sp + 4`, and 19 positional
`out`/`inout` head parameters across `_ide_rw_cont`, `_ide_ioctl`, `_bit_blt`, `_amutex`, `_aqueue`,
`_fs_input_cont` (`_ide_rw`'s `d3 = *(u16*)(sp + 0x52); // 0x00E079A2 move.w 82(sp),d3` is the
ticket's own example).

What the tree's cross-run entries are (unframed runs, measured):

| kind | where | sites | what it carries |
|---|---|---|---|
| same-group interior | owner run ↔ its `<owner>_cont` continuation(s) | 110 | the continuation's base delta in the owner's frame (or the branch back into the owner) |
| cross-function interior (shared tail) | a function-head run → another function-head run's interior label | 75, into 40 destinations | the caller's delta at the branch (the merged tail reads the caller's frame) |
| head goto → continuation | owner or another continuation → `<owner>_cont` head | 138 | the continuation's base |
| head goto → function | tail calls `goto _other;` | 76 | nothing: a function head is its own frame (delta 0) |

The plan — one whole-image fixpoint, simpler than per-group and covering the ticket's own
`_gsx_xline` bullet (which the ticket's "blocks entered from outside the group stay unknown" would
have left raw):

- **nodes** = the instructions of the unframed runs; every function-head run's head is seeded 0;
  **edges** = in-run edges + every cross-run `goto` of kind *branch* (into another run's interior,
  or a same-group branch) + every `goto` to a **continuation** run's head; a `goto` to a function
  head (or a `jsr`) carries nothing;
- a node's value is a **head-relative delta of the destination run** (the emitter's own
  declaration convention): a cross-run edge carries `value(source) + change(source)` unchanged,
  because both runs' heads are the reference (for a continuation that is its base; for a shared
  tail both heads are base 0);
- per run: `base` = 0 for a function-head run, the value at the head for a continuation run;
  per-statement delta = `value − base` — head-relative, so `CONTINUATION_PARAMETERS`' eight rows
  and `TryParameter` keep their meaning;
- a join of two different **known** values at one node is a conflict → unknown (report it); an
  unknown source carries no information across the edge; **fallback**: where the fixpoint has no
  value (unreachable, unknown source, unresolved base), keep the run's in-run result — never mark
  a currently known statement unknown;
- the **compiler** carries the same table (its pass 2a already lowers every statement once with
  labels bound to get the instructions): collect all functions' pass-2a instructions, run the same
  fixpoint, and take the per-run value with the in-run table as the fallback. The grouping needs no
  new data: a continuation is a function named `<owner>_cont` / `<owner>_cont_N`; every other
  function is a head;
- framed runs excluded on both sides.

What the measurement says it recovers (a Python replica of the emitter's rules; the numbers are a
target, re-take them in the sitting):

- **same-group edges only**: **464 statements** unknown → known, 0 conflicts, 40 raw accesses, 10 at
  offset ≥ 4. Names back: `_ide_rw` `count @ sp + 10`, `need_byteswap @ sp + 18` (3 accesses);
  `_ide_rw_cont` head params `inout u16 arg_32 @ sp + 50`, `out u32 arg_3e @ sp + 62`,
  `out u16 arg_42 @ sp + 66`; `_fs_input_cont` `arg_42 @ sp + 66`. Heaviest runs: `_ide_rw` 168
  statements, `_soundcmd_cont` 51, `_fs_input` 43, `_hwblit_raster` 37, `_app_start` 32,
  `_ide_rw_cont` 25, `_handle_mouse_mode_cont_3` 23, `_numconv` 20.
- **plus the shared tails**: **776 statements**, 42 raw accesses, 12 at offset ≥ 4. Adds
  `_gsx_xline`'s `ptscount @ sp + 4` (`reg_d3 = *(u16*)(sp + 0x20); // 0x00E21964 move.w 32(sp),d3`,
  the block `L_00E21960` entered from `_gsx_pline` `0xE21B22`, `_gsx_xbox` `0xE21C18`,
  `_gsx_xcbox` `0xE21D40`, all at delta 0), `_ata_identify`'s `dev @ sp + 4`, and the asm tails
  `_movep_write_byte` 55, `_compute_cksum` 49, `_d_xy2addr` 44, `_termuser` 32,
  `_movep_read_byte` 13, `run_00E1B476` 10.

The small alternative: land **slice 1** (same-group edges only — 464 statements, the `_ide_rw`
family) with its witness and stop. Slice 2 is the shared tails (the ticket's `_gsx_xline` bullet
needs it); the 40 destinations all agree on their caller's delta, so it is in reach.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st
git fetch origin && git log --oneline origin/main -2        # expect 0d6eb3b6 (or later)
git worktree add /opt/data/the-st-wt/729-stack-delta -b 729-stack-delta origin/main
cd /opt/data/the-st-wt/729-stack-delta
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build TheST.sln -c Release 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug --no-incremental 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 27 ok (row `sub 0, run 2`)
$H check-citations 2>&1 | tail -1             # PASS — 22 ok
$H check-emutos-reversible 2>&1 | tail -1     # PASS — 18 ok (artifact pins)
$H check-emutos-step 2>&1 | tail -1           # PASS — 18 ok (re-run alone on a loaded host)
$H check-reversec 2>&1 | tail -1              # PASS — 186 ok
$H check-lowering-table 2>&1 | tail -1        # PASS — 17 ok
$H check-st-calls 2>&1 | tail -1              # PASS — 48 ok
python3 scripts/check-emutos-continuations.py | tail -1   # continuations PASS (142 / 2)
python3 scripts/census-emutos-unknown.py | tail -1        # residue census PASS
scripts/check-layers.sh | tail -1                         # PASS — Host → Emulator → Machine, no edge up
mkdir -p /opt/data/cache/scratch-729
cp roms/emutos-1.4/etos256uk-reversec/project.json /opt/data/cache/scratch-729/base-project.json
```

Tooling-only ticket: the machine does not move (`src/TheST.Machine` diff empty, no
`scripts/validate.sh` end to end). The last line copies the **current** project the analysis reads;
never run a replica against the worktree's project after a regeneration has landed.

## 3. what the tree hands you

Artifact on `0d6eb3b6`: `project.json` **3 977 939 B** sha256
`e93947f5f763984257d9626dd02373edb3ab64a33d4c44d7e723f3e6572fc994`; `project.json.gz` **842 445 B**
sha256 `c3e479f4dee756f9742bd010899cc9e49f05be8190f03b0b077f7a7585e0721f`; `compile --verify`
`equal: true`. Census: 53 218 instructions (tier 1 24 515 / tier 2 28 218 / tier 3 485), 52 868
statements, 1 276 functions, 172 772 code / 89 372 data / 88 030 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | on `0d6eb3b6` | where |
|---|---|---|
| runs | 1 420: 1 284 unframed, 136 framed (`enter_frame(a6, …)`) | `project.json` |
| continuations | 142 `<owner>_cont` / `_cont_N` heads, 2 `run_` shared tails; 94 continuations with an unframed owner and self; 93 groups | `scripts/check-emutos-continuations.py` |
| unknown-delta statements (unframed) | **3 076**; raw accesses in them **62** | `/opt/data/cache/scratch-729/census.py` |
| body stack slots | **1 901 = 1 778 named + 123 `arg_XX`**: 59 `.S`/assembly, 45 continuation, 19 beyond/other | `project.json`; README |
| head parameters | 94 heads carry **137 `out`/`inout`** (123 named, 14 positional); 23 heads carry 25 `in` with 27 byte views | same |
| raw `(sp + 0x…)` accesses | **567**: 62 in unknown-delta statements, 505 in known-delta ones (offset < 4 or an adjuster), 0 in framed runs | same |
| placed data | 483 pieces = 55 named (15 839 B) + 428 `d_` views (73 533 B) | `scripts/census-emutos-unknown.py` |
| the generator | 1 989 `Parameters` rows (1 981 C rows + 8 `CONTINUATION_PARAMETERS`), 239 `STATIC_C_FUNCTIONS`, 26 `ASM_LABELS`, 3 `LOCATION_FIXES`, 266 `FunctionRenames`; idempotent | `scripts/derive-emutos-source.py` |
| the emitter | `SpDeltaFlow.Compute` (per run, #724) called from `BuildProjectV2` for `frameRegister < 0`; `runOwner` (continuation → owner) is already computed there | `Decompiler.V2.cs`, `SpDeltaFlow.cs` |
| the compiler | pass 1 neutral delta, pass 2a (label-bound measure, collects `measure.Instructions`), `statementDelta`/`statementDeltaKnown` from `SpDeltaFlow.Compute`, final pass sets `LowerEnv.StackDelta` | `Compiler.cs` |

Green now: `check-reversec` 186 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **27**, `check-lowering-table` 17, `check-citations` 22,
`check-st-calls` 48, `check-emutos-continuations.py` PASS, `scripts/census-emutos-unknown.py`
PASS, `scripts/check-layers.sh` PASS, four Rick Dangerous `./verify` `equal: true`,
`src/TheST.Machine` diff empty.

The rules #724 settled (in `references/emutos-source-names.md`, "The stack-pointer offset along
the run's own CFG"):

- the emitter and the compiler share **one** delta table (`SpDeltaFlow`); any change to the offset
  convention lands in `Compiler.cs` in the same commit, or `compile --verify` fails at the first
  slot whose linear/path deltas differ (`_disk_inquire`'s `stringlen` was the #724 example);
- the compiler's pass 1 uses a neutral delta (a slot displacement changes no length) and its
  forward branch targets are `Address + 4` placeholders — the CFG is built from the label-bound
  pass 2a instructions;
- a continuation's `Parameters` row is keyed at the continuation's address with the head-relative
  offset N (`CONTINUATION_PARAMETERS`), which is why #729 must keep the head-relative convention
  (`value − base`);
- the `unlk`-refusal fixture needs a manifest that covers its statements; the after-`rts` fixture
  is the #724 witness (keep both green).

## 4. the work, in order, with its witness

### Step 1 — the emitter's cross-run table

Add the whole-image fixpoint next to `SpDeltaFlow.Compute` (e.g.
`SpDeltaFlow.ComputeAcross(IReadOnlyList<IReadOnlyList<Instruction>> runs, ...)` returning per-run
`int[] before, bool[] known`), keeping `Compute` as its in-run special case. In `BuildProjectV2`
the unframed runs are known after the `LINK` scan; `runOwner` already maps each continuation to its
owner. Seed every run head that is not a continuation at 0; follow in-run edges, cross-run
`Bcc`/`Bra`/`Dbcc`/`Jmp`-absolute edges into another run's interior, and `goto`-to-head edges into
continuation runs; per run compute `base` (0 for a head run, the value at the head for a
continuation run, unresolved if the head has no known value) and write `value − base` into the
run's `spDeltaBefore`/`spDeltaKnown`, keeping the #724 in-run result wherever the fixpoint has no
value. Framed runs stay as they are (their `spDeltaKnown` is all false today).

### Step 2 — the compiler carries the same table

In `Compiler.cs`, collect the pass-2a instructions of **all** functions before lowering (they are
already lowered one by one to fill `statementInstruction`), build the same instruction lists with
their function heads, run the fixpoint, and for each statement take `value − base` when the
fixpoint has a value, else the per-function in-run value from today's pass. Grouping: a function
whose name matches `<owner>_cont(_\d+)?` is a continuation of the function named `<owner>`.

### Step 3 — fixtures (`CheckReverseC.cs`, section 11 beside the #724 fixture)

- a **shared-tail** fixture: function B's interior label reached from function A by a `bra` at a
  known delta, B's own head a plain `rts`; the emitter names the access at A's delta (in B's
  head-relative coordinates) and the ROM round-trips equal;
- a **continuation** fixture: function A branches into a run that is not a function entry (a gap
  or an rts) — or use the real `_ide_rw` group in the shipped artifact row below;
- keep the after-`rts` fixture and the `unlk` refusal green (they pin #724's rules).

### Step 4 — regenerate, measure, move the pins

`scripts/build-emutos-reversec.sh` twice (`REBUILD-IDENTICAL`), `compile --verify` `equal: true`,
then re-measure everything the pins hold: `CheckEmutosReversible.cs` (sizes, shas, census,
statements), `CheckMachineVocabulary.cs` (the `namedSlots`/`argSlots` totals, the `outInout`
count, the new `#729` row asserting the recovered names — `_ide_rw` `count`/`need_byteswap`,
`_gsx_xline` `ptscount`, `_ata_identify` `dev`, the `_ide_rw_cont` head params — and the raw
access count), `roms/emutos-1.4/etos256uk-reversec/README.md`, `design/analysis-toolchain.md`
§5.5 (a `#729` paragraph and the "On main" state), the guide chapters 7 and 12 and schemas
19/20/21/22, the `TheST.Emulator.csproj` comment, and the repo skill copy
`.hermes/skills/the-st-analysis-toolchain/references/emutos-source-names.md` (+ the profile copy —
diff the two first). Then the `#690` brief and `#690`'s numbers move with it (it lists these three
slots and the 19 head parameters as its blocked remainder) — re-take `the-st-690-emutos-names-residue.md`
or post the moved counts on `#690`.

Witness: a new `#729` row in `check-machine-vocabulary` with the named slots back, the new
fixtures in `check-reversec`, the moved artifact pins, `REBUILD-IDENTICAL`, and the record's
before/after table.

## 5. the bar to reproduce

Tooling-only ticket: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty, no `scripts/validate.sh` end to end (say so in the record).

| witness | expected on the branch |
|---|---|
| `dotnet build TheST.sln -c Debug` and `-c Release` | `Build succeeded` |
| harness project built Debug and Release (`--no-incremental` before quoting) | both succeed |
| `check-reversec` | 186 ok + the new fixtures |
| `check-emutos-reversible` | 18 ok, pins moved together if the artifact moves |
| `check-emutos-step` | 18 ok (a red budget row on a busy host is the host — re-run) |
| `check-machine-vocabulary` | 27 ok + the new `#729` row |
| `check-lowering-table` | 17 ok |
| `check-citations` | 22 ok (0 unresolved) |
| `check-st-calls` | 48 ok |
| `python3 scripts/check-emutos-continuations.py` | `continuations PASS` |
| `python3 scripts/census-emutos-unknown.py` | `residue census PASS` |
| `scripts/check-layers.sh` | `PASS — Host → Emulator → Machine, no edge up` |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg> && ./verify` | `"equal":true` (`ANALYSIS_CLI` = the worktree CLI) |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (hash both files before/after) |
| `analysis-cli compile --verify project.json` | `equal: true` |

## 6. traps

1. **Framed runs (`LINK a6`, 136 runs) never had an sp delta** and carry no raw sp access; exclude
   them and their continuations on both sides. A replica that includes them invents conflicts
   (`_ctlmgr`'s `L_00E1F5D8` at −42 vs −44: the code after the `LINK`'s `a6` frame is not sp-relative).
2. **A continuation head's base comes from the incoming branch only if every incoming branch agrees
   and its source has a known delta.** `_ob_sst_cont` is entered at `0xE2570C` after a jump-table
   switch whose owner flow is unknown in-run → base unresolved. **Fallback to the run's in-run
   table**, never unknown: the naive fixpoint "lost" 612 statements this way (`_do_format`,
   `_do_format_cont_2`, `_ob_sst_cont`, `_gloc_key_cont`).
3. **An unknown source carries no information across a cross-run edge.** Propagating unknown into a
   run that has known in-run values cascades (`_fs_input` lost 229 statements, `_fs_input_cont` 246
   in the first replica).
4. **A shared-tail jump carries the caller's delta into the callee's coordinates** (both heads are
   base 0): `_gsx_pline` `0xE21B22` (δ 0) → `_gsx_xline` `L_00E21960`; the three callers agree, and
   the merged block reads the caller's frame. `_bzero_nobuiltin` `0xE13B74` (δ −4) → `_memset`.
5. **A `goto` to a function head (tail call, 76 sites) or a `jsr` carries nothing** — the
   destination head is seeded 0; only a `goto` to a *continuation* head sets its base.
6. **Re-implementing the emitter's delta rules in Python: `clr.l -(sp)` is −4, not −2.** The first
   replica used `clr.w`'s −2 for all sizes and produced a phantom conflict at `_fs_input`
   `L_00E218AC` (−252 vs −250). Prefer a C# census over `SpDeltaFlow`/`Lowerer.StackDeltaChange`
   for the final numbers.
7. **A slot's width set depends on the accesses recovered**: recovering `move.w 32(sp),d3` at
   offset 4 restores the u16 width so `_gsx_xline`'s slot is `ptscount` again; with only the long
   access it stays `u32 arg_04`. Re-take the type-dependent names.
8. **The head-relative convention is what `CONTINUATION_PARAMETERS` and the compiler depend on**
   (`value − base`); if the fixpoint's value is written raw into `spDeltaBefore`, every
   continuation offset shifts by its base.
9. **`compile --verify` is not the witness for a name** (the view bytes decide it); the witness is
   the delta arithmetic against the source signature and the body's use (`count` decremented and
   looped, `need_byteswap` pushed to the swap, `ptscount` read in the polyline loop, `dev` to
   `ide_device_type`).
10. **The `Parameters` table matches by `(function address, entry offset, width)`**, so a recovered
    access names a slot only if the offset lands exactly on a row; the recovered raw accesses at
    offset ≥ 4 in the measurement are 12 and 6 of those match a row (the rest are `arg_XX` head
    params — written slots become `out`/`inout`).
11. **The compiler's instruction lists are per function today** (`statementInstruction` inside the
    pass 2a loop over `functionsOrdered`); the fixpoint needs them collected for all functions
    first, then lowered. `Lowerer.AdvanceStackDelta` is dead for statements (only the `RBlock`
    case still uses it).
12. **The `#724` record's numbers are history; do not rewrite them.** The `#690` brief
    (`the-st-690-emutos-names-residue.md`) is the live program that quotes the moved counts — update
    it (or post the moved numbers on `#690`).
13. **Never edit `EmutosSourceNames.cs` by hand; never blanket-replace a count across documents**
    (the image sha256 `3bfdc561…2aca241015…` contains `241`; patch pins whole).

## 7. reading list

- Issue **#729**, **#690** (the residue; its brief lists these slots as blocked on #729), #724
  (closed: the run's own CFG).
- **`docs/handoffs/the-st-724-after-stack-delta.md`** (the run-own-CFG pass, the movement, the
  traps), `docs/handoffs/the-st-690-emutos-names-residue.md` (the residue brief, re-taken),
  `the-st-690-after-residue-fifth-sitting.md` (the `CONTINUATION_PARAMETERS` rows' evidence).
- `src/TheST.Emulator/Analysis/ReverseC/SpDeltaFlow.cs` (the per-run table), `Decompiler.V2.cs`
  (`runOwner`, the `frameRegister < 0` call, `spDeltaBefore`/`spDeltaKnown`, `SpSlots`),
  `Compiler.cs` (pass 1, pass 2a with `measure.Instructions`, `statementDelta`, `LowerEnv.StackDelta`),
  `Lowerer.cs` (`StackDeltaChange`, `ResolveBindingLocation`'s `place.Offset - env.StackDelta`).
- `/opt/data/cache/scratch-729/`: `analysis.py` (delta rules + `flow`, the in-run replica),
  `group3.py` (edges, groups, the naive fixpoint), `group4.py` (`evaluate` with fallback),
  `group6.py` (the global fixpoint and the `Parameters` matches), `census.py` (the cross-run
  census).
- `roms/emutos-1.4/etos256uk-reversec/project.json` (`_ide_rw` 0x00E07938, `_ide_rw_cont`
  0x00E07B8E, `_gsx_xline` 0x00E218F4, `_ata_identify` 0x00E07144), `roms/emutos-1.4/src/`
  (`bios/ide.c` `ide_rw`, `aes/gemgsxif.c` `gsx_xline`/`gsx_pline`/`gsx_xbox`/`gsx_xcbox`).
- Skill `the-st-analysis-toolchain`, `references/emutos-source-names.md` → "The stack-pointer
  offset along the run's own CFG (#724)", "Continuation slots and inline-header locations".
