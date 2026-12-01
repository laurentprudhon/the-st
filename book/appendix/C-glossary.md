# C — Glossary

What do this book's words mean, and where is each one worked out in full?

> **In one page.** Sixty-one words, in six groups: the machine and the model it is rebuilt as, the board's parts,
> time, video, sound and the medium, the 68000's own terms, and the book's terms for its own apparatus. Each entry
> is the sense the chapter uses, compressed to a paragraph, and each names the chapter that says it in full — a
> glossary entry here is a pointer with a definition attached, never the last word. Where the project has retired a
> synonym, `_Avoid_` names it, because two words for one thing is how a book starts disagreeing with itself.

## 1. The machine and the model

### The machine

The one computer this book is about: a mature-production Atari 1040STE with 1 MB of RAM, TOS 1.62, PAL video and
the French Peritel output — not a family and not a menu of configurations. Two things do vary among machines that
all say 1040STE: the memory is on plug-in modules, so a 520 and a 1040 differ by two of them, and later boards fold
the blitter into another chip. Where either matters, the chapter says which machine it is describing.

_Avoid_: target, profile, configuration, preset, model.
*In full: `book/part-1/1.1-the-machine.md` §1 and §4.*

### STE

The enhanced ST, the 1989 revision this book models: the three chips of the ST's video path became the GSTMCU and
GST Shifter pair, and the sampled-sound path and the extended controller ports arrived with them. The badge is what
identifies the machine — a 1040ST is not a 1040STE.

_Avoid_: —
*In full: `book/part-1/1.1-the-machine.md` §3; `book/part-2/2.1-the-machine-as-components.md` §1.*

### TOS

The operating system the machine's ROMs carry — TOS 1.62 on the machine this book describes. It is what provides
the desktop and starts the program on a disk, and it is the reason a machine with no disk at all is still usable.

_Avoid_: —
*In full: `book/part-1/1.3-using-it.md` §2; `book/part-1/1.1-the-machine.md` §4.*

### Monitor

The display device, and the thing that decides the machine's whole display: a colour monitor gives colour at
320×200 or 640×200, a monochrome one gives 640×400, and the machine reads which one is plugged in.

_Avoid_: screen, display.
*In full: `book/part-1/1.2-what-you-plug-in.md` §2.*

### Image

A disk's contents in a file, standing in for the medium. The emulator reads five kinds, and one of them — `.stx` —
keeps enough of a track for copy-protected software to run.

_Avoid_: disk, ROM.
*In full: `book/part-1/1.5-the-emulator-from-where-you-sit.md` §4.*

### The model

The emulator as this book describes it: one fixed machine rebuilt as eight classes ordered by a single queue — not
a configuration screen, and not a second description of the hardware.

_Avoid_: simulation, emulator core.
*In full: `book/part-1/1.5-the-emulator-from-where-you-sit.md` §1; `book/part-4/4.1-architecture.md` §1.*

### Virtual chip

The unit of the model's decomposition: one of eight classes — CPU, System Control Unit, Video, Sound, Disk, Timers
and events, Controllers, Blitter — each with its own clock and the five verbs, and no other route to the machine.
The cut is the project's, not the hardware's.

_Avoid_: device, module, component, peripheral.
*In full: `book/part-4/4.1-architecture.md` §1; `book/part-4/4.3-how-a-chip-is-modelled.md` §1.*

### Model state

One of four words — `modelled`, `approximated`, `stubbed`, `not modelled` — saying how much of a part or a
behaviour the emulator has. It is not the register's vocabulary, and the two never share a column.

_Avoid_: fidelity level, coverage, completeness, accuracy level.
*In full: `book/part-4/4.4-what-is-not-modelled.md` §1.*

### Declared

The column that says why a row is not `modelled`: `scope` (outside the declared scope), `code to follow` for a
settled claim the code has not reached, `by ruling` for a value a later build fills in, `record open (row)` where
the record is silent, and `—` where there is nothing to declare. Most of its values are placeholders, not defects.

