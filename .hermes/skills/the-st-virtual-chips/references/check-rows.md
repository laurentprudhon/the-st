# Writing the harness rows that carry a chip change

The rows are the ticket's evidence; the gate stamps are the witnesses. These are the rules that keep a row
from being green for the wrong reason, distilled from rows that passed through a defect.

## A row's expectation is the reference's number, spelled in the check

Never read the expected value from the model's own constant or helper:

```csharp
const long Window = TheST.Machine.Chips.Controllers.ResetWindowTicks;   // WRONG
const long Window = 2_008_000;   // 502 000 CPU cycles x 4 ticks a clock (ikbd.c:108) — RIGHT
```

The first form makes the row blind to the very defect it exists to catch: shorten the model's timer and the
expectation shortens with it, so the mutation stays green and the campaign reports a "finding about the
check" that is not one. Spell the reference's figure with its arithmetic in a comment, and add **one row
that asserts the model's constant equals the spelled value** — that row is what makes a wrong constant a red
row instead of a silent shift of the whole set.

Same rule for instants derived from the model (`ResetWindowArmedAt`, `CharacterTicks` where the reference has
a number): a row may *read* the model to locate an instant, but the number it asserts is the reference's.

## A mechanism that suppresses work owes a row that pushes work at it

A gate that refuses everything while some interval is open — a boot window, a `busy` flag, a dead window, a
`Paused` state — can usually be deleted with every existing row still green, because no row exercises the
interval. The rule: for every such gate, a row does the same action **inside** the interval and **after**
it.

Row shape that works (a reset window, a key press):

- press inside the interval, then assert the report is refused *at that instant* and the refusal is counted;
- assert the same press after the interval is honoured, with the counter at zero;
- if the part re-arms at the interval's end (a fresh scan, a re-sync), assert what the guest sees then — the
  held key as a make, not silence.

## Two mutations, not one

Per mechanism, run two: one that **shrinks a value** (the timer set to the old character, the window to one
tick) and one that **deletes the mechanism** (the gate made unreachable, the drain removed). The first proves
the number is asserted; the second proves the mechanism is. The second is the one that finds a missing row —
when it stays green, that is the finding, and the row you then write is the ticket's real product. Keep the
  deleted-mechanism mutation non-constant so it compiles (`&& Drops < 0`, not `&& false`, which trips the
  unreachable-code warning the build treats as an error). **One mutation a line**: `scripts/mutate-and-run.sh`
  reads its list line by line, so an `old`/`new` pair written across two lines is silently several mutations
  (or a malformed line that voids the campaign) — keep every anchor on one line, and express a change that
  genuinely spans lines as a different instrument.

## A corner with three readings: ablate at run time, then spell the winner

When the manual is silent, the RTL and the reference emulators disagree and a shipped guest is the only
witness, do not guess a semantics and do not stop at the argument. Ablate it:

- put each candidate behind an env var read **once** (`static readonly int Mode = …GetEnvironmentVariable…`),
  wire the candidates into the one code path, and run the *same* guest command per mode (a boot with the
  same scripted input). One build, N runs, each eleven seconds or so;
- grade every mode against a **third thing**, never against the mode you like: the guest's own screen dump
  (`--screen-out`), a reference emulator's output, or the same guest on a tree where the chip is unreachable
  (the CPU path). The mode that matches it is the reading;
- then delete the switch, hard-code the winner, and write the row that spells it. A switch left in the tree
  is a second model of the chip with no owner.

Two traps that decide whether the ablation says anything at all:

- **A timing change can be invisible.** Moving a shift/latch from before an operand to after it may change
  nothing, because the next read shifts again and displaces the latched value. The observable is the
  *operand's own value*, so assert that, not the register file.
- **Choose a probe value that separates the candidates.** Two of three readings coincide whenever the source
  data has zeros in the discriminating bits (a zero fill and "no shift at all" give the same word): poke the
  destination/operand with a value whose low bits differ (`$1234` for a nibble-wide question) so each reading
  lands on a different word, and say in the row's comment which two readings the probe separates.

