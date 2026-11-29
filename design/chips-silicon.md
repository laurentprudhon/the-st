# The chips as their silicon — readable state and order, and the witness that proves it

The companion to [`cpu-silicon.md`](cpu-silicon.md), one layer down: that document is how the 68000 core
was re-expressed from its patents and its manual, and this one is how the System Control Unit and Timers and
events are re-expressed from a recovered gate-level design and a datasheet. It was opened by the witness
ticket ([#132](https://github.com/laurentprudhon/the-st/issues/132), 2026-11-29) and each campaign's
closure adds its own section; the map that charts both campaigns is
[#131](https://github.com/laurentprudhon/the-st/issues/131).

Nothing here is a plan. The rule below is the one a reviewer applies, the witness is the instrument that
runs beside every block, and the last section is what neither of them can do.

## 1. The readability rule

The owner's words for the chips — *"match the internal registers exactly, do things in the same order
exactly, and keep functions with 'what it does' names — do not reproduce the logic gate by gate"* — are
ADR 0015 §9–§10 applied to a part that has no microcode. Three layers, and only the first two are code:

| in the silicon | in the C# | example |
|---|---|---|
| **state** — registers, latches, counters | named fields with the design's names; one accessor per section where a register is wider than its access | `_vcount`, `_soundAddress`, `ReadVideoBase()` |
| **control** — the equations, decodes and tables | one function per decode, named for what it does, its branches in the equation's or the table's own order, the sheet and net in a comment | `SourceFor(...)`, `AtSoundBoundary` |
| **atoms** — gates, muxes, latches, sense amps | **nothing.** They live inside the function as a comment, never as types | `// sheet 25: ten 4:1 muxes, one select per MAD line` |

**The test a reviewer applies: a function must be readable without the netlist, and its comment must say
which sheet, equation or datasheet sentence it implements.** A `Mux41` class, a `SenseAmplifier`, a
`TimePhase` enum with eight members used as a bit pattern, or a ten-element array of address sources all
fail it — they are the interpreter returning, which §10 refuses for the 68000's control stores and this
map refuses here. The shape is what a green trace cannot buy: a block that lands as a graph of gates is
reverted even when every assertion passes.

## 2. The witness

`harness Debug check-scu-trace` and `harness Debug check-mfp-trace` are one instrument per chip, built from
four kinds of fact — the four a refactor can move, and the four the machine's own record stream cannot
report:

1. **the instant it wakes, and why** — `date` (an instant the chip computed for itself), `wire:<net>#<seq>`
   (a record on a wire it subscribed to), or `write:<net>` (its own awaited write);
2. **the records it appended during that wake** — inline for the first six, folded always, anchors
   included, because ADR 0008 §6's internal logs are part of what the chip publishes;
3. **its published counters** — the sampled fields, never a register access (a bus access *is* a wake, and
   the MFP's counter read is a latch taken at the last `DS` edge);
4. **`nextDeadline`** — the date the chip holds after it re-armed, which no record carries and which is the
   value a "fewer wakes, identical trace" refactor moves first.

The reason is the engine's fact, not the trace's inference. `WaitFor(deadline, params Channel[])` arms on a
date and on several wires and the resume knows only that it fired, so the engine records the reason at
dispatch (`Chip.LastWake`, written from a partial method) and a Debug-only sink hands it out once per
resume with the chip's own sample. In Release neither the field write nor the sink exists — ADR 0008 §6's
rule, and the reason the witness costs nothing G8 measures.

**Two legs, split by the owner's ruling (2026-11-29).**

- **The scripted leg is the traced one.** Three frames of a harness workload that drives the machine the
  way the synthetic trace does — a `Chip` in the tests, issuing the bus's own four assertion records and its
  release, so nothing here is machine knowledge. It sweeps the decode at known instants (bank sizes, video
  base, sync mode, the scan doubler, medium and mono resolutions and back), writes and reads the whole MFP
  register file through `MFPCS`, programs the modes the boot never uses (Timer A, Timer B's interval mode,
  Timer C at four prescalers down to 52 ticks, the USART's registers, the unmasked interrupt path), pokes
  `SINT` as a source, and probes the Blitter's empty range for its `BERR`. Every instant is a function of
  ticks, so every line is; 3 frames ≈ 15 080 SCU lines and 4 876 MFP lines, and the file is gzipped.
- **The boot is the hash-chain leg.** 38 002 SCU wakes a frame is not a committable file, so the boot folds
  every wake and every grid sample into one sha256, and keeps the line count, the first and last lines, and
  a **ladder** of rungs — `frames`, `frames/2`, `frames/4`, … — so a divergence is bisected by halving the
  frame count and comparing each rung against the golden's own. 100 frames is 3 515 510 SCU wakes and
  41 214 MFP wakes. There is deliberately **no traced window of the boot**: the desktop arrives at frame
  574, so a window is either the wrong frames or a second golden to re-bless every time behaviour
  legitimately moves.

**At a fixed grid — every 5 000 ticks, 128 samples a frame, so every frame boundary is one — both legs
also sample the chip's whole register file.** The System Control Unit's is 8 KB and is folded (its 8 KB of
hex a sample is not a trace); the MFP's is 64 bytes and is printed whole, read through the chip's own read
path (`ReadRegister`, which appends nothing) rather than through the bus.

**Where the goldens are, and the one way they change.** `tests/golden/`: `<chip>-scripted.trace.gz` with a
`.txt` beside it carrying the content's sha256, its line count and the gzip's size, and
`boot-<chip>-wakes.txt` with the image's sha256, the frame count, the wake count and the ladder. A golden
changes only through `--re-bless`, and the re-bless prints its summary — lines moved, the fields that moved,
the first divergent instant — which the ticket's record quotes. A generator that can rewrite its own
expected values silently turns the campaign's only witness into a rubber stamp. The sha256 is over the
trace's text, never over the gzip: a deflate stream is an implementation's business and a compiler upgrade
must not re-bless.

**Both checks must be seen red before a campaign leans on them.** The ticket's proof: one constant offset
by one tick (`DeAssertOffset` 56 → 57), and both chips' traces and both chains went red — the SCU's first
divergence at line 111, `dl: 79928 → 79929`, then line 112's `instant: 79928 → 79929` with its `DE` group
one tick late and its record fold moved; the MFP's at `instant 79928 → 79929`; the SCU's boot chain from
3 515 510 wakes to 3 664 668, and the bisect reaching frame 1. Then reverted, the boot's `run.digest` and
`run.stream` byte-identical across the whole instrument's landing (`4bb4c771…` and `ee613799…`, a 300-frame
Debug boot either side).

## 3. What the trace cannot see

**The trace observes the model's own decisions, so it proves a refactor moved nothing — never that the
model is right.** Every line is computed from the fields the model holds and the instants the model chose:
a chip whose phase generator is wrong in one place and consistently wrong everywhere produces a perfectly
reproducible trace, and a green one is still not fidelity. That distinction is `design/validation.md` §7's
standing limit and it is the sentence a session must not lose: **the trace is the witness of invariance, the
study is the witness of behaviour, and neither substitutes for the other.**

Four narrower blind spots, each structural rather than accidental:

- **It sees the chip it names, at the wakes it has.** A fact that a chip never decides — the RAM's refresh
  row (`Ram.Refresh(int row)` is a no-op: the row is charged and nothing observable happens), a register no
  code path reads, the sound chip's silence — has no wake to be sampled at. The grid is the only answer, and
  a grid is a sampler: a value that changes and changes back between two samples is invisible.
- **It sees records as records.** The trace reports the wire, the mask, the value and the instant, and folds
  their contents; it does not know which byte lanes a record was supposed to drive, so a model that drives
  the right value on the wrong lane in a record whose mask hides it is a divergence the digest sees and the
  trace's prose does not explain.
- **The reason names the wake, not the cause.** A chip woken by `wire:MFPS` has a record at that instant; why
  software wrote it, and whether the register it wrote is the one the part decodes, is the study's question.
  Two wires sharing an instant are not ambiguous here only because the engine records the one that fired —
  but a *stale* arm that fires late names the wire that woke it, not the one that should have.
- **The boot's chain is one number.** It says a divergence happened within a frame and (through the ladder)
  which frame; it does not say which field, because a sha256 cannot be undone. The scripted leg is where the
  fields get named, which is why it carries the register sweep and the boot carries the count.

**And the schema is a model, not a measurement of completeness.** Four kinds of fact is what this ticket
could name — instant, reason, counters, appended records, deadline at the grid. A later session may find a
fifth (the chip's own *pending* obligations at a wake, the byte lanes of a record, a second chip's reaction
inside the same instant) and will then extend the line and re-bless with the summary quoted. Nothing in this
document says the list is closed; saying so would be the same mistake as quoting a green trace as fidelity.
