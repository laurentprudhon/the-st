# `the-st` — `#195` the adder holds the access: the closing state

**The code is on the branch, the merge is the owner's word.** Branch `195-the-adder-holds-the-access`,
commit `032a8a6`, off `origin/main` = `727b29d`. `_au` is the die's `AU`: every program read is issued at
it and moves it by two, the decode no longer steps it, and `FetchPosition` is gone. Numbers re-taken on
`032a8a6`, Debug, from the worktree root: `decode-golden` 65 536 / 65 536, `--corpus mame` 317 500 /
317 500 state and exact-clock 100.0 % over 127 files, `boot --frames 800` `ab733cbd…` / `4b87d979…`
desktop 786, folds (`--frames 1400`) `5d3389ce…` / `05ff0dc3…` (786) and mono `e0b21e33…` / `dc2c47a1…`
(776), `cpu-surface` 0 divergences, `comment-states --check` 0 in 14 files, and `--clocks`' `frame_pc`
identical on all 184 867 framed records.

**The after-record is the measurement**, and it is the file to read first:
`docs/handoffs/the-st-195-after-the-adder-holds-the-access.md`.

## 0. The branch, not a worktree

```bash
cd /opt/data/the-st-wt/195-the-adder-holds-the-access
git log --oneline -1                        # 032a8a6
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug             # Build succeeded
dotnet build TheST.sln -c Release           # the shape check runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                            # 65,536 / 65,536
$H cpu-tests --corpus mame                  # 317,500 / 317,500, exact-clock 100.0 %, 127 files
$H boot --frames 800                        # ab733cbd… / 4b87d979…, desktop 786
$H cpu-surface                              # 0 divergences
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 0 findings in 14 files
```

Do not create a worktree and do not work in `/opt/data/the-st` (shared). The corpus symlinks and `roms/`
are already in this one. A fresh tree needs `scripts/fetch-m68000-microcode.sh` before the comments
checker (`research/vendor` is fetched, not tracked) — this tree has it.

## 1. What the branch hands you

- **`_au` is the adder.** `FetchAsync`, `PrefetchAsync`, `TrailingFetchAsync`, `CloseInstructionAsync` and
  `ReadQueueWordAsync` issue at `_au` and advance it on success; a fault leaves it where it is. `Run` and
  `StepAsync` no longer step it at the decode.
- **The positions are derived.** `AtEqualsConsumed` = `_au − 4`; `ConsumedAddress` = `_au − 4`;
  `BoundaryPosition` = the adder (plus two on the STOP seam); `FetchPosition` is deleted.
- **The seam converts both ends.** `Load` puts the corpus's opcode address at `_au − 4`, `Capture`
  reports `_au − 4`, the reset leaves the adder past the two prefetch words, the STOP rollback is
  `_at + 4`.
