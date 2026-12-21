# The board's `/RESET`: routing, per-package content, and the receiver recipe

The wire exists in the machine (`Wires.Reset`, one writer, the pin reads the level). What a chip ticket
usually needs is the *receiver*: which packages take the line, what each one clears, and how the clear is
modelled without moving the boot.

## Who takes it, per the board inventory

A receiver is a chip whose **pin** the board's net reaches and whose reference behaviour is documented.

| package | pin | note |
|---|---|---|
| CPU (68000) | 66 `RESET` | the writer, bidirectional |
| GSTMCU (U400) | 66 `RESET`, the board's leg drawn as `LRESB` | the registers it owns (`SYNCSEL` at `$FF820A`) are the ones an edge clears |
| MFP (68901) | 21 `RESET` ← `XRESET` | twenty registers, DDDR, timers, interrupt state |
| PSG (YM2149) | 23 `RESET` ← `XRESET` | register file and generators only |
| FDC (WD1772) | 13 `MR` | controller registers |
| blitter | 39 `RESET` | the reference resets nothing here — the row stays `read` |
| IKBD (6301) | none on the main board | reached through the keyboard connector |

**No reset pin at all** — do not give these a receiver because a reference function happens to write one
of their registers:

- **Shifter (U401)**: its only reset condition is `LOAD` and `CS` asserted together. The reference writes
  `$FF8260` from its GLUE reset path only because it keeps GLUE and Shifter in one file; on the board that
  write has nothing behind it.
- **DMA controller (U300)**: no pin; its disk-side registers are only reachable because the reference's FDC
  module owns the transfer.
- **6850 ACIA**: no pin; its only reset is the control register's two master-reset bits.

**Rule.** A census row is a receiver only where the pin and the reference agree. Where they disagree the row
is `read`, and the row names what settles it (a crop of the net, a strap reading), never a guess dressed as
a model.

## The reference's list, and its one trap

The reference emulator has a single CPU-reset callback whose comment is "reset all the peripherals connected
to the CPU's reset pin", calling the keyboard, the video, the PSG, the MFP and the floppy in that order.

The trap: that list is organised by **emulator file**, not by package. The video call writes two packages'
registers (`$FF820A` is the GSTMCU's, `$FF8260` the Shifter's), and the floppy call covers the FDC plus the
DMA's disk state. Attribute each write to the package that owns the register, and drop the ones with no pin
behind them.

## Content worth having per package

- **MFP**: the register file 0, `DDR` 0 (every line an input), pending/enabled/masked/in-service cleared, the
  four deadlines and the delayed `TAI` input. **Retract a held interrupt at the edge** through the normal
  `UpdateIrq` path, at the edge's own instant: a part cleared while asserting `IRQ` otherwise strands an
  interrupt nothing can retire.
- **PSG**: select 0, read latch 0, R0–R15 0, port A `$FF`, the three counters, the noise LFSR, the envelope.
  What is **not** behind this pin: the DMA block, its mode register, the FIFO, the sample clock, the Microwire
  link and the LMC — those belong to other packages.
  **Never re-base a staggered counter's clock to the edge instant.** Advance to the edge, then clear: moving
  the clock off its grid desynchronised the block fill from the counters and livelocked the boot at frame 1
  with no check able to see it.
- **GSTMCU**: `SYNCSEL` 0. A store made *inside* the hold wins over the edge — compare the store's own
  recorded instant against the asserting instant, because the latch is transparent while the line is low.
  Leave the ROM-overlay latch at address zero alone unless a source says the pin re-arms it.