## Prime a chip's persistent state before a row measures it

Most chip state has no reset but power-up: a skew remainder, a residual counter, a shift register. A row that
starts a transfer and asserts its first output word is really asserting *what the previous transfer left* —
it reads `$4567` where the arithmetic says `$4000`, and the session spends an hour on a correct model. Prime
it explicitly with one throwaway transfer whose input makes the state known (one read of a zero word), say so
in the row's comment, and keep the prime small enough that its own writes cannot land where the row peeks.

## A bare-ROM bench: `LoadRom` puts the vectors in RAM and nothing else

A check that builds its own image (`Put(rom, 0, ssp)`, `Put(rom, 4, pc)`, `Machine.LoadRom(rom)`) and writes
the program at image offset `$100` gets it in the **Rom store**, not in RAM: `LoadRom` copies the image into
`Rom` and only the first eight bytes into RAM. Two repairs, both used in the tree: point the reset vector at
the ROM's window (`$00FC0100`), or write the program into `Machine.Ram` after `LoadRom` (what the picture and
palette benches do with their `_code` list). Getting it wrong does not fail loudly — the row reads the
machine's power-on state (a mode still low, a palette still default) and looks like a model defect.

## Poll, do not run past

`TryAwait`/`Await` poll a register forward from an instant and advance the engine as they go. So:

- **never `Run(t)` past an instant and then poll from an earlier one** — the read is backdated against a
  machine that has already moved, and the byte you were waiting for is gone (read as the part's idle `$FF`).
  Either let the poller advance the engine from the instant you care about, or resume from the machine's own
  clock after the run;
- an `Await` with no configured silence window gives up after forty characters (`40 * Char`) — enough for a
  column pass, not for a multi-frame wait; pass the span you mean;
- read the first byte before a second can arrive: an unread receive register refuses the next byte as a
  collision, so two bytes queued back to back read as one byte plus a counter.

## A row that samples a sub-frame coincidence is a phase gamble, not a fence

Two conditions that only hold together for microseconds inside a VBL — the drive selected while the controller
is idle, a latch clear between two strokes — are not a fence: they hold at the sampled instant by luck, and any
*faithful* change elsewhere moves the guest's cadence and the row reds with nothing broken. Such a row must
either sample on the guest's own grid (an eighth of a frame: the drive-per-eighth-VBL rhythm a boot's media
poll keeps) or assert a state that is stable for whole frames.

Two measured cases of the class, both from the boot's own floppy path:

- **The settled desktop leaves drive A deselected between VBLs**, because the boot's `flopvbl` pass and the
  five-second deselect both run; the guest's selection is only visible inside the VBL handler for ~1–5 k
  ticks a few hundred thousand ticks into the frame, not at the frame boundary. A row that samples
  `SelectedDrive == 0 && !Fdc.Running` at boundaries only ever held through a selection left over from the
  boot and goes silent the moment a timing fix lets the probe finish. Walk each frame in 512-tick steps (the
  window is wider than 1 000 ticks), accept a selection opened **after** the call's own start (`Engine.MachineTime`
  lags the `t` handed to `Run`, so accept from `start + one frame`), and let the loop run all its programmed
  frames — the row's "the machine ran on" assertion reads the elapsed frame count.
- **The desktop frame is not a constant a row may hard-code.** EmuTOS's `flopcmd` waits out a 1.5 s
  (MOTORON) or 3 s (MOTOROFF) `_timeout_gpip` per empty-drive attempt, chosen by the FDC's MOTORON bit
  that `flopvbl` latches only every 8th VBL: a change to the guest's schedule inside the frame flips one
  attempt's sample and moves `frames_to_desktop` by 150–200 frames (and the last probe timeout, the settle,
  ends later still). Run a boot-driven row to a frame past the settle, and re-derive that frame when the
  bus timing moves.

When a neighbouring check reds after a change that never touched the guest-visible path, do not revert or
"repair" on the red — trace both trees per frame and let the trace name the phase:

1. put an env-guarded line in the check's sampling loop, so the trace is a rebuilt artefact and never a
   permanent one:
   `if (Environment.GetEnvironmentVariable("THEST_…_POLL") is not null) Console.Error.WriteLine($"… sel … busy … motor … cmds …");`
2. build and run on your tree, capture the trace;
3. `git stash push <only the src/ files that carry the change>` — the harness change stays in the tree —
   rebuild, run, capture;
4. `git stash pop`, rebuild, and quote both traces side by side in the record.

The two traces say which happened: a different command count at the same frame means the guest moved (and the
row was always a hair from its window); identical counts with the window still open means the change really
did move the sampled state.

## Recalibrating rows after a machine timing change

A machine-path timing fix (the SCU's answer instant, a fetch's placement, a blitter cost) leaves fixture
rows red even when the model is right: the rows are literal guest programs or scripted bus steps written
against the old clocks. Tell calibration from defect by arithmetic, not by loosening the row — the row's
comment carries the old cost, recompute the instant it now lands on and check it is still in the intended
frame or raster window.

- **A guest delay loop's iteration cost changes.** A `move.w #n,d0; dbra` loop was 16 clocks / 64 ticks an
  iteration and is 12 clocks / 48 on the four-clock bus; `subq.l #1,d0; bne` is 20 clocks / 80 ticks. Two
  existing counts' printed instants give the ticks per iteration without a new instrument
  (`(edge(3000) − edge(200)) / 2800 = 80`), and the count is re-solved so the mark stays in the same frame
  or raster window.
- **An absolute tick bound inside a count is a tuning, not a law.** `strobes[i].Instant > 300` excluded
  the first grants only because the slow bus landed the enable write later; count from the enable's first
  strobe (225/226 and up) instead of a fixed tick.
- **A read staged to answer inside a raster window moves with the answer latency.** Three byte reads staged
  at `lineStart − 24` land after the reload only while the answer is ~40 ticks; at 16 ticks an assertion at
  `lineStart − 8` answers at +8/+24/+40. Recompute the chain from `AckStrobe`, not by eye.
- **A faster bus brings an interrupt into a window that never saw it.** A guest that unmasks to SR `$2000`
  for a long window now receives the SCU's level-2 HBL inside it; with no vector 26 the CPU jumps through
  a null vector and re-runs over the row's markers. Install a no-op level-2 handler (vector 26, `RTE`) in
  the guest — keep the row about its own subject rather than raising the mask.
- **A harness check edited for diagnosis that fails to compile runs the previous binary and prints the
  previous verdict.** `CS0219` (an assigned, unread local) is an error under warnings-as-errors, and the
  check then silently reports the old tree; read `error CS` from the Debug build before trusting any
  diagnostic run. Back the check file up to scratch before the temporary edit and restore from the copy
  (a `git checkout` would also drop the real edit when it is uncommitted).

## A negative row passes vacuously — assert the value, not the absence

"the line falls nine revolutions after the interrupt", "the motor never drops", "nothing is sent": an
assertion whose truth is an *absence* is satisfied by the feature never having happened at all, so it is green
before the fix and says nothing after it. On a state that is a latch or a date, assert the value as well —
`!spinning && Math.Abs(offTick - drop) <= 2 * byteTicks` — because an unset date is `long.MinValue` and
"not spinning" is true for a line that never rose. Prove the red first and read *which* rows red: a red set
that omits the negative row is the tell that the row cannot fail.

## A boot row proves what the guest does, not what the mechanism does

A boot row is a ceiling, not a floor: it can only witness behaviour the guest actually causes. When the
guest's command is a **no-op at the state it starts in** — a `Restore` on a drive already at `TR00`, a seek to
the track the head is on, a write of the value a register already holds — the mechanism never runs, so the
sound/effect/counter the ticket asks about cannot appear, and a row demanding it is red for the guest's
reasons rather than the model's.