_Avoid_: status, TODO.
*In full: `book/part-4/4.5-the-customs-modelled.md` §1; `book/part-4/4.4-what-is-not-modelled.md` §5.*

### Stub

A chip that owns its register file and nothing else: it decodes its addresses, remembers what software writes
wherever software reads it back, answers idle everywhere else, and asserts no wire.

_Avoid_: placeholder, dummy, fake, mock.
*In full: `book/part-4/4.4-what-is-not-modelled.md` §3.*

### Register row

One question about the machine that a board, a drawing or a test in this tree would settle, carried in the register
with its state, what the record already gives, what the model does instead, and the one probe that would close it.

_Avoid_: limitation, known issue, TODO, open ticket.
*In full: `book/part-4/4.7-what-we-do-not-know.md` §1; `book/appendix/B-the-unknowns.md` §1.*

### Unknown

The book's claim label for a paragraph whose claim rests on an `open` row. It names the row, and the row names the
experiment — a doubt that could not name one would be a claim to cut.

_Avoid_: open question, gap, TODO, unresolved.
*In full: `book/part-4/4.7-what-we-do-not-know.md` §1.*

*Sources: the chapters named in each entry; `book/README.md`'s label rule; `design/emulator-limitations.md`
§"How to read an entry" for the register's own words, cited and not redefined here.*

## 2. The board

### GSTMCU

The large custom, `U400`, and the machine's whole nervous system: address decode, chip selects, the RAM's row and
column strobes and refresh, the display and sound fetches, and the interrupt combiner.

_Avoid_: GLUE, MMU.
*In full: `book/part-2/2.2-the-chips.md` §2; `book/part-2/2.1-the-machine-as-components.md` §2.*

### GST Shifter

The custom `U401` that turns display words into pixels: it shifts the words out, holds the sixteen-entry palette,
drives the three colour buses, and takes `DE` and `BLANK` from the GSTMCU rather than making them.

_Avoid_: video chip, shifter.
*In full: `book/part-2/2.2-the-chips.md` §2; `book/part-2/2.5-subsystem-video.md` §3.*

### Blitter

The block-transfer engine, `U101`: it copies rectangles between memory and memory or screen with masks and logic
operations, under its own mastership of the bus. It is not built yet, and the model says so.

_Avoid_: —
*In full: `book/part-2/2.2-the-chips.md` §2; `book/part-4/4.5-the-customs-modelled.md` §4.*

### DMA controller

`U300`: forty pins, sixteen of them data, and not one of them an address output — which is why it performs its
cycles through another chip's window, and why it keeps a sixteen-byte buffer for the disk's bursts.

_Avoid_: DMAC, floppy controller.
*In full: `book/part-2/2.7-subsystem-disk.md` §1; `book/part-2/2.2-the-chips.md` §2.*

### MFP

The 68901, `U203`: sixteen interrupt sources reduced to one line by a single rule — the highest-numbered source
that is pending, enabled twice over and not blocked by one already in service — plus four timers.

_Avoid_: PIC, interrupt controller.
*In full: `book/part-2/2.9-subsystem-interrupts.md` §1 and §3.*

### PSG

The YM2149, `U202`: a programmed tone generator of three square-wave channels, a noise source and an envelope, all
built from dividers off a 2 MHz clock in sixteen registers. Two of its ports drive the printer and the serial
handshake, not sound.

_Avoid_: sound chip, AY.
*In full: `book/part-2/2.6-subsystem-sound.md` §2.*

### FDC

The WD1772, `U301`: the floppy controller that turns the drive's analogue signal into bytes, finds a sector by its
header, and hands the data over as the DMA controller asks for it.

_Avoid_: disk controller.
*In full: `book/part-2/2.7-subsystem-disk.md`, its opening and §2.*

### IKBD

The keyboard's own processor, `HD6301V1`, on the far side of the keyboard link: it scans the key matrix, builds the
key, mouse and joystick packets, and answers a small command set.

