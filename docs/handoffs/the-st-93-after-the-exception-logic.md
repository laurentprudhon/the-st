# `the-st` — `#93` after-record: the exception logic

`#93` asked for four mechanisms and two instruments: `A0`/`A0S` as the selector's two overrides,
`SSW` as a type, the frame orders, `INL`/`TPEND` as latches, and `EntryStep`/`Interrupt` as display.
The tree already held more of the *contents* than the body's filing-day reading: the two frame orders
were #76/#138's and measured, the two latches existed with their probes, `SSW`'s word was a `ushort`
with the patent's bits named in constants, the double fault halted, and the trace/entry positions were
#87's. What it did not have was the **selection**: 25 call sites called `EnterExceptionAsync` themselves
— the brief counted 30 *lines* carrying the name (16 in `Scripts.cs`, 8 in `Instructions.cs`, 5 in
`M68000.cs`, 1 in `Decode.cs`), of which 13 + 8 + 4 are calls and the other five are comments and the
definition. That census is the ticket's own measure and it is re-derived below.

Graded on `f14ecab` (the seven code slices' tip), parent `f185c43` (the brief's `main`), stamp
`runs/20261209T001551Z/shape` (the shape check) and `runs/20261209T001937Z` (`validate.sh`). **Landed
as the merge commit `fb9c032` on `main` (2026-12-09)**, first parent `f5fca48`; the branch
`93-the-exception-logic` is pushed at the same sha and `#93` is closed. The merged tree's rows are
re-taken in §7.

## 1. The slices, and what each one was allowed to move

