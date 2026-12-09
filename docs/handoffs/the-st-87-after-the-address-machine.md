# `the-st` — `#87` the address machine: the after-record

**The ticket's `Done` is met, and it is on `main`.** Branch `87-the-address-machine`, commits `7ae4420` (code)
and `9916cdf` (docs), off `origin/main` = `2966113` (#94's landing); **merged as `9537cac`** on 2026-12-09 on
the owner's word after reviewing PR #196, with `776d52e` (#72's conformance landing) inbound. No field in
`src/TheST.Machine/Cpu/` is named `_pc`, `_fetchPointer`, `_irAddress`, `_fetchStateAddress`, `_streamStart` or
`_opcodeAddress`; the corpus holds **317 500 / 317 500 state and exact-clock** over 127 files, and the fold
pair is unmoved. The bar is §6.

**The merge is proved behaviour-neutral against the tree it merged into**, with the same command on both —
`boot --frames 800`, Debug, from each tree's root:

| | merged `9537cac` | inbound `776d52e` alone |
|---|---|---|
| `run.digest` / `run.stream` | ab733cbd32… / 4b87d97980… | ab733cbd32… / 4b87d97980… |
| desktop | 786 | 786 |
| `--corpus mame` | 317 500 / 317 500 | 317 500 / 317 500 |

and the merged tree's folds are the blessed pairs (`5d3389ce…`/`05ff0dc3…` at 786 and
`e0b21e33…`/`dc2c47a1…`). The merge added only #72's files (the conformance set, `CheckConformance.cs`,
`M68000.Conformance.cs`) and #193's sixteen lines in `WaitForStop`; nothing of this ticket's moved.

## 1. The three slices, in the order they were taken

Each slice was built and the corpus re-run before the next one, per the ticket's own trap.

**1.1 `_opcodeAddress` → `AT` (`AtEqualsConsumed`).** The instruction's own address is the address
temporary, and the declaration is where the die's entry states make it (`mulr1`, `srrw1`, `rset1` all
open with `m_at = m_au`): at the decode, `AT ← AU − 2`, the boundary's counter less one word. The four
read paths had been writing `AT ← address − 2` on every program access — `FetchAsync`,
`ReadProgramAsync`, `ReadQueueWordAsync`, `TrailingFetchAsync` — which is bookkeeping the die does not
have; all four stopped. Every site that read `_opcodeAddress` reads `_at`: the eight PC-relative
bases (`BSR`, `Bcc`, `JMP`/`JSR` `dpc`/`dpci`), `FrameSavesFirstExtensionWord`,
`FrameCounterForExtensionShape`'s four cases, the group-1/2 frame's "instruction's own address", and the
seam's `STOP` rollback. `MULU`/`MULS` take their restore from the temporary (`AtEqualsAu()` at
`mulr1`'s statement, `AuEqualsAt()` at the exit) exactly as `DIVU`/`DIVS` already did, and
`AuEqualsConsumed()` went with the register it read.

**1.2 `_pc` → the fetch state's declaration.** `CopyAuToPc(position)` — "`m_pc ← m_au`" — *is*
`FrameSavesOnFetch(position)` now: a state that names the die's copy declares where the counter stood, and
the frame reads the declaration instead of a register. `BeginFetchState`, the two trailing fetches, the
refill pair and the two resolution cases carry it. This is what the measurement dictated, not a taste: see
trap 2. The two reads of the register became the defaults a declaration overrides — a group-0 frame saves
the declared value, else `_au` for a fetch fault and `_at + 2` for a data fault; a refill declares each of
its own two read addresses, and the standing default is reached only when nothing declared, where the
boundary's word `AT + 2` is the value by construction. The field and its six writes are gone.

**1.3 `_streamStart` → `StreamMoved`.** The `refetched` column is `BoundaryPosition != _at + 4`: the
boundary the instruction began at is two words past its own address, and the boundary it left is the
derived position. One home (`ControlStores`), Debug only.

## 2. The witnesses

| witness | parent `2966113` | this tree `7ae4420` |
|---|---|---|
| `--corpus mame` state | 317 500 / 317 500 | **317 500 / 317 500** |
| `--corpus mame` exact-clock | 317 500 (100.0 %), 127 files | **317 500 (100.0 %), 127 files** |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| `boot --frames 800` digest / stream | ab733cbd… / 4b87d979… | **ab733cbd… / 4b87d979…** |
| `boot --frames 800` desktop | 786 | **786** |
| folds `--frames 1400` colour | 5d3389ce… / 05ff0dc3…, desktop 786 | **unmoved** |
| folds `--frames 1400` mono | e0b21e33… / dc2c47a1…, desktop 776 | **unmoved** |
| `cpu-surface` | 0 divergences | **0 divergences** |
| `comment-states.py --check` | 0 in 13 files | **0 in 13 files** |
| `--clocks` `frame_pc` column | — | **identical on all 317 500 records** |
| `--clocks` `ir_addr` column | — | moved on 214 246 (§4) |
| `--clocks` `refetched` column | — | moved on 61 694 (§4) |

