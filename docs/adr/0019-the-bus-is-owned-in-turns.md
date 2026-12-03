# The bus is owned in turns: three masters, one chain, and the CPU's own unit

The machine's bus has three masters — the CPU, the disk's burst (whose cycles the System Control Unit
performs) and the blitter — and one grant chain: the CPU grants, the Blitter **relays** the grant on to
the System Control Unit, and the acknowledge comes back through the relay. `BR` and `BGACK` are wired-OR
and therefore carry two drivers each; `BG` is point-to-point, in two segments. There is no priority table:
the CPU is the lowest master by the manual's own sentence, and the disk wins over the blitter by
politeness, not by rank. The window a master holds the bus for is that master's **own counter** of `AS`
edges, not a scheduler concept. And the CPU's half of the protocol is a five-state unit in the core, in
the block the die's floorplan calls **BUS CONTROL**.

**Status**: accepted (2026-12-03), on the owner's answers during ticket
[#30](https://github.com/laurentprudhon/the-st/issues/30)'s grilling session. The rulings, verbatim:
*"we want to implement the bus arbitration protocol exactly as it is described in the latest silicon
implementation research"*, *"use the latest research about the 68000 silicon implementation to design an
implementation in the 68000 core as close as possible from the silicon"*, and — for the window —
*"1"* on the ruling that it is the chip's own `AS`-edge counter. Shape:
[`design/blitter.md`](../../design/blitter.md); corrections owed by the same session:
`design/virtual-chips.md` §8, `design/crossings.md` §5, `design/subsystems-spec.md` §3,
`design/emulator-limitations.md` B5/B11.

## Context

A blit is a burst that asks for the bus, so it forced the model to say what asking for the bus *is*.
Four things the machine already had made that answer cheap to state and impossible to fake:

- The disk's burst was performed *behind* a silent `BR`: `SystemControlUnit.Pads.BR => false`, and the
  six grant records of a transfer existed "in the catalogue and not in the machine".
- The core's pins were literals: `M68000.Pins.BR/BG/BGACK => false`, with the campaign's note that
  arbitration was out of scope.
- The board's chain is documented three ways over (`research/blitter-implementation.md` §3.4): `BGI` 28 in,
  `BGO` 37 out, `BGACK` 29 out, `BGKI` 40 in on U101, with `XCPUBG` and `XBLTBG` the two segments — the
  Blitter is a **station**, not a requester that bypasses the memory controller.
- The manual's arbitration chapter (`M68000 User's Manual` §5.2–5.3, Figure 5-18) specifies the CPU's
  side as a five-state finite-state machine with synchronised inputs, not as a fixed delay.

## Decision

### 1. Ownership is transferred, never shared

At any instant exactly one master owns the bus. A transfer is an exchange with three instants — request,
grant, acknowledge — and a release. Three masters exist: the CPU, the disk's burst, and the blitter.
Nothing else takes the bus: the video and sound fetches are the memory controller's own timetable and
never request it (`research/bus-arbitration.md` §"three access paths").

### 2. The chain, and the resolver's second driver

| net | drivers | shape |
|---|---|---|
| `BR` | the System Control Unit (on `RDY`'s behalf) and the Blitter (`U101.30`) | **wired-OR** — the request is a level, and two drivers assert one value |
| `BG` | the CPU (`XCPUBG` → `U101.BGI` 28 → `U101.BGO` 37 → `U400`) | point-to-point, relayed: the Blitter passes the grant on |
| `BGACK` | the Blitter (`U101.29`) and the System Control Unit (`U400.26`) | **wired-OR** — held for the whole burst |

So the grant is two segments and the acknowledge is one wire with two possible drivers, which is what
`#23`'s open-collector question was about: the answer is *wired-OR by construction*, and the model has to
carry two drivers on `BR` and `BGACK` because the board does. Two masters acknowledging at once is a
**reported conflict**, not an arbitration (ADR 0007's rule for a resolver with two asserted writers).

The relay is not decoration: a disk burst's grant **passes through U101**, which is the trace `#103`'s
test 7 would confirm off a board, and it is why the model must model the relay rather than route the
disk around the blitter.

### 3. No priority rank — the manual's sentence and politeness

The manual: *"the processor … is at a lower bus priority level than the external devices"* (§5.2.1). So
the CPU always yields, at the end of its current cycle, and there is no ordering to invent there.

Between the two external masters the published rule is politeness, not a rank: *"if a disk transfer is in
progress, the DMA has priority over the blitter"*, which Cwik's RTL implements as `canRequest` waiting
while `BR` is already asserted and no `BGACK` is outstanding. The model carries that rule as a condition
on the blitter's request, and carries **no priority table** — a table would be a second truth about the
same wire.

### 4. The CPU's half is the core's, in the die's own block

The arbitration unit lives in `M68000`, in the block the floorplan names **BUS CONTROL** (*"DTACK · BERR
· arbitration"*), and it is the manual's Figure 5-18 machine:

- inputs `R` (synchronised `BR`) and `A` (synchronised `BGACK`), outputs `G` (`BG`) and `T` (the internal
  three-state control), five states;
- an asynchronous input is sampled on the falling edge of the clock and valid internally after the next
  falling edge (one clock, maximum); a state change happens on the next rising edge after that;
- **no state change while the bus is in S0 or S1**;
- `G` is asserted "as soon as possible" — and delayed when the processor has decided on the next bus cycle
  but has not yet asserted `AS`;
- `T` places `A`/`D`/control in high impedance **when `AS` is negated**;
- `G` is negated only after `A` (the acknowledge) is negated; the request is negated after the acknowledge
  is asserted.

**Amendment to ADR 0015 §1.1.** That ADR kept arbitration out of the core's scope and its freeze test
asserts the *member list*, not the members' values (`SurfaceCommand.cs:306` asserts each `Pins` member is
a `bool` property). So `Pins.BR`, `Pins.BG` and `Pins.BGACK` keep their names and types and start
returning real levels: **the surface does not move, the campaign's sentence does.** What remains out of
scope is a *priority encoder* — there is none on this board.

### 5. The unit of suspension is the bus cycle

An access is one bus cycle: 16 ticks, 500 ns, one internal slot and one external slot. A master computes
**at most one bus cycle in one resume**. This is not an optimisation budget: it is what keeps any other
chip's scheduled event from landing inside a region a master is computing, and it is why a blit is a loop
of reads rather than a computed block (the disk's present `PerformDiskBurst` is the exception this ADR
retires).

### 6. The window is the master's own counter

The 64-access window is **the master's**, counted by a 7-bit counter of `AS` falling edges that starts when
`BUSY` is set and times out at 64 (`tmoCntr[6]`); on timeout the master releases `BGACK` and re-requests.
Two consequences follow without a special case:

- a CPU access inside the 4-clock start latency is counted as one of the blitter's own, which is the
  published mechanism behind the 63-of-64 measurement (B1);
- `HOG` gates the **timeout only**: it stops the CPU's share being returned, and changes nothing about the
  disk's precedence — *"in either case the BLiTTER will yield to other DMA devices"*.

The counter is on the chip's surface and shows in the instruments; its subscription to the bus's access
records opens at the `BUSY` write and closes at the last access.

### 7. The latencies are computed, never scheduled

Four clocks to acquire, four before the request, four per access, four to release: each is an interval
between two ownership-change instants, computed from state (ADR 0008 §5). The blitter declares no
`nextDeadline`; cooperative mode is a count, not a deadline.

## What this rules out

- A priority table, a ranking, or a "share" policy anywhere in the model.
- A protocol on the CPU's frozen surface: no member is added, and the arbitration unit is internal state.
- Any master computing more than one bus cycle in a resume.
- A lockout on the blitter's register writes, and any "window" as a scheduler deadline.
- The disk's burst performed behind a silent `BR` — after this ADR a burst is a real transfer, and its six
  records are the machine's.

## Consequences

- `SystemControlUnit.Pads.BR` stops being a literal and the address mux's owner select becomes live
  (`SourceAt`'s only caller today is `check-address-path`).
- The disk's `BurstTicks = 32` ticks is **1 µs** on this timebase, while its comment and `check-disk` call
  it 4 µs at 125 ns (4 µs is 128 ticks). It was unobservable behind the silent wire; it must be settled
  with the migration, and `check-disk`'s row stops asserting the constant against itself.
- The class-1 ceiling becomes **workload-dependent**: a running blit is not idle traffic, and a full-screen
  masked copy is 48 000 accesses.
- The core gains a state machine that is **inert without a requester**: `check-corpus` must stay
  317 500/317 500 and the boot pair green, which is the witness that it charges nothing when nobody asks.

## Falsifiers

| claim | what would falsify it |
|---|---|
| the chain's order (CPU → U101 → U400) | `#103` test 7: a disk transfer with the blitter idle passes its grant *through* U101 |
| the 4-clock start latency and the CPU's partial instruction | `#103` test 2: part of the next instruction runs before the grant |
| the window's start point (the `BUSY` write) | `#103` test 1/8: a CPU access inside the latency must come out 63 data accesses on the blitter's side |
| the unit is inert without a requester | `check-corpus` 317 500/317 500 and the boot pair, unchanged |
| the disk's migration preserves instants | `check-disk` 52, `check-drive` 89, `check-cadence` 32, and the boot pair |
