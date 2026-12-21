# The keyboard link — the 6850, the IKBD behind it, and the resolver's join

Load this when building or wiring `Controllers` (`$FFFC00`/`$FFFC02` and the keyboard processor behind
it), or when a ticket asks what a keyboard model must own. The repo's own evidence, in reading order:
`research/ikbd-implementation.md` (§3 the turn-taking walk, §4 the command table, §5 the packets, §6 the
matrix, §7 the link priced, §8 what the model owns), `research/standard-parts-implementation.md` §5 (the
pins, which chip is which, ÷64 vs ÷16), `design/virtual-chips.md` §7 and `design/subsystems-spec.md` §1
(the Controllers row), `design/emulator-limitations.md` §7 (K1, K3, K4) and G5 (the paddle law).

## The pinned facts

- **`U201` is the keyboard ACIA**, `$FFFC00` status/control and `$FFFC02` data (the odd addresses mirror);
  `U200` is MIDI at `$FFFC04`/`$FFFC06`. Settled by Atari's own diagnostic (500 kHz on `U201` pin 3), not by
  the parts list, whose "MIDI"/"RS-232" labels are wrong twice over.
- **EmuTOS programs it twice**: master reset, then
  `ACIA_RIE | ACIA_RLTID | ACIA_DIV64 | ACIA_D8N1S` — `$03` then **`$96`**
  (`roms/emutos-1.4/src/bios/acia.h:21-47`, `ikbd.c:1064-1072`). A status read immediately after the master
  reset answers `$02`, the one emulator-visible fact the reset carries.
- **The status byte is the datasheet's**: 0 `RDRF`, 1 `TDRE`, 2 `DCD`, 3 `CTS`, 4 `FE`, 5 `OVRN`, 6 `PE`,
  7 `IRQ`. Bit 7 **mirrors the open-drain pin**, which is a level held while a cause is present and enabled —
  never a pulse.
- **One character is ten bits** (start, eight data, stop) at 128 µs = **1.28 ms = 40 960 ticks** of the
  32 MHz oscillator; the line carries 781.25 bytes a second. A three-byte mouse record is 3.84 ms, so at most
  260 records a second and six queued records is 23 ms of lag.
- **`IRQ` reaches `GPIP4`, which is MFP source 6** (channels 0–3 are `GPIP0`–`3`, then 4→6, 5→7, 6→14,
  7→15). Both ACIAs' `IRQ` are wired-OR onto that one line, so Controllers owes the **level and its changes**
  and the MFP's `AER`/`DDR` edge rule decides whether a change becomes pending.
- **The firmware's two buffers**: the command buffer is **7 usable of 8** (a byte arriving at 7 is refused —
  the newest is lost and the partial command abandoned); the event/reply ring is **21 cells, 20 usable**,
  because the store test is `needed >= free`, so a report that does not fit is dropped **whole**.
- **The port block is Controllers'**: `$FF9200`/`$FF9202` (joypad fire buttons, and DIP switches on later
  models — **word access only**), `$FF9211`–`$FF9217` (analogue pads), `$FF9220`/`$FF9222` (light pen). The
  Microwire registers are `$FF8922`/`$FF8924` and are Sound's; a `$FF92xx` extent test labelled "Microwire"
  is a retired label and routes the block to the wrong chip.

## The three shapes a keyboard model can take, and the evidence for each

| shape | cost | what it gains and loses |
|---|---|---|
| documented behaviour in `Controllers` (a command table keyed on byte+count, the reset answer, the packet families, the ring and the command buffer, paced by the ACIA) | a session of code plus a check | every quirk the ST can observe is the document's; the matrix, the scan cadence (K1) and the reset window (K4) are **not** modelled and are recorded as model choices |
| a 6801-family core running Atari's 4 kB mask ROM | a second CPU plus its scheduling | exact by construction; but the ROM is Atari's, present only inside Steem's vendored distribution, and making it a required asset is the act the TOS policy refuses |
| a scripted byte stream (reset answer + make/break, the set-up writes swallowed) | least | types at the desktop; no mouse record at all, and the ring, the buffer and the pacing have nothing to attach to |

