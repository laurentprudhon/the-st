# The input path — the 6850, the IKBD behind it, and the resolver

Ticket [#21](https://github.com/laurentprudhon/the-st/issues/21). This document is the machine side of
the input path: the keyboard ACIA as a part, what answers behind it, the two buffers the firmware owns,
the byte pacing of the wire, and the resolver that turns a host character into the make and break bytes
an image's own table says. It is the counterpart of [ADR 0017](../docs/adr/0017-how-the-host-becomes-the-machine.md),
which fixes what the *host* does and hands this ticket the far side in its §7: *"the IKBD's ring and drop
rules, the link's byte timing, the ACIA's one-byte buffer and overrun, and the command sink."*

> **Status — settled, ready for the build.** Every question this ticket put is answered and quoted where it
> is used: §3 (`Controllers` carries a behaviour model, Hatari's method, the HD6301 deferred to
> [#143](https://github.com/laurentprudhon/the-st/issues/143)), §4 (one character at a time, both buffers
> modelled), §5 (the four model values, the reset window modelled, its length's coupling recorded). §1, §2,
> §6 and §7 are ADR 0017's, ADR 0016's, the study's and the board's, written down here so the build does not
> re-derive them.

Sources: `research/ikbd-implementation.md` (the protocol study, §-numbered below), `research/standard-parts-implementation.md`
§5 (the two ACIAs, the pins, the ÷64 and ÷16 arithmetic), `design/virtual-chips.md` §7 (Controllers),
`design/subsystems-spec.md` §1 (the register split), `design/crossings.md` §8 (the one crossing),
`design/emulator-limitations.md` §7 (K1, K3, K4), `research/keyboard-layouts.md` +
`research/keyboard-layouts.json` (the per-image tables the resolver compiles against), and the vendored
oracles: `hatari/src/ikbd.c`, `hatari/src/sdl/keymap.c`, `roms/emutos-1.4/src/bios/{ikbd,acia}.h`.

## 1. What crosses, and what is on each side

ADR 0017 §5 ends with the sentence this document starts from: *"Nothing in the Machine changes. It
receives make and break bytes and knows nothing about characters."* So the boundary is:

| what the host has | what crosses | what the machine sees |
|---|---|---|
| a character, resolved by the host's own layout and composition, plus the physical key's block | a **scancode** and the shift state its image's table requires | a make byte, then its break, on the wire |
| a key with no character — an arrow, a function key, a modifier | a **scancode**, by position | the same two bytes |
| pointer motion in window pixels and the two buttons | a **count pair** per emulated pixel, fraction carried (ADR 0017 §3.4) | `$F8`-family records |
| a pad's four directions and its fire buttons | the port's **four switch lines and two fire lines** | either IKBD `$FE`/`$FF` records or the joypad register, per §8 |

Three consequences are design constraints, not commentary:

- **The machine never reads a clock the host owns.** The host *offers* events; the machine owns the
  instants (§7).
- **The mapping is the image's and is read once, before the first fetch** (ADR 0017 §3.2). The resolver of
  §6 is constructed from the image, not consulted per keystroke with a fallback.
- **Controllers owns both ends of the wire** — `U201` and the IKBD behind it — because the far end has no
  board symbol and no timeline of its own: it is driven by the ACIA's writes and by what the host says the
  keyboard is doing (`design/virtual-chips.md` §7, 2026-11-28 correction).

## 2. The ACIA, as a part

`U201` is an MC6850 at `$FFFC00` (status read / control write) and `$FFFC02` (data), the odd addresses
mirroring it. Its clock is `KHZ500` ÷ 64 → **7 812.5 baud**, 8N1 (`research/standard-parts-implementation.md`
§5.1–§5.3; the board settles which chip is which: Atari's own diagnostic names `U201`'s pin 3 as the
500 kHz receive clock).

1. **The control register's low two bits are a field with a fourth state**: `00` ÷1, `01` ÷16, `10` ÷64,
   `11` master reset. The 6850 has no reset pin, so a bus write is its only reset. EmuTOS writes the
   register twice — `ACIA_RESET` (`$03`), then `ACIA_RIE | ACIA_RLTID | ACIA_DIV64 | ACIA_D8N1S` = **`$96`**
   (`roms/emutos-1.4/src/bios/acia.h:21-47`, `ikbd.c:1064-1072`). A status read immediately after the
   master reset answers `$02` (`TDRE` only), which is the one emulator-visible fact the reset carries
   (`hatari/src/ikbd.c`'s header records a demo depending on it).
2. **The status byte is the datasheet's**, not a shorthand: bit 0 `RDRF`, 1 `TDRE`, 2 `DCD`, 3 `CTS`,
   4 `FE`, 5 `OVRN`, 6 `PE`, 7 `IRQ`. Bit 7 **mirrors the pin**, and the pin is a level that stays low
   while a cause is present and enabled — it is not a pulse.
3. **The receive register holds one byte.** A word arriving while the register is full is **lost** and
   `OVRN` sets; the register keeps its old byte. `CTS` and `DCD` are tied low on this board, so neither
   ever applies (§5.2; `research/ikbd-implementation.md` §7.2).
4. **`IRQ` reaches `GPIP4`, which is MFP source 6, shared with MIDI's `IRQ` through one wired-OR**
   (ticket #28's comment on #21: *"the keyboard ACIA's interrupt (`N6850`) reaches `GPIP` bit 4, which is
   source 6 in the MFP's encoder (not source 4)"*). What Controllers owes is therefore the **level and its
   changes**; whether a change becomes a pending bit is the MFP's `AER`/`DDR` edge rule, already built
   (`src/TheST.Machine/Chips/TimersAndEvents.cs`, the `GPIP` input path from #137).

**The second ACIA is a second instance, not a special case.** `U200` is MIDI: the same part, ÷16 on the
same 500 kHz tap → 31 250 baud, at `$FFFC04`/`$FFFC06`. MIDI is out of scope on the map, but the decode
must not lie about it, and a model with one `Acia6850` class in it should not carry an `if` for the other
chip. So: **two instances of one class, each with a peer; the keyboard's peer is the IKBD of §3, MIDI's
peer is nobody.** A peer that never transmits is exactly the stub's behaviour today (`TDRE` set, `RDRF`
clear), and it earns the class rather than an exception. The wired-OR on `GPIP4` then has a real second
driver that is simply always idle — which is also the state a machine with no MIDI cable in it is in.

**Pacing is one character at a time, in both directions.** A character is ten bits — start, eight data,
stop — so **1.28 ms = 40 960 ticks** of the 32 MHz oscillator, and the line carries at most 781.25 bytes a
second. `TDRE` comes back one character after a byte is written (the shift register is not modelled, the
character is: see §5.1 for the question that fixes this), the receive register loads one character after
the peer starts sending, and `OVRN` is latched against the load instant. Nothing in the machine samples
bits: the bit cells decide *when a byte exists*, never what it means.

## 3. What answers behind the ACIA

> **Ruling — owner, 2026-12-01, on this ticket's question 1**, quoted: *"if we want to be true to our
> mission of a real atari STE simulation, we should simulate the HD6301 at the same level of fidelity as
> the 68000. but it would be a really big job, and it would dilute my attention AND the attention of the
> end user who will the study the machine architecture. and there is the question of the ROM intellectual
> property. So i decide that we should take option 1 here, and defer a full emulation to a later version of
> the-st emulator. in the meantime, follow the Hatari approach."*

So `Controllers` carries a **behaviour model of the documented protocol** — the option the study's §8
already priced as the minimum — written the way Hatari writes it: its own header states the method, *"Due
to lack of real HD6301 emulation, those commands are handled by functionally equivalent code that tries to
be as close as possible to a real HD6301"*, and its `ikbd.c` is the ROM's analysis turned into code. What
we copy is the method and the shape of the model (a command decoder keyed on counts, a report generator,
the ring), never its code: the facts come from Atari's protocol document and the ROM disassembly
(`research/ikbd-implementation.md`), which is the tree's own evidence.

**The defer, stated so it stays reversible.** The full HD6301 — a 6801-family core running Atari's 4 kB
mask ROM, at the 68000's fidelity — is out of *this* version and is not an exclusion: it is filed as
[DEFER — IKBD: emulate the HD6301 and its firmware](https://github.com/laurentprudhon/the-st/issues/143)
with its reversal condition (a title in the validation ladder that loads or executes 6301 code, or the
owner's own word). What the model ships, what it stubs, and what the defer leaves behind:

| | what it is |
|---|---|
| **shipped (the compatibility floor)** | the ACIA as a part (§2), the reset handshake, the command sink with its counts, both packet families, the two buffers (§4), the byte pacing (§2) |
| **stubbed, and how** | `$20`/`$21`/`$22` (load, read and execute controller RAM) answer **nothing** — with no core there is no RAM to read and no code to run, and silence is the protocol's own failure mode (§4.4), not a fabricated zero |
| **left behind as model choices** | the matrix scan period (K1), the reset window (K4) and the floating-line question (K3) — §5, each with its probe still in the register |

Two costs are accepted with the ruling and are named here so a later reader can weigh them: **a program
that ships its own 6301 code does not run**, and the reports a real keyboard produces reach the wire at
the host event's instant rather than at the next matrix column's pass (§5.2). Neither is observable in a
desktop boot, and both are the price of the deferral rather than defects.

## 4. The command sink, the packets, and the two buffers

> **Ruling — owner, 2026-12-01, on this ticket's question 2**: *"ok with your recommendation"*, on a
> question whose recommendation was stated as **two halves under one answer** — (a) pace the wire one
> character at a time in both directions, (b) model both of the firmware's buffers with their own drop
> rules. Taken as: **40 960 ticks a character each way, the 7-usable command buffer, the 21-cell / 20-usable
> output ring, and no bit-level modelling** (the smallest time unit on this wire is a character; the bit
> cells, the start-bit sync and framing detection are not modelled, and K3 stays open).

**What it answers.** The table is `research/ikbd-implementation.md` §4.1, twenty-odd rows keyed on
parameters. The model answers exactly where the protocol answers and is silent where it is silent:

| the command | the answer | why the model owes it |
|---|---|---|
| `$80 $01` | `$F1` | the boot's only handshake (`ikbd.c:1032-1053`) |
| `$12`, `$08`, `$0B xx xx`, `$0F`/`$10`, `$07 xx` | **nothing** | the desktop's set-up is silent writes (§4.5); a sink that consumes their counts is the whole reason the parser stays aligned |
| `$0D` | `$F7` + 5 | a program in absolute mode asks |
| `$16` | `$FD` + 2 | the joystick's interrogation |
| `$1C` | `$FC` + 6 | the clock, if §5.3 models it |
| `$87`–`$9A` | `$F6` + 7, padded | the status family: the reply minus its header is re-sendable by construction |
| `$20`, `$21`, `$22` | **nothing** | they are the door into the 6301: with no core there is no RAM to read and no code to run, and silence is the protocol's own failure mode (§4.4) |
| every other byte | nothing | NOPs by the document's own rule |

**What it sends unprompted.** Make and break for a key; the three-byte mouse record with the button bits
in the header's low two and the Y origin as the image set it (`$0F`/`$10`); the two-byte joystick record
when a pad is plugged into a port and event reporting is on. Not repeats (TOS owns them, §6.5), not a
matrix scan (the model owns the packets, not the part).

**The two buffers.** The firmware's own depths, from the ROM, both modelled (the ruling above):

| buffer | depth | the rule |
|---|---|---|
| commands | **7 usable** of 8 | the receive routine refuses a byte at 7 — the **newest** byte is dropped and the partial command is abandoned |
| events and replies | **21 cells, 20 usable** | the store test is `needed >= free`, so a record is written only if it fits with one byte spare, and a report that does not fit is dropped **whole** |

Three-byte mouse records mean at most six queued reports, so a burst of six is 23 ms behind the hand that
caused it (`research/ikbd-implementation.md` §7.4–§7.5) — the only *visible* consequence of the ring, and
the reason it is worth modelling at all.

## 5. The model values the register carries

> **Ruling — owner, 2026-12-01, on this ticket's question 3**: *"Q3. ok with your recommendations, but
> check what hatari does here"*. Taken as the four values below **and** the check it asks for: §5.5 is
> `hatari/src/ikbd.c` row by row, and it changed one row's picture — §5.3 is re-posed rather than flipped,
> because the ruling accepted "not modelled" on a premise the check weakens.

Each value lands in `design/emulator-limitations.md` §7 as a dated **model choice**, never as a hardware
fact, with the probe that would settle it.

### 5.1 The reset answer's latency — one character

The protocol allows 300 ms; EmuTOS waits in 300 ms steps and then drains 5 ms (`bios/ikbd.c:1041-1053`).
A behaviour model has no self-test to run, so the value is derived from the model itself: **the reply
queues behind one character** (§2), ≈1.3 ms. Nothing in a boot can tell that apart from Hatari's 63 ms; a
program that measured the handshake could, and no title in the corpus does.

### 5.2 The matrix scan period (K1) — not modelled

The model owns the packets, not the part (§3). The row stays open in the register with its bound
(0.7–5 ms a pass) and its probe (a scope on `DR1`): the fact is a hardware fact whether or not a model
needs it. What the choice costs is written down — a key's report reaches the wire at the host event's
instant, not at the next column pass, so a burst can be a few hundred microseconds early.

### 5.3 The reset window (K4) — modelled, as two latches inside the reset's own window

> **Ruling — owner, 2026-12-01, on this ticket's question 4**: *"model it"*, after the check of §5.5 showed
> that Hatari does not implement four special cases but a general rule.

What the model does, in Hatari's shape and with our own window:

- the window is **the reset's own**: it opens when `$80 $01` is consumed and closes when `$F1` leaves —
  §5.1's one character, not Hatari's 502 000 cycles;
- **`$08` inside the window** latches *mouse was enabled during the reset*;
- **`$12` inside the window** latches *mouse was disabled during the reset*; with `$14`/`$1A` in the same
  window the two together mean *both reporting modes were turned off during the reset* — and the firmware
  then turns relative mouse **and** joystick reporting back on, reporting the buttons inside the mouse
  record (`$F8`'s low two bits) and the stick as `$FE`/`$FF`;
- outside the window both commands mean exactly what the table says, which is the common case and the
  reason the quirk is invisible to a desktop boot.

What it costs: two booleans and the packet selector's reading of them — fifteen lines, and the reversal is
one `if`. What it buys: *Barbarian* and *Hammerfist* (Hatari's two named cases, `ikbd.c:167-174`) get the
reports the real machine gives them rather than silence.

**The coupling this ruling creates, written down so it is not discovered as a bug.** The window's *length*
on real hardware is K4 and still open, and ours is now inherited from §5.1's one-character answer to a
different question. A title that writes its mouse command later than 1.28 ms after the reset would be
caught by Hatari (63 ms) and missed here. So the register carries **two rows**, not one: the quirk
(`modelled, on Hatari's T3 rule`) and the window's length (`open`, probe: a real machine with a timer
between `$80 $01` and `$08`, sweeping the delay until the quirk stops firing). The second row is what says
whether our window is short or Hatari's is long.

### 5.4 The machine's time-of-day clock — modelled

`$1B`/`$1C` answer from six packed-BCD cells ticked once a second off the machine's own clock: one wake a
second, no state anywhere else, and the clock is the one thing on the IKBD that survives a reset. The
command is in the table, the tick is the machine's clock, and a program that reads the clock gets an
answer that moves rather than silence.

### 5.5 What Hatari does, row by row

Read 2026-12-01 from `hatari/src/ikbd.c` (3 258 lines). Every entry is Hatari's own code, not a
recollection; the labels are the study's.

| value | what Hatari does | where | verdict |
|---|---|---|---|
| the reset answer's latency | waits `IKBD_RESET_CYCLES` = **502 000** 68000 cycles (≈62.8 ms) after the command, then sends `IKBD_ROM_VERSION` = `$F1` with a `IKBD_Delay_Random(0, 3000)` jitter; bytes the model's own producers try to send during the window are **dropped** | `:108`, `:637-651`, `:1022-1028` | **agrees in shape, disagrees in value**: Hatari models the self-test the ruling removes, and its 502 000 is its own choice (the comment dates it, it does not measure it). Our one character stands; the row is a model choice on both sides, and the divergence is *ours is derived from the model, theirs from the ROM's test*. |
| the matrix scan (K1) | **no scan at all**: `IKBD_PressSTKey` writes the scancode into the output ring on the host event, and the only debounce in the file is a fast-forward helper for key repeat | `:1743-1765`, `:2834-2866` | **agrees**: K1 not modelled, and Hatari's file is the precedent. Two of its behaviours ride with it and the model copies them: joystick-monitoring mode **suppresses key reports** (`:1746`), and a press that finds no room in the ring is dropped rather than held (`:1757`, `IKBD_OutputBuffer_CheckFreeCount ( 1 )`). |
| the reset window (K4) | **modelled as two latches inside a window**, not as the four pairs — see §5.3 | `:596`, `:637-651`, `:1822-1848`, `:1960-1968` | **disagrees**, and the disagreement is worth a ruling: Hatari has a *general rule* (both-disabled-during-reset → both re-enabled), so "invent a rule from four observations" no longer describes the choice. |
| the time-of-day clock | **modelled**: `Clock[6]` as packed BCD, `$1B` takes six bytes and ignores a non-BCD one, `$1C` answers `$FC` + six, the clock is **cleared on a cold reset and kept on a warm one**, and it **does not tick until month ≠ 0** | `:204-205`, `:247-248`, `:319-322`, `:533-560`, `:1100-1195`, `:2384-2460` | **agrees on the shape**, and adds three facts the study did not have, all copied into our model as `T3`: the month guard, "cold clears / warm keeps", and the tick's own carrier — Hatari accumulates `Clock_micro` per VBL (`:1138-1143`), which is its approximation of the part's 1 ms output compare; ours is arithmetic on the machine's clock, which is the same value without the approximation. |

### 5.6 What the check adds to the model beyond the four rows

Four rules no ruling has yet covered, read out of the same file, each `T3` and each cheap:

1. **A byte cannot leave the IKBD before the host programs the ACIA.** Hatari drops a byte whose ACIA has
   no divisor yet (`pACIA_IKBD->Clock_Divider == 0`, `:1029-1035`) — the comment says "ikbd acia not
   initialized, can't send byte". A model that queues bytes into the ACIA regardless would let a boot's
   `$F1` arrive before TOS wrote `$96`.
2. **Nothing is transmitted during the reset window at all** (`:1022-1028`) — the same early return, one
   gate earlier. Copying §5.1's one-character window makes this a two-line rule.
3. **Joystick-monitoring mode stops key reports** (`:1743-1748`), and fire-button monitoring stops
   everything else (`$18`: `:1491-1510`) — the protocol's own §3.3 rule 13, which the model needs anyway
   for `$17`/`$18` to mean anything.
4. **Mouse and joystick packets are generated on a cadence, not on the event**: Hatari's auto-send runs
   every `150 000` cycles (≈18.75 ms, `:612-617`, `:1790-1812`) and only after the twentieth VBL
   (`:1813-1817`, "to avoid that TOS gets confused during its boot time"). This is Hatari's way of
   modelling the scan pass we ruled out, and it is the one place where our model is *more* immediate than
   an oracle: we send at the event's instant. Recorded, not copied — a 18.75 ms cadence is the thing
   §5.2's ruling removes.

## 6. The resolver — settled by ADR 0017, and this is the join

ADR 0017 §3.1–§3.3 decides the rule; #25 ships the data; this section is the arithmetic between them,
because the two documents never meet in one place.

**Inputs, read once per boot.** The image's layout and charset, from `research/keyboard-layouts.json`:
its `images` array gives the image's row (`os_conf` country, charset name, layout id, witness), and
`layouts` gives that layout's three 128-byte tables (`norm`, `shift`, `caps`), its Alt layer (a pair list
or a second full layer) and its dead lists. `charsets` gives the name → 128 codes → character table.

**The join, in the order the image's own decoder uses it** (`roms/emutos-1.4/src/bios/ikbd.c:580-680`,
`keytbl_<lang>_*` in `keyb_*.h`):

1. The host delivers a **character** and the **block** its physical key sits in (main, keypad).
2. Map the character to a **code in the image's charset** (identity for ASCII; the national block by the
   image's charset table; the ASCII fallback list for typographic variants — ADR 0017 §3.1's three
   policies).
3. Find the position: search the **unshifted** column for that code first, then **shifted**. The Caps
   column is **never searched** (ADR 0017 §3.2: it is what the machine prints when its own Caps latches).
   The block decides which of two matching positions wins — `1` exists on the main row and on the keypad,
   and the key's own block picks the right one; when the intended block has no match the main block's
   answer stands.
4. An **Alt layer** entry is consulted only if the character exists nowhere in the two columns and the
   host's chord carried Alt (ADR 0017 §3.3 step 4).
5. Emit: the make for the position, the break for it, with Shift **sent or released to match the entry**
   and restored afterwards if it differed from what the user holds (ADR 0017 §3.3 step 3). A key with no
   character goes by position and Shift passes through untouched.

**The block is a property of the position, and the layout data does not carry it.** `keyboard-layouts.json`
holds characters per position; which positions are keypad is a fact about the machine's keyboard. The
witness is already read: `hatari/src/sdl/keymap.c:199-218` groups the keypad's eighteen positions (digits
`$67`–`$70`, `.` `$71`, Return `$72`, `/` `$65`, `*` `$66`, `-` `$4A`, `+` `$4E`, `(` `$63`, `)` `$64`,
`=` `$61`), each named by the SDL key the switch arm carries, and the rest of the same switch names the
main block position by position. So #21's build ships **one table of position → block**, 94 entries, and it
is data with a witness rather than a heuristic. (ADR 0017 §3.5's four PC-less keys are positions too —
Help `$62`, Undo `$61` — and they are in that table by name.)

**Where it lives, and what it needs first.** In `TheST.Emulator` (ADR 0016; ADR 0017 §5), as a pure
function from (character, block, held modifiers) to the bytes to send. It needs the image's layout **before
the machine's first fetch**, and no TOS loader exists in the Emulator yet — the harness reads the image and
its `.sym` (`tools/validation-harness/BootCommand.cs`). So this ticket's build consumes a loader contract,
and the two-line shape it needs is: *image bytes → `os_conf` at `$1C` → country → layout id → charset*. That
read is ADR 0017 §3.2's, already ruled; whoever builds the loader (the host layer #12, or a task ticket of
its own) implements it against this paragraph, and the resolver never re-reads the image.

**Two facts the join must not lose**, both already in the data and both easy to throw away:

- **The two TOS `se` images disagree in six shifted positions** (`1.62-se-retail` vs `1.62-se-rebuild`,
  keypad `7 8 4 6 2 0`): both are accepted, so the resolver is per image and never per language.
- **`1.62-cz` prints no code above `$7F` in any state**: its accented letters are untypeable through the
  keyboard, and the resolver must find *no* position for `é` there and fall to the position rule rather
  than reach for a neighbouring layout.

## 7. Events, instants, and determinism

The rule is ADR 0017 §4.5 — *"the host offers events; the machine owns instants"* — and the mechanism is
the scheduler's, not a new one:

1. The host posts an event **between machine runs**: `Controllers.Post(in KeyboardEvent)`, a queue on the
   chip, no thread, no clock (`TheST.Machine` has no `System.IO` and no window — ADR 0016).
2. The event is stamped with **the machine's own drained instant** at the moment it is posted
   (`Math.Max(at, Engine.MachineTime)`, the engine's standing rule), never with a host timestamp. Nothing
   in the machine reads the host's clock.
3. At its next wake the chip **drains the queue in arrival order** and applies each event at the instant it
   was stamped: a keystroke becomes a make byte queued for the ring, and the ring's transmit moves the
   level on `N6850` one character at a time.
4. A run is therefore reproducible **given the same injection points** — which is what the harness needs:
   `check-controllers` posts its events at fixed ticks, and `boot --type "abc"` posts them at a fixed frame
   boundary. The digest of a typed boot is a measurement of the machine, not of the host's speed.

What the host may *not* do: write the ACIA's registers directly (that would bypass the pacing and the
ring), or hand the chip a byte without a block/position (that would be a character the machine cannot
type).

## 8. The port block, and the decode correction

`$FF9200`/`$FF9202` (joypad fire buttons and, on a MegaSTE, the DIP switches — **word access only**,
`hatari/src/joy.c:403-417`) and `$FF9211`/`$FF9213`/`$FF9215`/`$FF9217` (analogue pad positions) are
**Controllers'**, per `design/subsystems-spec.md` §1 and `design/partition-audit.md`'s address row. The
light pen's `$FF9220`/`$FF9222` are the same chip's.

> **Correction — 2026-12-01** (`src/TheST.Machine/Chips/SystemControlUnit.cs:866`, this session's reading).
> The decode sends **`$FF9200–$FF9217` to Sound**, with a comment calling that block "Microwire" — a label
> that predates the 2026-11-11 ruling that moved the Microwire registers to `$FF8922`/`$FF8924`. Sound's
> block is `$FF8800`–`$FF88FF` and `$FF8922`/`$FF8924`; the extent test's `0xFF9200 … 0xFF9217` arm is the
> joypad and the pads, and it belongs to Controllers. `$FF9220`/`$FF9222` decode nowhere at all. Nothing
> reads either block during a boot, so no digest moves — it is a decode fact the build corrects, and the
> correction is listed here rather than fixed in a comment so that a reader of the partition audit and a
> reader of the code meet the same sentence.

The block's own fidelity is bounded by the 2026-11-01 ruling recorded on this ticket: **`$FF9200`/`$FF9202`
are implemented, the mouse/joystick scan is implemented, and the ADC is stubbed** — reads answer a defined
value rather than a conversion, as `design/emulator-limitations.md` G5 already records. The pad's state
therefore has two views and one source: the IKBD's `$FE`/`$FF` records for a standard joystick, and the
joypad register's button bits for a pad, both fed from the same host pad state of §1's third row (ADR 0017
§3.7: the pad's socket is session state, defaulting to the second port).

## 9. Crossings and rates

`design/crossings.md` §8's row stands — one class-1 crossing, driver the keyboard, subscriber Controllers —
and this document only fills its rate, which the 2026-11-11 correction left as *"input only moves when the
user does"*:

| traffic | bytes | wakes (class 1) | ticks |
|---|---|---|---|
| a keystroke | 2 (make, break) | 2 | 2 × 40 960 |
| a mouse record | 3 | 3 | 3 × 40 960 |
| a pad event | 2 | 2 | 2 × 40 960 |
| a boot's handshake | 1 out, 1 in | 2 | 2 × 40 960 |
| idle | 0 | 0 | — |

A record burst is bounded by the ring, not by the model: six queued records is 23 ms of line. Nothing here
needs the FIFO, the leaf or a second wake shape.

## 10. What this document does not decide

- **What the host does** — the character, the counts, the socket: ADR 0017, all of it, and #12 owns the
  window that produces them.
- **The TOS 1.62 side of the handshake.** EmuTOS's reader is in the tree (§2); TOS 1.62's is the
  reconstruction's (`research/keyboard-layouts.md` [121], `bios/chardev.S`), and the protocol shape it must
  satisfy is the one §3–§5 model. A typed-at-desktop check runs on EmuTOS, the shipped image; a check on a
  TOS image is a second row, not a second design.
- **K1, K3, K4's remains** — the register's rows, with their probes, unchanged.
- **Where the loader lives** — §6's contract is this document's; the loader itself is the ticket that
  builds it.
- **The keyboard matrix, the debounce, the scan cadence** — out by §5.2's ruling.

## 11. What would reopen this

| falsifier | what it reopens |
|---|---|
| a title in the validation ladder that loads or executes 6301 code (`$20`/`$22`) | §3's shape: the behaviour model cannot answer, and the choice between a 6801 core and a user-supplied ROM returns |
| a title that depends on the six known reset-window pairs | §5.3 — the quirk has to be modelled, and K4's rule has to be settled first |
| a program that measures the reset handshake | §5.1 — the one-character latency becomes observable and the value has to be argued from hardware |
| a character in an accepted image's set that no position prints, or two positions that both print it in one block | §6's step 3 — the block table gains a row, or the join is wrong |
| a paddle or pen title | G5 and §8's stub — the defer's reversal condition is a title that needs it |
| a host that cannot deliver composed text | ADR 0017 §8's fourth row, and §6's step 1 with it |
