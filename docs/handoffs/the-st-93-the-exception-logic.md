# `the-st` — `#93` the exception logic: `A0`/`A0S`, `SSW`, the frame orders, `INL` and `TPEND`

**Numbers** taken 2026-12-08 on **`main` = `81746a3`** (`#92`'s merge; its four slices are `973c7fe`,
`15569d5`, `deb3d9c`, `3412924`), from the tree root, Debug. Re-taken on that tree: `decode-golden`
65 536/65 536, `--corpus mame` 317 500 / 317 500 state and exact-clock, folds `6ab0d3ca…`/`7e1efb50…`
desktop 786, mono `bc8a5a3e…`/`914d81a2…` desktop 776, `cpu-surface` PASS. The campaign's own gate
(`runs/20261208T223008Z/shape`, taken on `3412924`) is green on corpus, both folds and the interface,
and its G8 row is the host's: delta at parity, absolute marginal on both sides (`#176`; the re-take on
a quiet host is `the-st-92-after-what-counts.md` §5a).
**Read first**: `#93`'s body, then **`the-st-92-what-counts.md`** (the closing state — its §1 is what
this ticket branches from) and `the-st-92-after-what-counts.md` §5/§5a (a red G8 absolute is the host's).
Then `the-st-68000-core` (`references/silicon-shape.md`, `references/decode-encoding.md`) and
`the-st-perf-measurement` (G8).
**Branch**: `93-the-exception-logic`, in its own worktree off `main`:

```bash
git worktree add -b 93-the-exception-logic /opt/data/the-st-wt/93-the-exception-logic main
cd /opt/data/the-st-wt/93-the-exception-logic
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
git status --short                        # empty: roms/ is ignored, research/vendor is a symlink
```

**Do not work in `/opt/data/the-st`** — it is shared with another session, and this branch's own gate
was run while that session's typed boot held a core (`#176`).

## 0. Preconditions — green before you touch it

```bash
cd /opt/data/the-st-wt/93-the-exception-logic
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                 # Build succeeded, 0 warnings
dotnet build TheST.sln -c Release               # validate.sh runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                                # 65,536 / 65,536
$H cpu-tests --corpus mame                      # 317,500 / 317,500, exact-clock 100.0 %, 127 files
$H boot --frames 800                            # ab733cbd… / 4b87d979…, desktop executed 786
$H cpu-surface                                  # PASS (frozen) — read SurfaceCommand.cs before adding a member
```

Export the env inside the same command string as the run (the SDK is not on `PATH`).

## 1. What the tree already has — most of this ticket's *contents* are done

`#93`'s body was written before `#92`/`#76`/`#87` landed. On this tip:

| the body's bullet | the tree today |
|---|---|
| **`A0`/`A0S`** as the two override addresses | **names exist, selection does not** — `AddressSource` (M68000.Sequencer.cs:70–78) carries both `A0` and `A0S`; `M68000.Instructions.cs:39` reads `entry.Ty is AddressSource.A0`. But `EnterExceptionAsync` still has **30 call sites**: 16 in `M68000.Scripts.cs`, 8 in `M68000.Instructions.cs`, 5 in `M68000.cs` (the frame, the fault, the interrupt, the privilege check) and 1 in `M68000.Decode.cs`. That count is the ticket |
| **`SSW` as a named type** | **a word with named constants** — `_ssw` (M68000.Registers.cs:158), `ComposeSsw`/`BusStatusWord` (M68000.cs:1725/1766), `SswData 0x01` / `SswProgram 0x02` / `SswNested 0x08` (M68000.cs:1722). The bits are named after the patent; what is missing is the *type* and the frame's `SSW_N` deciding, not composing |
| **the frame orders** | **done, and do not touch it** — group 0's seven words in the hardware's order (M68000.cs, `frame + 12/8/10/6/4/0/2`) and group 1's low-PC/SR/high-PC, both settled by FINDINGS rows 45 and 76 and by `SavesInstructionAddress` (`4/8/10/11`) — the rule row 61 measured as a **hang** when taken from MAME alone |
| **`INL`/`TPEND`** | **the latches exist** — `_inl` (M68000.Registers.cs:145) latched at the boundary from `_iplLog` (M68000.cs:1510), `_tpend` (:151) set from `T` at the boundary (M68000.cs:1425). What is *not* the die's is the level-7 rule: `CheckInterruptAsync` asks whether the pin has been stable for 4 clocks (`Clock - changedAt < 4 * TicksPerCpuClock`), which is a **window on the host's log**, not a latch the part holds |
| **the displayable entry** | **`EntryStep` is a stub** — `Instruments.EntryStep` returns `string.Empty` (M68000.Emulator.cs:122, comment: "the sequencer is #93's"); `Instruments.Interrupt` (:125) answers `"none"`/`"taken"`/`"masked"` only, where the body asks for `"edge-triggered"`, `"autovector"` and `"spurious"` too |
| **`BERR`'s double fault, the 14-byte frame** | **modelled as far as the core goes** — a frame fault and a faulting vector read set `_halted` (M68000.cs, "the hardware's rule"); the non-restartability is a comment's job and belongs beside `#72` |

So this is **one selection mechanism, one type, one latch, and two instruments** — not a rewrite of the
entry. The frame's bytes and the corpus's clocks are already `#76`/`#87`'s and must not move.

## 2. The asks, in order, with the witness for each

### 2.1 The selection: `A0`/`A0S` and the thirty call sites

The die chooses the next microcode address at a boundary: `A1` normally, `A0` when an exception is
pending, `A0S` immediately for reset, bus error and address error (§7). The C# chooses inside each
script (`await EnterExceptionAsync(...)`) — 30 sites, each of which has already decided *when* and *with
what vector*.

The port: a boundary selection that answers "the entry's first state" instead of the family's, with the
vector and the level carried as the sequencer's inputs (they are `function_code`-shaped: the vector is
already in `FTU` via `VectorToFtu`). `A0S`'s three cases are the immediate ones — a `TakeFaultAsync` and
the reset — so they are the first slice; the group-1/2 sites (illegal, privilege, `TRAP`, `TRAPV`,
`CHK`, divide-by-zero, trace, interrupts) are the second, and they are where the count drops.

