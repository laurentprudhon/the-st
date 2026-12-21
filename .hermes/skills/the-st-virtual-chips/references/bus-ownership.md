# Bus ownership in `the-st` — the ruled design

Use when a chip needs the bus: the blitter, a second DMA, or anything that must be a bus
master, and when the CPU's arbitration comes up.

## The fidelity standard

> we want to implement the bus arbitration protocol exactly as it is described in the latest
> silicon implementation research

> use the latest research about the 68000 silicon implementation to design an implementation in
> the 68000 core as close as possible from the silicon

So: the *latest* research decides the shape; **when the research is silent, say so explicitly**
and fall back to the vendor manual — never invent a plausible mechanism. `the-st`'s own documents
(`design/*.md`, the studies) are the record; a stale sentence in them gets a dated correction, not
a silent override.

## The chain (read off the board, owner-confirmed 2026-11-28)

CPU → **U101** (`BGI` 28 in, `BGO` 37 out) → **U400** (grant in, `BGACK` 29 back); the blitter's
`BR` is pad **30**, wired-OR with the GSTMCU's; `BGACK` wired-OR; the blitter yields to a busy `BR`
(Cwik's `canRequest`; "the DMA has priority over the blitter" is politeness, not a rank).
The disk's `RDY` → U400 → `BR`, and **the grant passes through U101** — so a disk burst is a real
transfer, not the computed burst behind a silent `BR` that `PerformDiskBurst` does today
(`SCU.Pads.BR => false`). `#103` test 7 is the board trace that confirms the relay.

## The CPU's half — the manual's Figure 5-18 machine, in the core

The arbitration unit lives in `M68000`, in the die's **BUS CONTROL** block (the floorplan names it
"DTACK · BERR · arbitration"), **not** in the System Control Unit. Its specification is the manual's
§5.2–5.3, Figure 5-18: inputs `R` (synchronised `BR`), `A` (synchronised `BGACK`); outputs `G`
(`BG`) and `T` (three-state); `BR` sampled on the falling edge and valid after the next falling
edge; state changes on the next rising edge; **no state change while the bus is in S0 or S1**; `T`
three-states address/data/control **when `AS` is negated**; `BG` "as soon as possible", delayed when
the CPU has decided on the next cycle but not yet asserted `AS`; `BG` negated only after `BGACK` is
negated. Priority is the manual's: "the processor … is at a lower bus priority level than the
external devices" (§5.2.1).

**Do not quote a state count from the plate: it has two diagrams and only the wrong one is numbered.**
Figure 5-18(a), the **3-wire** machine this board uses, is drawn as **seven unnumbered circles** — name
them by position (`top`, `centre`) and read each circle's `GT` pattern, because the bars over those
letters are the state's output, not decoration. Diagram (b) is the 2-wire variant and is the only one
printing `STATE 0`–`STATE 4`, so "the manual says five states" is a sentence about the machine whose
`BGACK` is permanently negated. Edge labels are `R`/`A`/`X` with overbars that **do not survive any text
extraction** (`RA`, `R̄A`, `RĀ`, `R̄Ā` all extract as `RA`): settle them mechanically as strokes — the
recipe, the width test and the two consistency checks a transcript must pass are in
`research-silicon-chip-implementation`'s `references/recovered-cad-drawings.md` §2b. **The table is
settled and in code**: ADR 0019 §4.1, transcribed into `M68000.Arbitration.cs` and graded by
`check-arbitration` — seventeen rows written as `(state, R, A) → (state, G, T)` — so any document still
saying "five-state" takes a dated correction rather than another reading.

**The labels are the trap, not the circles.** `R̄Ā` is both negated, `RĀ` is *R asserted and A
negated*, `R̄A` is *R negated and A asserted*, `RA` both, `X` don't-care. So "stay" appears twice in one
state facing opposite ways — `bottom` has `RĀ`, `upper-right` has `R̄A` — and reading the bars as
decoration swaps two rows that no path-level test would separate. Write the table into the check as its
own transcription, one row per label, and let it disagree with the implementation.

Sources: the manual is vendored at
`atari-st-hardware/docs/downloads/motorola_m68000_users_manual.pdf` (pypdf reads it; no pdftotext on
this host). `research/m68000-silicon-implementation.md` has **no arbitration section** — it gives the
block (`research/68000-silicon/schematics/00-floorplan.svg`) and the S0–S7 cycle
(`03-timing.svg`) and nothing else about `BR`/`BG`/`BGACK`.