The sharpest proof is the `frame_pc` column: the frame rules are what this ticket rewrote, and the column
carries a value on **184 867** of the 317 500 records and is byte-identical on every one of them — the
state's declaration, the boundary's `AU`, or `AT`, as the shape says. A substitution that had merely looked
right would have moved a class of them, and the column would say so.

## 3. What the tree hands you

The address machine is now three statements over two registers and the pipeline:

- **`AT` is the instruction's own address**, declared by the decode (`AtEqualsConsumed`). Nothing else
  writes it except the states that latch a *position* into it and restore the adder from it
  (`AtEqualsAu`/`AuEqualsAt` — the shifts, the multiplies, the divides).
- **`PC` is not a cell.** A state that says `m_pc = m_au` declares the frame's counter
  (`CopyAuToPc` → `FrameSavesOnFetch`), and `_frameFetchPc`'s four consumers read the declaration.
- **The pipeline's position stays derived** (`FetchPosition`, `BoundaryPosition`), and `_au` is still the
  consumption counter — the die's `AU` is `FetchPosition`, two (or four) past it. That gap is what the
  campaign's plan calls the invert's remaining half; #87 did not need it.

The closing grep:

```
$ grep -rn '\b_pc\b\|_opcodeAddress\|_streamStart' src/TheST.Machine/Cpu/
(no output)
```

## 4. What moved beside the ticket, and is reported rather than explained away

Two `--clocks` columns read cells this ticket redefined; both are Debug instruments, neither is gated, and
both movements were measured on the same command on both trees (`cpu-tests --corpus mame --clocks`, 317 500
records):

- **`ir_addr` — 214 246 records.** It reads `AT`, which used to be "the last read's address less one word"
  and is now the instruction's own address. The column's meaning moved with the register; the *frame* is
  `frame_pc`, and that one is unmoved.
- **`refetched` — 61 694 records.** The loops latch their position in `AT` (`AtEqualsAu`), so a shift, a
  multiply or a divide now reads 0 where the deleted field read 1. The reading is still "did the stream move
  past the boundary it began at", and it now distinguishes the latching families. Getting the old bit
  back exactly needs the instruction's start position latched somewhere — the kind of field this ticket
  removed, kept for an instrument — which is the owner's call and not a silent one.

## 5. The traps that were real, numbered for the next session

1. **`_pc` was not derivable at its read sites, and that is a measurement, not an opinion.** Before the
   change the tree carried a probe at every read of the field, tabulating it against `_at`, `_at + 2`,
   `_au` and `FetchPosition` over the whole corpus. At a group-0 data fault (`n = 15 000` of the marks that
   were printed) it equals `_at` on 5 527, `_at + 2` on 6 156 and `FetchPosition` on 3 317 — **no single
   expression holds**, and the same is true of the refill's default (identical counts, the same records: the
   refill's undeclared path is only ever reached from the exception entry). So the replacement is a
   *declaration* (`FrameSavesOnFetch`), not an expression: the die's own statement is `m_pc = m_au`, the
   register is the tree's missing half, and the declaration is where the state says it.