_Avoid_: keyboard controller.
*In full: `book/part-2/2.8-subsystem-controllers.md` §1 and §3.*

### Bus

The wires a cycle happens on. The machine has two interfaces that both look like buses: the processor's — `A1–A23`
(a word is the smallest unit), `D0–D15` and the control group — and the DRAM interface, whose address is multiplexed
nine bits of row and then nine of column on the same wires, and which the memory controller owns. The part that
separates the two is the display chip; the data bus reaches the peripheral chips through an octal transceiver.

_Avoid_: system bus, bus system.
*In full: `book/part-2/2.3-buses-and-signals.md` §1.*

### Bus cycle

One access on the bus: eight states in four clock periods — a state is half a clock period — with the function codes
and `R/W` up first, the address next, and a device answering by asserting its acknowledge.

_Avoid_: bus access, bus transaction, memory cycle.
*In full: `book/part-5/5.5-bus-cycles-and-signals.md` §1; `book/part-2/2.3-buses-and-signals.md` §2.*

### Wait state

Whole clocks inserted into a cycle when the device has not answered by the end of the state that samples it. On
this board a slow device is one that answers later in the slot grid, so a cycle's cost depends on where its data
lives.

_Avoid_: delay, stall.
*In full: `book/part-2/2.3-buses-and-signals.md` §3; `book/part-5/5.5-bus-cycles-and-signals.md` §4.*

### Bus grant

The processor's permission for another master to take the bus: request, grant, acknowledge. Two clients ask
differently — the blitter, which drives addresses and takes the acknowledge itself, and the disk path, which asks
through the memory controller, and the controller then performs the burst.

_Avoid_: arbitration, bus request.
*In full: `book/part-2/2.3-buses-and-signals.md` §4; `book/part-3/3.3-bus-slots-and-arbitration.md` §4.*

### Decoder

The part that turns an address into chip selects. Exactly one part on this board decodes addresses — the GSTMCU —
and a decode is not a device: an address that decodes is not proof that anything answers there.

_Avoid_: chip select logic, address map.
*In full: `book/part-2/2.4-memory-map.md`, its opening and §2.*

*Sources: the chapters named in each entry; `research/standard-parts-implementation.md` and the two custom studies
for the part-level evidence, cited by those chapters.*

## 3. Time

### Oscillator

A crystal circuit that produces one fixed frequency. The board has three that matter: an 8.010613 MHz oscillator
for the processor cluster, a 32.084988 MHz master for the video and controller tree (32.215905 MHz in the NTSC
build, one or the other fitted, never both), and a 2.4576 MHz crystal on the MFP that clocks that chip's timers and
nothing else.

_Avoid_: crystal, master clock, clock source.
*In full: `book/part-3/3.1-clocks.md` §1.*

### Clock domain

A set of parts that run from one clock source. The machine has three — the video and controller tree on the 32 MHz
master, the processor cluster on its own 8.010613 MHz oscillator, and the MFP on its 2.4576 MHz crystal — and a signal
that crosses between two of them is where a phase becomes a delay.

_Avoid_: domain, sync group, clock island.
*In full: `book/part-3/3.1-clocks.md` §2.*

### Clock period

One complete cycle of a clock: 125 ns at 8 MHz, and twice a state. The board's clocks are not all at one frequency,
so where a number depends on which clock it is, the entry names it.

_Avoid_: cycle, tick.
*In full: `book/part-3/3.1-clocks.md` §1.*

### Machine time

The model's single timeline: one oscillator counted in ticks. It is the queue's head or the earliest date a chip
holds, whichever is earlier — and a chip's own clock is not machine time.

_Avoid_: emulated time, cycle count, timestamp.
*In full: `book/part-4/4.2-time-and-ordering.md` §1.*

### Instant

One point on machine time, finished only when nothing at that instant remains — including entries born while it is
being drained. Ordering inside it is arrival order, the sequence number an entry draws when it is inserted; a date
draws its number when it is armed, which is how a chip's held instant takes the place its queued entry would have
had.

