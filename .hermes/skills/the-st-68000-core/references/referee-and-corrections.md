# The T2 referee, and what a correction may look like

The referee decides **state**. It cannot decide an instruction's clock total. Everything below was measured
on this host while closing `#72`'s exception-frame families.

## The instrument

- Built, never vendored: `scripts/build-winuae-referee.py` fetches WinUAE and the tester driver at pinned
  shas (~18 s) into a git-ignored `tools/referee/`; the binary is `tools/referee/build/winuae_referee`.
- Protocol, one case per line: `C <index> d0..d7 a0..a7 usp ssp sr pc <count-hex> addr:byte…` — memory is
  **byte pairs**, the count is **hexadecimal**. Answer: `R <index> exc= pc= sr= r= usp= ssp= cyc= excyc=
  trace= frame=`.
- `r=` is `d0–d7, a0–a6, a7`: `a0` is index 8 and `a4` is index 12. Indexing by the register's own number
  silently reads another register and manufactures a disagreement.
- `cyc` is the clocks **up to the exception**, not the instruction's total — a clean `CHK` reports `cyc=4`
  against a 38-clock instruction, a faulting `MOVE.w D6,-(A3)` `cyc=16` against 62. `excyc` is WinUAE's own
  model of the exception's cost (`getexceptioncycles`/`check_cycles` in the tester's Amiga side, which the
  generator-only build does not carry). So `cyc + excyc` is not a clock count, and a clock row can never be
  ruled on this instrument — see `design/emulator-limitations.md` C7 before anyone tries.

## What a correction may be

A correction is admissible only when it is **derived from the record** and **counted** beside the verdict:

- derived: the predicate names a shape the record already carries, never a list of record names and never a
  table of families. The working predicate for the `An` class is "an exception was taken (the supervisor
  stack pointer moved) **and** a register moved exactly two onto the odd address that faulted".
- counted: `cpu-tests` prints `T2 corrections N` and `T2 frames N` beside the pass/fail line, so a
  correction can never quietly absorb a new class.
- the first loose version of that predicate ("a write happened") let in a clean instruction — `MOVE.b (An)+,
  (An)+` at an odd address is *served*, not faulted (referee: `exc=0`, register stepped by two). A predicate
  is a claim about the machine and needs the referee behind it.

## The frame's stacked counter (group-0), measured per family

| family | MAME's trace | the part | where |
|---|---|---|---|
| `JSR (d16,An)/(d8,An,Xn)/(d16,PC)/(d8,PC,Xn)`, odd target | `instruction + 4` | **`instruction + 2`** | `FrameSavesOnFetch(_at + 2)` at the target's read |
| `DBcc` to an odd target | `instruction + 4` | **`target + 2`** | declared beside `target` in `DecrementAndBranchAsync` |
| `MOVEM (d8,An,Xn)/(d8,PC,Xn)` at an odd address | `+ 8` | **`instruction + 4`** | **not landed** — see the trap below |

- The corpus grades **every byte of the final memory map**, so it sees the frame's words: changing one
  declaration reddened 847 `JSR` records at `ram … (corpus …)`. A frame change and its correction belong in
  the same commit.
- `FrameSavesOnFetch` is **not universal**. On `MOVEM`'s transfer fault it has no effect at all — three
  placements in `case 6` of `MovemLoadAsync` gave byte-identical results. Do not tune the expression; find
  which route takes the fault (`_frameFetchPcDeclared`'s default in `M68000.cs` versus `returnPc` in
  `M68000.Exception.cs`).

## Two decode facts that cost hours

- `Decode.Size` is the raw size field: 3 on every shift, 2 on `CHK`. `Decode.OperandSize` is the
  family-aware one. Gating a correction on `Size` silently rewrites the wrong classes.
- A faulting `(An)+` leaves `An` where it stood — word forms *and* a long whose **first** word faults (the
  referee answers the register's start value, not `+2`). Shapes that commit after their access register no
  pending increment; `SettlePostIncrement` restoring on any fault cannot reach them, so it does not
  double-undo.

## The witness that says you didn't break the rest

`boot --frames 1400` unmoved — `digest 5d3389ce…`, `stream 05ff0dc3…`, `frames_to_desktop 786`,
`instructions 7 332 834`, `bus_cycles 17 815 297` — after every fault-only slice of this campaign. EmuTOS
never takes a faulting `(An)+` access, so a moved pair means the change was not fault-only.