So, before writing a boot row for an effect: read the guest's own source for the command it issues, and check
whether the machine's state at that moment makes the command do anything. Then split the evidence in two —
the **fixture row** asserts the mechanism (feed the model the level, the edge, the step it needs), and the
**boot row** asserts only what the guest really produces, stating in its text *why* the rest is absent. A
record that claims "the boot clicks" on the strength of a command the guest issued but that moved nothing is
the kind of sentence the next session has to disprove.

## An instrument is not safe beside the compiler that rewrites it

A probe that reads the tree's own types and prints them (a raster histogram, a register grid, a frame digest)
run while `dotnet build` rewrites the same `bin/obj` can print a mixture of two binaries — an all-white
raster, a zero counter — with no error and a plausible-looking line. Build, then run; and when a reading
looks impossible, re-run it on a settled tree before believing it or quoting it in a record.

## What a row must print

The `ok`/`FAIL` detail string is the record's quote, so it carries the numbers: the instant measured against
the instant expected, the counters that separate the paths (refusals, drops, collisions, sent, ring), and the
one clause that says which defect the row would catch. A row whose failure text says "expected 0x1C" without
saying *at which instant* or *against which counter* costs the next session the same investigation it just
cost.

## A chip's byte registers are written as bytes

A block that exposes byte fields beside word registers (`$3A`/`$3B`/`$3C`/`$3D` on the blitter) is written
by the guest with single-lane strobes, and the host's bus puts the value in both halves (`$0707` for `LOP 7`).
A trace or a row that takes the word reads `$0707` and concludes the setup is garbage: take the lane
(`size == 0` means byte, and the lane is the address's bit 0), or read the register through its own door.

## A scripted bus bench: stage every step, launch the chip, and count the fault

A bench that drives the bus by script (a `WorkloadDriver` walking `Step`s) has three traps that all read as
"the decode is broken":

- **Stage every step before the first `RunTo`, in ascending instant order.** The driver's coroutine is
  launched there and walks the list from that instant, *not* the sorted timeline: a `Read`/`Write` appended
  between two `RunTo` calls is never taken, and a step staged after another with an *earlier* instant is
  executed immediately at the driver's current clock (after the previous answer). Both make the access land
  against the wrong state and read as a model defect; stage everything up front, chronologically, and when a
  row needs a count between two accesses take a fresh machine per measurement.
- **Do not call `Machine.Start()` in a `WorkloadDriver` bench.** Full `Start()` launches the CPU's reset bus
  cycles and the Video chip: the reset answer records collide with the driver's `Wires.Answer` sequence and
  the Video fetch fills the 256-record `MD` ring with 4 records a group, so register reads answer `$0000`
  (or an unrelated old `MD` record) while the decode is fine. Launch only the chips the rows read
  (`SystemControlUnit`, `Timers`, `Sound`, `Disk`, `Controllers`, `Blitter`); **`Controllers.Launch()`
  already launches both ACIAs** — calling `Keyboard.Launch()`/`Midi.Launch()` again trips assertion 2.
  A blitter BUSY/GPIP3/tas-wait row that needs bus grants belongs in a tiny 68000 program (`Machine.Start()`
  with a real program), not in the scripted driver.
- **Launch the chip the read reaches.** A read of a chip's own register file (a sound page, a timer) needs
  that chip running: with `Launch()` missing the access never completes, no answer record lands, and it looks
  exactly like a fault. Add it where the bench is constructed, not in the row.
- **A peer byte injected with `Receive` needs a programmed part and a future instant.** `Acia6850.Receive`
  before the control write is dropped by the unprogrammed gate; stage all the row's reads, run the bench to
  just after the control write, call `Receive(value, futureInstant)`, then `RunTo` the end (calling it between
  `RunTo`s is safe because it writes a wire record, not a script step).
- **A guest program sees GPIP pin levels but no pending bit until the MFP edge detector is armed.**
  `_xorInputs` is set by an MFP `DDR`/`AER` write; a program that just lets a device drive GPIP3/4/5 never
  gets its edge latched. Write `AER`, `DDR` and a clearing write to `IPRA`/`IPRB` at the start of the
  program before driving the line.
- **On this model the MFP's `IMRA`/`IMRB` are a second enable, not a mask** (`IERA/IERB` and
  `IMRA/IMRB` bits must both be 1 for pending to assert IRQ; clearing the `IMR` bit releases the level,
  which is what EmuTOS and Hatari's `(IPRA & IMRA) | (IPRB & IMRB)` say). A row that writes `IMR = 0` to
  unmask and `IMR = bit` to mask is backwards and never sees the IRQ record.
- **A fault and a zero answer are the same number.** A bus error is an answer with `BERR` on the wire, so the
  driver's recorded answer is `$0000` either way: the discriminators are the fault counter
  (`SystemControlUnit.BusFaults`) and the absence of an `MD` record. Assert the counter *and* the answer, and
  put the counter's delta in the detail string — a row that only reads the value passes over a decode that
  faults where it should answer, and the other way round.
- **`BusBench`/`WorkloadDriver` live under `#if DEBUG`** (`BusDriver.cs` is wrapped whole). A check method that
  names them compiles in Debug and fails the Release build with "type or namespace `BusBench` not found"; wrap
  the method AND its call site in `#if DEBUG` (or guard the whole check file where the others do), and build
  both configurations before running the gate.
- **A word step is not a byte store.** `WorkloadDriver.Step` defaults to `Byte: false` (a 68000 word cycle): stage an even-address byte register with `Byte: true`. Odd addresses become byte accesses on their own; even ports such as `$FF8800/02`, `$FF820A`, `$FF8260/62/64` written without the flag rely on the old low-byte use of word values and red when the SCU takes the word's high byte for the even lane. A bench written before a lane-law change — including a sibling ticket's bench that arrives in a merge — must repair its staging, not revert the law.
- **Cover the whole net list, not only the ticket's pair.** Drive every writable read net, read each read-only counter triple and assert stores leave it unchanged, then put the read-only pair in its own bench if the counter needs a base set first. The total is every `HasReadNet` byte across the block and sound pages, not just the failing address.

A page's holes deserve one row per hole *class* rather than one address: the registers inside a window, the
window's other bytes, and the next block over — with a store to a hole asserted to latch without faulting,
which is the asymmetry between read and write nets and is easy to lose in a rewrite.

## A CPU-program bench for an interrupt-driven part

When the part's observable is a CPU interrupt (vector, EOI, mask), a bus-driven bench is only half the
witness; add a minimal 68000 guest bench beside the chip-seam rows:

- Build a zeroed ROM with SSP and PC at offsets 0/4, `Machine.LoadRom`, then write the program, handlers and
  vector table into `Machine.Ram` before `Machine.Start()`. Vector entries are 4-byte longs at `vector * 4`;
  read the low word when printing one (`Word(vector*4 + 2)`), not the high word. Keep the main loop in
  `bra.s` to itself and handlers end in `RTE`.
- **Make the timer period longer than the handler's read path, or stop the timer before the per-handler
  sample.** A short period re-expires while the handler reads `IPRB`/`ISRB`, so the pending bit is already
  set again by the *hardware* and the row reads as a model bug. The same applies to any check that clears a
  pending bit via an IER/IPR write: stage a timer stop before the clear, or the next expiry re-arms it.
- Assert the handler was entered through the intended vector (marker address unique per handler), the SR
  mask/S bit inside the handler, the pending/in-service bytes **read in the handler** (state must move at
  IACK, not RTE), and the first/second handler order for priority tests. A CPU-facing diagnostic suite with
  known red rows stays out of `scripts/validate.sh`; register only its `Program.cs` case/usage while the
  fixes are pending.
- **The stale companion checks are part of the finding.** Before writing "model wrong" list any existing
  green check that asserts the opposite law — e.g. a latch check whose two reads are more than one prescaler
  count apart, or pending-bit rows written without IER — and say both must change with the fix. **Grep the
  whole harness, not just the checks a brief names**: `grep -rn 'Iprb\|Ipra\|Pending'
  tools/validation-harness` finds every row asserting pending bits without enabling the channel; the full
  gate also finds boot-driven checks whose fixed `frames:` window now ends before the guest's event. Fix
  those rows in a follow-up test commit, then re-bless the instrument goldens after the rebase.

## A data-driven table's rows are parsed, pinned, and re-based with the law

When rows come from a TSV/JSON table, assert the row count and the derived device/key set against pinned
literals in the check, and validate every parsed line's column count up front — a missing tab otherwise
surfaces as an index crash halfway through the table instead of a named table failure. A table transcribed
from an earlier record is a snapshot: when a sibling ticket lands while the branch is open and changes what a
row describes (a register map, a write net, a timeout law), rebasing is not enough — re-measure the row and
rewrite it to the new law in the data file and the check, naming the correction in the record rather than
reverting the sibling's landing. **A ruling can also edit the check file itself** (new rows or sections in the
same `check-*`), so on conflict take upstream's file whole and re-apply your partial hooks and section labels,
then assert the ruled law in your rows — the row that used to name the divergence now names the decision; a
`partial class` split into extra files keeps the merge small when upstream edits the main file. **A
one-row-per-id TSV merges by replacement, not by appending:** when upstream and your branch both changed the
row for the same id, the resolved file carries one row for that id — prepending your row beside upstream's
leaves a duplicate that passes the text merge and fails the check's pinned id set; and when both sides
changed the same expected-value line, compose the modifiers rather than pick a side (an upstream readback
override applied to your masked store, `readValue ?? stored`), then re-run the check to prove the
composition. **A mutation
campaign on a data file needs the harness's real build** — `--build true` skips the copy of the TSV/JSON into
`bin`, so the check reads the old table and the mutation reports green; pass the real
`dotnet build … -c Debug` command, and regenerate every anchor from the current row when a ruling edited it
(a deleted divergence id or renamed class matches zero times and voids the campaign).