_Avoid_: tick, step.
*In full: `book/part-4/4.2-time-and-ordering.md` §4.*

### Subscription

The verb a chip uses to be resumed when a wire it watches is touched: it names the wire, the sequence number the
chip has already seen, and the chip to resume — where a *dated read* names the instant instead. It is one of the
five verbs a virtual chip has.

_Avoid_: wake, trigger, callback, listener, event handler.
*In full: `book/part-4/4.2-time-and-ordering.md` §2 and §5; `book/part-4/4.3-how-a-chip-is-modelled.md` §2.*

### Same-tick ordering

The rule that everything due at one instant is drained before time advances, in the order it arrived — which is
what makes the same run always the same run.

_Avoid_: tie-break, race, ordering hack, priority.
*In full: `book/part-4/4.2-time-and-ordering.md` §4.*

### Line

One horizontal scan of the display: 512 processor clocks, which is 64 µs in colour, and 313 of them make a frame.

_Avoid_: scanline, row.
*In full: `book/part-3/3.2-video-timing.md` §1.*

### Frame

313 lines: 160 256 processor clocks, 20.032 ms, 49.92 Hz — the idealisation the book uses throughout, with the
board's own processor producing the real interval.

_Avoid_: field, refresh.
*In full: `book/part-3/3.2-video-timing.md` §1.*

### Window

The memory controller's scheduling unit: 500 ns, 128 of them in a colour line, each of two slots. The display fetch
takes one slot of each window it uses.

_Avoid_: burst, block.
*In full: `book/part-3/3.2-video-timing.md` §2.*

### Slot

The smallest unit of the memory bus: 250 ns, 256 of them in a colour line. One client's access is one slot, and
who gets it is decided by the controller's phase counter, not by a ranking.

_Avoid_: bus cycle, tick, time slot.
*In full: `book/part-3/3.3-bus-slots-and-arbitration.md` §2.*

### Phase

The high or low portion of a clock — half a clock period. A phase of the 8 MHz CPU is 62.5 ns, and a bus cycle is
eight of them; a phase of the controller's 16 MHz node is 31.25 ns, and that is the unit Part 3 counts its slot grid
in.

_Avoid_: sub-cycle, tick, state.
*In full: `book/part-3/3.1-clocks.md` §1; `book/part-3/3.3-bus-slots-and-arbitration.md` §2; `book/part-5/5.6-timing-diagrams.md` §1.*

### State

Half a clock period: 62.5 ns at 8 MHz, and the unit a bus cycle is counted in — eight states over four clock periods,
`S0`–`S7` in the manual's own tables. A wait state inserts a whole clock period, which is two of them.

_Avoid_: step, half-cycle, phase.
*In full: `book/part-5/5.5-bus-cycles-and-signals.md` §1 and §4; `book/part-5/5.3-instruction-scripts.md` §1.*

### Refresh

The DRAM's periodic recharge, done by the controller inside the slot grid: it is filler, and it is the one cycle
with no column strobe.

_Avoid_: memory refresh, RAS-only.
*In full: `book/part-3/3.4-refresh-and-dma.md` §1.*

### Video fetch

The controller's read of display words from RAM for the Shifter: one word per internal slot, four words to a group
every 2 µs. The Shifter receives them and decides nothing about them.

_Avoid_: DMA, screen read, blit.
*In full: `book/part-3/3.2-video-timing.md` §3; `book/part-2/2.5-subsystem-video.md` §2.*

### Blanking

The part of a line with no display fetch: the border and the retrace. It is where the sound DMA and refresh get
their slots, and the memory the fetch does not use is not spare capacity.

_Avoid_: border, overscan.
*In full: `book/part-3/3.2-video-timing.md` §4; `book/part-2/2.6-subsystem-sound.md` §5.*

*Sources: the chapters named in each entry; `research/memory-bus-slots.md` and `research/gstmcu-silicon-implementation.md`
for the slot arithmetic those chapters print.*

