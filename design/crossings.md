# The crossing catalogue — a subscription table

Every wire that leaves one virtual chip and can make another chip run, with the class of the signal,
the chip that drives it, the chip that subscribes to it, the resolver that turns its drivers into a
value, and its rate on the machine's timeline. Chip names are the eight from
`design/virtual-chips.md`; pin names and numbers are the inventory's (`design/board-inventory.md`
§3–§4).

Under ADR 0006 the engine has no "wake" call: a queue ordered by instant, filled by dated resumes and
by **subscriptions** — pending undated reads, fired by the writer's record. This table is the set of
subscriptions the machine is allowed to have, so it is also the bound on the queue's insertion rate.

Frame = **641 024 ticks** = 20.032 ms = **313 lines** of 2 048 ticks (512 CPU cycles), 49.92 Hz — the
GSTMCU's vertical-sync period (`research/gstmcu-silicon-implementation.md` §5.3; ADR 0001's dated
correction of 2026-12-06, #173). The 640 000-tick / 312.5-line / 50.000 Hz frame this line carried until
then was the idealisation. **× 49.92 converts per-frame to per-second** (22 000 frames a second is 1.3 %
off; nothing counts a second in frames).

> ### Correction — 2026-11-11 (ticket #31, owner's ruling)
>
> The virtual chip this file calls *Memory* is the **System Control Unit**, and the DRAM and the TOS
> ROMs are no longer members with pins: they are plain data structures (`Ram`, `Rom`) inside it —
> stores with no timeline, no record, no subscription and no wake. Every statement below about the
> counter, the owner equation, the clients, the beam, the buffer or the leaf stands unchanged; only
> the name and the store boundary moved. Owner's words: *"GSTMCU is too cryptic when you want to
> understand the machine, what about keeping only three letters of the name : SystemControlUnit ?"*
> See [ADR 0014](../docs/adr/0014-the-stores-are-data-structures.md) and `design/system-control-unit.md`.

> ### Correction — 2026-11-11 (owner's ruling, same session)
>
> This chip is the **Timers and events chip** (`TimersAndEvents`). It was *Timers and interrupts* in the
> partition and *Timers* in every operational artefact — a half-renamed vocabulary, which is what made
> the name worth settling. Owner's words: *"maybe we could name it : TimersAndEvents ?"*, on the rule
> that at this stage the chip **selects and names an event**, and presenting it to the CPU as a level is
> the System Control Unit's act. The block that does the selecting is the **event selector**; the file
> `design/timers.md` is now `design/timers-and-events.md`. No decision, rate, record or instant changed.

## 1. The rules

**Class 1 — a crossing.** A subscription whose firing *starts new work* in the receiver: a delivery, a
request, a select that changes a chip's state, a level change, an ownership transfer. Rate set by the
writer, unbounded. These are the rows that matter.