| commit | slice | allowed to move | moved |
|---|---|---|---|
| `fcd5cc4` | the exception block gets the file the map names it (`M68000.Exception.cs`, `design/cpu-silicon.md`'s row): the interrupt, the trace's entry, the privilege check, the entry with its two frame orders, `TakeFaultAsync`, `SSW` and `CheckInterruptAsync` leave `M68000.cs` | nothing: a move | nothing |
| `19d30bc` | the boundary selects `A0`: `RaiseException` writes the exception logic's request, `TakePendingExceptionAsync` takes it at the instruction's last state, `EnterExceptionAsync` keeps `A0S`'s two sites (`TakeFaultAsync`, the reset); 25 call sites become raises | nothing: the entry sits where the scripts' call sat | nothing |
| `528ecb0` | `Ssw`, the type: `Data`/`Program`/`Supervisor`/`Nested`/`Read` and `Of()`, `_ssw` typed, the frame writes `.Word` | nothing: the frame's first word, byte for byte | nothing |
| `d52736e` | `INL` the latch: `SampleIpl` writes the level, the four-CPU-clock hold and level 7's edge; `WaitForStop` reads the same test | nothing — measured, see §3 | nothing |
| `832e4ad` | the entry as five named states (`EntryState`), `EntryStep` and `Interrupt`'s three answers, and `--trace` collecting clocks and the entry's steps | nothing | nothing; the trace prints rows it did not print before |
| `6e1fc0e` | the boundary's take is the loop's: `ExecuteAsync` back to its synchronous self, `TakePendingExceptionAsync` called by `Run` and `SingleStep` | nothing — the same call, one statement later | the first gate run priced the wrapper it replaced at +1.18 / +1.23 / +2.09 ms (§7) |
| `f14ecab` | the IPL sample's edge test: an O(1) "any record newer than the last sample?" test before the ring walk | nothing | +1.00 → +0.01 ms, three interleaved pairs (§7) |

One mechanism per commit, and the corpus, both folds and the boot pair after each — each commit's
message carries the four numbers it was taken with. The call-site census after: `grep -c
'EnterExceptionAsync('` is **2** in `M68000.Exception.cs` (its definition and the two calls), **0** in
every other file. The two calls are `TakePendingExceptionAsync` (`A0`) and `TakeFaultAsync` (`A0S`).

## 2. The witnesses, before and after

| witness | before (`f185c43`) | after (`f14ecab`) |
|---|---|---|
| `decode-golden` | 65 536 / 65 536 | 65 536 / 65 536 |
| `decode-vectors` | 60 167 / 60 167 (5 369 runtime) | 60 167 / 60 167 (5 369 runtime) |
| illegal census | 0 words / 0 families | 0 words / 0 families |
| `--corpus mame` | 317 500 / 317 500 state, exact-clock 317 500, 127 files | same |
| `--corpus clk --dir tests/680x0/full` | 863 265 / 1 000 060, 124 files, 136 795 red | same totals; the failure list byte-identical to the parent's (`cmp`) |
| folds `--frames 1400` | `6ab0d3ca…` / `7e1efb50…`, desktop 786 | same pair, desktop 786, 39 142.8 pops |
| mono fold `--frames 1400 --monitor mono` | `bc8a5a3e…` / `914d81a2…`, desktop 776 | same pair, desktop 776, 41 769.6 pops |
| `boot --frames 800` | `ab733cbd…` / `4b87d979…`, desktop 786, 3 976 interrupts | same |
| `cpu-surface` | PASS (frozen) | PASS (frozen); both builds |
| G8 | — | delta **+0.01 ms** median on the desktop (parent 7.70 / 8.03 / 7.82 vs child 7.71 / 7.64 / 7.95 ms); **absolute red on both sides** (child's frames median 7.32 ms, parent's own desktop 7.7–8.0, the bar 6.68) — the host's (§7) |

**The witness that carries the ticket is the call-site census** and the trace: the entry is no longer a
call anywhere, and a TRAP's `--trace` now names the five manual steps in order (§4). The corpus cannot
see an exception's *selection* — every record it holds is one instruction in isolation, and the entry
a record takes is the one its own vector names — so it proves only that nothing moved, which it does at
317 500 on both columns.

## 3. The measurement that decided the ticket: `INL` is sampled, and the four clocks are the part's

The brief asked for the sampling-window rule to become the latch the part holds, "not a 'stable for 4
clocks' guess". The session took that literally, and the boot answered: every reading but the last moves
the machine's records, and only the last is the parent's. All are `boot --frames 800` on this tree,
Debug, same roms; `run.stream` is the record stream *without* the record's identity, so a difference
there is a record moved, not a wake schedule.

| `INL`'s rule | interrupts | `run.digest` | `run.stream` | bytes |
|---|---|---|---|---|
| parent (`f185c43`): level now, last change ≥ 16 ticks old | 3 976 | `ab733cbd…` | `4b87d979…` | 280 115 426 |
| sampled at `Clock`, no hold | 3 976 | `f608f98c…` | `2fd9385c…` | 280 047 052 |
| sampled at the last microcycle, STOP immediate | 99 | `5e14d99b…` | moves | — |
| sampled at the last microcycle, STOP waits a clock | 3 976 | `d3f2fbde…` | `c698af3a…` | 280 040 643 |
| **sampled at `Clock`, the level held four CPU clocks** | **3 976** | **`ab733cbd…`** | **`4b87d979…`** | **280 115 426** |

So the 16 ticks are not a tolerance on a guess: they are the part's input filter, and the only rule
under which the machine's records are the parent's. The VBL's first take is 16 ticks after its assert
on both trees, which is the rule's own witness. The session named the filter (`_iplStable`) and the
sample instant (`SampleIpl`), and the old `LastIplChangeAt`/window arithmetic is gone: the boundary
reads two sampling instants of the latch, not the wire's last record.

Level 7's edge is the ticket's one behaviour change, and **this board has no level-7 source** (the MFP
raises 6, the GLUE 4 and 2; `IPL7` is a pad with nothing on it), so no boot can witness it: the record
says so, and the instrument's `edge-triggered` is the code's only reader. `INL`'s take for levels 1–6
and the mask compare are the die's and unchanged.

## 4. The instruments, and the trace that shows them

`EntryStep` reads `_entryState`, written by the entry's own five states and cleared in a `finally`, so
it is empty at every boundary (§1.1's noise rule). `Interrupt` reads the pads and the mask, and — for a
taken interrupt — the acknowledge's own answer, which is where `autovector` (`VPA`, vector 24 + L) and
`spurious` (`BERR`, vector 24) come from; `edge-triggered` is level 7's row. `masked`/`taken` keep
their meaning. The acknowledge's verdict is latched with the level it answered (`InterruptAnswer`), so
one level's answer is never reported for another. No public member was added: `EntryStep` and
`Interrupt` were on the ADR's frozen list, and the entry observer is `internal` and `#if DEBUG`, like
`LastDispatch`.

`--trace` could not show any of it: it collected bus cycles only, so on every record that charges a
clock the reference's `n` rows printed against our cycle rows, and the entry's `n 4` — where the first
two steps are — was invisible. It now collects `ClockObserver`'s rows, prints the entry step beside
each row, and prints the steps in order. A TRAP #8 (corpus `TRAP.json`, record 0):

```
  reference's transactions             ours                         entry
  n 4                                n 4                          2 status
  w fc5 2de810 0dd0                  w fc5 2de810 0dd0            3 push PC
  w fc5 2de80c 230e                  w fc5 2de80c 230e            4 push SR
  w fc5 2de80e 007b                  w fc5 2de80e 007b            4 push SR
  r fc5 0000a0 a604                  r fc5 0000a0 a604            5 load PC
  r fc5 0000a2 0a42                  r fc5 0000a2 0a42            5 load PC
  ...

  entry: 1 vector → 2 status → 3 push PC → 4 push SR → 5 load PC
```

and `RTE.json` record 3 (a return, no entry) is five reads, identical on both sides, the entry column
empty. The trace's remaining `≠` on the TRAP is FINDINGS row 91's third item — the entry's trailing
`n 2` and second fetch — not a new finding: the corpus places the 2 clocks between the handler's two
fetches, `RefillAsync` charges them before the pair, and #87 refused to split the pair. It is filed
here so no later session reads it as this ticket's.

## 5. What the session found beside the ticket

- **The brief's "30 call sites" is a line count.** 25 are calls (13 + 8 + 4); five lines carry the
  name in comments and in the definition. The census to quote is the call count, and the brief's §1
  table is corrected in the closing state.
- **`#82`'s open question — "does the group-0 frame's `SSW` deserve its own type?" — is answered yes**,
  and the type is `Ssw`: bits 15–5 the instruction's, 0–4 the access's class, the frame writing `.Word`.
  `SSW_N` stays the one bit named and never composed (this core halts on a double fault; #72 owns the
  14-byte frame's non-restartability).
- **The `INL` filter is a finding the corpus cannot see** (§3). It belongs in `FINDINGS.md` and in the
  skill's traps; `#94` writes the row, this record has the numbers.
- **The boot's G5/G6 rows are red on the parent too** — `_gl_apid` reads 0 and G5 has no window — so
  they are inherited, not this ticket's: both trees' `--frames 800` runs print the same two lines.
- **The trace could not align before this ticket**, which means every earlier `--trace` reading in the
  records and briefs compared a reference row list with a cycle-only list; the fix is in this branch's
  harness, not in the core.

## 6. Traps that turned out real

1. **The 16-tick rule is load-bearing.** Trap 3 of the brief ("a moved fold is most plausible here")
   was right in this exact shape: removing the hold moves `run.stream` (280 115 426 → 280 047 052
   bytes), so the rule is the part's input filter, not a tolerance. Do not re-open it as a "window on
   the host's log".
2. **The STOP loop's wait is the same period.** Sampling the pads one CPU clock before the boundary
   while the STOP loop waits one clock lost four fifths of the boot's interrupts (99 of 3 976) — the
   stopped part re-samples and takes; there is no "one instruction later" for it.
3. **`SSW_N` is never a fetch's** (5 211 records at row 62). The type keeps it named and uncomposed;
   a fetch's frame word is `Program|Read` and no more.
4. **`EnterExceptionAsync` is also the fault's and the interrupt's.** `TakeFaultAsync` keeps `A0S` and
   its two vectors; the interrupt's raise-and-take is at the boundary (`CheckInterruptAsync`), so the
   latch is empty when it runs and the acknowledge still precedes the entry.
5. **A `finally` in the entry is the noise rule**, not a convenience: an aborted entry (its own read
   faults, a double fault) must also read empty, and `EntryState.None` in one place makes that true on
   every path.
6. **G8 caught two real regressions before it became the host's reading.** The first gate run read
   median +1.23 ms and that was real: `ExecuteAsync` had become `async` to call the take, which put a
   second custom-awaitable layer in front of every instruction; the sixth slice took it out. The second
   run still read +1.00 ms, and that was `SampleIpl` walking the 256-record ring at every boundary; the
   seventh slice put the O(1) test in front of the walk. The graded run is at **+0.01 ms** median and
   still reds the *absolute* (7.32 ms of a 6.68 budget, parent's own desktop 7.70 / 8.03 / 7.82) —
   `#176`'s host reading, quoted and not re-rolled.

## 7. The bar as it stands

Graded on `f14ecab` (the seven code slices' tip), stamp `runs/20261209T001551Z/shape` (child
`f14ecab`, clean tree; parent `f185c43`):

| verdict | measured | status |
|---|---|---|
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| folds | `6ab0d3ca…` / `7e1efb50…`, desktop executed 786, 39 142.8 pops | PASS |
| mono fold | `bc8a5a3e…` / `914d81a2…`, desktop executed 776, 41 769.6 pops | PASS |
| G8 | parent 7.89 / 7.11 / 7.13 vs child 7.32 / 7.41 / 7.24 ms over the run; on the desktop 7.70 / 8.03 / 7.82 vs 7.71 / 7.64 / 7.95, deltas +0.01 / −0.39 / +0.13, **median +0.01 ms**; **absolute red on both sides** (child median 7.32 of 6.68) | FAIL — the absolute sub-row, the host's |
| interface | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok | PASS |

**The landing.** `fb9c032`, first parent main's `f5fca48`, branch pushed at the same sha, `#93` closed
with this table. The inbound range since the brief's parent (`f185c43..f5fca48`: #182's settle window,
#184's sound frame and its mono bless, #165's vendor doc, #190's kickoff) touched no `src/` file of this
block, and the landed tree re-takes:

| row | landed `fb9c032` |
|---|---|
| corpus mame | 317 500 / 317 500 state, exact-clock 317 500, 127 files |
| colour fold `--frames 1400` | **`5d3389ce…` / `05ff0dc3…`**, desktop 786 — main's constant (`#182`) |
| mono fold `--frames 1400 --monitor mono` | **`e0b21e33…` / `dc2c47a1…`**, desktop 776 — main's constant (`2216c3a`, `#184`'s bless: the digest moved by 928 empty instants fewer while `run.stream` is unmoved) |
| `boot --frames 800` | `ab733cbd…` / `4b87d979…`, desktop 786 |
| interface | `cpu-surface` PASS (frozen) |

**G8 on a quiet host** — the owner's re-measure. Five interleaved `--frames 1400` Release boots against
`aa7a773` (the inbound tip's code; `f5fca48` above it is docs and the script's constants), order
alternating, load 1.0–1.7 then 0.19–0.51 with no sibling harness (`ps -eo pcpu,args` sampled before and
after):

| pair | order | parent (ms) | child (ms) | delta, desktop window |
|---|---|---|---|---|
| 1 | parent → child | 6.29 | 6.58 | +0.29 |
| 2 | child → parent | 6.39 | 6.36 | −0.03 |
| 3 | parent → child | 6.93 | 7.25 | +0.32 |
| 4 | child → parent | 5.93 | 6.14 | +0.21 |
| 5 | parent → child | 5.80 | 5.71 | −0.09 |
| **pooled** | | 5.80–6.93 | 5.71–7.25 | **median +0.21, mean +0.14 ms** |

So the delta is inside `parent + 0.3 ms`, and the absolute (5.7–6.9 ms against the 6.68 budget) is the
host's on both sides: the parent's own desktop window reads 5.80–6.93 ms. In pairs 1 and 3 the second
boot of the pair reads 0.29–0.32 ms slower whichever tree it is, which is the ordering bias the
alternation is there to spread, and the pooled median is the number to read.

`validate.sh` (`runs/20261209T001937Z`): every row PASS but G8's absolute (7.24 ms of the 6.68 budget,
7.85 on the desktop — the parent reads the same range); G9's typed boots and the perturbed run, G1 and
G2 are green. CLK: 863 265 / 1 000 060, 124 files, the failure list byte-identical to the parent's.

## 8. What is left, and whose

- **Nothing of `#93`'s scope.** `A0`/`A0S`, `Ssw`, the frame orders, `INL`/`TPEND`'s latching, the two
  instruments and the five named steps are the die's; the residue the body named is documented gaps
  that belong to `#72` (`BERR`'s double fault, the 14-byte frame's non-restartability). The die's
  per-instruction `SSW` write site is deliberately not taken: writing `_ssw` per bus cycle costs
  50 752 records (the skill's `silicon-shape.md` §7), and the frame is this core's one reader.
- **The next ticket is `#94`** — the clocking and the closure — whose brief is
  `the-st-94-the-clocking.md`. It inherits this tree's `EntryState` (the microcycle names go at the
  charge sites, not on the entry), the `--trace` fix, the `INL` row to write, and the skill's
  `silicon-shape.md` §7 row that still says `INL`/`TPEND` are absent.