- **Shifter**: nothing. The row that *does not* move is the one that witnesses the routing.
- **FDC + disk DMA**: the reference's content is `FDC_Reset(false)` — controller registers 0, status 1, step
  direction 1, the command state null, the interrupt cleared, and **TR/DR kept** (the warm path; the cold one is
  power-on's). Model it on the controller, with the DMA's status-1/mode-0 clear through the controller's own
  signal seam in the MFP→SCU cross-chip style, because the DMA has no pin to justify it. Two things the
  reference clears have no field on such a part and must be **said in the code** rather than invented: the step
  direction is the command word's bit (computed per command), and the index pulses are the drive's, armed from
  the motor output — dropping the motor (status bit 7) is what loses them. **The IKBD**: its entry point is the ROM's boot state, and that state is **shared** with the host's `$80 $01`
  command — the reference's reset callback calls the same boot routine with the clock kept, so model one
  `BootRom` reached from two doors and two counters (the command's, the pin's), never two copies of the state.
  What the boot clears is read off that routine, not off a brief's reconstruction: both buffers and the parse
  state, the key-state table and the scan's firmware cursors, the reporting modes (the stick's default is the
  **event** mode, not off), the boot timer armed — **not** the version byte queued, see the timer rule below —
  and the six BCD clock cells
  **kept**, which is the whole content of the warm argument (the cold variant that clears them is power-on's,
  not the instruction's). "The SCI is cleared", where the model has no shift register, is the receive side's
  clear — see the date trap below.

## Recipe for adding a receiver

1. **Instrument first, on the wire.** A check that prints the wire's own timeline — how many records, their
   instants, the hold between them, whether the release shares the trailing fetch's instant — and an
   assertion that the pin answers the *level at the chip's clock*. Prove it on a detached worktree at the
   parent commit with the same files: identical instants is what makes it a reading of the line rather than
   of the change.
2. **Wire it into the chip's own wait — unless that wait is the hot one.** `WaitFor` carries the date plus up
   to five event inputs; an absent input is `default, 0`. A part that wakes on events (the MFP, the PSG) takes
   the subscription for free, with the drain at the top of the loop behind `HasRecordAfter(cursor)` so an
   empty log costs one comparison. A part whose commands **suspend** is not idle while it works: the edge
   arrives while the chip sits in the command's wait, so the input goes on the one funnel every suspension
   goes through as well, and that funnel reports back whether the edge cancelled the command. A part that wakes
   tens of thousands of times a frame pays a subscription at every wake, and it shows: one extra input on the
   machine's hottest loop measured +1.32 ms a frame against a 7.00 ms budget and the shape gate refused it.
   There the clear is applied at a wake the chip already has — its own counter, or a bus cycle — with the same
   one-comparison guard, which is equivalent because everything that can observe the register *is* a wake and
   the drain runs before the cycle is answered. Decide the shape with the gate and quote its stamp; do not
   argue it from the code.
3. **Rows**: a register written before the edge is gone; one written *inside* the hold survives the release;
   two records cost exactly one clear; and a program with no reset clears nothing (a receiver that always
   fires must fail a row). Where the part runs commands, add the row a state-only clear passes by accident: a
   command suspended at the edge, asserted not just "not busy" on the next instant but **silent past the
   instant it would otherwise have completed** — no completion interrupt, no step, no transfer resumed. A row
   that stops at the next instant cannot tell a cancelled command from a covered-up one.
4. **Witnesses**: the boot pair and both folds byte-identical (the machine did not move), and the wake chains
   moving by one or two per edge, re-blessed with their scripted legs quoted (the receiver ran) — **or, when
   the boot itself executes the instruction, stream and work unmoved with the digest moved**: the stream, the
   desktop frame and `pops a frame` are what say the guest reads nothing new, and the digest is then the
   owner's bless, never the session's. A pair that
   stays identical is also what a receiver that never fired would produce — the chain is the row that
   distinguishes them. **Before believing a moved chain is yours, run the same check on the parent tree**: an
   identical chain hash there proves the change moved nothing and the golden went stale in an earlier landing
   — put the parent's hash beside the new one in the bless commit instead of claiming the movement.

## Traps that cost real time

- **One live wake per chip.** A resume stales every other subscription the chip holds (the wake token is
  bumped), so a second coroutine on the same chip is *dead* and fails silently — the row simply fails and
  nothing says why. Always widen the existing wait; never add a second loop.
- **A value log is a window, not a latch.** The ring is bounded and the past is unreachable, so answering a
  register from the wire's log at read time is a coin flip; apply the edge while the record is live. An empty
  log proves nothing on its own — a bench that reached into a chip before `Start()` released the ROM overlay,
  the program never ran, and the log was empty for *that* reason. Confirm the program executed before you
  blame the ring.
- **A host write in a bench is not a bus cycle.** It carries no instant (the chip's clock is its last wake's)
  and it bypasses the map's side effects. Pass the instant explicitly when the API allows it; and never write a
  register that releases the ROM overlay before the machine has fetched its vectors — `Run(8)` first, or better,
  let the guest write it with an instruction (`move.b #n,$FF820A`), which is the stronger row anyway.
- **A chip's `Register` takes the bus offset, not the register number.** On the PSG that is `0` to select and
  `2` to write the selected register, so "R7 = `$FF`" is two calls; passing the register number as the offset
  selects nothing, leaves port A at `$FF`, and every row that reads the drive-select lines then silently
  measures an unselected machine (a command still reports `BUSY` and never spins up, so the row looks like a
  behaviour bug rather than a bench bug).
- **The falsifier campaign's list is line-based** (`name|old|new`, split at the first and last pipe): a
  multi-line edit cannot be expressed there, so apply it by hand with the same discipline — backup, build,
  run, restore, `sha256sum`. A mutation that does not compile proves nothing, and one that stays **green** is a
  finding about the row (it is asserting another path): widen the row before trusting the set.
- **`WaitFor` has no two-wire overload**: the three-argument form is one wire; two or more wants the
  four- or five-input form with `default, 0` padding.
- **A clear of something *in flight* is a date, not a log cursor.** The engine materialises a record at its
  **landing** instant, so at the edge the log holds only what already arrived: a receiver that skips the log's
  cursor at the clear drops nothing, and its row reads "the byte arrived" while looking correct. Record the
  clear's reach as a date (`edge + one character`) and let the sink drop what lands before it — a write made
  *inside* the hold lands past it, which is the row that keeps the two cases apart.
- **`Math.Max(instant, Engine.MachineTime)` dates a peer's write, and `Machine.Start()` is not tick 0.** A
  register written "before the edge" after `Run(0)` is already past a leading `RESET` at `$100`, and a busy
  engine re-dates the write to its own clock, so the row measures the wrong character. Write before `Start()`
  (split the bench's program-write into a `Prepare()` the first `Run` calls), and when the edge has to fall
  later than one character give the program a delay loop (`MOVE.L #n,D0` / `SUBQ.L #1,D0` / `BNE.S`) and
  assert the edge read off the log against the last landing — never an assumed tick count.
- **A peer completes a character one character after the offer.** The ACIA loads its receive register at
  `offerAt + CharacterTicks` and refuses a second offer inside that window as a collision, so a row that polls
  the register a few hundred ticks after the offer reads `TDRE` alone and looks exactly like a model defect:
  read at offer + the part's own character time.
- **The boot may execute the instruction itself.** Witness the boot before promising a receiver is
  pair-neutral: EmuTOS runs its own `RESET` early in start-up, so a new receiver there restarts its state and
  can offer a byte into a part that is still unprogrammed (the reference's own unprogrammed-drop rule). The
  signature is a moved **digest** with an unmoved **stream**, desktop frame and `pops a frame` — quote all
  four in the bless ask, and never resolve it in the session.
- **A reference's reset path that delays its work is a reading, and the model follows it.** The IKBD's boot
  state arms a timer (502 000 cycles at 8 MHz) and the *same* handler both ends the reset-critical window and
  sends the version byte — so the window's length and the greeting's instant are one date, and the window is
  a span of silence, not bookkeeping. Model it that way or the ticket comes back: a window closed by the
  greeting's own transmission is a character long, a guest that writes its mouse commands 2 ms after the
  reset is then outside a window the real part still holds open, and the same shortcut silently shortens the
  **boot**, because a firmware that waits for the greeting waits 62 ms instead of 1.3.
  Three things ride the timer and each needs its own line: nothing leaves the part while it runs (refuse at
  the queue and count the refusal); the boot state's own answers (a stuck-key self-test's break codes) are
  *held*, not sent, and go out at the close ahead of the greeting; and the scan is fresh at expiry (`the
  previous-row table cleared`), so a key held across the reset is a **make** to the guest — which is why a
  desktop's Ctrl+Alt+Del reads break, greeting, make.
- **When the timer's length is the ticket, the boot pair moves and the folds are the owner's.** A firmware
  that waits for the greeting delays every frame after it: the desktop arrives a few frames later, both folds
  and their streams move, and the wake chains move in opposite directions (the run's tail is a different
  phase, and the two chains weigh the boot and the desktop's idle differently). Present the four numbers
  (desktop frame, digest, stream, pops a frame) per tube, re-bless with the ladder's own bisect, and ask for
  the word — then write the word into the shape script's own comment and the census row so the next session
  inherits a settled bar rather than a question.
- **A level wire's release cannot be a queued write.** `/RESET` is a wired-OR, so its value at the release is
  the OR of both drivers' lanes *at that instant* — a queued record carries a value computed when it was
  queued, so a guest asserting inside the host's hold (or releasing after the host's release) gets the wrong
  edge, and the lanes go stale until the record lands. Landed shape (`#239`): the machine's verb asserts,
  `Engine.Run(releaseAt)` while both lanes are still real, then releases at the hold's last tick; the CPU's
  entry is a latch set at the release and sampled at the loop head as `_latched && !Pads.RESET` (the level is
  read only while a reset is pending, so a boot pays one bool a boundary).
- **A warm reset finds the vectors in low RAM, not at the image.** The pin clears the receivers and does not
  re-arm the ROM overlay, so `$000000` answers the low RAM — which the model mirrors from the image's first
  two longwords at provisioning (`Machine.LoadRom`, the oracle's *Mirror ROM boot vectors*). Without it the
  part re-enters at a zeroed vector, executes garbage and halts: a warm reset that "does nothing" on the page
  is this row, not the reset's.
- **The engine is single-threaded; the shell is not.** A host that ticks the machine on a timer *and* runs a
  page's verb on the socket's thread corrupts the queue (symptom: instructions frozen, `PC` at a nonsense
  address, no exception). Serialise every engine advance at the object that owns the machine, and assert a
  verb that steps the machine takes that lock.
- **A queued record lands at its own instant, and `MachineTime` lags `t`.** `Engine.Run(t)` stops at the last
  *drained event*, not at `t`, so after a verb that queues a record (a release dated a hold ahead) the next
  bound written `MachineTime + n` can fall **before** the record you are waiting for — the row then samples a
  machine that never reached it and reads like a model defect (a reset whose `PC`/`SR` never moved). Bound the
  next run from the record's own instant (`asserted + HoldTicks + n`), never from `MachineTime`, and when the
  machine is idle or `STOP`ped during the hold `MachineTime` may not move at all.
- **A bench whose program begins with the instruction under test re-enters itself.** A host reset re-enters at
  the vector's `PC`, so `RESET; STOP` at `$100` executes the instruction again 496 ticks later and the wire's
  record count doubles: assert the *first* pair (and say the later pair is the program's own), or replace the
  program under a stopped part (`WriteProgram`) so the row proves the re-entry instead of counting records it
  cannot bound.