## 4. Video, sound and the medium

### Group

Four display words — sixty-four bits — as the Shifter takes them: sixteen pixels in low resolution, thirty-two in
medium, sixty-four in mono. A transfer into the shift path is always those four words, whatever the mode; what the
mode changes is how the four shift registers are chained, never how much moves.

_Avoid_: block, chunk.
*In full: `book/part-2/2.5-subsystem-video.md` §3.*

### Palette

The sixteen colour registers the Shifter holds: each twelve bits wide, four per channel, written as a rotated
nibble and read out by the pixel path. Twelve digital lines leave the package, four per channel.

_Avoid_: colour table, CLUT.
*In full: `book/part-2/2.5-subsystem-video.md` §5.*

### Sample frame

A block of words the controller fetches for the sampled-sound path: a frame base, a running count and a frame top live
in the memory controller and point at it, and each sample takes one 16-bit word.

_Avoid_: sound buffer, DMA block.
*In full: `book/part-2/2.6-subsystem-sound.md` §3.*

### Sector

The unit the floppy controller transfers: a header holding its address, then a block of data — 512 bytes on this
machine. The controller finds it by comparing track, sector and CRC, up to four revolutions, and hands the data
over in bursts.

_Avoid_: block, cluster.
*In full: `book/part-2/2.7-subsystem-disk.md` §3; `book/part-1/1.4-media-and-formats.md` §2.*

### Track

One concentric ring on a disk's surface. The 3.5" medium this machine uses has 80 of them, nine sectors each, and a
track is what the drive seeks to before anything is read.

_Avoid_: cylinder.
*In full: `book/part-1/1.4-media-and-formats.md` §1.*

### Burst

The DMA controller's transfer granule: sixteen bytes as eight words, thirty-two clocks, 4 µs of bus. A 512-byte
sector is thirty-two bursts — 128 µs, 0.78 % of the sector's time — and a drive streaming continuously asks for one
every 16.4 ms.

_Avoid_: block transfer.
*In full: `book/part-2/2.7-subsystem-disk.md` §4.*

*Sources: the chapters named in each entry; `research/gst-shifter-implementation.md`,
`research/floppy-media-and-images.md` and `research/dma-controller-implementation.md` for the evidence behind the
numbers those chapters print.*

## 5. The 68000

### Addressing mode

How an instruction names its operand. A six-bit field — three bits of mode, three of register — holds twelve
effective-address modes; the manual's table counts fourteen because it also counts quick immediate, a value packed
into the instruction's own bits, and implied, a register named without an operand field. Both counts are the same
hardware counted two ways.

_Avoid_: operand form, EA.
*In full: `book/part-5/5.1-the-programming-model.md` §5.*

### Status register

The processor's 16-bit register of condition codes and control: the supervisor bit, the interrupt mask, the trace
bits, and the five arithmetic flags.

_Avoid_: flags register, CCR.
*In full: `book/part-5/5.1-the-programming-model.md` §2.*

### Supervisor mode

The privileged mode the part starts in. The `S` bit of the status register selects which stack pointer `A7` names —
user or supervisor — and eight instructions on this part require the supervisor.

_Avoid_: kernel mode, privileged state.
*In full: `book/part-5/5.1-the-programming-model.md` §3.*

### Exception

An event that breaks the instruction sequence and sends the processor through a vector: reset, address error, bus
error, trace, interrupt, illegal instruction, privilege violation, and the TRAP, TRAPV, CHK and zero-divide
families.

_Avoid_: fault, trap.
*In full: `book/part-5/5.4-exceptions-and-interrupts.md` §1 and §2.*

### Exception frame

The words the processor pushes before the handler runs, decided by the exception's group: none for reset, seven
for the two group-0 faults, and three for trace, interrupt, illegal instruction, privilege violation, `TRAP`,
`TRAPV`, `CHK` and zero divide. The order is fixed, and it is not the order the frame reads in.