2. **`_opcodeAddress == _at` held at ten of the eleven sites only because those shapes issue no bus read
   before they build their base.** `Bcc`, `BSR`, `JSR` and the status-register lines take their displacement
   from the queue, so `AT` was still the boundary's value when they read it — measured exact on every
   record, and `frame-shape` (which reads after the EA's extension reads) is the eleventh, mixed. Substituting
   `_at` while the reads still wrote it failed **exactly 45 `JMP (xxx).l` records**, one byte of the pushed
   PC each: the shape is the one whose base is built *after* two queue reads (`jmal1`/`jmal2`). The two
   changes are one slice, and the corpus said so in a way the plan could not.
3. **Every read path is a separate piece of bookkeeping.** There are four (`FetchAsync`,
   `ReadProgramAsync`, `ReadQueueWordAsync`, `TrailingFetchAsync`) and three of them were found by looking;
   the fourth (`ReadQueueWordAsync`) survived the first attempt and moved 45 records. Grep
   `_at = ` before believing the set is closed.
4. **A probe that buckets its samples must cap per site.** A first version capped the printed buckets
   *globally*; `frame0` and `refill` filled the cap in the first thousand records and the other eleven sites
   printed nothing at all — a whole 14-second corpus run that measured one site. The counts per site, not the
   sample lines, are the instrument.
5. **A probe written into a call site can change the call site.** The JSR probe was inserted by splitting
   `target = base + (short)await JumpWordAsync(0)`, and the split dropped the displacement — three records
   red, and the corpus was still "green" in the greps that only looked for the probe lines. Read the
   failure count, not the probe output.
6. **The comments guard counts a bare line.** `comment-states.py --check` reads 0 in 13 files both before
   and after, but the comments this ticket touched are inside `#if DEBUG` blocks in three places — a
   reformat that adds a blank line there is the guard's business, not the diff's.

## 6. The bar as it now stands

Taken on this tree at `7ae4420`, Debug unless said otherwise, from the worktree root:

```
dotnet build TheST.sln -c Debug                     Build succeeded, 0 errors
dotnet build TheST.sln -c Release                   Build succeeded, 0 errors
validation-harness decode-golden                    65,536 / 65,536
validation-harness cpu-tests --corpus mame          317,500 / 317,500, exact-clock 100.0 %, 127 files
validation-harness boot --frames 800                ab733cbd… / 4b87d979…, desktop 786
validation-harness boot --frames 1400               5d3389ce… / 05ff0dc3…, desktop 786
validation-harness boot --frames 1400 --monitor mono  e0b21e33… / dc2c47a1…, desktop 776
validation-harness cpu-surface                      0 divergences from ADR 0015 §1
scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   0 findings in 13 files
scripts/cpu-shape-check.sh 2966113                  the table below, stamp runs/20261209T230534Z/shape
```

| row | reading, stamp `runs/20261209T233155Z/shape` | verdict |
|---|---|---|
| corpus | 317 500 / 317 500 state, exact-clock 317 500 (100.0 %), 127 files, 1 389 374 bus cycles | PASS |
| folds, colour | `5d3389ce…` / `05ff0dc3…`, `frames_to_desktop` 786, 44 314 608 queue pops (37 650.5 a frame) | PASS |
| folds, mono | `e0b21e33…` / `dc2c47a1…`, 776, 46 872 170 pops (40 302.8 a frame) | PASS |
| G8 | parent 6.63 / 6.64 / 6.50 vs child 6.71 / 6.59 / 6.80 ms, deltas +0.15 / −0.03 / +0.37, **median +0.15 ms** on the desktop, frames median 6.71 ms; 390 frames a side and 37 650.5 pops a frame on both | PASS, against the 7.00 ms the owner set while this ticket ran (§6.1) |
| interface | `cpu-surface` PASS (frozen), `comment-states` 0 findings in 13 files, `gen.py` Sync+Folded and both Release builds ok | PASS |

The script's own verdict, verbatim: *"PASS — the corpus is closed on both columns; the folds are the blessed
pairs (colour and mono); G8 holds inside the parent's +0.3 ms at the same n; the interface (the freeze test
or its documented absence, the comments checker) and both generated variants stand."*

### 6.1 The bar moved while this ticket ran, and it is the owner's ruling

The first stamp (`runs/20261209T230534Z/shape`) was red on G8's **absolute** row at the 6.68 ms the rule had
held since 2026-12-05 — child median 6.89 ms against its parent's own 6.79, both over, while the delta
passed at +0.02 ms. On 2026-12-09 the owner raised the bar to **7 ms** ("raise the G8 bar to 7 ms"):
`G8_BUDGET` reads 7.00 and `design/validation.md`'s G8 row carries the ruling in its own cell. Editing the
script retires every stamp taken before the edit — a stamp is a fact about the script that produced it — so
the check was re-run on the clean tree and the row above is that run's.

Three series, and they are the evidence for the host question rather than a hunt for a green:

| stamp | the box | pairs, parent vs child (ms) | deltas | median |
|---|---|---|---|---|
| `20261209T230534Z` | a sibling session's harness on the box (`/opt/data/the-st-wt/72-conformance`, `check-view`/`check-disk`); load 1.56 / 1.35 / 1.23 after | 7.01 / 6.79 / 6.72 vs 7.08 / 6.89 / 6.64 | +0.04 / −0.14 / +0.02 | +0.02 ms — red at 6.68, before the ruling |
| `20261209T232416Z` | the same session, mid-boot | 7.41 / 7.16 / 7.16 vs 7.20 / 7.17 / 7.02 | −0.14 / −0.06 / −0.18 | −0.14 ms — red at 7.00 on **both** sides, frames median 7.17 against the parent's 7.16 |
| `20261209T233155Z` | quiet, load 0.15 | 6.63 / 6.64 / 6.50 vs 6.71 / 6.59 / 6.80 | +0.15 / −0.03 / +0.37 | +0.15 ms — **PASS** |

The middle series is why the number is the host's: the *parent* moved 6.79 → 7.16 ms on the same commit
inside one session. And the quiet run's third pair sits exactly on the +0.3 slack edge while its median is
+0.15 — the rule the row has always used.

## 7. What is next

The campaign's next ticket is **#88, the pins and the bus state machine** — see
`docs/handoffs/the-st-88-the-pins-and-the-bus.md`, written in this session. It is unblocked by this one in
the sense that matters: `AT`/`AU` and the declaration mechanism are the vocabulary its byte-lane and
access-class work needs, and nothing in §3 has to move for it.