The core's public surface does not move: `cpu-surface` asserts each `Pins` member is a `bool`
property (`SurfaceCommand.cs:306`), never its value — so real levels are allowed behind the freeze.
**As built** (`M68000.Arbitration.cs`, internal, ADR 0019 §4): `Arbitration.Br`/`.Bgack` are the two
inputs the wires will drive, `.Grant` is `BG`, `.OwnsBus` is the predicate a cycle's start asks, the
cycle touches the unit at three instants (`CycleBegins`/`StrobesAsserted`/`CycleEnds`), and
`OpenWindow`/`AssertStrobes`/`Sample`/`Decide` are the unguarded primitives for a per-clock drive. The
bench reaches them through `InternalsVisibleTo`, never through a new public member. `T` three-states the
address, data and control pads while `AS` is negated, so those pins read *undriven* between cycles
while a grant is out. The wires do not exist yet (`Wires` has no `BR`/`BG`/`BGACK`, `SCU.Pads.BR =>
false`), so the unit stays in `top`: falsifier — `cpu-tests --corpus mame` stays 317 500/317 500 on
both columns and the boot pair green.

## The answering instant, and why the model's bus cycle costs 4 or 6 clocks

The System Control Unit answers a CPU bus assertion at the **external-slot instant (phase 8, `SlotTicks`
mod `CycleTicks`) at or after one full bus cycle (`CycleTicks` = 16 ticks) past the assertion**
(`AckStrobe`). An assertion standing in the external slot is the zero-wait cycle — 4 clocks, the manual's
figure; one standing in the internal slot (phase 0) loses that slot and is answered in 6 clocks (study
§5.4's "a slot's worth of waiting costs 250 ns = two clocks"). Rounding the assertion up to the *window*
boundary and then adding the slot answers a phase-8 assertion 8 clocks later and puts 1.5–2× the manual's
clocks into every machine-side instruction: the boot still reaches the desktop, the single-step corpus is
still 100 %, and only the guest's per-field instruction rate and every event's landing instruction are
wrong (about 60 % of a reference emulator's work a field). When the machine runs slow per instruction
while the corpus is exact, check this formula first; `check-phases` recomputes the rule from the design's
words and `check-bus`'s S5 row accepts the 4-clock cycle (`halves == 8`).

**Do not answer the phase-0 case at phase 0 to make every access 4 clocks.** The data bus `MD` is shared
with the video fetch's four payload records, and `Md.ValueAt(answerInstant)` then read back the group's
word: a harness row saw an ignored-write register answer `$0000` and the boot ended in a TOS panic. (An
answer at phase 8 never collided across the whole suite.) The 6-clock internal-slot cycle is the designed
cost of keeping the answer phase clear; a formula change alone is not the way to remove it.

## The chip's rules (the blitter, and any future master)

- **Discrete `U101`**, not folded into U400. The later CA4003290 revision folds it in; `the-st`
  chooses the discrete board, and the design must *say* it chooses, or the question returns.
- **The window is the chip's own counter**: 7-bit, `AS` falling edges, opened by the `BUSY` write,
  timeout at 64. B1's 63 is then a consequence (a CPU access inside the 4-clock latency counts as
  the blitter's), not a special case.
- **One suspension per access** (4 clocks, 16 ticks — one internal slot + one external slot). Never
  a computed region longer than a bus cycle: it would straddle slots other chips own and delay
  their records. A full-screen blit is 16 000 words = 16 000/32 000/48 000 accesses = 8/16/24 ms in
  HOG (40/80/120 % of a 20 ms frame), doubled in non-HOG; at 87.7 ns a pop that is 1.4–4.2 ms of
  host time a blitting frame.
- **Registers**: one storage each — the counts *are* the counters, the addresses the adder's
  register (a read returns the remainder/current pointer); word-only, a byte access is dropped; no
  lockout, a mid-blit write lands; `BUSY` set at the end of the control write.
- **Operation model**: one function over the die's 16-entry `LOP` table + 4-entry `HOP` merge, with
  the sixteen rows written out as per-row comments; the word's access count (1/2/3) derived from
  the same table, never a declared list.
- **End masks are registers the guest writes** — the chip merges `(op & mask) | (dst & ~mask)` and
  forces a destination read when `mask ≠ $FFFF`. B5's one pixel is therefore a *caller's* formula:
  the test helper carries `k+1` bits as `ours`, falsified by `#103` test 4.
- HOG halts the CPU only; video and sound fetches never ask for the bus, and the disk still
  pre-empts a HOG blit at an access boundary ("in either case the BLiTTER will yield to other DMA
  devices").

## Pitfalls found in the record

- `research/blitter-implementation.md` §4.1 says `FXSR` "forces this read even when it is not
  needed". **Both working implementations gate it on the op reading the source** (Hatari
  `blitter.c:732` `need_src`; Steem SSE `blitter.cpp:249` `Op%5!=0 && (Hop>1 || Hop==1&&Smudge)`),
  and the manual says "a read will only be performed if it is required". Gate it, and correct the
  study with a dated note.
- `Disk.BurstTicks = 32` is **1 µs** on the 32 MHz timebase (31.25 ns a tick); the comment and
  `check-disk`'s row call it 4 µs at 125 ns, but 4 µs is **128** ticks — and that row asserts the
  constant against itself, so it cannot fail for the right reason. The unit error stays invisible
  because `PerformDiskBurst` computes the eight word cycles with **no bus records at all**: no cycle
  consults the owner select and nothing measures the burst's span.
- A chip's end masks, X COUNT's formula and B5 are *the caller's* arithmetic — do not put them in
  the chip's behaviour, and do not let a test helper and the chip each own a copy.

## The video fetch: four bus cycles delivered as one — the fold, and what it costs

The video fetch is the one place where the machine's quantum (one bus cycle) is not the delivery unit:
the System Control Unit appends four `MD` records at **one** instant plus one `LOAD`+`DCYC` group record
(4 000 group deliveries and 16 000 payload records a frame). Silicon fetches one word per 500 ns into the
Shifter's four-word buffer and reloads at the fourth; the model **retro-dates the first three fetches to
the fourth's slot**.

**It is not a claim of a wide bus.** `MD0–MD15` is 16 bits and carries four *records*, not one; the single
group record is the control crossing ("four words are available"), never the data. Write it that way in a
record — "four records at one instant", not "four words in one exchange" — or the bus arithmetic reads as
a lie the next reader has to disprove.

**The fold is safe because of the slot grid, not because "there are buffers on both sides".** Every date
the controller wakes on has a fixed phase in the 16-tick cycle: a video group at **8**
(`DeAssertOffset = 3 × 16 + 8`), burst words and the HBL release at **0**, the `DCYC`/`SLOAD` strobe and
the sound slot at **2**, `SINT`'s release at **1** (its boundary + 15 ticks). No other chip's date can be
inside a group, and the only event whose instant may fall in the display window — the sound slot — is
barred by the controller's own `!_de` term. That is the argument to write down; the buffers only make the
*delivery* legitimate.

What it still costs, largest first:

- **a torn group** — silicon fetches word 1 at `t − 48` and word 4 at `t`, so a guest write inside those
  2 µs leaves one to three words old. The model reads all four at `t`, so the whole group takes the new
  bytes: up to **12 px of content** differ, and it is the difference a mid-group raster split exploits.
- **a write's quantisation, and it is not small** — a palette or scroll write lands at the group boundary
  instead of the next emitted pixel. For one or two changes a line that is **0–15 px of phase** (declared
  payload in `design/video.md`); for software that changes a colour **every 4 pixels** — Spectrum 512 /
  PhotoChrome pictures, demo menus, plasma effects — four changes collapse into one per group and the model
  **cannot render the picture at all**: twenty blocks a line where the machine shows up to 128 changes. Both
  vendored references take that class seriously (Hatari keeps `spec512.c`, dedicated conversion functions
  and a `--spec512` threshold defaulting to 1), `research/palette-per-scanline.md` carries the evidence and
  the named titles, and the cheap fix is a paint that samples the palette per pixel one group late from the
  register log — **no record moves and no wake is added**, so it needs no bless, unlike un-folding the fetch.
- **the line's preamble** — the first group's four fetches, reload and two-pixel latency are not modelled;
  the model paints at `DE`.

Un-folding costs **three** extra wakes a group, not four, and it was measured after the fact: 12 000 extra
fetch dates a frame bought +7 230 suspensions (`suspensions_per_frame` 42 927.4 → 50 157.7) and **+0.79 ms**
of frame at ~109 ns a suspended wake, with `pops_per_frame` unmoved — a fourth date at the delivery's own
instant is free, because the drain runs every event due at one instant inside a single wake. The hand
projection's +1.8 ms was 2.6× high: it priced 12 000 *suspensions*, and a dated wake is not a pop. The fold
still stays (0.79 ms is ten times the headroom), so a session that needs the four dates **derives** them
(`group − 48, − 32, − 16, 0`) rather than scheduling them, and quotes the measured number, not the estimate.

**A schedule that did place them has one carve-out: the mono raster's first group.** `MonoDeAssert` is 16
ticks and a group is 64, so that group's first fetch date falls 32 ticks *before* its line begins; a schedule
that only fires dates at or after the line start loses three words, and the mono line paints from stale words
until something fetches them at the delivery. Any future un-folding fetches a word it could not place inside
the delivery wake (the folded shape, for that one group), or starts the mono line's fetch window before
`BeginLine`.

**Stamping the four reads into the past instead of scheduling them does not work, and the reason is the
wire, not the bill.** A channel's instants must be non-decreasing: `ValueLog.Append` does not refuse a
back-dated record, but `SearchBack` walks back while `Instant > instant`, so an older stamp appended under
a newer record makes `ValueAt` answer a stale word — and on `MD` the next reader is the **CPU**
(`M68000` reads `_mdLog.ValueAt(answerInstant)`). Between a group's first and last fetch the CPU appends
its own records (a bus cycle is 16 ticks; about three fit in the 48), and forward-dating fails the same
way in reverse. So the four dates exist only as four scheduled events. Expect the question — "why not
timestamp them correctly and keep one wake?" — and answer it with this mechanism, not with the cost.

**A row that would guard a fold must name a reachable failure.** A "burst under the open display window"
stress row is vacuous, because the phases make the collision impossible — proposing one reads as not
having read the grid, and the owner will say so. Read the wake list and the phase constants first; when no
other date can land on the folded instant, the guard is a comment or a Debug assertion, not a check.

## The window's cursor: a polled log needs re-anchoring

The `AS`-edge counter is read from the bus log by **cursor** — `IndexAfter(_busSeq)`, walked at each wake, since a
subscription per edge would cost a wake a fetch. A cursor is exact only while the ring has not overwritten it, and
this machine's ring is 256 records while a frame appends ~40 000: **an idle master is the reader the window
outruns**. Measured on a boot whose guest finally blitted: the first transfer after a long quiet stretch asked for
a cursor **301 645 records behind** the window's oldest, with 82 M appended since the chip was last looked at.

Two shapes reach the same assertion, and the site names which:

| throw site | what it is | the fix |
|---|---|---|
| `ValueLog.OnAsked` (a sample / an index) | the wake set omits a lane, so the reader slept past the wire's history | give the wait the missing channel and sample at the instant the wire moved |
| `ValueLog.OnCursor` (a seq) | the drain ran before the event that re-anchors the cursor | re-anchor at that event, before touching the log |

**The blitter's window opens at the `BUSY` write** (`Start` sets `_busSeq` to the bus's newest seq, `Release`
refreshes it), so a part that is not armed has **no window open** and its stale cursor is a number the next start
discards. Guard the drain on that state rather than reordering the loop only: `DrainControl()` first would fix the
current call site and leave the next one (a command that does not start a transfer) asking the same question. The
shape that holds is a two-line prelude — *if not armed, take the bus's newest seq* — before `DrainBusEdges()`.

**Expect this class to surface when a decode opens, not when the part is built.** A block reachable only through
a faulting address is dead code under a guest: TOS's detection reads, gets a bus error, and never starts a
transfer, so the counters read 0 transfers / 0 accesses for every boot and the polled cursor is never asked a
stale question. Turning the decode on is what first runs the part under real software (5 transfers, 400 accesses
in one boot), and with it the latent window bug — so a flip whose witness is "the desktop is pixel-identical" must
be measured *after* the guest uses the part, and the two counters beside the picture are what say it did.

**That pair is the witness**: the picture byte-identical (0 of 238 560 pixels, `--frame-out` PPM compared byte for
byte) **and** `blitter_transfers`/`blitter_accesses` non-zero. Either alone proves little — an idle blitter also
leaves the desktop unchanged, and a used one whose picture moved is a model bug in the loop, the masks or the LOP.

## The record of authority

The design ADR is `docs/adr/0019-the-bus-is-owned-in-turns.md`; the designing ticket's closure comment carries
the rulings verbatim with their falsifiers. Both are on `main`; a scratch rulings file kept during the
interview is a working aid, never the record a later session cites.