**Class 2 — an answer inside an open exchange.** There is a subscription, but the subscriber opened the
exchange and the answering chip bounds the instant (a bus cycle, a DMA cycle, a vector fetch). It
starts no new work and can later be inlined (ADR 0005's leaf) without moving an instant.

**Class 3 — phase.** A clock is not a wire: it is arithmetic on machine time. No records, no
subscriptions, however fast.

**Data.** Address and data buses are wires with records and no class-1 subscription. A subscriber that
needs the value samples the data wire at the instant of the control record that woke it.

**Self-wake.** A chip resumed at an instant it computed itself — next DRAM slot, timer expiry, group
cadence, FIFO deadline — is not a crossing and has no row here. ADR 0003 requires it to be registered
as a wake instant; that obligation is what keeps the catalogue from becoming a tick table.

**One initiator per exchange, and it is the chip whose timeline the exchange serves** — the System
Control Unit for the video group (the beam), Sound for its refill (the sample clock), the burst owner for a bus grant, the
CPU for a register write. The subscriber is the other end, always.

**Driver identity and release.** A record names the chip that drove it; releasing is a `Z` record. A
release is a crossing in its own right where the receiver reacts to it (`BGACK` released → the CPU
resumes).

**The monitor device is not a chip and has no row here** (owner ruling 2026-12-17, #410): the tube
(`design/beam-raster.md` §6.1) sits off-board at J600 and is fed through a declared synchronous
**pin-level seam** — the levels and the emitted pixel at the machine instant that carried them — with
no record, no subscription and no wake. The pixel stream is that seam's bulk case (ADR 0012: the video
subsystem writes the pixels of its virtual screen); a record per pixel is refused for the same reason
as ADR 0012 refuses it.

## 2. Video and sound delivery

| Wire | Driver | Subscriber | Resolver | Class | Wake condition | Rate/frame | Basis |
|---|---|---|---|---|---|---|---|
| `LOAD` (U400.106 → `U401.37`) + `DCYC` (U400.138), one record per group | System Control Unit | Video | single-driver | 1 | **four words are available** — one record per group, not per word | 4 000 | 80 words per active line ÷ 4 × 200 lines = 16 000 words. The group is the modelled unit because the Shifter's input buffer is 4 words: a stated approximation of the **buffering**, not of the timing |
| `MD0–MD15` (U401.56–71) | System Control Unit | Video (samples, does not subscribe) | tristate bus | data | — | 16 000 records | 4 records per group; payload only |
| `SREQ` (`U401.36` → U400.107; **driver: Sound**) | Sound | System Control Unit | single-driver, active low | 1 | the sample FIFO is about to underflow | ≤ 313 | one refill per line at 50 kHz (3.2 of 4 words consumed per line); ~125 at 25 kHz, ~63 at 12.5, ~31 at 6.25. A 4-word FIFO holds 1.25 lines at the top rate, so refills cannot exceed one per line |
| `SLOAD` (U400.106 port group: 1 control lane + 16 data lanes) | System Control Unit | Sound | single-driver | 2 | answers the `SREQ` it just served | ≤ 313 | up to 4 words per refill, one internal slot (250 ns) each |
| `DE` (U400.141) | System Control Unit | Video (level read, no subscription) | single-driver | data | — | 400 (200 asserting + 200 releasing) | one window per vertically active line, so **two** records a line: a level in an append-only log is its two edges (owner's ruling, 2026-11-13, below). Gates the fetch and the pixel output: Video **samples** the level at each group delivery (`Video.cs`, `ValueAt`), and a group only exists inside the window — `DeliverGroup` runs from the assert edge and from the cadence inside it — so the sample answers 1 by construction and an arm would wake Video 400 times a frame to tell it what its own group record already implies (ticket #55) |
| `DE` — second subscriber: `TBI` (U203.20) | System Control Unit | Timers and events | single-driver | 1 | the same write, counted by Timer B | 200 counts (of the 400 records) | one count per active line: **the assert edge** is what Timer B counts, the release carries no count. Documented (`board-inventory.md` §6.15), not drawn in the redraw |
| `BLANK` (U400.140) | System Control Unit | Video (level read, no subscription) | single-driver | data | — | 313 records | Video is already running when blanking changes, so it reads the level; nothing starts |

> **Ruling — 2026-11-13** (owner, on the third gap comment of #32: *"ok with 1"*). `DE`'s two rows above
> said 200 records a frame, which an append-only log cannot express: a level is its two edges, so a model
> that answers "what is `DE` at instant *t*" from the log emits **400 records a frame** — 200 asserting the
> display window open, 200 releasing it. The row therefore reads 400, and the two per-wire rows are the
> only place that changed: the class-1 wake table below already counted `DE` 400 with two subscribers, so
> the budget never assumed 200. Timer B's own rate is unchanged at **200 a frame** because it counts the
> asserting edges. The alternatives were rejected on their cost, not their correctness: one record per line
> carrying the window's two instants in its lanes makes `DE`'s value composite and takes the level query
> away from `ValueAt`; one record with no release leaves the level reading "open" for the rest of the frame,
> which no reader of the past can undo without looking forward in time.
>
> **Correction — 2026-11-15 (ticket #55).** The ruling above is right about the records and was wrong about
> *who reads them*: the second subscriber is **Timer B only**, and Video is a **level read** — `Video.cs` samples
> `ValueAt(Wires.De, delivery.Instant)` at each group delivery and paints nothing when it answers 0, which is the
> shape `BLANK` already had. The two rows above are now `DE → Video (level read)` and `DE → Timer B`; the record
> count is unchanged at **400**, and so is the class-1 figure below, because a group delivery only exists inside the
> window (`DeliverGroup` runs from the assert edge and from the cadence inside it), so an arm would wake Video 400
> times a frame to tell it what its own group record already implies. `design/video.md`'s own row said this before
> the catalogue did; the three ADRs that still repeat "two subscribers" are filed as their own correction.
>
> **Correction — 2026-12-11 (ticket #68).** Filed and landed: the four ADR statements that repeated it are
> corrected in place — ADR 0008 §1's catalogue bound and §5's rate test, ADR 0011 §6's "what crosses out",
> and ADR 0012 §4, whose title and bullet are restated as *two subscriptions and two level reads* — each
> with a dated block at the head of its file that points back here. No count moved anywhere: the 400 records,
> Timer B's 200 counts and the ≈ 4 734 idle total are the same numbers this table already carried.
| `HSYNC` 143, `VSYNC` 142 | System Control Unit | **nobody in the machine** | single-driver | data | — | 313 + 1 records | the host display stage is not a virtual chip; it reads the log per frame (ADR 0004) |
> **Correction — 2026-11-11** (ticket #27, `research/ste-super-hires.md`). This table's last row read
> `MWE`/`MWD`/`MWK` | **System Control Unit** | **Video** | "a Super Hi-Res write" | ~0 | "never exercised at
> functional level; kept so the pin set is complete". All three of those cells were wrong: the three
> signals are the **Microwire** link (MicroWire Enable/Data/clocK) that the **Shifter drives into the
> LMC1992** (ST Magazine n°44 §"The GST Shifter"; the LMC1992's first three pins; Atari's own
> `MWMASK`/`MWDATA` routine in the *STE Developer Addendum*), and **the STE has no Super Hi-Res mode at
> all** — that name belongs to the TT Shifter.
>
> **And the row does not exist at all.** The LMC1992 is a *member* of Sound, so the Microwire wire never
> leaves the virtual chip — the same case as `FDCS`/`FDRQ` inside Disk — and the two CPU-visible
> registers (`$FF8922`, `$FF8924`) are Sound's, on the owner's ruling of 2026-11-11 (the `SREQ`
> precedent: the pins are on the Shifter's silicon, the logic belongs to the chip whose timeline it
> serves). The CPU's write rides the `SNDCS` select row in §6. Nothing crosses here, so there is no row
> and no rate.

> **Correction — 2026-11-09** (ADR 0011, ticket #20). The first row's basis line called the 4-word buffer
> an approximation of the Shifter's. The buffer is now **the System Control Unit's own**: filled one word per 250 ns
> internal slot, drained as one delivery when the fourth word lands. The delivery instant, the 4 000/frame
> rate and the four data records per group are unchanged; what retires is the hedge on the buffering. What
> remains approximate is the buffer's occupancy against the Shifter's own latch.

> **Correction — 2026-12-01 (#135).** The `SREQ`/`SLOAD` rows' **rates** are the requester's, and the model now
> serves what the level asks. The counter's clock is the granted slot: while `SREQ` stands outside the display
> window, every internal slot is the sound's (`SADEN = ~HDE1 & SREQ`, sheet 20) and the System Control Unit
> fetches one word and asserts `SLOAD` at that slot's +2 phase — so a level held over a whole line would be
> 48 words, not the four the FIFO asks for. The cap stays in the table because it is still the truth about
> the machine: **U401's four-word FIFO is what drops `SREQ`** after "up to four words back to back", and
> that requester is not built (`#135` names it; `research/gst-shifter-implementation.md` §3.7/§4.5 own it).
> `SINT` is a pulse pair 15 ticks apart, not a level, and the same correction applies to any row that read it
> as one: `design/system-control-unit.md` §16 has the four sentences and `check-sound-boundary` the rows.

## 3. CPU, memory and the bus

| Wire | Driver | Subscriber | Resolver | Class | Wake condition | Rate/frame | Basis |
|---|---|---|---|---|---|---|---|
| `AS`, `LDS`, `UDS`, `R/W`, `FC0–FC2`, `A1–A23` | CPU | System Control Unit | tristate bus | 2 | the CPU opens a bus cycle | ≤ 40 000 | one per access; the exchange is bounded by the System Control Unit's answer one full bus cycle past the assertion on the processor clock's 4-tick grid, so this is a request-and-answer, not a crossing |
| `D0–D15` | CPU / System Control Unit / Disk / Blitter | the open exchange | tristate bus (**conflict reported**) | data | — | ≤ 40 000 records | lanes travel together; two differing drivers is a modelled conflict |
| `DTACK` (71) | System Control Unit | CPU | single-driver | 2 | the answering instant arrives | ≤ 40 000 | computed on the processor clock's 4-tick grid; the CPU's wait state is its clock advancing to this record |
| `BERR` (23) | System Control Unit | CPU | single-driver | 2 | a bus fault | ~0 | should never fire on valid TOS software |
| `VPA` (25), `VMA` (24) | System Control Unit / CPU | System Control Unit / CPU | single-driver | 2 | a 6800-style peripheral cycle | per MFP access | the MFP's cycle shape, not an event |
| `RESET` (66) | the CPU (`RESET`'s `rset2`/`rset5`) and the reset network (id **9**, the host's button) | System Control Unit, Video, Timers and events, Disk, Controllers | two drivers, one level, **not exclusive**; **1 = asserted** | 1 | an edge | 2 per `RESET` instruction, 2 per host reset, 1 per boot | **`#92`'s ruling**: the line is low for exactly 124 clocks (measured at 496 ticks), `Pins.RESET` reads it, and the instruction's states wait 2 clocks each so a peripheral can be woken inside the hold. **`#101`** landed the net and its receivers; **`#239`** made the second driver a part (`ResetNetwork`, id 9) and the CPU's own entry real: the machine goes low for 496 of its own ticks and the part re-enters `ResetSequenceAsync` at the first boundary after the release. Two pullers at one instant is normal operation on this net, so the resolver reports no conflict — the record's author is whoever moved the level (`check-reset`, `check-host-reset`) |

## 4. Interrupts

| Wire | Driver | Subscriber | Resolver | Class | Wake condition | Rate/frame | Basis |
|---|---|---|---|---|---|---|---|
| `IRQ` (U203.32) | Timers and events | System Control Unit | single-driver, active low | 1 | the MFP has a pending, unmasked source | one per assertion | the MFP's 16 sources and its priority encoder are internal to Timers and events, one line carries them all |
| `IPL0–IPL2` (33/34/35) | System Control Unit | CPU | single-driver, 3 lanes | 1 | the **resolved level changes** | 1 + 313 + one per MFP assertion | System Control Unit arbitrates VBL 4, HBL 2 and the MFP's request 6 and drives the winner. HBL is raised on **all 313 lines**, vertical blanking included — see the correction below |
| `IACK` (83) | CPU | Timers and events | single-driver | 2 | the CPU acknowledges | one per acknowledge | part of the cycle `IPL` opened |
| `D0–D7` vector | Timers and events | CPU | tristate bus | data | — | one per acknowledge | the MFP supplies its vector; autovector levels need no data |

| `FDINT` 16, `DINT` 17, `BINT` 60, `SINT` 105 | System Control Unit | Timers and events | single-driver, active low | 1 | floppy command done, disk DMA done, blit done, sound frame end | per completion | each sets an MFP pending bit; that is the whole behaviour |
| `KHZ500` (6), `CLK8/4/2` (3/4/5), `SCLK`, `FCLK`, `CLK` | System Control Unit / Video | — | **class 3** | — | never | — | phase only; no records, no subscriptions |

**Correction — 2026-11-21** (U300 study, `research/dma-controller-implementation.md` §4.5). The `FDINT`/`DINT` row of the table above does not describe a hop from the System Control Unit to Timers and events: `FDINT` (`U400.16`) and `HDINT`
(`U400.15`) are **inputs** to the GSTMCU's combiner, driven by the WD1772's `INTRQ` (`U301.28`) and by the ACSI
header's `_IRQ` (`J301.10`), and the GSTMCU NORs them into `DINT` — `*DISKINT` — which is the single disk line
the MFP sees, on `I05` (GPIP bit 5), the pin Atari's guide names. Neither signal comes from the DMA controller,
which has no interrupt pin at all. `BINT` and `SINT` are unaffected: each still reaches its own GPIP source.

**Correction — 2026-11-11** (ticket #28). The `IPL0–IPL2` row and §11 point 4 assumed HBL is suppressed
during the VSYNC pulse, giving ~309 lines. **It is not suppressed.** The horizontal machine runs on all
**313** lines, vertical blanking included: a PAL signal keeps its line-sync pulses through the
vertical-sync lines, and the vendored reference schedules the HBL unconditionally once per line —
`hatari/src/video.c`, `Video_InterruptHandler_HBL`: *"this occurs at the end of every line, on cycle 512
(in 50 Hz)"*, with `Video_AddInterruptHBL` called for every `HblCounterVideo`. So the CPU sees **313**
level-2 autovectors a frame, which is also what makes fullscreen/border demos possible (they act on HBLs
inside the vertical blank). §10's idle total becomes **≈ 4 734** class-1 wakes. What stays open is the
HBL's *position* inside the 2 048 ticks, which is `derived` from the same line ("cycle 512") and remains
the System Control Unit's.

**Note — 2026-11-11** (ticket #28, [ADR 0013](../docs/adr/0013-the-mfp-is-one-encoder-on-one-line.md)).
The `IACK` row and the vector row now have their semantics: the vector byte is `(VR & 0xF0) + n` with *n*
selected **at the acknowledge instant**, the pending clear and the in-service write happen at that instant
(never at `RTE`), and an `IACK` with no selected source is answered by nobody — the System Control Unit's `BERR` timeout
takes the CPU to the spurious vector 24. `IRQ`'s row is unchanged: Timers and events is one line, level 6 only.

## 5. Bus ownership

| Wire | Driver | Subscriber | Resolver | Class | Wake condition | Rate/frame | Basis |
|---|---|---|---|---|---|---|---|
| `BR` (29 in, `BGO` 27 out) | Disk DMA, relayed by the System Control Unit; Blitter directly (`U101.30`) | CPU | **wired-OR (open collector)** | 1 | a burst wants the bus | 1 per transfer | two possible drivers — #23 must confirm the resolver. **Corrected 2026-11-28** (from `research/blitter-implementation.md` §3.4 and register row B4): this row said `U101.13`, which is `D13`; the blitter's request pad is 30, and its grant pads are `BGI` 28, `BGO` 37, `BGACK` 29, `BGKI` 40. **Settled 2026-12-03 (#30)**: two drivers it is, `U400` on `RDY`'s behalf and `U101.30`, and the resolver is wired-OR by construction (`docs/adr/0019-the-bus-is-owned-in-turns.md`) |
| `BG` (28 in / `BGI`) | CPU, in **two segments**: `XCPUBG` CPU → `U101.BGI` 28, `XBLTBG` `U101.BGO` 37 → `U400` | the requesting burst owner, through the relay | single-driver per segment | 1 | the CPU has finished its cycle | 1 per transfer | the CPU stops driving; a real state change. The relay is why a **disk** burst's grant arrives through the blitter |
| `BGACK` (26) | the burst owner: Blitter `U101.29`, or the System Control Unit `U400.26` | CPU, through `U101.BGKI` 40 when the System Control Unit acknowledges | **wired-OR** | 1 | the device has taken / released the bus | 2 per transfer (assert + release) | the release is a crossing: the CPU resumes. Two asserted at once is a **reported conflict**, not an arbitration |
| `RDY` (38 → 135) | Disk | System Control Unit | single-driver, active low | 1 | **one sixteen-byte FIFO has filled** — a burst, not a transfer | ~39 bursts a frame = 234 records (2026-11-21) | the System Control Unit's part is a relay into `BR`; the relay adds no wake |

Six wakes per **ownership change**: three to acquire (`BR`, `BG`, `BGACK`), three on release. The 4-cycle
acquire and release latencies are computed, not scheduled.

> **Correction — 2026-12-03 (#30, [ADR 0019](../docs/adr/0019-the-bus-is-owned-in-turns.md)).** The
> sentence that stood here said cooperative mode is *"a release between words"* and called it a second
> transfer. Both are wrong: **the window is 64 accesses (256 clocks), counted by the master's own 7-bit
> counter of `AS` falling edges from the `BUSY` write**, so a non-HOG blit is `ceil(accesses / 64)`
> ownership changes — a full-screen copy is 500 of them, 3 000 records — and a release can fall *inside* a
> word's read-mix-write, because the state survives the hand-over. `HOG` gates the timeout only: it keeps
> the CPU's share and does not stop the disk from pre-empting at an access boundary. Consequence for the
> class-1 ceiling: a running blit is **not** idle traffic — a full-screen masked copy is 48 000 accesses —
> so the catalogue's ≈4 734 is the desktop's idle figure, and G5's row is workload-dependent. And the
> disk's six records per burst stop being catalogue-only: after #30 its burst is a real transfer too,
> whose grant passes through `U101`.

> **Note — 2026-12-05 (#163).** The four rows above are built. `BR`, `BG` and `BGACK` are real nets
> (`Wires.Br`/`.Bg`/`.Bgack`, with `BusGrant`'s resolvers): `BR` and `BGACK` wired-OR with the
> board's two drivers each, a second acknowledging master a **reported conflict** and not an
> arbitration (ADR 0007), and `BG` point to point in two segments — the CPU's `XCPUBG` is a channel,
> the relay's `XBLTBG` is the blitter's own `BGO` pad read where it lands, because a combinational
> pass-through **adds no record and no wake**. A disk burst is a real transfer now: six records per
> ownership change, `BR` → `BG` → `BGACK` to acquire, the grant falling where the acknowledge arrives
> (`G` negated after `A`, §5.3) and the acknowledge and the request falling together at the end. And
> `RDY`'s 4 µs is **128 ticks**, not 32: eight word cycles are eight bus cycles of 16 ticks on the
> 32 MHz timebase. `Disk.BurstTicks` read `32` with a comment calling it "4 µs at 125 ns" — a unit
> error (32 ticks is 1 µs) whose second victim was `check-disk`'s row asserting it against itself.
> Both are corrected, and the row now asserts the burst's *shape*.

> **Note — 2026-12-06 (#164).** A master's *own* word cycles are **not records**: the blitter's loop
> performs one access a resume and the memory controller answers it through
> `SystemControlUnit.MasterWordCycle`, exactly as the disk burst's eight words go unrecorded. The
> crossings a blit costs are the ownership changes around the loop — six records per window — and that
> is why the class-1 figure for a running blit is `ceil(accesses / 64)` changes rather than 48 000
> records (`check-blitter`'s timetable row counts them). `INT` is the one other crossing: it is a
> **pin level**, `BUSY` duplicated, driven onto the MFP's `GPIP3` through `TimersAndEvents.DrivePin`
> and recorded as no wire at all, the same shape the two ACIAs' `IRQ` takes.

**Correction — 2026-11-21** (U300 study, `research/dma-controller-implementation.md` §4.2). The `RDY` row's
rate and its wake condition were both wrong by a factor of 32. The DMA controller asks for the bus **once per
sixteen-byte FIFO fill**, not once per transfer: `RDY` is asserted for one burst (eight word cycles, 32 CPU
clocks = 4 µs) and released, 32 times a sector and **~39 times a frame** while the floppy streams continuously
(625 bytes ÷ 16) — so the row's "~60" is the burst count and the class-1 records are **234 a frame**, six per
burst. `design/disk-path.md` §3 carries the same correction.

## 6. Register accesses and selects

| Wire | Driver | Subscriber | Resolver | Class | Wake condition | Rate/frame | Basis |
|---|---|---|---|---|---|---|---|
| `CS` on the Shifter (`A1–A6`, `LD`, `HD`) | System Control Unit | Video | single-driver | 1 (write) / 2 (read) | a **write** to a Shifter register | ~10 idle, up to 939 in a raster demo | a write changes the target's future behaviour; a read only answers the cycle |
| `MFPCS` | System Control Unit | Timers and events | single-driver | 1 / 2 | a write to the MFP; reads answer | per access | the MFP's register file is its state |
| `SNDCS` 19, `SNDIR` 18 | System Control Unit | Sound | single-driver | 1 / 2 | a PSG or LMC write | per access | `SNDIR` is the Microwire direction line. **This row now carries `$FF8922`/`$FF8924` too**: the LMC1992 is a Sound member, so its two registers and the Microwire shift live inside Sound (owner's ruling on #27, 2026-11-11 — the same rule as `SREQ`: physical pins on the Shifter, logic owned by the chip whose timeline it serves) |
| `FCS` 136 | System Control Unit | Disk | single-driver | 1 / 2 | a DMA-controller register access | tens | |
| `JOYWE` 101, `JOYWL` 102 | System Control Unit | Controllers | single-driver | 1 | a joystick port read select | per read | the strobe is the crossing, the data is not |
| `N6850` 48 | System Control Unit | Controllers | single-driver | 1 / 2 | a keyboard-ACIA access | per access | MIDI shares the pin and is out of scope |
| `CMPCS` 139 | System Control Unit | — | single-driver | — | cartridge/shadow, out of scope | — | listed for completeness |

**One write costs two wakes**: the CPU's cycle start wakes System Control Unit (class 2, bounded) and the System Control Unit's select
wakes the target (class 1). ADR 0004's driver identity is what makes the second hop honest — the System Control Unit is
the machine's only address decoder (its `RAM`/`DEV`/`DMA` space selects never leave `U400`), so it is
not a relay that could be collapsed away.

## 7. Disk

| Wire | Driver | Subscriber | Resolver | Class | Wake condition | Rate/frame | Basis |
|---|---|---|---|---|---|---|---|
| `DCYC` (138, DMA-cycle record) | System Control Unit | Disk | single-driver | 2 | the DMA cycle is serviced | 312 while streaming | 625 bytes/frame ÷ 2 |
| `FDCS`, `FDRQ`, `CD0–CD7`, `CR/W`, `CA1`, `CA2` | Disk (internal) | — | — | — | **not crossings** | — | both `U300` and `U301` are inside the Disk chip, so the FDC↔DMA handshake never leaves it |
| `STEP`, `DIRC`, `WG`, `WD`, `MO`, `RD`, `DDEN`, `TR00`, `WPRT`, `IP` | Disk | drive (off-board) | — | 1 | drive control | 0 in v1 | no drive model in the skeleton; listed so the pin set is complete |

## 8. Input

| Wire | Driver | Subscriber | Resolver | Class | Wake condition | Rate/frame | Basis |
|---|---|---|---|---|---|---|---|
| `JOYAH/JOYAL`, `BUTTON`, `PEN`, `PAD0X–PAD1Y` | host (J500/J501) | Controllers | single-driver per lane | 1 | the user moves something | ~0 idle | input only moves when the user does |
| `ACC` | paddle network (LM556) | Controllers | single-driver | 1 | a paddle conversion | per conversion | the GSTMCU measures the pulse width |
| IKBD serial data in | keyboard (off-board) | Controllers | single-driver | 1 | a key or mouse event | ~0 idle | the walking skeleton has to be typed on |

> **Correction — 2026-11-11** (ticket #10, owner's ruling). The last row's basis line is superseded: the
> walking skeleton is **not typed on**. Its Controllers chip is a stub — the ACIA decodes and answers
> "transmitter empty, no received byte", no IKBD byte ever arrives, and EmuTOS gives up after its own
> 300 ms timeout (`bios/ikbd.c:1041`). Typing, the mouse and the pads belong to
> [#21](https://github.com/laurentprudhon/the-st/issues/21), with [#12](https://github.com/laurentprudhon/the-st/issues/12)
> owning the window they would be typed into. The row itself — one class-1 crossing, driver the keyboard,
> subscriber Controllers — stands unchanged; see `design/walking-skeleton.md` §1.

> **Rate filled — 2026-12-01, #21.** The last row's `~0 idle` is right about the *wire* and now priced per
> record, since the model paces it one character at a time (40 960 ticks, 781.25 bytes/s —
> `design/input-path.md` §2, §9): a keystroke is 2 wakes (make, break), a mouse record 3, a pad event 2, a
> boot's handshake 2; idle is zero bytes, and the only bound on a burst is the IKBD's own ring — six queued
> mouse records, 23 ms. The level the row carries into the machine is `N6850` → `GPIP4` → MFP source 6, per
> #28's comment on #21, and Controllers owes the level and its changes, never the interrupt.
>
> **What drives the first row now — 2026-12-01, #21.** The joystick's four directions and its **first** fire
> button are the only lanes here with a producer; `PEN` and `PAD0X`–`PAD1Y` have none, because **pads and the
> pen are not emulated** (owner's instruction 2026-12-01; `design/input-path.md` §8). Those pins rest inactive
> and a constant level changes no instant — the same treatment `walking-skeleton.md` §5 gives `GPIP`'s tied
> lines. The row stays in the table because the pins exist on the board and the wiring is what the reader is
> looking at.
>
> **The one cost at idle is the chip's own cadence, and it is not a crossing**: Controllers resumes **once per
> matrix column** — 1 408 ticks, 15 to a pass, ≈454 resumes a frame — because the scan is the model's
> (owner's instruction, 2026-12-01: the reader must see how the keyboard works, and the pointer is its port's
> quadrature pairs). That is a chip's own timeline in ADR 0003's sense, not a wire; nothing is appended.

## 9. What is explicitly not a crossing

Kept as a list because the ticket's requirement is that these are **invisible by construction**, not by
convention: a wire that appears here has no class-1 subscriber to register, and where the wire does not
exist at all (class 3, internal state) nothing can subscribe.

- **Data buses**: `D0–D15`, `A1–A23`, `MD0–MD15`, `CD0–CD7`, `SD0–SD7` (internal to Sound), `PD0–PD15`.
- **Completions**: `DTACK`, `BERR`, `VPA`, `VMA`, `IACK`, `*SLOAD`, `DCYC`. Class 2: they answer an
  exchange the subscriber itself opened.
- **Clocks**: `CLK`, `CLK8`, `CLK4`, `CLK2`, `FCLK`, `SCLK`, `KHZ500`. Class 3: not wires.
- **Inside a chip**: the video beam counter, the DRAM refresh counter (its address advances every 2 µs and
  reaches the DRAM muxes as `RA0`–`RA9` — `MAL0–MAL9` in our pin list is the same ten lines), the
  sound address counter and frame pointers, the slot scheduler, the decode PLA, the MFP's four timer
  counters and its event selector, the PSG tone counters, the Blitter's address pointers,
  the FDC's MFM shift register and CRC, the keyboard ACIA's framing counters.
- **Glue absorbed by a chip**: the palette latch `U511`, the pixel pipeline `U500/U501`, the DE/LOAD
  pipeline `U304/U306`, the RAM transceivers. `LATCH` is therefore Video-internal, not a crossing.

## 10. Totals

Class-1 wakes per frame, by workload:

| Workload | Wakes/frame | Dominant terms |
|---|---|---|
| GEM desktop, idle | **≈ 4 734** | video groups 4 000 · `DE` 400 (Timer B counts the assert edge; Video reads the level) · HBL 313 · VBL 1 · Shifter/MFP register writes ~20 |
| Floppy load | ≈ 4 810 | + `RDY` ~60, `FDINT` ~20, disk selects |
| Raster demo | ≈ 5 670 | + up to 939 Shifter register writes |

Class-2 queue entries are separate and much larger: **≤ 40 000 bus cycles/frame**, ~4 entries each —
the 40 % bill ADR 0005 records for #10, and the reason the memory leaf exists as a planned option.

**Note — 2026-11-14** (ticket #44, measured on the boot at `42d8358`). The bus costs **4.44 pops a bus
cycle**, not 4: the CPU's assertion group wakes the System Control Unit once, the release wakes it once
more to read a record it never uses, and the leftover arm of the previous instant fires stale. The
*release wake* was priced as removable by naming the lane a subscription accepts, and it is not: it also
re-arms the chip's held date, so its arrival number orders that chip's next structural event against
another chip's — removing it moves `run.stream` at 711 instants of a 300-frame boot while every counter
of the machine stays identical, and it is 0.63 ms a frame *slower* over six alternating pairs. The rows
above are unchanged; `tests/performance/FINDINGS.md` §9 is the measurement (ADR 0006's revision of the
same date records the ruling).

The old 10²–10³ band is gone, and the reason is a decision, not an error: the video group delivery is a
crossing at 4 000/frame by the owner's ruling of 2026-11-05 (one wire event per four words, an approximation
of the Shifter's input buffer). Everything else in the table stays two to three orders below the bus
traffic, which is the property the design actually needs.

## 11. Open points

1. **Resolvers.** Which nets are genuinely open-collector is #23's inventory. Until it lands, every wire
   defaults to tristate, the strictest resolver, so an unlisted multi-driver net shows as a reported
   conflict rather than as a wrong value. `BR`/`BG`/`BGACK` are almost certainly wired-OR (`U101` and
   `U400` both on the net).
2. **`DE` → `TBI` is documented, not drawn** (`board-inventory.md` §6.15): one `System Control Unit → Timers and events`
   crossing per active line, unverified at the pin level.
3. **`TAI`'s edge — answered by #28 (2026-11-11).** Timer A counts the **74LS164-delayed copy** of `*SINT`
   (128 master ticks ≈ 4 µs; `derived`), while `GPIP` bit 7 / source 15 sees the record's own instant. See
   [ADR 0013](../docs/adr/0013-the-mfp-is-one-encoder-on-one-line.md) and `design/timers-and-events.md` §3.
4. **HBL during the VSYNC pulse — answered by #28 (2026-11-11).** There is no suppression: the
   horizontal machine runs on all 313 lines, so the CPU sees 313 level-2 autovectors a frame. Evidence
   and the corrected totals in §4's dated block.
5. **The sound refill's exact slot — answered by #20 (ADR 0011).** It is a rule, not a slot number: the
   refill takes the **first blanking internal slot after `SREQ` is asserted**, up to four words
   back-to-back, and never enters a display window (`snden = ~hde1 & sreq`, `mcucontrol.v:95`). #26 keeps
   the FIFO depth and the sample cadence; placement is settled here.
6. **Same-tick ordering — answered by #7, and there is no table** (ADR 0007). The three `IPL` sources
   never reach the queue as three wire events: the System Control Unit resolves them into one three-lane record by taking the
   highest asserting level (6 > 4 > 2). Two bus masters on `BR` produce one identical wired-OR record,
   and the grant follows request order (earliest assertion, `seq` breaking a same-instant tie), with a
   simultaneous `BGACK` double drive reported as a conflict. A video group and a CPU cycle never share
   an instant: they occupy an internal and an external slot, 8 ticks apart.

## 12. Revision history

The first version of this document was drawn on the seven-chip partition and on a "wake = any event"
reading. Four corrections produced this version, each with its evidence in the ticket:

1. **The partition is eight chips**, and the Blitter is one of them (two-DMA rule).
2. **`SREQ`/`*SLOAD` are the sound path; `DCYC`/`*LOAD` the video path** —
   `research/bus-arbitration.md`, `research/schematic-evidence.md` §1.
3. **The video delivery is one wire event per four words, initiated by the System Control Unit**, and the sound refill is one
   wire event per FIFO demand, initiated by Sound (owner's rulings, 2026-11-05).
4. **The catalogue is a subscription table, not a trigger list** (ADR 0006): a class-2 completion costs
   a queue entry and starts nothing.

Rates also changed where the old arithmetic was wrong: the video fetch is **16 000 words/frame** (80 per
active line × 200), not a per-line count multiplied by 313; the sound word rate is **1 000 words/frame
at 50 kHz stereo** (2 000 bytes), not 1 001 or 500 — the 1 001 was the 20.032 ms arithmetic and the
model's frame is 20.000 ms (#26); and the FDC↔DMA handshake is internal to Disk, so `FDRQ` is not a crossing at all.