_Avoid_: stack frame, context.
*In full: `book/part-5/5.4-exceptions-and-interrupts.md` §2.*

### Vector

One entry of the table at the base of memory: the address of the handler the processor jumps to, at the vector
number times four. The table's base is one address the part cannot move.

_Avoid_: interrupt number, handler.
*In full: `book/part-5/5.4-exceptions-and-interrupts.md` §1.*

### Prefetch

The instruction words the processor fetches ahead of its decoder. A fetch is an ordinary read in program space, and
where an instruction issues its fetches is its prefetch class — a counting rule, not a separate bus operation.

_Avoid_: pipeline, instruction cache.
*In full: `book/part-5/5.7-cycle-counting.md` §1 and §2.*

### Microword

One row of an instruction's script: the word the sequencer executes, two clock periods — four states — and eight
when it performs a bus cycle. An instruction's clock count is the length of its script, not a row in a table.

_Avoid_: micro-state, cycle, micro-operation.
*In full: `book/part-5/5.3-instruction-scripts.md` §1 and §2.*

*Sources: the chapters named in each entry; `research/m68000-silicon-implementation.md` for the die and the corpus
that those chapters print, and M68000UM Section 8 for the tables they check.*

## 6. The book's own terms

### Provenance line

The italic `*Sources:*` line that closes every numbered section and names what the section's claims rest on: a
repository path and its section, a ledger id, a sheet, or the book's own arithmetic. A section without one fails
the gate.

_Avoid_: citation, reference list.
*In full: `book/README.md` §"How this book is sourced"; `book/_template.md`.*

### Audit table

The record of a chapter's second read, one row per paragraph, with a verdict (`found`, `overstated`,
`wrong source`, `not found`) and the source's own words where the verdict is not `found`. It lives beside the
chapter, not in it.

_Avoid_: review, proofread.
*In full: `book/README.md` §"How this book is sourced"; `docs/handoffs/documentation-phase.md` §5.*

### In one page

The boxed summary at the head of every chapter: five to eight sentences that are true if the reader reads nothing
else. No claim may live only there — if it matters, it appears again, sourced, below.

_Avoid_: summary, abstract.
*In full: `book/_template.md`.*

### Deep dive

A block inside a section for the reader who will implement the thing: the pin sequence, the micro-states, the
timing arithmetic. It carries evidence like any other paragraph, and a first read may skip it.

_Avoid_: sidebar, detail.
*In full: `book/_template.md`.*

### Reading path

The route through the book that answers one reader's question — use the machine, draw the board, walk a frame,
explain the emulator, programme the 68000, call TOS — named in `book/README.md` so that a reader can take one and
stop.

_Avoid_: guided tour, track.
*In full: `book/README.md` §"Read it along your own path".*

### Claim label

The mark a paragraph carries when its evidence is not a plain document reading: `measured`, `read`, `inferred`,
`ours` or `unknown`. The label travels with the sentence, and an `unknown` names its register row.

_Avoid_: confidence, certainty.
*In full: `book/README.md` §"How this book is sourced"; `book/part-4/4.7-what-we-do-not-know.md` §1.*

*Sources: `book/README.md` (the sourcing rules and the reading paths); `book/_template.md` (the box and the deep
dive); `docs/handoffs/documentation-phase.md` §5 (the second-read rule).*

## Where this comes from

This appendix is the book's vocabulary, not the project's: `GLOSSARY.md` at the repository root carries the design
sessions' words for their own machinery, and it is a different document with a different reader. Every entry above
names the chapter that uses the word in full; where the two documents share a term, the `_Avoid_` line is
`GLOSSARY.md`'s, because retiring a synonym is the project's ruling and the book inherits it.

1. `book/README.md` — the sourcing rules, the reading paths and the label rule.
2. `book/_template.md` — the box, the deep dive and the shape of a section.
3. `docs/handoffs/documentation-phase.md` §5 — the second read, and the two passes.
4. `GLOSSARY.md` — the project's own vocabulary, cited for the retired synonyms and not copied.