## The row count moves in three places

Adding rows moves the check's own header, the brief's "done-when" list and any prose that quotes a count.
Update all three in the same commit — and when a commit message's count turns out to be off by one, correct
it in the after-record rather than rewriting history. **Compute the delta from the two logs' `grep -c '   ok '`
counts, not from the assertions you remember adding** — a precondition row beside two falsifier rows is a
third; if a posted closure comment already carries a wrong delta, post a correction comment (never edit
the old one).

## A batch that merges while you are graded

When another session lands on the same files mid-ticket, the conflicts are predictable and the resolution is
"keep both answers", not "pick one": a header that lists the rows (both sides added an item), a single-line
summary row in the census that names which ticket settled what (name both), and a prose file where both
tickets wrote "next sitting is the other one" — which auto-merges into a contradiction. After the merge,
re-grade: a `git diff --stat <stamped-sha> HEAD -- src/ tools/ tests/` that is empty is the only proof the
stamp still stands, and it belongs in the merge commit.

**Run the full gate in the background, not under a foreground timeout.** The full `scripts/validate.sh` run
takes far longer than the shell's foreground limit; a timeout kills it mid-run, making the stamp void (delete
its artifacts) and possibly leaving children alive (`pgrep -f validate.sh` until empty). Launch it with
background execution and completion notification, tee stdout to `runs/gate-<ticket>.log` so a quoted line
survives the stamp directory, and copy the log into the stamp directory after the run.