**The strongest oracle chose the first**, and its header says so in one sentence: Hatari's `ikbd.c` models
the ROM's behaviour "due to lack of real HD6301 emulation", and the file is the disassembly's analysis turned
into code. Quote that sentence when the choice is challenged — it is more persuasive than any cost argument.

## What Hatari's file does, value by value

Open `hatari/src/ikbd.c` before pricing any row of a keyboard model: it answers four of them outright, and
one answer is not what a first reading of the study predicts.

| the value | Hatari | where |
|---|---|---|
| the reset answer | `IKBD_RESET_CYCLES` = **502 000** 68000 cycles (≈62.8 ms) after the command, then `$F1` with a `IKBD_Delay_Random(0, 3000)` jitter; bytes a producer tries to send during the window are dropped | `:108`, `:637-651`, `:1022-1028` |
| the matrix scan (K1) | **no scan at all**: `IKBD_PressSTKey` writes the scancode into the ring on the host event; the only "debounce" in the file is a fast-forward key-repeat helper | `:1743-1765`, `:2834-2866` |
| the reset window (K4) | **a general rule, not the four published pairs**: `bDuringResetCriticalTime` set at the reset and cleared by the timer above, plus two latches — `$08` inside the window records "mouse was enabled", and "both disabled inside the window" re-enables relative mouse *and* joystick (`bBothMouseAndJoy`) | `:596`, `:637-651`, `:1822-1848`, `:1960-1968` |
| the clock | `Clock[6]` packed BCD; `$1B` ignores a non-BCD byte; `$1C` answers `$FC`+6; incremented per VBL; **does not tick until month ≠ 0**; a cold reset clears it and a warm one keeps it | `:204-248`, `:1100-1195`, `:2384-2460` |

Three rules ride with the rows and are cheap enough to copy even in a model that rules the scan out:

- **A byte cannot leave the keyboard before the host has programmed the ACIA** (`Clock_Divider == 0` →
  dropped, `:1029-1035`), and **nothing is transmitted during the reset window** (`:1022-1028`) — without
  both, a boot's `$F1` can arrive before the operating system writes its control byte.
- **Joystick-monitoring mode stops key reports** (`:1743-1748`), and fire-button monitoring stops everything
  else (`:1491-1510`) — the protocol's own rule, and what `$17`/`$18` mean.
- **Hatari substitutes a 150 000-cycle (≈18.75 ms) auto-send for the scan pass it does not model**, started
  only after the twentieth VBL (`:612-617`, `:1790-1817`). That one is a divergence to **record, not copy**:
  a model that reports at the event's instant is more immediate than the oracle, and saying so is the finding.

## Traps

