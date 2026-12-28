# The input path — the 6850, the IKBD behind it, and the resolver

Ticket [#21](https://github.com/laurentprudhon/the-st/issues/21). This document is the machine side of
the input path: the keyboard ACIA as a part, what answers behind it, the two buffers the firmware owns,
the byte pacing of the wire, and the resolver that turns a host character into the make and break bytes
an image's own table says. It is the counterpart of [ADR 0017](../docs/adr/0017-how-the-host-becomes-the-machine.md),
which fixes what the *host* does and hands this ticket the far side in its §7: *"the IKBD's ring and drop
rules, the link's byte timing, the ACIA's one-byte buffer and overrun, and the command sink."*

> **Status — settled, ready for the build.** Three rulings of 2026-12-01 and two instructions of the same
> session are quoted where they are used: §3 — `Controllers` carries **the mask ROM's program transposed into
> C#**, one method per ROM routine with its address, the 6801 core itself deferred to
> [#143](https://github.com/laurentprudhon/the-st/issues/143) — §4 (one character at a time, both buffers),
> §5 (the four model values, the reset window modelled, its length's coupling recorded), and two widenings:
> **the matrix scan is modelled** (§5.2, *"the user must understand how the keyboard works"*) and **the pointer
> and the joystick are modelled as their port lines**, quadrature pairs and switches (*"same for mouse and
> joysticks : we must write code that reflects the real hardware"*). §1, §2, §6 and §7 are ADR 0017's, ADR
> 0016's, the study's and the board's, written down here so the build does not re-derive them. And one scope
> ruling: **the keyboard, the mouse and joysticks are emulated; pads and the pen are not** (§8).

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
| a character, resolved by the host's own layout and composition, plus the physical key's block | a **scancode** and the shift state its image's table requires | a cell of the matrix closes; the scan finds it and the table names the byte (§5.2) |
| a key with no character — an arrow, a function key, a modifier | a **scancode**, by position | the same two bytes, by the same cell |
| pointer motion in window pixels and the two buttons | **counts**, one per emulated pixel, fraction carried (ADR 0017 §3.4) | the counts advance the port's **quadrature pairs**, the scan samples them, the decoder accumulates and a record is built (§5.2) |
| a joystick's four directions and its **first** fire button | the port's **four switch lines and one fire line** | the lines are held, the scan samples them, and the record is built from what it sampled (§5.2) |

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

> **Correction — 2026-12-15 (#340): the ACIA on a word cycle.** The ACIAs sit at even addresses wired
> to `D15–D8`; a word cycle at `$FFFC00`/`$FFFC04` takes the **high** byte for the even register and does
> not strobe the byte-only odd alias. Before #340 the SCU passed the whole word to `Controllers.Register`
> and used the low byte: a `move.w #$9600,$FFFC00` left the keyboard divisor at ÷1 instead of ÷64
> (Hatari STE `ioMemTabSTE.c:248–254` lists `$fffc00/02/04/06` as `SIZE_BYTE`; Steem `ior.cpp:71`
> derives `uds`/`lds` and `iow.cpp:1832` duplicates a byte store into both halves). A word read now
> answers `((status & 0xFF) << 8) | $00FF` (`$02FF` after reset), with the floating low lane. The odd
> addresses mirroring the even ones is this model's design choice (`$FFFC01` → `$FFFC00`, `$FFFC03` →
> `$FFFC02`); both oracles list the odd bytes as void — a named divergence, not an oracle law.
> `Controllers` is layer 1 (it receives a byte and a register offset); the SCU's `AccessIo` is the layer 2
> bus decode that applies the lane rule — design/system-control-unit.md §18.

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

**Pacing is one character at a time, in both directions, at the ACIA's programmed divisor and
word-select frame.** The frame's bits come from the control register's bits 4–2 — Hatari's
`ACIA_Serial_Params` (`acia.c:198-207`): an eight-data-bit, no-parity, one-stop character is ten bits
— start, eight data, stop — so **1.28 ms = 40 960 ticks** of the 32 MHz oscillator at ÷64 (7 812.5
baud), **10 240** at ÷16, **640** at ÷1, and the line carries at most 781.25 bytes a second at ÷64; a
7E2 frame (word-select 0) is eleven bits, 45 056 ticks at ÷64. The programmed divisor paces **both**
directions: the CPU's command reaches the IKBD one character after the write and the IKBD's reply
loads the ACIA one character after that. **`TDRE` comes back one bit time after a data write** — the
byte waits in TDR and the bit clock's first tick (4 096 ticks at ÷64, 1 024 at ÷16) moves it to the
shift register; a write while `TDRE` is clear overwrites TDR in place while that timer keeps its
deadline (`hatari/src/acia.c:895-922`). A write the CPU makes after `TDRE` returns starts the next
character; while the previous one is still on the wire the sink holds it one character behind — the
TDR buffer's wait in the part — so a program that writes back to back on `TDRE` still puts one byte
at a time on the line. The receive register loads one character after the peer starts sending, and
`OVRN` is latched against the load instant. Nothing in the machine samples bits: the bit cells decide
*when a byte exists*, never what it means.

## 3. What answers behind the ACIA — the ROM, transposed into C#

> **Ruling — owner, 2026-12-01, on this ticket's question 1**, quoted: *"if we want to be true to our
> mission of a real atari STE simulation, we should simulate the HD6301 at the same level of fidelity as
> the 68000. but it would be a really big job, and it would dilute my attention AND the attention of the
> end user who will the study the machine architecture. and there is the question of the ROM intellectual
> property. So i decide that we should take option 1 here, and defer a full emulation to a later version of
> the-st emulator. in the meantime, follow the Hatari approach."*
>
> **Instruction — owner, 2026-12-01, later the same session**, which fixes *how* option 1 is written:
> *"as we have the HD6301 ROM code in steem and code to execute it, we should write C# code equivalent to the
> code inside the HD6301 (we can't replace this code as i understand demos did, but its emulation is
> correct)"*.

So the model is **the mask ROM's own program, transposed into C#** — not a protocol state machine written
from the document, and not a 6801 core running Atari's image. One method per ROM routine, the RAM map's
cells as fields, the ports as accessors, the firmware's loop as the chip's timeline, every method carrying
its ROM address in a comment so the reader can lay the C# beside the listing.

**The three shapes, and why this one.** All three exist in the reference emulators, so the choice is real
rather than stylistic:

| shape | who does it | what it costs, and what it gives |
|---|---|---|
| the **documented protocol** as a state machine | Hatari, whose header says so (*"Due to lack of real HD6301 emulation, those commands are handled by functionally equivalent code that tries to be as close as possible to a real HD6301"*), and Steem's high-level mode (`ikbd.cpp`) | cheapest; correct on everything the document names, and silently its own thing wherever the firmware is not the document |
| a **6801 core running the ROM** | Steem's low-level mode (`3rdparty/6301`, 5 755 lines, GPL-3 — a *design* reference, not a source to port: this project is Apache-2.0) | exact by construction, and needs the 4 kB image as a runtime asset: it is **not in the tree** (Steem loads it from a file beside the binary and CRC-checks it), and it hands the reader an instruction stream instead of the machine |
| **the ROM transposed into C#** — ruled | ours | the reader reads the firmware's structure in the project's own language; no core and no ROM file; what is lost is exactly what [#143](https://github.com/laurentprudhon/the-st/issues/143) defers |

**The routine map, read out of the listing** (`steemsse-V4.2.0_R10/steem/doc/SSE/Atari ST 6301 Rom
disassemby commented.txt`; every address below is the listing's own). This table is the build's first
deliverable: the map is completed, in address order, before a line of C# is written.

| ROM | the routine | what it does |
|---|---|---|
| `$F00B` | **reset entry** | `DDR1 = 0`, `DR2 = $01`, `DDR2 = 1`, `DR3 = DR4 = $FF`, `DDR3 = DDR4 = $FF`; the RAM/ROM test; `TDR = $F1` at `$F0DC`; the stuck-key scan at `$F08E` |
| `$FECC` | **the main loop** | the column scan, the ring, the SCI's flags, the command buffer's check — one column per pass |
| `$F1B9` | **scan one column** | `DR2 = $01`, the column pattern into `DR3`/`DR4` (with `DDR4` switched to out), `DR1` read twice, the lines released, the buffer re-selected |
| `$F2D5` | **shift the pattern** | the 16-bit column pattern in `$8C`/`$8D`, counter `$8A`, the sixteenth shift wrapping |
| `$F2EA` | **the key decode** | the small table at `$F2F3`, the cell's code to `$8B` |
| `$FEE2` | **the SCI interrupt** | `OVRN` → `$FF40`, `RDRF` → `$FF04`, `TDRE` → `$FF00` (`$FD68`) |
| `$FF04` | **receive one byte** | the buffer at `$CD`–`$D4`, counter `$CC`, flags `$CB` (bit 5 the collector's abandon flag, bit 7 a new command); the newest byte refused at 7 |
| `$FF40` | **the overrun handler** | read `RDR`, set `WU`, spin, re-arm — the ten-bit deafness of the study's §7.5 |
| `$FD43` | **store into the ring** | `$D9`–`$ED`, index `$D5`, wrap at 21, the `needed >= free` test against `$D7` — the whole-report drop |
| `$FD68` | **transmit** | one byte to `RDR`, the ring's index advanced |
| `$F132` | **the clock's tick** | `FRC` → `OCR`, `+1000` a millisecond, the BCD cells at `$82`–`$87` |
| `$F556` | **the ring-empty test** | bit 7 of `$D7` |

**The four rules the transcription follows**, each with the reason it exists:

1. **One method per routine, its ROM address in the comment.** A method that spans two routines is a
   reorganisation the reader cannot follow, and a method with no address is a claim nobody can check. A
   routine the listing names but the model does not need is written anyway, with a comment saying who calls
   it — deleting it is how a transcription becomes a summary.
2. **The RAM map is the field list** (`Atari ST 6301 RAM map.txt`, beside the listing): `$82`–`$87` the
   clock's BCD cells, `$8A` the column counter, `$8C`/`$8D` the pattern, `$9B` the key state, `$CB` the
   receive flags, `$CC` its counter, `$CD`–`$D4` the command buffer, `$D5` the ring index, `$D7` the free
   counter, `$D9`–`$ED` the ring. Fields carry the map's names; the address is beside the name.
3. **The ports are accessors, because the ROM's writes are state changes**: `DR2`'s select, `DR3`/`DR4`
   driven from the pattern with `DDR4`'s direction flip, `DR1`'s read (twice, and the second read compared —
   that comparison **is** the debounce). A plain field assignment where the ROM changes a mode is the
   transcription's characteristic bug.
4. **The loop is the timeline.** The coroutine resumes at the column instant (§5.2), runs one pass of the
   ROM's loop, and suspends; the SCI's per-byte path and the clock's 1 ms compare are its other two wake
   causes. The firmware is a polling loop with interrupts, and the model's scheduler says so.

**What the transcription cannot do, and the defer that owns it.** There is no instruction stream, so `$20`
(load into RAM), `$21` (read it back) and `$22` (execute it) answer **nothing** — a demo's own 6301 program
does not run, which is the owner's *"we can't replace this code as i understand demos did"* said as a
limitation. And the firmware's *timing* is the model's (the column's 44 µs), not the instruction count's.
Both are [#143](https://github.com/laurentprudhon/the-st/issues/143)'s, whose reversal condition is a title
that loads or executes 6301 code.

| | what it is |
|---|---|
| **shipped (the compatibility floor)** | the ACIA as a part (§2), the ROM's program as the C# of this section, both packet families, the two buffers (§4), the byte pacing (§2), the scan (§5.2) |
| **stubbed, and how** | `$20`/`$21`/`$22` answer **nothing** — there is no RAM to read and no code to run, and silence is the protocol's own failure mode (§4.4), not a fabricated zero; `$20`'s data phase is swallowed and dropped without touching the command buffer, so the parser stays aligned for the next command |
| **left behind as model choices** | the column period K1 and the floating-line question K3 — §5, each with its probe in the register. The reset window's length (K4) was one of these and is settled (#238) |

**Licence position, said plainly.** The project is **Apache-2.0** (`LICENSE`; the GPL-3 text the tree
carried until 2026-12-01 is corrected in the README's Licence section and in `NOTICE`), so two facts follow
and neither is a technicality:

- **the transcription is this repository's C# and Atari's logic at the same time.** The disassembly and the
  RAM map are read out of the **read-only GPL-3** Steem SSE reference tree; the tree carries **no ROM image**
  at all — Steem loads it from a file beside its binary and CRC-checks it (`ikbd.cpp:1550-1571`). `NOTICE`
  names the artefact in the project's own voice, the address in every method is the evidence it is a
  transcription, and a method that cannot name its ROM address does not belong in the file.
- **Steem's 6301 core cannot be ported into this tree** — it is GPL-3 and this project is not. So
  [#143](https://github.com/laurentprudhon/the-st/issues/143), if it is ever taken, is a **fresh core written
  here**, with Steem's file as a design reference; a copy is licence-incompatible and a "port" that keeps its
  structure would be the same act with a different name.

## 4. The command sink, the packets, and the two buffers

> **Ruling — owner, 2026-12-01, on this ticket's question 2**: *"ok with your recommendation"*, on a
> question whose recommendation was stated as **two halves under one answer** — (a) pace the wire one
> character at a time in both directions, (b) model both of the firmware's buffers with their own drop
> rules. Taken as: **a character time paced at the ACIA's programmed divisor (40 960 ticks at ÷64,
> 10 240 at ÷16, 640 at ÷1, 8N1) each way, the 7-usable command buffer, the 21-cell / 20-usable
> output ring, and no bit-level modelling** (the smallest time unit on this wire is a character; the bit
> cells, the start-bit sync and framing detection are not modelled, and K3 stays open).

**What it answers.** The fount is the ROM's own dispatch (its command table in the listing), and
`research/ikbd-implementation.md` §4.1 is the same table read as prose — twenty-odd rows keyed on parameters,
which the transcription reproduces in the dispatch method of §3. The model answers exactly where the firmware
answers and is silent where it is silent:

| the command | the answer | why the model owes it |
|---|---|---|
| `$80 $01` | `$F1` | the boot's only handshake (`ikbd.c:1032-1053`) |
| `$12`, `$08`, `$0B xx xx`, `$0F`/`$10`, `$07 xx` | **nothing** | the desktop's set-up is silent writes (§4.5); a sink that consumes their counts is the whole reason the parser stays aligned |
| `$13`, `$11` | **nothing** | pause / resume output: `$13` sets `$CB` bit 3 so the transmitter holds while the scan, the clock and the ring keep running; the `$F91B` epilogue *every other completed handler* tail-jumps to clears it and the held records drain in order — so `$14` (and `$07`–`$10`, `$12`, `$15`–`$1C`, `$21`, `$22`, `$0D`/`$16` when they answer) resume as well as `$11`. The handlers that exit through `$F929` without the epilogue leave `$CB` bit 3 as they found it: `$13` itself, `$20` (`$FC0E`'s `oim 808` / `rts`), the status family, `$80`, and the silent paths of `$0D` (`$FB5C`) and `$16` (`$F9F0`) (#584) |
| `$0D` | `$F7` + 5 | a program in absolute mode asks; answered only while the mouse is on and absolute mode is set (`$09` — ROM `$FB39` tests `$C9` bits 7 and 5; silent otherwise) |
| `$16` | `$FD` + 2 | the joystick's interrogation; answered only while joysticks are in an interrogable mode — `$14` (events) or `$15` (interrogation); silent after `$1A` and in the monitoring modes (`$17`/`$18`/`$19`) — ROM `$F9CC` tests `$CA` bit 5, `$F9D5` tests bits 3\|4 and the monitoring modes fall to `$F9F0`'s exit |
| `$1C` | `$FC` + 6 | the clock, which §5.4 models |
| `$87`–`$9A` | `$F6` + 7, padded | the status family: the 13 commands with a ROM routine (`$87`–`$8C`, `$8F`, `$90`, `$92`, `$94`, `$95`, `$99`, `$9A`) answer the stored set parameters padded to eight bytes; the seven table gaps (`$8D`, `$8E`, `$91`, `$93`, `$96`, `$97`, `$98`) have no routine and are silent |
| `$20`, `$21`, `$22` | **nothing** | they are the door into the 6301: with no core there is no RAM to read and no code to run, and silence is the protocol's own failure mode (§4.4); `$20` consumes its data phase and drops the bytes without touching the command buffer, so the parser stays aligned |
| every other byte | nothing | NOPs by the document's own rule |

**What it sends unprompted.** Make and break for a key, **found by the scan** (§5.2) rather than by the host
event directly; the three-byte mouse record, whose deltas are **the accumulator the quadrature decoder filled**,
with the button bits in the header's low two and the Y origin as the image set it (`$0F`/`$10`); the two-byte
joystick record, built from the four lines the same pass sampled. Not repeats (TOS owns them, §6.5).

**The mouse record's button bits are DR2's two lines, so a joystick's fire rides them too** (#586). `$FB9E`
reads `DR2 & $06` into `$C0` (0 = closed, inverted) and `$F568` shifts it into the header's low two bits:
bit 0 is the right button **or port 1's trigger**, bit 1 the left button **or port 0's trigger**. A pad's
fire therefore reaches a program twice in the same pass — as the mouse header's bit (`$F9` for port 1's
trigger, `$FA` for port 0's, built first) and as the stick record's bit 7 — and a program that reads its
fire off the mouse record (`Gods`: `$1E5C1` is the header's low two bits, its confirm is `btst #0`) sees a
pad button that never moves a mouse. `Controllers.ButtonState` is that `$C0` byte.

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
> `hatari/src/ikbd.c` row by row, and it overturned one row's premise — the reset window *does* have a general
> rule there, so the row was re-posed and answered separately (*"model it"*, §5.3).

Each value lands in `design/emulator-limitations.md` §7 as a dated **model choice**, never as a hardware
fact, with the probe that would settle it.

### 5.1 The reset answer's latency — the boot timer's 502 000 cycles

> **Ruling — 2026-12-11 (#238): the one-character window was a shortcut, and the machine now has the
> timer.** The paragraph below is what this section said until #238, kept because its reasoning is the
> ticket's subject; the model now waits `IKBD_RESET_CYCLES` like the reference (§5.3 carries the ruling and
> what moved with it).

The protocol allows 300 ms; EmuTOS waits in 300 ms steps and then drains 5 ms (`bios/ikbd.c:1041-1053`).
The transcription carried the self-test's *structure* but not its instruction count, so the value was
derived from the model itself: **the reply queued behind one character** (§2), ≈1.3 ms — and the claim that
"nothing in a boot can tell that apart from Hatari's 63 ms" was half right: the *boot* cannot see the
*window*, but it does wait for the greeting, so the 63 ms it was missing came off the boot's own length
(#238 measured it: the desktop arrives at frame 789, not 786). A program that measured the handshake was
never the only witness.

### 5.2 The matrix and its scan — modelled, because the code is the teaching artefact

> **Instruction — owner, 2026-12-01, after this ticket's question 3**: *"the user must understand how the
> keyboard works, so we must write code that mimicks the keyboard keys matrix scan even if we don't emulate
> the HD6301 properly"*. This supersedes the row that said "not modelled": the scan is the thing the reader
> learns from, so it is in the model, at behaviour fidelity rather than at the core's.

**What is in it.** The keyboard is a **matrix of 120 cells**: fifteen driven lines (`DR3` bits 1–7 and `DR4`
bits 0–7) by eight read lines (`DR1`), 94 of them populated
(`research/ikbd-implementation.md` §6.1; the ROM's own 120-byte table at its own address, one entry per cell,
zero where no key sits). A cell is a switch; the table names the **make code** (the "scancode") that closing
it produces. So the model's machine side holds three things the reader can look at:

| the thing | in the model | where it comes from |
|---|---|---|
| the switches | a 120-cell state the host sets and clears, indexed **cell = column × 8 + row** | the host's key event, through the resolver's scancode inverted through the table |
| the table | 120 bytes, cell → make code, 94 non-zero | the ROM listing's table (`steemsse-…/Atari ST 6301 Rom disassemby commented.txt`), cross-checked cell by cell against Hatari's named keys (`sdl/keymap.c`) so that a transcription error is a failure and not a warning |
| the walk | one column per resume, the firmware's own five steps | `research/ikbd-implementation.md` §6.2 |

> **Correction — 2026-12-02 (#146).** The "94 populated" above, and the table row's "120 bytes … 94
> non-zero", are the keyboard's **key count**; the ROM populates **95 cells**, from two paths. Its table is
> **96 bytes at `$F311`** — the twelve drive lines 4–15, indexed `(column − 4) × 8 + row + 1` by the lookup
> at `$F2F7`'s own `ldx #f311` — and the four modifier keys come from the scan's separate path for columns
> 1–4 (`$F1FE`'s masks `$04 $08 $10 $20`, `$F206`'s codes `CTRL $1D`, `LSHIFT $2A`, `ALT $38`,
> `RSHIFT $36`; `RSHIFT` lands on cell 29, in drive line 4's group). 91 non-zero table bytes plus those four
> keys is **95 populated cells**, and the set is exactly the 95 scan codes `keymap.c` names — so the cell's
> 94 is the count of keys on the keyboard, not of cells the ROM lights. `check-controllers` builds the
> expected table from the two paths independently and asserts the bijection cell by cell (row 13).

**The walk, as the code writes it** — the ROM's order, because the order is the lesson:

1. `DR2 = $01` — deselect the 74LS244, so the joystick's pins are not driving `DR4`;
2. drive **one** line low: the 16-bit pattern (`$8C`/`$8D` in the firmware's RAM) shifted into `DR3`/`DR4`,
   the other fourteen driven high and their cells isolated by the matrix diodes;
3. read `DR1`, read it again, and **re-sample at the next pass if the two differ** — the debounce is
   read-until-stable, not a timer (`§6.3`);
4. release the lines (`DR3 = DR4 = $FF`), re-select the joystick buffer (`DR2 = $FE`), `DR4` back to input;
5. shift the pattern one place and store it; the sixteenth pass wraps to the first column;
6. **compare the column against what it was on the previous pass** and emit, per changed cell,
   `table[cell]` for a close and `table[cell] | $80` for an open — the break's bit 7 is the protocol's, and
   this is the one place it is set.

**Three behaviours that come free with the scan, and did not exist without it:**

- **the reset's stuck-key scan**: at `$80 $01` the model walks all fifteen columns once and emits a **break**
  (`| $80`) for every closed cell **before** `$F1`, which is the firmware's own order and the reason a boot
  that holds a key sees `$9D`, `$F1`, `$1D`, `$38`, `$53` (§9.7);
- **the joystick and its button are sampled by the same pass**, through `DR4` (directions) and `DR2`
  (buttons), so a joystick's change is reported at the next pass rather than at the host's event — the sampling
  instant the reader is meant to see;
- **a report's latency is the scan's**, not the host's: a key press reaches the wire at the pass that reads
  its column, bounded by one column period.

**The cadence, and why it is a model choice.** K1 — the loop's real cost — is open (`design/emulator-limitations.md`
§7). The column block itself is **44 machine cycles at E = 1 MHz**, i.e. 44 µs, so the model's column period is
**44 µs = 1 408 ticks of the 32 MHz clock** and a full pass is **660 µs**. That lands just under the study's
0.7–5 ms bound because the loop's *other* paths (the mouse, the command buffer, the SCI) are not counted; the
register keeps K1 open with its probe (a scope on `DR1`), and the model's value moves by one constant when
someone measures it. The rate this adds is the chip's **own** cadence, not a crossing: 15 resumes a pass,
**one resume a column, ≈454 a frame** at 50 Hz.

**The pointer and the joystick are lines, not counts** — owner's instruction, same day: *"same for mouse and
joysticks : we must write code that reflects the real hardware"*. So the four direction lines and the fire
line are the model's, and the counts the host offers (ADR 0017 §3.4) enter through the hardware's own shape:

| the line | what drives it | what the model does |
|---|---|---|
| `UP`, `DOWN`, `LEFT`, `RIGHT` — the port's four direction pins | **a mouse**: two **quadrature pairs** (`LEFT`/`RIGHT` one axis, `UP`/`DOWN` the other), the two lines of a pair 90° apart, so a full cycle is the Gray walk `00 → 01 → 11 → 10` | the host's counts feed a **per-axis pending count**; each column sample advances that axis's phase **one state** and takes one count off the queue — the model never fabricates a jump the real encoder cannot make |
| the same four pins | **a joystick**: four switches to ground, any number closed at once | the host's stick state *is* the four levels; the model holds them and the scan reads them |
| `BUTTON` / the second fire line (`DR2`) | the mouse's two buttons and a **joystick's single fire line** — the second fire line and the pad's extra buttons are the joypad's, and no pad is emulated (§8) | the model holds the levels; the scan samples them in the same pass |
| `DR2`'s buffer select (`$01`/`$FE`) | the firmware, every column | the model **reproduces it**: while a column is driven low the joystick's pins are off `DR4` (step 1), and they return when the column is released (step 4) — which is why the stick and the mouse share those four lines without fighting |

**The quadrature decode is the model's, and it is the firmware's algorithm**, not a pass-through: at each
sample the pair's new state is compared with the previous one, one step forward adds **+1** and one step back
**−1** to that axis's accumulator, and two steps at once is the impossible state the real decoder reports as a
lost count rather than as motion. A report is built from the accumulator when it reaches the threshold
(`$0B`'s default 1,1 — threshold 0 means any nonzero motion) or when a button changed, a delta beyond ±127 is **split** into several records, and the
accumulator is what "resolution is never traded for the threshold" means (§5.2 of the study). A zero
delta never builds a record and never queues a zero-motion packet: the builder stops when no motion is
left (`Hatari IKBD_SendRelMousePacket` requires a nonzero delta too).

**The tracking requirement is the cadence's own falsifier, and it is why sampling is per column and not per
pass.** The guide's mouse requirement is ~200 counts per inch tracking at 10 in/s — **2 000 counts a second**
(`research/ikbd-implementation.md` §7.4). The decoder needs the pair sampled at least once per state, i.e.
four samples a count, so at 8 000 samples a second nothing is lost; at **44 µs a column** the model samples
**22 700 times a second**, 11 samples a count, with margin. Had the port lines been read once per *pass*
instead, the 660 µs figure would give 1 515 samples a second — under the requirement, and the model would
have been manufacturing a mouse that cannot track a fast hand. That arithmetic is the reason the reading is
attached to the column and not to the pass, and it is recorded as a derived fact, not as a measurement.

**What the model still does not own, named so it is not discovered as a gap**: the mouse's ball and slotted
wheels (the host's counts are the ball — ADR 0017 §3.4), the enhanced-port **analogue** path and its ADC law
(G5 reserve), and the 6301's instruction stream — which is [#143](https://github.com/laurentprudhon/the-st/issues/143)'s.

**The divergence this ruling makes, recorded rather than hidden.** Hatari has **no scan at all**
(`ikbd.c:1743-1765`: a key event writes its scancode into the ring) and models the mouse as accumulated deltas
(`IKBD_SendRelMousePacket`). So this is the one row of §5.5 where the model deliberately goes beyond the
oracle — on the owner's instruction, with the ROM's own scan walk and the port's own lines as the authority
and Hatari silent rather than dissenting. The cost is one 120-byte table, a Gray decoder and 454 self-wakes a
frame; the gain is that the keyboard, the pointer and the joystick are a machine the reader can follow.

### 5.3 The reset window (K4) — modelled, as two latches inside the boot timer's window

> **Ruling — owner, 2026-12-01, on this ticket's question 4**: *"model it"*, after the check of §5.5 showed
> that Hatari does not implement four special cases but a general rule. **Ruling — 2026-12-11 (#238): the
> window is the boot timer's**, 502 000 cycles, not one character; §5.1 carries the change and what moved
> with it.

What the model does, in Hatari's shape and with Hatari's window:

- the window is **the boot timer's**: it opens when the boot state is entered (`$80 $01`, or the `/RESET`
  pin) and closes 502 000 cycles later — the same instant `$F1` leaves (`ikbd.c:617`, `:637-651`). Nothing
  leaves the IKBD before then (`QueueReport` refuses and counts, `:1022`);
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

**The coupling, and how #238 closed it.** Until #238 the window's length was inherited from §5.1's
one-character answer to a different question, and a title writing its mouse command later than 1.28 ms after
the reset was caught by Hatari (63 ms) and missed here. The register carried two rows for it — the quirk and
the length — and the second is now `settled` at `IKBD_RESET_CYCLES`: the reference has one timer, not a
guess, and this tree runs it.

> **Measured — 2026-12-02 (#147), superseded by #238.** The latches are built (`$08`'s
> `_mouseEnabledInWindow`, the both-disabled rule). The window's reach *then* was the reset's own instant —
> `$F1` queued and handed to the ACIA in the same pass — so a wire byte could never land inside it and the
> quirk was reachable only through the command sink. #238 replaced that window with the timer, and the rows
> now drive both sides of it: a `$08`/`$12`/`$14` inside 62.75 ms fires the quirk, the same command after it
> does not (`check-controllers` rows 25–26 run at `armed + Window + 1`).

### 5.4 The machine's time-of-day clock — modelled

`$1B`/`$1C` answer from six packed-BCD cells at `$82`–`$87` ticked once a second by the RAM's 1 ms
output-compare counter: `$1B` stores the valid cells and writes `$03E8` into the counter (`$FA88`), so
the next tick is **one full second after the command lands** rather than on any global grid, and the
clock is the one thing on the IKBD that survives a reset. The rollover is the ROM's own BCD limit table
(`$FDCE`–`$FE29`, `$FED0`): each cell is DAA-incremented against its limit — minute and second `$60`,
hour `$24`, day from the month's table (`0x32` for 31 days; February `0x29`, `$30` on the ROM's
leap-year test `(year & 0x10) + 0x0A`, then `year & 3`), month `$13`, and the year wraps through the
DAA's lost carry (99 → 00) — with a matched limit wrapping day and month to **1** and the other cells
to 0 and carrying into the next cell; no tick at all while month is 0 (`$FDB6`). Hatari's
`IKBD_UpdateClockOnVBL` (`ikbd.c:1108–1195`) reproduces the same table; its `Clock_micro` stays
free-running rather than being reset by `$1B` (an oracle split). The command is in the table, the tick
is the machine's clock, and a program that reads the clock gets an answer that moves rather than silence.

### 5.5 What Hatari does, row by row

Read 2026-12-01 from `hatari/src/ikbd.c` (3 258 lines). Every entry is Hatari's own code, not a
recollection; the labels are the study's.

| value | what Hatari does | where | verdict |
|---|---|---|---|
| **the model's shape** | a **protocol-level high-level model**: its own header says *"Due to lack of real HD6301 emulation, those commands are handled by functionally equivalent code"* | `ikbd.c:1-30` | **disagrees by instruction**: the owner's second word of the day takes the *code* from the ROM's structure instead (§3). Steem carries both extremes — a high-level model (`ikbd.cpp`) and a real core with the ROM image (`3rdparty/6301`) — which is why the choice could be made on cost rather than on availability. |
| the reset answer's latency | waits `IKBD_RESET_CYCLES` = **502 000** 68000 cycles (≈62.8 ms) after the command, then sends `IKBD_ROM_VERSION` = `$F1` with a `IKBD_Delay_Random(0, 3000)` jitter; bytes the model's own producers try to send during the window are **dropped** | `:108`, `:617`, `:637-651`, `:1022-1028` | **agrees since #238** — the 502 000 is adopted as the window and the greeting's date, and the drop-during-the-window rule with it. What stays ours: the jitter is not modelled (one exact instant instead of 0–3 000 random cycles), and the self-test is a *structure* in our transcription rather than a cycle count. |
| the matrix scan and the port lines | **no scan at all**: `IKBD_PressSTKey` writes the scancode into the output ring on the host event, the mouse is accumulated deltas (`IKBD_SendRelMousePacket`), and the only "debounce" in the file is a fast-forward helper for key repeat | `:1743-1765`, `:1384-1450`, `:2834-2866` | **disagrees, deliberately** (§5.2): the owner's instruction of 2026-12-01 puts the matrix walk, the quadrature decode and the port's own lines in the model where the oracle has none. Two of Hatari's behaviours are copied anyway: joystick-monitoring mode **suppresses key reports** (`:1746`), and a press that finds no room in the ring is dropped rather than held (`:1757`). |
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
   (`:1813-1817`, "to avoid that TOS gets confused during its boot time"). Its cadence is a *substitute* for
   the scan this design models; ours is the column's 44 µs and its reports come from the accumulator and the
   threshold, so the divergence is recorded and the 18.75 ms value is not copied. Hatari's twentieth-VBL gate
   is a different fact — "we don't send keyboard data automatically within the first few VBLs to avoid that
   TOS gets confused during its boot time" — and is **not** copied either: our model sends when the machine's
   own state says to, and a boot that confuses TOS would be a defect to find, not a gate to install.

### 5.7 The input views — the host's projection of this section (#152)

> **Built — 2026-12-03 (#152).** The input path's faces are drawn the way #126 drew the drive's:
> `Controllers.Sample(long now)` gathers one `ControllersView` — the 120 cells and their make codes, the
> driven column and its pattern, `DR1` at that column, the two quadrature pairs, port 1's four switches
> and trigger with the two port bytes, the modes, the reset window and the counters, every field an
> existing accessor and nothing cached — and `ControllersViewProjection.Of(sample)` in `TheST.Emulator`
> is a pure function of that one sample: the 15 × 8 matrix with the make code in each square and the lit
> line, the ball's two wheels at their Gray states with the counts still owed, the accumulator and
> `$0B`'s mark, the stick's four contacts and trigger taken from `DR4`'s top nibble and `DR2`'s bit 2
> (with the `$FF` + `%x000yyyy` record and the mode that produces it), and the state strip
> (`$14`/`$15`/`$17`/`$18`/`$1A`, the both-disabled rule, the window's two instants, the ring's use, the
> counters). `check-input-view` prints one row per sentence of the ticket's acceptance list, drives the
> real chip and reads the make, the break and the `$FF` record off the ACIA, and closes with the two
> guards every projection owes (`references/host-view.md`): the same sample answers identically after
> the machine has moved on, and the mirror enum names exactly the model's members by reflection.
>
> **Two sentences the code settles.** The sample's `Phase` is the **index** into the walk's four states
> (0 = `00`, 1 = `01`, 2 = `11`, 3 = `10` — the model's own numbering), so the picture names the state
> from that table and never from the index's bits: printing the bits would draw `10` where the walk says
> `11`. And the picture draws the **contact lines**, not `StickLevel` — a closed switch is a low line,
> the port's own sense — so the stick on screen cannot be one the port is not carrying. The model's
> `DR4` nibble carries the phase *index*, which no software sees: TOS reads the IKBD's `$F8` records, and
> the quadrature lines never leave the chip. What the view does not draw, named so it is not
> rediscovered as a gap: a timeline (a pure function of one sample has no past, as
> `design/disk-drive-model.md` §6 says of the drive), the absolute-position mode's position
> (`$09`/`$0C`–`$0E` keep none), and **the pads and the pen** — the owner's instruction of 2026-12-01
> (*we emulate the keyboard, mouse and joysticks, but not pads and pen*): their registers answer the
> empty port, no host path feeds them, and the view draws none of them (§8).

## 6. The resolver — settled by ADR 0017, and this is the join

ADR 0017 §3.1–§3.3 decides the rule; #25 ships the data; this section is the arithmetic between them,
because the two documents never meet in one place.

**Inputs, read once per boot.** The image's layout and charset, from `research/keyboard-layouts.json`:
its `images` array gives the image's row (`os_conf` country, charset name, layout id, witness), and
`layouts` gives that layout's three 128-byte tables (`norm`, `shift`, `caps`), its Alt layer (a pair list
or a second full layer) and its dead lists. `charsets` gives the name → 128 codes → character table.

**The join, in the order the image's own decoder uses it** (`roms/emutos-1.4/src/bios/ikbd.c:580-680`,
`keytbl_<lang>_*` in `keyb_*.h`):

1. The host delivers a **character**, the **block** its physical key sits in (main, keypad), and the host
   key's own **position** on the machine's keyboard (read from the keyboard table; absent in a V1 `post`,
   where the character's code point is the key's identity — #685). A key with no character (a modifier, an
   arrow) carries the position alone and goes by the position rule.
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

> **Correction — 2026-12-02 (#148, built).** Two numbers in the paragraph above are wrong, and the
> check pins the measured ones. **The keypad's block holds eighteen positions and `=` `$61` is not one
> of them.** Hatari's switch does have nineteen keypad-grouped arms, but the last
> (`SDLK_KP_EQUALS → $61`, `keymap.c:218`) names a *host* key: `$61` is Undo in the main block — ADR
> 0017 §3.5's own row says the ST has no keypad `=` at all — and filing it here would make Undo answer
> as the keypad's `=`. **The table ships 95 entries, not 94**: the switch names exactly 95 scan codes
> (77 main + 18 keypad), which is `research/ikbd-implementation.md` §6.1's 2026-12-02 correction —
> 91 table bytes plus the four modifier keys `$1D`, `$2A`, `$36`, `$38`. The table is
> `src/TheST.Emulator/Input/KeyboardPositions.cs`, one row per position with the switch arm in a
> comment, and `check-resolver` asserts 95 = 77 + 18, `$61` main, and the eighteen keypad positions.

**Where it lives, and what it needs first.** In `TheST.Emulator` (ADR 0016; ADR 0017 §5), as a pure
function from (character, block, held modifiers) to the bytes to send. It needs the image's layout **before
the machine's first fetch**, and no TOS loader exists in the Emulator yet — the harness reads the image and
its `.sym` (`tools/validation-harness/BootCommand.cs`). So this ticket's build consumes a loader contract,
and the two-line shape it needs is: *image bytes → `os_conf` at `$1C` → country → layout id → charset*. That
read is ADR 0017 §3.2's, already ruled; whoever builds the loader (the host layer #12, or a task ticket of
its own) implements it against this paragraph, and the resolver never re-reads the image.

**The keyboard table's columns — settled by #232, and it is not a list.** ADR 0017 §3.1 makes the mapping
the image's, so the *paragraph above is the resolver's order* (character → code → the unshifted column, then
the shifted one) and the page's rendering is the same table read the other way. The rule, in one sentence:
**a column is a position the image names, and a pair is one that position prints twice.**

| the question | the answer | why it cannot be a hard-coded list |
|---|---|---|
| what is one column on the page? | one position: `Normal[position]` is its unshifted character, `Shifted[position]` its shifted one — read through `KeyboardLayout.CodeAt`, not through the resolver | the positions are the image's; a French image, a rebuilt TOS with six shifted positions differing from its sibling, and a Czech image whose accented letters are untypeable all group themselves |
| which two characters are *one direct mapping*? | the two the same position prints: `CodeAt(Normal, p) ≠ 0`, `CodeAt(Shifted, p) ≠ 0`, and the two codes differ — one key, two legends | the correspondence is the make code's own (`ikbd.c`'s `keytbl_<lang>_norm/_shft` are two columns of one array); a list of pairs would be a second, hand-kept copy of it |
| which character is an *alternative*? | the shifted one — the character the resolver reaches by wrapping the make in Shift (`NeedsShift`), because it exists in no position's unshifted column first | that is the resolver's order, already ruled; the legend and the keystroke are then one fact, and a `check-input-post` row counts both sides |
| what about a position whose two columns print the same character? | one column, one legend — it is a single, not a pair | a pair whose halves are equal is not two mappings |
| and a character reachable from two positions (main and keypad `1`)? | two columns, because they are two keys on the machine; the block in the stroke's own event decides which one the host's key types (step 3 above) | ADR 0017 §3.1's own sentence: "a `1` from the host's keypad and a `1` from the main row are the same character and different keys, on both machines" |

The counts are a measurement, not a ruling: on the UK image the table names **78 positions — 54 pairs and
24 singles**, of which **48 of the 54 shifted characters are reached at their own position through the Shift
wrapper** and the other six print a code some earlier position's unshifted column already carries, so the
resolver's own order types them from there (`check-input-post` leg 7, the projection
`the-st/keyboard-table/3` in `design/host-layer.md` §2.1). The `Caps` column stays where §3.2 put it: read,
never searched, and never drawn as a third legend.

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

> **Measured — 2026-12-02 (#149), and it settles the harness's injection shape.** `boot --type "abc"`
> posts one character a frame, and the row reads EmuTOS's own ring (`_ikbdiorec`, `bios/iorec.h`)
> back. Two facts come out of the run and neither was predicted here:
>
> - **A burst pressed at one instant is reported in the scan's phase order, not in typing order.** All
>   three cells closing at one boundary came back `c b a` — the walk was at column 4 when they closed,
>   so it reached `c` (column 4), `b` (column 5), then `a` (column 2, one pass later). That is the
>   machine, not a defect: a continuous scan cannot report a simultaneous press in an order it does
>   not have. The harness therefore types **one character a frame boundary**, each held one frame, and
>   the row's order is the typist's.
> - **The ring's store is `tail += 4` then write** (`bios/ikbd.c:157-173`), so a probe that reads
>   `[tail, now]` mis-names every record by one: the read-back walks `(tail, now]`. The first record
>   the boot pushes after the injection is at the ring's first cell *after* the old tail, and a
>   harness that reads the old tail finds the empty cell 0.

> **Since #685 the seam orders one stroke's switches.** The resolver's bytes are an ordered answer — a
> Shift break must reach TOS before the make it qualifies, or the guest reads the character by the scan's
> phase — and a stroke's bytes are offered one full matrix pass apart (the chip's column period over its
> fifteen columns). The session's cursor never runs behind the machine's drained clock and never goes
> backwards, so the chip's queue stays in arrival order.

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

> **Correction — 2026-12-02 (#147), measured on `boot --frames 1400`.** The sentence above's *last clause*
> is false: **EmuTOS reads the block at boot**. Its `detect_dip_switches` probes `$FF9201` with
> `check_read_byte` (`roms/emutos-1.4/src/bios/machine.c:339`), then `setvalue_swi` reads the word at
> `$FF9200` for the switch byte (`:355`). The range used to answer **Sound's flat register**, i.e. `$00` at
> every address — a byte that told the guest "DIP bit 7 on", so it cleared `SND_8BIT` from the `_SND` cookie
> (`:445`) and, in `setvalue_fdc`, named the **AJAX** controller (`:491`). Corrected, the block answers the
> empty port (`$FF` at `$FF9201`, `$FFFF` at the word), and the guest keeps 8-bit DMA sound and the WD1772.
> The cost is the canonical boot pair: three instructions fewer of 8 751 322, the desktop still first
> executed at frame 1 123 — **blessed by the owner on 2026-12-02** (`c637ed7a…` / `bfff33b1…`, asked on
> #147 with both shas and the parent's own boot).

**What the block answers, and what the model does not emulate.** Two rulings, in order. The 2026-11-01 defer
said `$FF9200`/`$FF9202` were to be implemented and the ADC stubbed; the owner's instruction of 2026-12-01
narrowed that to a **scope**:

> we emulate the keyboard, mouse and joysticks, but not pads and pen

So the registers decode (they are Controllers', per the correction above) and each answers **the idle state of
an empty port**, never a device:

| the register | what the model answers |
|---|---|
| `$FF9200`/`$FF9202` | fire bits released, no DIP switch set — **word access only**, as `hatari/src/joy.c:403-417` has it; a byte access at `$FF9200` is refused the way the hardware refuses it |
| `$FF9211`/`$FF9213`/`$FF9215`/`$FF9217` | a **defined constant** — the ADC's reading for nothing plugged in, never a conversion (G5) |
| `$FF9220`/`$FF9222` | the same: decode, answer a constant, no pen |

**No host path feeds any of them.** The host's stick control (ADR 0017 §3.7) produces a **joystick** — four
directions and its first fire button — and that crosses through the IKBD's `$FE`/`$FF` records, not through
this block. A joypad's second button, an analogue stick read as directions, a paddle and the pen are all out by
the same instruction; ADR 0017 §3.7 carries the dated correction, and `book/part-1/1.5` §3's pad paragraph
follows at the next book pass. **The reversal is one ruling, not a redesign**: the registers already decode, so
a pad becomes a host control and a few bits in the scan, and a paddle becomes G5's law — which is why the
deferral costs nothing to keep open.

## 9. Crossings and rates

`design/crossings.md` §8's row stands — one class-1 crossing, driver the keyboard, subscriber Controllers —
and this document only fills its rate, which the 2026-11-11 correction left as *"input only moves when the
user does"*:

| traffic | bytes | wakes (class 1) | ticks |
|---|---|---|---|
| a keystroke | 2 (make, break) | 2 | 2 × 40 960 |
| a mouse record | 3 | 3 | 3 × 40 960 |
| a joystick event | 2 | 2 | 2 × 40 960 |
| a boot's handshake | 1 out, 1 in | 2 | 2 × 40 960 |
| idle | 0 | 0 | — |

**And the scan's own cadence, which is not a crossing**: the chip resumes **once per column**, 15 to a pass —
**1 408 ticks a resume, 660 µs a pass, ≈454 resumes a frame** at 50 Hz, whether or not anything moves. That is
the chip's own clock, the same kind of thing as the MFP's counters (ADR 0003: a chip is one timeline), and it
is the one place this path costs something at idle. The alternative — reading the port lines once a pass — is
what the tracking arithmetic in §5.2 rules out.

A record burst is bounded by the ring, not by the model: six queued records is 23 ms of line. Nothing here
needs the FIFO, the leaf or a second wake shape.

## 10. What this document does not decide

- **What the host does** — the character, the counts, the socket: ADR 0017, all of it, and #12 owns the
  window that produces them.
- **The TOS 1.62 side of the handshake.** EmuTOS's reader is in the tree (§2); TOS 1.62's is the
  reconstruction's (`research/keyboard-layouts.md` [121], `bios/chardev.S`), and the protocol shape it must
  satisfy is the one §3–§5 model. A typed-at-desktop check runs on EmuTOS, the shipped image; a check on a
  TOS image is a second row, not a second design.
- **K1 and K3's remains** — the register's rows, with their probes, unchanged. K1's is now the scan's own
  constant: the column period is the column block's 44 µs, which is derived, and a scope on `DR1` replaces it.
  K4 is no longer here: #238 settled the window on the reference's own timer.
- **Where the loader lives** — §6's contract is this document's; the loader itself is the ticket that
  builds it.
- **The mouse's mechanics and the ball** — the host's counts are the ball (ADR 0017 §3.4); the wheels, slotted
  discs and their backlash are the device, not the machine.
- **The enhanced-port analogue path** — G5's law and the EJP's resistive ladder; `$FF9211`–`$FF9217` answer a
  defined value.

## 11. What would reopen this

| falsifier | what it reopens |
|---|---|
| a title in the validation ladder that loads or executes 6301 code (`$20`/`$22`) | §3's shape: the transcription cannot answer, and the 6801 core of #143 (or a user-supplied ROM in it) becomes the only way |
| **a pointer that loses counts at the guide's own tracking rate** — 2 000 counts/s, 10 in/s — in a run the check can repeat | §5.2's cadence: the decoder or the column period is wrong, and the 11-samples-a-count margin is the first number to re-derive |
| the scan's 120-cell table disagreeing with Hatari's named keys at any cell | §5.2's table — a transcription error, and the cross-check is the reason it is a failure rather than a warning |
| a title that depends on the six known reset-window pairs | §5.3 — the quirk is modelled and K4 is settled (#238): a title that still fails inside the window is a *rule* finding, not a length one |
| a program that measures the reset handshake and disagrees with 502 000 cycles | §5.1 — the timer is the reference's reading (#238); a measured disagreement means the *reference* is wrong about the part, not the model |
| a character in an accepted image's set that no position prints, or two positions that both print it in one block | §6's step 3 — the block table gains a row, or the join is wrong |
| a title that needs a **pad** (its second button, an analogue stick read as directions), a **paddle** or the **pen** | §8's scope: pads and the pen are out by the 2026-12-01 instruction, so a title graduates them — a host control and a few scan bits for a pad, G5's law for a paddle |
| a host that cannot deliver composed text | ADR 0017 §8's fourth row, and §6's step 1 with it |