**Witness**: the corpus's 30-odd exception-bearing files (every faulting record) at 317 500 both columns,
and the boot — EmuTOS runs on `TRAP` (row 61). Take the call-site census before and after
(`grep -c EnterExceptionAsync`), and keep `TakeFaultAsync` as the one function that *is* a fault.

### 2.2 `SSW` as a type, and `SSW_N` deciding

`_ssw` is a `ushort` with three constants. The ask is a named type whose bits are the patent's, and —
the part that is behaviour — **`SSW_N` is a nested-fault marker, never a fetch's** (the body's 5 211
records; the comment at M68000.cs:1731 already says so). The type must not change the word the frame
writes: the corpus compares frame bytes.

**Witness**: the frame's first word on every group-0 record (the corpus's `ram` column), and the
`--trace` of a two-deep fault if one exists.

### 2.3 `INL`/`TPEND` and the level-7 rule

Replace `CheckInterruptAsync`'s time window with the latch the part has: `INL` holds the level the pads
showed at the sampling instant, and level 7 is taken on its **edge** — a change, not a level, and not a
"stable for 4 clocks" guess. `_iplLog` stays the machine's log; the CPU's latch is what the boundary
reads. The mask compare (`level <= InterruptMask && level != 7`) is the die's and stays.

**Witness**: the corpus's interrupt records are not in MAME's set; the evidence is
`Instruments.Interrupt`'s cases plus the boot's `_frclock`/G6 rows and the typed boots
(`boot --type`), which are where a lost or doubled interrupt shows. Say in the record which of the five
answers each case came from and that `"spurious"` has no record.

### 2.4 The two instruments

`Instruments.EntryStep` must read §6's five steps in the manual's words (`"1 vector"`, `"2 status"`,
`"3 push PC"`, `"4 push SR"`, `"5 load PC"`) and be empty outside an entry — which means the entry has
to *be* a sequence of named states, not a method's body. `Instruments.Interrupt` gains the three cases
the body names.

