# `the-st` — `#195` the adder holds the access: the after-record

**The ticket's `Done` is met on the branch, except the flag deletion its trap asked for — and the merge is
the owner's word.** Branch `195-the-adder-holds-the-access`, commit `032a8a6` (code), off `origin/main` =
`727b29d` (the ticket's own brief). `_au` is the die's `AU`: every program read is issued at it and moves
it by two, the decode no longer steps it, and `FetchPosition` is gone. Corpus **317 500 / 317 500** state
and exact-clock over 127 files, both folds unmoved, `frame_pc` identical on all 184 867 framed records.
The gate's four behavioural rows PASS; its G8 **absolute** row reds on the host in two of three runs —
on the parent as well — and §6 quotes all three series rather than hunting a green.

**The trap's flag deletion was attempted and refuted, measured.** `_freePop` and `_queueShort` remain,
because the queue's fill is not derivable from the adder: deleting them lets `PrefetchAsync` fire after
the queue went short and skips a closing read — **56 `MOVE.b` records** of the indexed-source,
absolute-long-destination shape (`pc` two low; the byte form takes the same pair-address class as the
long one). The change was reverted by path and the corpus re-counted before anything was committed. The
queue's two valid bits are a follow-up ticket, not this one's remainder.

## 1. What the commit does

- **The four stream reads and the queue-word read move the adder.** `FetchAsync`, `PrefetchAsync`,
  `TrailingFetchAsync`, `CloseInstructionAsync` and `ReadQueueWordAsync` issue at `_au` and advance it on
  success; a fault leaves it where it is. `Run`/`StepAsync` no longer step it at the decode.
- **The positions became derivations.** `AtEqualsConsumed` is `_au − 4` (the opcode is two words behind
  the adder at a boundary); `ConsumedAddress` is the popped word, `_au − 4`; `BoundaryPosition` is the
  adder (plus two on the STOP seam); `FetchPosition` is deleted.
- **The seam converts at both ends.** `Load` puts the corpus's opcode address at `_au − 4`, `Capture`
  reports `_au − 4`, `ResetSequenceAsync` leaves the adder on the word past the two prefetch words, the
  STOP rollback is `_at + 4`.
- **The frame is a declaration over the adder.** A fetch state's `CopyAuToPc()` is `FrameSavesOnFetch(_au)`
  — the bare copy. The undeclared fetch-fault defaults are declared where the fault is: `_au − 2` inside
  an instruction (the pop's read, the PC-relative operand read) and `_au − 4` at the boundary's odd-PC
  test.
- **An interrupt or a trace names its return pc.** `ExceptionRequest.ReturnPc` (new) carries the next
  opcode: `_au − 4` at a boundary, `_au` from the STOP wait. §5.1 is why.
- **The call and status tails read the die's `m_pc`.** The JSR/BSR return address is `AT + 2` plus one
  word per extension word consumed (`ConsumedAddress` replaced per shape); the to-SR refill targets
  `ConsumedAddress + 2`; `TRAPV`'s leading read is the adder; `FrameCounterForExtensionShape`'s
  absolute shapes save `_au − 2`.

## 2. The witnesses

| witness | parent `727b29d` | branch `032a8a6` |
|---|---|---|
| `--corpus mame` state | 317 500 / 317 500 | **317 500 / 317 500** |
| `--corpus mame` exact-clock | 317 500 (100.0 %), 127 files | **317 500 (100.0 %), 127 files** |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| `boot --frames 800` digest / stream | ab733cbd… / 4b87d979… | **ab733cbd… / 4b87d979…** |
| `boot --frames 800` desktop | 786 | **786** |
| folds `--frames 1400` colour | 5d3389ce… / 05ff0dc3…, 786 | **unmoved** |
| folds `--frames 1400` mono | e0b21e33… / dc2c47a1…, 776 | **unmoved** |
| `cpu-surface` | 0 divergences | **0 divergences** |
| `comment-states.py --check` | 0 in 14 files | **0 in 14 files** |
| `--clocks` `frame_pc` | — | **identical on all 184 867 framed records** |

The sharpest proof is the `frame_pc` column: this ticket re-derived the frame's counter from a different
cell, and the column carries a value on **184 867** records and is byte-identical on every one of them.
The other `--clocks` columns *moved*, and §4 says which and why.

## 3. The boot hung first, and it was the interrupt frame

The first `boot --frames 800` after the edits printed `never reached the desktop`, `floppy=none`, no
waits, and a new fold pair. The corpus was already 317 500 — it cannot see an interrupt's frame, because
a single-step record takes no interrupt. The cause: the group-1/2 frame's default for a boundary entry
read `ConsumedAddress + 2`, which at a boundary is the *next-word* position, not the next opcode —
`RTE` returned two bytes early. With `ExceptionRequest.ReturnPc` declared by the interrupt (`_au − 4` at
a boundary, `_au` from the STOP wait) and by the trace, the boot reached the desktop at 786 and the fold
pair returned to its blessed value in the same run. The STOP case is separate and measured: a stopped
part's successor is `_au` (the free-popped status word consumed the head and no read followed), not
`_au − 4`.

## 4. What moved beside the ticket

`cpu-tests --corpus mame --clocks` on the parent (`727b29d`, a detached worktree) and on this branch,
diffed by `clocks-column-diff.py`: **317 437 of 317 500 records differ in at least one column**, all of it
in the four readings whose cells this ticket redefined:

| column | records | what it reads now |
|---|---|---|
| `pc_counter` | 315 137 | `_au` — the adder, four bytes above the old consumption counter at a boundary |
| `ir_addr` | 61 694 | `_at` in the latching families (shifts, MUL/DIV, RESET): the latch now takes the read address |
| `refetched` | 92 870 | `BoundaryPosition != _at + 4`, both cells moved |
| `fetch_ptr` | 2 358 | the entry's sample now reads the adder, not the derived position |

The *frame* column is `frame_pc`, and it is unmoved (§2). Whether the old `ir_addr`/`refetched` bits are
wanted back is the owner's call and would need the cells this ticket removed kept for the instrument.

## 5. Traps that were real

1. **The corpus cannot witness an interrupt's frame.** A single-step record takes no interrupt, so the
   group-1/2 default for a boundary entry has no corpus row — the boot is the only witness, and it hangs
   silently (no desktop, no waits) when the return pc is two bytes off. Declare the return pc at the
   raise; do not derive it from the boundary's cells.
2. **A stopped part's successor is `_au`, not `_au − 4`.** The STOP status word is a free pop: the head is
   consumed and no read follows, so the boundary's next opcode is the adder itself. The two cases look
   identical in the queue's flags.
3. **The queue's valid bits are not derivable.** Deleting `_freePop`/`_queueShort` reads green for 317 444
   records and reds the 56 `MOVE.b` records with an indexed source and an absolute-long destination: a
   prefetch fires after the pair left the queue short and the close skips a read. The bit is the fill, not
   a correction to a position.
4. **The byte and long absolute-long destinations share the pair class.** The class is the address's, not
   the data size's — a byte MOVE into `(xxx).l` takes `FetchMoveAbsoluteLongAsync` too.
5. **The seam converts both ends.** `Load` must put the opcode address at `_au − 4` and `Capture` must
   report `_au − 4`; one end left at the corpus's convention reads every record two low.

## 6. The bar, stamped

```
dotnet build TheST.sln -c Debug / -c Release        0 errors
validation-harness decode-golden                    65,536 / 65,536
validation-harness cpu-tests --corpus mame          317,500 / 317,500, exact-clock 100.0 %, 127 files
validation-harness boot --frames 800                ab733cbd… / 4b87d979…, desktop 786
cpu-surface                                         0 divergences
comment-states.py --check src/TheST.Machine/Cpu/*.cs  0 findings in 14 files
scripts/cpu-shape-check.sh 727b29d                  four rows PASS; G8 absolute red on the host
```

Three gate series, because G8 is the host's number and this box moved during the session:

| stamp | the box | pairs, parent vs child (ms) | deltas | median | frames median |
|---|---|---|---|---|---|
| `20261210T002922Z` (working tree) | quiet | 7.01 / 6.70 / 6.80 vs 6.81 / 6.61 / 6.77 | −0.03 / −0.24 / +0.16 | −0.03 | 6.77 — PASS |
| `20261210T003401Z` (clean `032a8a6`) | a foreign `cpu-tests --corpus mame --quiet` at 102 % CPU, loadavg 1.83 | 8.59 / 8.54 / 9.17 vs 8.12 / 8.57 / 9.91 | −0.29 / +0.76 / −0.79 | −0.29 | 8.57 — FAIL, both sides over |
| `20261210T005908Z` (clean `032a8a6`) | loadavg 0.15, no foreign harness at start; a sibling `boot --frames 1400` ran just before | 7.46 / 7.42 / 7.54 vs 7.63 / 7.58 / 7.36 | +0.06 / +0.30 / −0.28 | +0.06 | 7.58 — FAIL, both sides over |

The parent read **6.63–6.71 ms** on `727b29d` when #87 landed it; the same commit reads **7.42–7.54 ms**
now, on a quiet box. The absolute row is the host's, the delta is inside `+0.3 ms`, the pops a frame and
both folds are unmoved. The 7.00 ms budget is the owner's, and a box whose *parent* reads 7.5 is a
question for him — not a verdict to file against this tree and not a reason to re-roll.

## 7. What is next

**#88, the pins and the bus state machine** — `docs/handoffs/the-st-88-the-pins-and-the-bus.md` exists. The
branch's merge is the owner's word; after it, #88 is unblocked in the vocabulary this ticket settled
(`_au` is the access's address, `AT` the instruction's own, and a fetch state's `m_pc = m_au` is the bare
copy). The residue this ticket did **not** take is filed as its own step: the queue's two valid bits
(`_freePop`/`_queueShort`) as an explicit fill model, and `AUH`/`AUL` (`B2`), which the campaign's plan
keeps for after the pins.