**Resolve a conflicted file in its own call, verify, then `git add` / `GIT_EDITOR=true git rebase --continue`
in the next.** If the resolver script and the add/continue share one assistant turn and the resolver fails,
the continue still stages the conflicted file with `<<<<<<<` markers in the commit — grep for markers, check
the build, and only then continue. And when a multi-commit branch has been replayed over a sibling ruling
that changed its laws or counts, squash the replayed commits back to the base (`git reset --mixed <base>`),
stage the code paths once, and make one code commit before the gate; otherwise an intermediate commit in the
branch carries pre-ruling law, stale row counts or an old divergence set. A console heading string in a
check file is compiled code, not record prose: fix it before the gate, not after, or re-run the gate.

## A dual-oracle probe table: scripts, verdicts and split findings

When the deliverable is "does the model match the vendored emulators?", make the suite a TSV of CPU-bus
scripts, not a prose table:

- One row per probe: `id`, area, `script` (`wb`/`rb`/`ww`/`rw ADDR VAL`; `d` wait; a state observation such
  as `disk` for a port side effect), `hatari`, `steem`, `ours`, `verdict`, `refs`, `note`. Execute each row
  through `Machine`/`WorkloadDriver` on a fresh bench with every step staged before the first `RunTo`;
  record uniform tokens (`ok`/`BERR` for writes, value/`BERR` for reads; byte reads normalize `(answer &
  0xFF)` as the CPU sees it). The check should validate columns, unique ids and verdict vocabulary.