**Witness**: one worked case, quoted in the PR — a `TRAP` whose `--trace` shows the five steps in order
and the `RTE` that follows. `cpu-surface` is the freeze test: run it first, and if a new member on
`Instruments` reds it, re-freeze in the same commit and say so in the message (read
`tools/validation-harness/SurfaceCommand.cs` before deciding it is a bug).

## 3. Order of work

1. **`A0S`** — the immediate overrides (`TakeFaultAsync`, the reset), the smallest selection slice. Corpus.
2. **`A0`** — the boundary selection, group-1/2 sites, family by family; corpus after each; the boot before
   it lands.
3. **`SSW`** the type, with the word unchanged.
4. **`INL`/`TPEND`** — the latch and the level-7 edge; the instruments follow because they read it.
5. **The instruments**, and the record.

One mechanism per commit; `--corpus mame` both columns after each; the boot is the one witness that row 61
says the corpus cannot replace.

## 4. Traps

1. **Row 61's hang.** A frame rule taken from MAME alone (the saved `pc` for the illegal lines, `ANDI` to
   `SR`, `MOVE` to/from USP and `SR`, `RESET` — but not `TRAP`/`TRAPV`/`CHK`/`RTE`) raised the corpus to
   268 097 and the boot never reached the desktop, because EmuTOS runs on `TRAP` and an `RTE` through the
   changed frame returns to the `TRAP`. **Run the boot before landing any frame or entry change.**
2. **`SSW_N` is never a fetch's** (5 211 records), and it is a marker, not a value to read back.
3. **The pair is the verdict, not the corpus.** This is the one ticket where a moved fold is most
   plausible (the entry's phase): if `6ab0d3ca…`/`7e1efb50…` moves, quote the first differing frame and
   treat it as a finding for the owner, not a re-bless.
4. **`EnterExceptionAsync` is also the interrupt's and the fault's.** `TakeFaultAsync` calls it with
   vectors 2/3 and `_faultIsFetch` state around it; a selection that swallows it will lose the frame's
   `pc`, which is `#76`'s measured column.
5. **`_au`/`AT` decide the frame's saved counter** (`#87`). A selection that re-enters an entry without
   passing through a boundary must not carry a stale `_at`.
6. **G8's absolute is the host's** (`#176`, three occurrences now). Quote the delta's median and the
   parent's own absolute; a red absolute is not a licence to merge.

## 5. The bar

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census 0 / 0 · MAME
**317 500/317 500 state, exact-clock 317 500** (100.0 %), 127 files · CLK **863 265 / 1 000 060, 124
files**, red set identical record for record · `boot --frames 800` **`ab733cbd…`/`4b87d979…`**, desktop
786 · folds (`--frames 1400`) `6ab0d3ca…`/`7e1efb50…` desktop 786 and `bc8a5a3e…`/`914d81a2…` desktop
776 · `cpu-surface` PASS (frozen) · G8 delta from three interleaved pairs, `parent + 0.3 ms` on the
desktop window.

## 6. Reading list

- `#93`'s body; `the-st-92-what-counts.md` (the closing state) and `the-st-92-after-what-counts.md` §5.
- `research/m68000-silicon-implementation.md` §7 (A0/A0S, the five PLAs), §8 (the sequencing word's
  `CBC` and the four-way branch), §9 (`SSW`'s field).
- `the-st-68000-core`'s `references/silicon-shape.md` (the exception block) and `references/device-oracles.md`
  (why MAME gates and CLK does not).
- `tests/680x0/FINDINGS.md` rows 45, 61, 62, 76, 88 — the frame's `pc`, the hang, the nested marker, the
  saved counter, and the entry's one diverging leading read.
- `scripts/microcode-walk.py --op 0x4e70` (`RESET`), `--op 0x4e40` (`TRAP`), `--op 0x4e72` (`STOP`) and
  the `trap1`…`trap9` block — the entry's own states, which `EntryStep` has to be able to read.