- **The character resolver's join is not in the layout data.** A per-image layout is three 128-byte tables
  indexed by **position** (unshifted, shifted, Caps) plus an Alt list; character→position is therefore an
  inverse lookup, and it needs a **position→block table** (main block vs keypad) before it can choose: a `1`
  exists on both, and without the block the wrong key gets typed. Witness for the table: Hatari's
  `src/sdl/keymap.c:199-217` keypad arms — digits `$67`–`$70`, `.` `$71`, Return `$72`, `/` `$65`, `*` `$66`,
  `-` `$4A`, `+` `$4E`, `(` `$63`, `)` `$64` — **eighteen positions, and `=` `$61` is not one of them**: the
  nineteenth arm (`:218`, `SDLK_KP_EQUALS → $61`) names a *host* key, `$61` is Undo in the main block, and the
  ST's keypad has no `=`. The whole table is **95 rows (77 main + 18 keypad)**, not the design's 94 — the switch
  names 95 scan codes = 91 table bytes + the four modifiers `$1D`/`$2A`/`$36`/`$38`. **The Caps column is never
  searched** — it is what the machine prints when its own Caps latches, not an input state — and a table can
  carry Caps-only characters (the Czech EmuTOS caps row's accented capitals, the Swiss `Ü`): they must fall to
  the position rule, or the machine types the neighbouring key's character. **Built** (#148):
  `TheST.Emulator/Input/` — `KeyboardLayouts`, `KeyboardPositions`, `KeyResolver` (`Press`/`Release` with a
  per-key Shift wrapper and `ReleaseAll`), `check-resolver` over all 22 layouts. A resolver byte is a *wire*
  byte (break = make | `$80`) while `Controllers.Press`/`Release` takes the make code, so the wiring maps
  `b < $80 → Press(b)`, `b >= $80 → Release(b & $7F)` and asserts `UnknownKeys == 0`.
- **The two accepted TOS `se` images disagree in six shifted positions**, so a resolver is per **image**, never
  per language; and one accepted image prints no code above `$7F` in any state, so its accented letters must
  fall to the position rule rather than a neighbouring layout.
- **The boot probes the link before anything is behind it, and the probe costs the wiring stage its digest.**
  EmuTOS writes `$03` then `$96` to the control register, then `ikbd_reset` writes `$80` then `$01` to the
  data register with a `TDRE` poll between them (a Debug probe on the 2026-12-02 tree read `$FFFC00 ← $03`,
  a status read, `$FFFC02 ← $80`, `$FFFC02 ← $01`, and `$FFFC04 ← $03` for MIDI). With the datasheet's `TDRE`
  (set one bit after the write, Hatari `ACIA_Clock_TX`) the second write spins a bit (~4 096 ticks) instead of
  a character (40 960), so the CPU's poll stream and instruction timing move even though the two bytes still
  reach the IKBD one character apart: **building the part is test-path only and the boot pair is unchanged;
  wiring it into `Machine` moves the pair** and owes the owner the re-bless with both shas. Do not keep the
  pair still by latching `TDRE` — that is the stub's answer, and the part's own check fails it.
- **A CPU-visible poll-latency fix moves the guest's boot through unrelated races.** Changing how long a
  status bit stays clear shifts when the guest issues its next write, which can flip a timeout choice far
  from the device: on EmuTOS the faster `TDRE` moved `frames_to_desktop` by 74 frames because a floppy
  probe's motor-state race switched between its 1.5 s and 3 s timeout, moved the SCU/MFP boot chains, and
  made a boot-observation check (`drive-sound`'s disk-less EmuTOS boot waiting for `motor-off` inside a
  1 200-frame window) read red while TOS 1.62's boot was unchanged. Measure the parent and the branch boots,
  list every check that observes a boot before calling the fix done, and change boot-observation windows only
  with the owner's pair bless — never read the moved desktop frame as a regression in the new law.
- **A neighbouring check can depend on the defect being fixed.** The memory-load `$20` data phase filled
  the command buffer in the old model, so the buffer-bound row used it as its fixture; once the data phase
  is swallowed the row goes red for the right reason. Grep the existing checks for the path before editing
  it, and rewrite such a row to witness the corrected law (the widest command fills six slots and executes at
  the seventh), never delete it or keep a special case to satisfy it.
- **Nothing in the machine samples bits.** Pace bytes at character instants and latch `OVRN` against the load
  instant; a per-bit wake buys only the floating-line question (K3), which is unanswered anyway.
- **The reset answer's latency is a model choice, not a measurement**: the protocol allows 300 ms, TOS waits
  312 ms and ignores what arrives, EmuTOS reads until it sees `$F0`/`$F1` then drains 5 ms, and Hatari's
  ~63 ms is T3. A behaviour model with no self-test has no reason to be late; record the value it picks as a
  model choice with what would reopen it (a program that measures the handshake).
- **A quirk that lives in a window inherits that window from an unrelated choice.** With a one-character reset
  answer the reset window is 1.28 ms, so a title that writes its mouse command later is caught by an oracle
  whose reset answer takes 63 ms and missed here — the quirk's fidelity then hangs on a value chosen for a
  different reason. Record the coupling as its own open row with its probe (a timer between the reset command
  and the follow-up on a real machine) instead of silently narrowing the quirk or widening the window.
- **Repeats are TOS's, not the keyboard's** (300 ms then every 40 ms, re-emitted without asking the link), and
  a model that synthesises them passes every boot test and fails the first title that looks at the timing.

## Grading the link as the CPU sees it

A CPU-visible conformance suite for `Controllers` (the `check-controllers-cpu` shape) launches
`SystemControlUnit`, `Timers` and `Controllers` (which launches both ACIAs) with one `WorkloadDriver`, stages
all accesses before `Launch`, and sorts steps stably by instant with read-answer ordinals assigned **after**
the sort (or handles tied to step objects). Two harness rules prevent false model findings:

- **Leave ≥500 ticks between a boundary observation and the event on either side.** The SCU answers a bus
  cycle at `AckStrobe(assertion)` (assertion rounded up to the 16-tick bus grid plus the 8-tick external slot,
  up to ~55 ticks later), and `WorkloadDriver` sets its own clock to that answer instant. A later step staged
  only 1–20 ticks after a previous access therefore executes at the previous answer's clock, and a status
  read staged at `event − 1` can observe `event`. A `±1` boundary read is invalid here; stage at `event ± 500`
  (safe for ÷16's 10 240-tick character and the 1 408-tick column) or poll every 2 048–4 096 ticks. The
  status/data pair helper reads status then data at the same instant with the +500 margin, so status sees the
  pre-read state and data clears RDRF/OVRN for the next byte; never stage a poll after `RunTo` has launched
  the driver (later steps are ignored or throw inside the unawaited coroutine).
- **Run the board past its last staged access, and stage every helper before the first `RunTo`.** The
  driver returns from a read only after `AckStrobe` answers it; a `RunTo(lastReadInstant)` can stop before
  that answer exists, leaving handle ordinals out of range (or zero answers). Give the final run its ack
  margin (a few thousand ticks, e.g. `instant + 16 384`), and never stage a poll/read helper after `RunTo`
  has launched the driver — those steps execute never and their handles answer `-1`.
- **Assert deltas/streams where a model may legally split.** A 300-count move behind a busy output ring is
  several records (the ring drains at 10 bits per character while the decoder accumulates per column); sum
  the signed deltas and check the record headers, not one packet. Likewise a four-count move can be a 1-count
  record plus a 3-count record depending on when the ring empties.

Pin these ROM/datasheet rules when auditing the path (each is a row in that check):

- **ACIA timing is the part's, in both directions and both word lengths.** TDRE clears on a data write and
  sets when TDR moves to TSR (~one bit time), not at the end of the 10-bit character (Hatari
  `ACIA_Clock_TX`/`ACIA_Prepare_TX`; Steem holds it for a character). The control register's word-select
  field sets the character length: `7E2` is 11 bits = 45 056 ticks at ÷64, `8N1` is 10 bits = 40 960 ticks.
  The divide field paces **both** TX and RX: ÷16 is 10 240 ticks each way, ÷1 is 640. A second data write while
  TDRE is clear overwrites the one pending TDR byte; do not queue two characters. A write *after* TDRE returns,
  while the character just moved to the shift register is still on the wire, is the TDR's double-buffer case:
  it waits behind that character and reaches the peer one character later, so the sink serializes arrivals at
  least one `CharacterTicks` apart. Without that wait a poll loop (EmuTOS writes `$01` one bit after `$80`)
  launches the next byte one bit after the previous one and the peer's receive collision guard drops it — the
  reset handshake silently loses its parameter and the boot stalls or delays. Master reset clears the
  programmed divider until CR is rewritten and leaves the old data-register byte readable (Hatari keeps RDR;
  Steem clears it). Status after reset is `$02` on both ACIAs. OVRN sets at the loss instant and clears on the
  RDR read; Hatari/Steem delay showing the OVRN bit until RDR is read.
- **Reset and status are observables.** `$80 $01` opens a **502 000 CPU-clock** reset window (2 008 000 ticks)
  that closes by sending `$F1` one character later; replies generated inside the window are dropped. Stuck-key
  breaks precede `$F1` (ROM; Steem sends `$F1` first, Hatari omits them). Inside-window `$08/$14`,
  `$12/$1A` and `$12/$14` latches keep both mouse and stick reporting; outside the window `$14` turns port 0
  into a stick. An ACIA master reset and the `$80` warm reset both keep the IKBD clock; cold reset clears it.
  The clock's tick phase is set by `$1B` (the ROM writes 1000 into the millisecond counter `$80`), not by a
  free-running boundary; month 0 freezes it. BCD validation accepts only valid nibbles (`$2A` ignored whole;
  valid out-of-range values such as `$30` store; Steem repairs/clamps instead). Rollover carries at BCD
  limits: month/day wrap to 1, time cells to 0, February leap rule per the ROM table; a naive `value < limit`
  check or wrapping day/month to 0 is wrong.
- **Command semantics that are easy to get backwards.** `$0B` takes **XThreshold then YThreshold** (not
  axis+value). A zero threshold must not make the record builder spin on a zero delta — guard the loop when
  both deltas are 0, or the engine hangs. `$13` pauses output and `$11` resumes it (the scanner keeps
  running and queues; consuming both as NOPs is wrong). `$16` is ignored while joysticks are disabled (`$1A`);
  `$0D` is answered only in absolute mode (C9 mode bits); Steem and the ROM guard both, Hatari does not.
  The status family occupies only `$87–$8C`, `$8F`, `$90`, `$92`, `$94`, `$95`, `$99`, `$9A`; every answer is
  eight bytes, `$F6` + opcode + stored parameters + zero padding, and the table's gaps
  (`$8D/$8E/$91/$93/$96/$97/$98`) are silent. `$1B` is six packed-BCD cells; `$1C` answers `$FC` + them.
  `$20` consumes three parameters then a count byte (`& 0x7F`) of data bytes that must be dropped without
  entering the command buffer; `$21`/`$22` are the documented silent stub in our model (ROM returns
  `$F6 $20` + 6 RAM bytes / executes; Hatari and Steem emulate them). `$20`'s data phase must still leave the
  parser aligned (`$1C` afterwards answers `$FC`).
- **Pointer/stick/port facts.** `$F8|buttons` header low bits are `right = 1`, `left = 2`; `$0F` negates ΔY,
  `$10` reports host-down as positive. `$17` monitoring sends a two-byte pair at the rate parameter
  (hundredths of a second; 10 ms = 320 000 ticks); `$18` samples the trigger eight times per byte at
  `CharacterTicks/8` (Hatari stubs it, Steem sends six bytes per VBL). Keyboard make/break is emitted at
  column passes (15 columns × 1 408 ticks; Return's cell is column 12); a held key makes at its column pass
  and breaks at the next same-column pass after release. `$FF9200/$FF9202` are word-only and fault byte
  accesses; `$FF9211/13/15/17` answer neutral `$24` and ignore writes; unassigned `$FF92xx` cells answer `$FF`;
  `$FF9220/$FF9222` answer `$0000` on a word and fault a byte (Steem decodes paddles at even addresses and
  returns `$FBFE` for the pen).
- **TX timing and the boot shift.** `TDRE` returns one bit after a write (`write + 4 096` ticks at ÷64), and a
  write while `TDRE` is clear overwrites the pending byte in place (same deadline and origin). Character time
  is the word-select frame: 40 960 (8N1 ÷64), 45 056 (7E2 ÷64, eleven bits), 10 240 (÷16), 640 (÷1); the
  word-select byte `0x14` = 8N1. A write arriving while the previous character is still on the wire must be
  held one character behind it (the TDR buffer's wait): EmuTOS's `ikbd_writeb` writes the next byte on
  `TDRE`'s return, and without that hold the byte collides at the IKBD's `Receive` (a second offer before
  `_loadAt` is dropped). Changing `TDRE` from one character to one bit legitimately moves TOS's boot:
  EmuTOS polls `TDRE` per IKBD byte, its floppy probe's `MOTORON`/`MOTOROFF` timeout branch flips, colour
  desktop 864 → 938, motor-off <1200 → frame 1239, SCU/MFP boot chains diverge in frames (6, 12], mono
  desktop stays 929 with digest/stream moved. The owner blesses the pair and the chains; widen boot-observation
  windows (`check-drive-sound` 1200 → 1600).