- **A fetch state's copy is the bare adder.** `CopyAuToPc()` is `FrameSavesOnFetch(_au)`; the undeclared
  fetch-fault defaults are declared at their sites (`_au − 2` inside an instruction, `_au − 4` at the
  boundary's odd-PC test).
- **A boundary exception declares its return pc.** `ExceptionRequest.ReturnPc`: an interrupt at a
  boundary is `_au − 4`, one taken from the STOP wait is `_au`, the trace is `_au − 4`. The corpus cannot
  see an interrupt's frame — only the boot can (after-record §5.1).
- **The call and status tails read the die's `m_pc`.** JSR/BSR return `AT + 2` plus one word per
  extension word consumed; the to-SR refill targets `ConsumedAddress + 2`; `TRAPV`'s leading read is the
  adder; `FrameCounterForExtensionShape`'s absolute shapes save `_au − 2`.

## 2. What remains, in this order

1. **The merge** — the owner's word, not a session's. The gate's four behavioural rows PASS; its G8
   absolute row reds on the host in two of three runs, **on the parent as well** (parent 7.42–7.54 ms on
   `727b29d`, which read 6.63–6.71 when #87 landed it; the child's delta is +0.06 median). The three
   series with their stamps and the sampled consumers are the after-record's §6. A box whose parent reads
   at 7.5 is the owner's question, not a tree verdict.
2. **The queue's two valid bits, a follow-up ticket.** `_freePop` and `_queueShort` remain. Deleting them
   was attempted and measured: 56 `MOVE.b` records (indexed source, absolute-long destination) fail,
   `pc` two low, because `PrefetchAsync` then fires after the queue went short and the close skips a read.
   The fill is not derivable from the adder; modelling it as an explicit read-ahead depth is the step,
   and it is its own ticket rather than a "cleanup" inside this one.
3. **`#88`, the pins and the bus state machine** — `docs/handoffs/the-st-88-the-pins-and-the-bus.md`
   exists, written against `#87`'s tree; **re-take its numbers** on the branch before using them. Its
   vocabulary is this ticket's (`_au` the access's address, `AT` the instruction's own), and nothing in
   §1 has to move for it.
4. **`AUH`/`AUL` (`B2`)** — after the pins, per the campaign's plan.

## 3. The bar to reproduce

`--corpus mame` **317 500 / 317 500 state and exact-clock** · `decode-golden` 65 536/65 536 · `boot
--frames 800` `ab733cbd…`/`4b87d979…`, desktop 786 · folds (`--frames 1400`) `5d3389ce…`/`05ff0dc3…`
(786) and `e0b21e33…`/`dc2c47a1…` (776) · `cpu-surface` PASS · `comment-states.py --check` 0 in 14 files ·
`--clocks` `frame_pc` identical on the 184 867 framed records (the other columns' movements are the
after-record's §4) · G8 median `parent + 0.3 ms` on the desktop window and never above **7.00 ms**
(`G8_BUDGET`, the owner's word of 2026-12-09), from three interleaved Release pairs at the same
`frame_n` · `scripts/cpu-shape-check.sh 727b29d`.

## 4. Traps, numbered for the next session

1. **A boundary interrupt's frame has no corpus row.** The single-step seam takes no interrupt. If the
   group-1/2 default at a boundary is off, the corpus stays 317 500 and the boot hangs with no waits and
   no desktop. Declare the return pc at the raise; do not derive it from the boundary's cells
   (`ExceptionRequest.ReturnPc`).
2. **A stopped part's successor is `_au`, not `_au − 4`.** STOP's status word is a free pop: the head is
   consumed and no read follows. The two boundary cases are indistinguishable in the queue's flags; the
   call site knows which it is.
3. **The byte and long absolute-long destinations share the pair class.** `FetchMoveAbsoluteLongAsync`
   serves `MOVE.b` into `(xxx).l` too — the class is the address's, not the data size's. 56 records say
   so.
4. **Deleting the queue's valid bits changes behaviour; it is not cleanup.** The 56-record measurement
   above is the refutation. Revert by path and re-count before believing a tree is whole.
5. **The seam converts both ends.** `Load`/`Capture` must both speak the corpus's opcode address; one end
   left in the adder's convention reads every record two low.
6. **G8 is the host's number.** The parent itself moved 6.63 → 7.5 ms on the same commit during this
   session, and a sibling session's harness moved both sides. Quote the series, sample the consumer with
   `ps -eo pcpu,args` and `loadavg`, and do not re-roll for a green.

## 5. Reading list

- The after-record (before anything else): the commit's shapes, the witness table, the moved instruments,
  the three G8 series.
- `M68000.ControlStores.cs`: `CopyAuToPc`, `BeginFetchState`, `ConsumedAddress`, `BoundaryPosition`,
  `AtEqualsConsumed`, `JumpWordAsync` (the free pop), and the deleted `FetchPosition`'s replacement.
- `M68000.cs`: `FetchAsync`, `PrefetchAsync`, `TrailingFetchAsync`, `CloseInstructionAsync`,
  `CloseAfterLongDestinationAsync`, `RefillAsync`/`RefillFromAsync`, `ReadQueueWordAsync`,
  `ResetSequenceAsync`, `Run`, `WaitForStop` (the STOP return pc).
- `M68000.Exception.cs`: `ExceptionRequest.ReturnPc`, the group-1/2 default, `CheckInterruptAsync`'s
  `returnPc`.
- `M68000.SingleStep.cs`: `Load`/`Capture`, the two conventions.
- `M68000.Instructions.cs`: `MiscAsync`'s RESET (the adder as a countdown), the to-SR refill tail.
- `M68000.Scripts.cs`: the JSR/BSR return address, `FrameCounterForExtensionShape`, `TRAPV`'s leading
  read, `MoveStoreAsync`'s absolute-long case.
- `design/cpu-bottom-up.md`'s C3 entry: the landed paragraph and what the split still owes.