- Assert each row's current observation equals its `ours` column — `ours` is the model law, so a later fix
  deliberately trips the row — and classify it against both oracles. Print every `DIFF` (model differs from
  both) and `SPLIT` (Hatari and Steem disagree, with whether the model matches one or neither) with the
  verdict, refs and note. Never silently collapse an oracle disagreement to one column; record both
  expectations and say which source settles the verdict (`oracles-right`, `ours-right`, `hatari-right`,
  `steem-right`, `open`, `oracle-split`).
- Put timed or stateful probes in a second scenario TSV whose scenario name dispatches to a C# method.
  Derive an unknown phase or count from the model's own returned state (e.g. infer the Microwire shift bit
  number `k` by matching the rotated mask against rotations of the start value) rather than hard-coding a
  tick offset; a hard-coded tick breaks on any scheduler phase change and the row looks like a regression.
  **Two reads in one script step sequence are two different bus instants, not one phase:** the
  WorkloadDriver serialises them and a chip clock can advance between them (a data-register read one bit
  behind the mask read), so infer or assert the phase per read or allow the per-read shift count — never
  compare two registers against one inferred `k`.
- A split row can combine two independent questions; split it into two rows when the two have different
  verdicts (e.g. Microwire data-write-while-busy follows the oracles, but mask-write abort follows the
  silicon reconstruction). Adding an `ours-right` verdict to the allowed set is part of the schema when the
  study beats both oracles.

## A row whose bug hangs synchronously needs a wall clock — and the wait must match the cursor's guard

A coroutine that awaits an already-completed awaiter resumes on the caller's stack, so a defect of this
shape does not print a red row — it hangs the whole check. `WaitForAwaiter.IsCompleted` ORs
`HasRecordAfter(cursor)` over every wire the await passes and `HasRecordAfter` ignores the record's
`Instant`, so a wire whose cursor the wake loop advances only while some state is published (a FIFO, a
`BUSY`) that is still passed while that state is absent keeps the await completed forever: the chip spins
at one instant, the machine's clock never moves, and `Engine.Run` never returns. The two halves of the
rule:

- **The wait passes a guarded wire only while the guard's state is published.** Match the wire list to the
  cursor's advance condition, not only to the wake cost — sound being on does not publish a FIFO, so the
  sound-enabled wait must take the burst wires only while a burst is in flight.
- **The row runs the frame on a worker with a wall timeout and asserts both halves in one `Check`.**
  `Task.Run(() => bench.RunTo(FrameTicks)).Wait(TimeSpan.FromSeconds(2))` is safe because thread-pool
  threads are background threads: the process still exits and prints the FAIL. Assert that the frame
  finished inside the timeout *and* that the post-fix counters moved (`MachineTime` reached the frame
  tick, the chip's own `WakeLoops`/`Events` > 0), so the row shows the frame ran instead of only "did not
  hang". One `Check` keeps the check's `ok` count moving by exactly one; prove it red on the unfixed tree
  first and quote the red detail (loops counted in 2 s against a frozen `MachineTime`) beside the green
  one in the record.

