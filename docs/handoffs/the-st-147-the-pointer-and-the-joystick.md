# the-st — #147, the pointer and the joystick: the quadrature decode, the records, and the port block

> **Not executed yet — this is the handoff a session opens.** #130 (the Shifter) closed 2026-12-02 and its
> successor named the input path as the front; #146's session left the seam table on the ticket, and this
> document turns it into the four slices below. It was written by the #130 session **without building
> anything of #147**: every code path below was read in the tree at `7690250`, and none of it was run.

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`). **Worktree for this stage**:
make your own (`git worktree add /opt/data/the-st-wt/147-pointer -b 147-pointer origin/main`) — do not share
one, the tree sweeps another session's work.
**Ticket**: [#147](https://github.com/laurentprudhon/the-st/issues/147), `wayfinder:task`, **open**, assigned
to the owner; part of the map [#144](https://github.com/laurentprudhon/the-st/issues/144).
**Tip when written**: `7690250`, 2026-12-02. **Session type**: a build — one stage of a map whose design is
settled (`design/input-path.md`), driven by the ticket's thirteen done-criteria.

## 0. What this stage is, and the seam it inherits

`Controllers` (933 lines, `src/TheST.Machine/Chips/Controllers.cs`) is the keyboard link's chip: two
`Acia6850` instances and the IKBD's mask ROM transposed into C# — the 120-cell matrix, the fifteen-column
walk, the two buffers, the clock. **What it does not have is the pointer, the joystick, the monitoring modes,
the reset window's latches and the port block** — this stage, and the class's own doc comment names them so
they are not rediscovered (`Controllers.cs:40-45`).

The seams #146 left, verified against the code:

| member | direction | what it decides | today |
|---|---|---|---|
| `QueueReport(ReadOnlySpan<byte>)` (`:747`) | any routine → the ring | `needed >= free` on 21 cells / 20 usable, a report dropped **whole** | built and asserted; **#147 is its first real caller** |
| `ScanColumn()` (`:654`), `_previous[column]` (`:147`), `Sample(int)` (`:716`) | the walk | the column sample is the instant `DR4`/`DR2`'s lines are read — the quadrature decode and the stick's switches hang here | built for the matrix only |
| `Press(byte make, long)` / `Release(...)` (`:258`) | host → the chip | a key is one **cell**, stamped with the machine's drained instant | built |
| `ResetWindowOpen` (`:644`) / `ResetWindowClosesAt` (`:647`) | the chip → this stage | the window opens at `$80 $01`'s consumption, closes when `$F1` leaves | built, **unused** |
| the sink's `_buffer` and `Execute(opcode, instant)` (`:532`) | bus → the program | `$07`, `$08`, `$0B xx xx`, `$0C xx xx`, `$0F`/`$10`, `$12`, `$13`, `$14`–`$1A` are consumed **silently** | their parameters are this stage's |
| `$16` → `$FD` + 2 (`:564`), `$0D` → `$F7` + 5 (`:558`) | the chip | the idle images | this stage fills them from the stick's lines |
| `Machine.Controllers` | — | **still the stub** (`ControllersStub`, `Chips/Stubs.cs`) | #149 wires the chip and owes the re-bless |

**The two host ends are not the same seam.** A key is a *cell* closed and opened; a pointer is *counts* that
must become states. So this stage needs its **own** host entry — `Move(int dx, int dy, bool left, bool right)`
or the same idea — feeding the per-axis pending queues of `design/input-path.md` §5.2, never `Press`.

**Two facts already settled — do not re-open them.** The matrix carries **95** populated cells (96 bytes at
`$F311` plus four modifiers; one dated correction in `design/input-path.md` §5.2 and one in
`research/ikbd-implementation.md` §6.1, asserted cell by cell by `check-controllers` row 13). And the reset
window is **one character** long (§5.1), which is K4's open consequence, written down in §5.3.

## 1. The five slices, each with its instrument

`check-controllers` is 31 assertions today (`tools/validation-harness/CheckControllers.cs`, 788 lines). The
bench builds the chip and the two ACIAs (`:723-731`), drives the register file through `Bench.Write`
(`:755`), and takes its expected instants as **literals** (`Char = 40 960`, `Column = 1 408`, `Second =
32_000_000`) — keep that rule: a row that reads the model's own constant proves nothing.

**Slice 1 — the port's lines and the quadrature decode.** The four direction lines are `DR4`'s bits; the
firmware deselects the stick's buffer with `DR2 = $01` at the start of a column and restores `$FE` after
(§5.2's steps 1 and 4, which the model's walk already reproduces for the matrix). Build:

- a **per-axis pending count** (signed) fed by the host entry, and a per-axis **phase** (`00 → 01 → 11 →
  10`, a Gray walk);
- at each column sample, advance the phase **one state** if the queue is non-empty and take one count off:
  one step forward `+1`, one step back `−1`, **two steps at once is a lost count, not motion** (§5.2, the
  firmware's algorithm, not a pass-through);
- the accumulator and the trigger: a report is built when the accumulator reaches the threshold (`$0B`'s
  parameter pair, default 1,1) or a button changed; a delta beyond ±127 **splits** into several records;
  resolution is never traded for the threshold.

Rows: the ticket's 1, 2, 3, 12, 13 — and row 11 (2 000 counts a second lose none) is the *tracking*
falsifier, the arithmetic that puts the sampling on the column (22 700 samples a second, 11 per count) and
not on the pass (1 515, under the requirement). Row 12 ("a 100-count flick posts as 100 single-state
advances, not one jump") is the one that fails if you shortcut the walk.

**Slice 2 — the records, and the ring's own drop.** The mouse record is `$F8 | right | (left << 1)`, ΔX, ΔY,
two's complement, **up the screen negative** with the default origin at the top, inverted by `$0F`; motion
accumulated while a record is in flight must survive; six records queued and a seventh motion is dropped
**whole** by `QueueReport`, which is already the asserted store rule. Rows 1, 4.

**Slice 3 — the reset window's two latches** (§5.3, the owner's *"model it"*). `$08` inside the window
latches *mouse was enabled during the reset*; `$12` inside it latches *disabled*; both in the same window
mean *both reporting modes were off*, and the firmware then re-enables relative mouse **and** joystick, with
the buttons riding in the mouse record and the stick as `$FE`/`$FF`. Outside the window both commands mean the
table's ordinary meanings. Test against `ResetWindowOpen`/`ResetWindowClosesAt`, nothing else. Rows 5, 6.
**The window's length is K4** — do not "fix" it to Hatari's 63 ms; §5.3 explains why ours is one character
and why the register carries a second, `open` row for it.

**Slice 4 — the joystick and the two monitoring modes.** The stick's state **is** the four `DR4` levels,
sampled in the same pass; its first fire button is on `DR2` with the buffer select. Records: `$FE`/`$FF` then
`%x000yyyy`; `$16` answers `$FD` + the same two bytes; `$17` monitoring at the host's rate, `$18` fire-button
monitoring, `$1A` off; **monitoring suppresses key reports** (Hatari's own behaviour, `ikbd.c:1746` — one of
the two rows where the model copies the oracle). Rows 7, 13. The pad's second button and its analogues are
**out** (§8's ruling) — a second fire bit is the pad's, not the stick's.

**Slice 5 — the port block, and the decode correction.** `$FF9200`/`$FF9202` are **word access only** and
answer the empty port's released bits; a byte access at `$FF9200` is refused the way the hardware refuses it
(`hatari/src/joy.c:403-417`); `$FF9211`/`$13`/`$15`/`$17` and `$FF9220`/`$22` answer **a defined constant**
and no input of any kind moves them. The decode today:

- `SystemControlUnit.cs:888` sends `$FF9200–$FF9217` to **Sound** under a stale "Microwire" label — the
  Microwire registers moved to `$FF8922`/`$8924` on 2026-11-11, and this extent is the joypad's and the
  pads' (`design/input-path.md` §8's dated correction). Route it to Controllers.
- `$FF9220`/`$FF9222` **decode nowhere**.
- The design says nothing reads either block during a boot, so no digest should move — **verify it** with a
  before/after `boot --frames 1400` rather than trusting the sentence.

Rows 8, 9. The constant the analogue registers answer is **not in the record**: pick it from the register's
own idle reading, write down which value you picked and why, and file the law as G5's (deferred, the
`emulator-limitations` register).

## 2. The pair, and what may move it

Row 10 asks for the boot's `digest_sha256` **byte-identical to the parent commit's**, Debug and Release. The
tip's pair is the one #130's session had blessed: `abfac41f2a67ed26458f2cea1c6c00099a64929f3c0115a006255795d7b3ab48`
/ `527c85004139a5cd6e1a2497e3db31c3d64e03a07b1affa6fc25c2bb85f4e7cb`, with `frames_to_desktop=1123`,
`instructions=8751322`, `bus_cycles=20921735`, `groups=5084000`, `chunks=5084000`, `de_records=508400`,
`pops_per_frame=40486.2`.

Nothing in this stage runs during a boot: the pointer is silent (no host events), and the port block is read
by nothing TOS does. So a moved pair is a **finding**, not a permission — the last session's lesson is that a
dropped store that starts landing adds a record by construction, and `run.stream` differing in *one* word is
the signature of exactly one record appearing. If it moves, isolate it (skip the emission, re-measure) and
post both shas with the counts before asking the owner; a fold is never blessed on your own word.

## 3. The instrument, and how to add a row

`check-controllers` is Debug-only, its bench is `new Controllers(engine, Machine.ControllersId, "Controllers",
this)` with `this` an `IGpipPins` that records `GPIP4`'s levels and instants (`:723-751`). A row prints one
`ok`/`FAIL` with the measured value in the detail; the check's own header carries the oracle comparison
(Hatari read, never run) and the design's citations. When you add the decode rows, drive the block through
`Bench.Write`/`Read` **after** the SCU decode is fixed, or they will pass while the machine still answers
through Sound.

`scripts/validate.sh` runs `check-controllers` (the row #146 added, `step "controllers — the keyboard on the
wire (#146)"`); nothing else needs registering unless you add a second command.

## 4. Order, gate, commits

1. the decode correction and the port block last (it is the only change that could touch the boot);
2. slices 1 → 2 first: the quadrature decode has no observable without the record builder, and rows 3 and 12
   are the pair that proves the walk is a walk;
3. slices 3 → 4: the latches, then the monitoring modes (which change key reporting, so run the keyboard rows
   again — a monitoring mode left on would fail them);
4. one commit per green slice, the message naming the rows it turns green; the gate (`scripts/validate.sh`,
   ~6 min, G8 in Release) green before each commit that lands code. Quote the gate's `runs/<stamp>`.
5. **Do not wire `Machine.Controllers`** — that is #149, and it is the stage that owes the owner the re-bless
   (a real transmitter makes the boot's second `$80 $01` write spin 40 960 ticks).

## 5. Traps

- **A fresh worktree has no `research/vendor/m68000/`.** The book gate needs `m68000.lst` and
  `m68000gen.py`; copy them from `/opt/data/the-st` and `sha256sum -c SHA256SUMS`, or `verify-book.sh` fails
  with a `paths:` error that reads like a book defect.
- **`dotnet` is at `/opt/data/.dotnet`, not on `PATH`**: `export DOTNET_ROOT=/opt/data/.dotnet
  PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` (no ICU on this host).
- **`boot` resolves `roms/…` from the current directory**; a run launched elsewhere writes no `run.state` and
  says nothing on stdout.
- **The check's `Bench.Write` drains the engine to the access's instant first** (`:755-763`) — an event you
  staged for "later" has already happened when the write lands, which is the point of the drain and the
  usual source of an off-by-one-character row.
- **A mutation that writes `if (false)` does not compile here** (warnings are errors, `CS0162`). Revert a
  predicate instead, and keep the pre-fix numbers for the ticket — each row must be seen *red* once.

## 6. References

- `design/input-path.md` §4 (the commands and the two buffers), §5.2 (the matrix, the port's lines and the
  quadrature decode — the whole algorithm in three paragraphs), §5.3 (the reset window and K4), §8 (the port
  block and the decode correction), §9 (crossings and rates).
- `docs/adr/0017-…` §3.4 (counts, one per emulated pixel, fraction carried) and §3.7 (the joystick, pads and
  pen — the dated correction).
- `research/ikbd-implementation.md` §6.1 (the matrix table's count), §7.4–§7.5 (the tracking requirement and
  the ring's drop), §7.6 (the monitoring modes).
- Oracle, read not run: `hatari/src/joy.c:403-417` (word access and the byte refusal), `ikbd.c:167-174` (the
  reset window's two titles), `:1746` (monitoring suppresses key reports), `:1757` (a press with no room is
  dropped).
- The ticket's own thirteen done-criteria are the acceptance list; #146's session comment on it is the seam
  table this document re-verified.

## 7. What is left after this one

The map's ladder: [#148](https://github.com/laurentprudhon/the-st/issues/148) (the resolver, a pure function
in `TheST.Emulator`, independent of this stage and runnable in parallel), then
[#149](https://github.com/laurentprudhon/the-st/issues/149) (typed at the desktop — the row that proves the
ladder, and the stage that wires the chip). The disk's two (#125, #127) are the other open front.
