# #239 — the host's reset: executed, and the state it left

**Executed and closed on 2026-12-12** (branch `239-reset`, rebased onto `origin/main` `0e70696` — the merges of
#213, #232 and #214's bless). The session's own record is
`docs/handoffs/the-st-239-after-the-host-reset.md`: commits, witnesses, the three findings beside the ticket,
the traps that turned out to be real, and G8's inherited row. This file used to be the program for the ticket;
it is now the state a later session reads so it does not re-derive — or re-execute — work that is done.

**Read the sha from `git log --oneline -1` rather than from this line.** On the merged tree `check-reset`
reads **25** `ok` and `check-host-reset` **21** `ok`.

## §1 — what the tree hands you now

| the ticket's clause | the tree today |
|---|---|
| the wire's second driver | `ResetNetwork : Chip` at id **9** (`Machine.ResetId`), `src/TheST.Machine/ResetNetwork.cs`; two methods, `Assert(instant)` and `Release(instant)`, no coroutine. The CPU drives the same net — `M68000.ControlStores.cs`'s `DriveReset` is `ResetNet.Drive(this, Clock, asserted)` |
| the resolver | `Machine.ResetNet` is a `BusGrant.WiredOr` with drivers `(CpuId, ResetId)`, mask `0x0001`, **not** `_exclusive`: two asserted pullers is normal operation on this wire and is not reported (`check-host-reset`'s puller row) |
| the hold | `ResetNetwork.HoldTicks` = 496 (124 clocks); `Machine.Reset()` asserts at the machine's own instant, runs the machine through the hold and releases at its last tick. The release is **not** a queued record — its value is a lane OR at its own instant, which is why the brief's "enqueue the release" was dropped — and no host millisecond enters the span |
| the CPU's entry | `_resetPending`, latched by `Release()` (`M68000.LatchResetPin`), sampled at `Run()`'s loop head as `_resetPending && !Pads.RESET`: one bool a boundary, the level read only while a reset is pending. `ResetSequenceAsync` runs there; `WaitForStop` waits on `Wires.Reset`, so a STOPped part is re-entered too |
| the vectors | `Machine.LoadRom` mirrors the image's first two longwords into `$000000`/`$000004` (the oracle's *Mirror ROM boot vectors*, register M9) — the warm reset reads them out of the low RAM, because the pin does not re-arm the overlay |
| the shell | `MachineHost.Reset()` (warm; refused while paused) and the seam answering `{"reset":"warm"}`; `MachineHost._gate` serialises every engine advance against the frame pump — `run-ticks`, `step-instruction` and `reset` all take it, and a future verb that steps the machine must too |
| the rows | `check-reset` **25** `ok` — its writer row split into "a `RESET` instruction's edges carry `CpuId`" and "a host reset's carry the network's id, and the two never mix" (24 on the merged base: #213's FDC rows and #214's IKBD rows are already in it) — and `check-host-reset` **21** `ok`, both in `scripts/validate.sh`'s reset section |

The plain boot is unmoved by all of it: `boot --frames 1400` reads
`a61f107a342501b3a9e7ade41c652b885a95df404346180256a65d768dfa97cc` /
`17fb76c076c8186447e5287390a73a32f32c63bf4410e81dc3bcf82963389531`, desktop 786, `pops_per_frame` 37 646.5.
EmuTOS executes `RESET` at instant 1416 of the boot, so that pair is a reading *through* the new resolver —
the strongest witness the ticket has.

## §2 — the residue, which is not this ticket's

- **M3's receivers** — the ACIA and the blitter's `XRESET` as `/RESET` receivers, each with its own line
  (`design/emulator-limitations.md` M3, re-cut by #213/#214); the blitter's `XRESET` crop. Unchanged here.
- **`#238`** — the IKBD's reset window is one character here and 502 000 cycles in the reference.
- **V2** — the debugger's reset and cycle stepping; the page's button styling; the cold path, which is
  `PowerOn` and already works.
- **M9's "which part"** — the model presents the vectors from the low RAM (the oracle's answer); a board
  reading still settles which part drives the decode. Nothing in the model depends on it.

## §3 — the next ticket

#232 and #213 are closed; the open tracker's next is **#233** (`V1: sound`), then **#234** (`V1: disks`), with
**#235** (M1 — the owner's look) the row only he can grade and **#238** the IKBD's window. Two things this
landing changed that the next session reads against: the engine is serialised behind `MachineHost._gate`, and
`reset` is warm now, so a guest's state survives it — which is what the hardware does, and what any
"after a reset" row must be written against. **The owner picks.**
