# Building and driving a T2 CPU referee

Use when a core question cannot be settled inside this repo — the model, the gate corpus and the second
corpus all descend from the same emulator lineage, so a disagreement between them is a disagreement about
conventions and nothing in the tree can arbitrate it. The referee is a core its author corrected **on real
hardware**, run here as a one-instruction oracle.

## The tier rule, in one line each

| tier | what it is | where it lives |
|---|---|---|
| **T1** | expectations captured from silicon | an exhaustive table a hardware-validated ROM embeds (the packed-decimal table) |
| **T2** | an emulator corrected **on** silicon | WinUAE's CPU tester — every 68000 test confirmed on a 7 MHz Amiga |
| **T3** | emulator only | the gate corpus and the second corpus; our own core |

A T3 source can raise a question; it cannot settle one. Say which tier answered every row that goes into a
record, and never let a T2 number be quoted as if it were a scope the referee's author confirmed — see
"what it cannot judge" below.

## The build

WinUAE's tree is GPL-2.0+ and the driver is MIT; both are **fetched at their pins, built, and left
untracked** (`tools/referee/`, git-ignored) — nothing is vendored into this repo. A script that does the
whole thing from an empty directory runs in well under a minute on this host; two sessions is the wrong
estimate for it, and the risky half is a script rather than a research question.

The steps are the tester's own readme, on Linux:

1. **`od-unix/machdep/m68k.h` defines `cctrue()` inline**; the tester brings its own. Make it `extern` in a
   copy of the header and put that copy first on the include path — do not edit the fetched tree.
2. **`gencpu.cpp`'s tester switch is a literal `#define CPU_TESTER 0`** — copy the file, turn it to `1`,
   build it against `readcpu.cpp` + the tree's committed `cpudefs.cpp` (no `build68k` run needed; the
   generated file is in the tree), **then run it**: it emits `cpuemu_9x_test.cpp` and `cpustbl_test.cpp`
   into the output directory. The 68000 is `cpuemu_90_test.cpp`; the others are 68010–68060.
3. **Compile the generator's units** with `-DCPUEMU_90 … -DCPUEMU_95 -DCPU_TESTER` — `cpustbl_test.cpp`,
   the six `cpuemu_*_test.cpp`, `cpudefs.cpp`, `cputest_support.cpp`, `newcpu_common.cpp`, `readcpu.cpp`,
   `disasm.cpp`, `fpp.cpp`, `fpp_softfloat.cpp`, the three `softfloat/` units, `ini.cpp`, plus the driver —
   and link against `-lz`.

Useful flags: `-w -fpermissive -std=gnu++17 -DUAE_TARGET_UNIX=1 -DUAE_NOGUI=1`. Expect duplicates and
message-size warnings from the generated core; they are not errors.

## The protocol, and the three facts that decide what is comparable

The driver reads one case per line and prints what the generator would have recorded:

```
C <id> <d0..d7> <a0..a6> <usp> <ssp> <sr> <pc> <n> <addr>:<byte> …   ← every number hexadecimal
R <id> exc=<n> pc= sr= r=<16 regs> usp= ssp= cyc= excyc= trace= frame= frame1= extra= a=… w=… flags=…
```

- **Memory is one byte per pair.** `1000:4e71` writes `0x71` at `0x1000` and nothing at `0x1001`; the
  opcode then reads as `0x7100`. Write `1000:4e 1001:71`. The pairs are stored as `uae_u8`.
- **The pair count is hexadecimal**, like every other number on that line — `14` means twenty pairs, and
  the parse then runs off the end of the line and reports a bad pair.
- **`pc` is a convention, not a fact.** The gate corpus's `pc` is MAME's `m_au` (the prefetch pointer,
  which runs ahead of the instruction); the referee prints the instruction's next address. Comparing them
  produces 2 500 "disagreements" per file on any instruction set. Compare registers, SR, USP/SSP and the
  writes on cases that raise nothing, and compare the **frame** on cases that raise.

## The entry normalization — the only hard part

The referee never executes an exception. When the instruction raises one it records the number and builds
the frame separately, so its view is the state **at the raise** plus the frame; a corpus case's final state
is **after entry** (PC at the vector, `SR` in supervisor mode, `SSP` lowered, the frame already stacked).
Normalize before comparing: recover the frame from the corpus's own stack writes and the `SSP` before it,
and compare field by field against `frame=`. The referee also reports the exception's own cost separately
(`excyc=`), which the hardware run adds after the instruction's clocks — a clock row that ignores `excyc`
reads short by a fixed 28–58 clocks depending on the vector.

## What it cannot judge

Keep this list beside every number the referee produces: the order of bus cycles and the prefetch queue's
contents (the core reads the queue from memory), clock differences of ≤2, halting (every test that would
halt or reset is skipped), write bus errors (presets exist but were not in the author's last
re-verification), and any corner the generator's random operands did not reach — a checked *rule* is T2, a
particular operand combination is only as covered as the generator went.

## Calibrate the comparator against the published run before trusting it

The project that published the referee's numbers also published its calibration (a judged-case count and an
agreement count per corpus). Reproduce those two figures with your own comparator *first*; a comparator
that reads 100 % on a corpus the published run scores at 97.9 % is not reading the same cases, and a
comparator that reads 0 % has a field mapping wrong. Only then do the per-family verdicts mean anything.
