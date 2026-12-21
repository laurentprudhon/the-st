# External referees for the 68000 core

Use when a question about the core is one the corpora cannot settle: exception frames, flags on
undefined cases, an address register after a fault. Both corpora are emulator output, so they agree
with each other by lineage — a referee corrected against real hardware is the only third opinion
available offline.

## The tiers, and the one thing a corpus can never do

- **T1** captured from silicon (the exhaustive packed-decimal table).
- **T2** an emulator corrected *on* hardware — WinUAE's CPU tester: its author ran each test on a 7 MHz
  Amiga until the hardware agreed, so its expectations are silicon-derived even though software emits them.
- **T3** emulator only: MAME's microcoded core and CLK — i.e. both corpora the tree gates on.

A green corpus proves agreement with an emulator. When T1 or T2 disagrees with the corpus, **the corpus
is the finding**: the core follows the referee, and the corpus goes red by design — see "Re-cutting the
corpus gate" below. Do not soften a corpus row to keep it green; re-cut it by rule and count the class.

## Building the referee (18 s from an empty directory, no vendored code)

`scripts/build-winuae-referee.py` in the repo does the whole thing; read it before rebuilding by hand.
The steps it encodes, in order:

1. fetch WinUAE at the pinned commit (the pin the repo's provenance file already carries);
2. fetch the driver and the two Unix shims of the project that published the referee table;
3. patch a copy of `od-unix/machdep/m68k.h` so its inline `cctrue()` becomes `extern` (the tester brings
   its own definition);
4. build `gencpu` with its `CPU_TESTER` switch flipped to 1 and **run it** — it emits `cpuemu_9x_test.cpp`
   and `cpustbl_test.cpp`; that generated core is the 68000 in cycle-exact prefetch mode with address
   and bus errors;
5. compile ~20 units with `-DCPUEMU_9x -DCPU_TESTER`, link with `-lz`.

Sources and build go to a git-ignored `tools/referee/`; never commit a third-party tree.

## Driving it

The driver answers one case per line. Input `C <id> d0..d7 a0..a6 usp ssp sr pc <count> <addr>:<byte>...`,
output `R <id> exc= pc= sr= r= usp= ssp= cyc= excyc= frame= frame1= a= w= flags=`. Three facts that cost
a session if missed:

- **Every number on a case line is hexadecimal, including the pair count.** A decimal `14` is read as
  0x14 and the driver fails with `bad ram pair` — which reads like a protocol problem and is arithmetic.
- **Memory pairs are one BYTE per pair** (`1000:4e 1001:71`). The driver stores `(uae_u8)`, so a word
  pair (`1000:4e71`) silently writes one byte and the instruction it executes is not the one you meant.
- **`pc` is the instruction's own address.** The corpus's `pc` is MAME's `m_au` (the prefetch pointer,
  which runs ahead); subtract the corpus's own shift for it before building the case.

Feed a whole corpus file as one batch and read the `R` lines in order — 2 500 records answer in well
under a second, the whole 317 500 in about thirteen.

## Normalising the comparison — the part that decides whether the numbers are real

A first-pass comparator produces thousands of false disagreements. These four scopes are what turn it
into a measurement; with them the residual collapses to one clean class, and that collapse is the proof
the comparator is right:

- **`pc` is not comparable on a non-exception record.** The corpus's is `m_au`, the referee's is the
  instruction's next address; compare it and 100 % of records disagree.
- **An exception record's `final.ram` is a diff, not the memory.** Reconstruct memory from the record's
  initial image plus every write its own transactions list; a frame byte that happened to be unchanged
  in memory otherwise reads as zero and the whole class looks broken.
- **`-skipexeccr` is the tester's own rule and applies to the frame too.** The Amiga-side tester does not
  compare the CCR when the instruction raised a bus error, an address error, a divide by zero or a CHK
  trap — and byte 1 of the stacked frame *is* the CCR. Comparing it invents ~1 300 disagreements that
  the referee itself declines to judge.
- **The group-0 frame's last two words are the tester's scratch**, not the part's: the faulting address
  and the instruction register. Compare the first three words of a 14-byte frame; compare all of a
  6-byte one.

Sanity anchor: the cited referee run over MAME's corpus reads ~98 % agreement with a few thousand not
judged (RESET, STOP, an access in the top 1 KB). Landing in that band means the normalisation is right;
landing far below it means one of the four scopes is still wrong, not that the core is broken.

## Re-cutting the corpus gate around a T2 verdict

When the ruling is "follow the hardware", the corpus stops being the authority for one class and the
gate has to say so without going silently green:

- **Derive the correction from the record, never from a list of names**: the aborted access marker, the
  register the corpus moved, and the operand's width are all in the record. Print the count of records
  graded against the hardware beside the verdict, so the pass line states what it skipped.
- **A rule-derived correction exposes the sites you have not fixed** instead of hiding them. Expect the
  first run after a core fix to fail, and read the failing families as the next site list — a correction
  that passes on the first try after one fix is probably comparing the core to itself.
- **`Decode.Size` is the raw encoding field**, not the operand width: it reads 3 on every shift and 2 on
  `CHK`. Use the family-aware `Decode.OperandSize`.
- **A fault-only change does not move the boot pair.** The ROM takes no faulting access, so the folds
  stay byte-identical and no re-bless is owed — say that explicitly, because an unmoved pair otherwise
  reads as "the change did nothing".
- **The corpus is not a `validate.sh` row**, so the gate script will not tell you the class broke; the
  corpus figure will. Carry both numbers (passed, graded-against-hardware) and the residual by family in
  the repo's findings/CONFORMANCE record, or the next session inherits a silent regression.

## What a referee does not judge

It never executes the exception: it records the exception number and builds the frame separately, so a
comparison is the state *at the raise* plus the frame, never the post-entry state. It does not model bus
order or the prefetch queue's contents. Clock totals are its own ±2 convention. Anything it declines to
judge is not evidence — say "the referee is silent here" rather than choosing the corpus by default.
