# The System Control Unit — the counter, the owner equation, the stores, the clients

> ### Correction — 2026-11-11 (ticket #31, owner's ruling)
>
> This file is `design/memory.md` renamed. The chip it describes is the **System Control Unit**, and
> the DRAM and the TOS ROMs are no longer members with pins: they are plain data structures
> (`Ram`, `Rom`) inside it, defined in §2. Owner's words: *"GSTMCU is too cryptic when you want to
> understand the machine, what about keeping only three letters of the name : SystemControlUnit ?"*
> and, on the store interface, *"the C# interface of the ram and rom data structures should reflect
> as much as possible the real pins (row / columns) but not the timing, all folded in a single
> call."* The decision is [ADR 0014](../docs/adr/0014-the-stores-are-data-structures.md); the
> vocabulary rule is *memory names the resource, never the chip* (`GLOSSARY.md`). Everything below
> about the counter, the owner equation, the clients, the buffer and the leaf is unchanged by the
> split — §1, §2 and §6 are the sections the split rewrote or added.

Implementation-facing companion to tickets [#20](https://github.com/laurentprudhon/the-st/issues/20)
and [#31](https://github.com/laurentprudhon/the-st/issues/31), and to
[ADR 0011](../docs/adr/0011-memory-owns-the-slot.md) and
[ADR 0014](../docs/adr/0014-the-stores-are-data-structures.md). Decisions live in the ADRs; this
file is the shape the code takes, so #10 has nothing left to interpret. Engine rules assumed: ADR
0003 (a chip owns its clock), ADR 0004 (wires are append-only logs), ADR 0005 (the chip is on the
same rules), ADR 0006 (subscriptions), ADR 0007 (no priority table), ADR 0008 (five verbs, anchors
not samples), ADR 0009 (the answering-instant contract).

Catalogue rows and rates are `design/crossings.md`'s. Pitch, slot and window figures are
`research/memory-bus-slots.md`'s; the owner equation is read from the STE reconstruction
(`research/gstmcu-reconstructions.md`, correction of 2026-11-09).

## 1. What the chip is

**Members (inside the System Control Unit):** the DRAM controller and its decode, the refresh
counter, **the video fetch stream** (video address counter, `LINEWIDTH`, hscroll, the **4-word
fetch buffer**), **the sound fetch stream** (sound address counter and frame pointers), sync
generation (`HSYNC`, `VSYNC`, `DE`, `BLANK`, `DCYC`), the chip-select decode, `DTACK`/`BERR`, and —
from #20 and #28 — the `IPL` arbitration.

**Inside it as plain data, not as members:** `Ram` and `Rom`, the two stores of §2. They are not
chips and not members in the sense above: no pin of theirs leaves the chip, they own no clock, they
subscribe to nothing, nothing wakes them, and their access instants are this chip's slot grid
(ADR 0014). That is the distinction the split buys, and a reader needs it anyway — *what has a
timeline* versus *what holds bytes*.

**Clients (served, not members):** the 68000, the Blitter **as a bus master**, and Disk DMA **as a client**
— the DMA controller has no address pins and no grant logic, so it raises `*RDY` and this chip performs the
burst (§14); Sound as a refill requester.

**Not members, and not clients either:** Sound's Shifter-side FIFO and its `SREQ` generation
(Sound's, by the 2026-11-05 ruling); the disk DMA controller (Disk's); the Blitter (its own chip,
external master, #30). Membership was settled by #5's two-DMA rule and is not re-opened here.

## 2. The stores

Two data structures, sketched in [`design/stores-sketch.cs`](stores-sketch.cs). The interface **is**
the pins, each access is one call, and no timing crosses it: no cycle cost, no latch state, no
strobe sequence, no record, no subscription, no wake.

```csharp
public enum Lane : byte { High = 0, Low = 1 }        // CASnH / CASnL — and U102 / U103

public sealed class Ram                                // 2 banks x 512 rows x 512 cols = 1 MB
{
    public ushort Read (int bank, int row, int column);
    public void   Write(int bank, int row, int column, ushort word);
    public byte   ReadByte (int bank, int row, int column, Lane lane);
    public void   WriteByte(int bank, int row, int column, Lane lane, byte value);
    public void   Refresh(int row);                    // both banks, one row address
    public Span<byte> MachineBytes { get; }            // host only
}

public sealed class Rom                                // 2 x 27C010 = 128K words = 256 KB
{
    public ushort Read(int address);
    public byte   ReadByte(int address, Lane lane);
    public Span<byte> MachineBytes { get; }            // provisioning path (ADR 0010)
}
```

**Why this shape.** `RAS0`/`RAS1` select a bank, `MAD0–MAD9` carry the row and then the column,
`CASnH`/`CASnL` pick the byte lane inside the bank, and `WE` decides the direction — so those are
the parameters and nothing else is. The **controller computes row and column** (it owns `MAD0–MAD9`
and the address latch); the store receives two indices and does no address arithmetic. The ROM has
no multiplexing and no strobes, so its signature is *shorter* than the RAM's — which is what the two
parts look like on the board, and why `Ram` and `Rom` are two types rather than one type with a
read-only flag. Every call is closed: one access in, one value out, no state left behind that a
caller must revisit.

**The population, once** (one machine, no switches — the map's standing preference):

| | Parts | Wiring | Capacity |
|---|---|---|---|
| Bank 0 | 16 × `C0101743-002` (41256-class, 256K×1) | `RAS0`, `CAS0L`/`CAS0H`, 512 rows × 512 columns × 16 bits | 512 KB |
| Bank 1 | 16 × `C0101743-002` | `RAS1`, `CAS1L`/`CAS1H`, same geometry | 512 KB |
| Total | 32 parts in the four SIMM sockets `U600–U603` | | **1 MB** |

`design/board-inventory.md` §2.3 reads "16 × … populate them (1040STE = 2 banks populated)"; the
figure is **per bank**, which is why the inventory's arithmetic (16 × 256K×1 = 512 KB) and the
machine's 1 MB agree. `MAD0–MAD8` carry the nine bits a row or a column needs; this population does
not use `MAD9`.

**`Refresh(row)` is one row, not one row per bank.** The controller keeps a single 512-row counter
and strobes one row address on both `RAS` lines; the counter advances one row per 2 µs, so a bank is
walked every 1.02 ms and a per-bank refresh would halve that — it does not (ADR 0011 §5, corrected
2026-11-21 against the design; the old 7.8 µs / 8.2-slot arithmetic is retired). `documented` in the
study's §3.4 from the design's own chain, not read off a schematic.

**`MachineBytes` is the host's, and only the host's.** It is a `Span<byte>` over the store in
**machine byte order** — big-endian pairs, index `2n` the high byte of word `n` — which is why the
backing array is a `byte[]` and the word accessors assemble from two bytes: a raw span over a
`ushort[]` would show every word byte-swapped on a little-endian host, and the debugger would lie.
It serves display inspection, the debugger and side-loading, and it is **not** a second path into
the machine: no virtual chip may hold it (ADR 0005 invariant 1 stands — a chip's only route to
memory is its pins). And because a host write is a change of state with no bus cycle behind it, it
carries no record and no instant: **the host writes only while the machine is stopped** — before
instant 0 for provisioning and fixtures, or between two scheduler steps for a debugger poke. That is
the whole determinism argument, and it needs no new record kind.

**A store is not a chip, and the proof is measurable.** `design/crossings.md` keeps the same rows
and the same rates after the split: 4 000 group deliveries, ≤313 refills, ≤40 000 class-2 bus
entries. Nothing in that table is a DRAM or a ROM pin, because none of those pins ever crossed to
another virtual chip — `MAD0–MAD9`, `RAS0/1`, `CAS0H/L`, `CAS1H/L`, `WE` and `ROM0–ROM6` are
internal to `U400`'s decode and to the sockets beside it.

## 3. One cycle, two slots, one counter

```
cycle  = 500 ns = 4 CPU clocks = 16 phases          (31.25 ns each; the ring's period)
slot   = 250 ns = 2 CPU clocks = 8 phases           (one DRAM access)
cycle  = 1 internal slot + 1 external slot          (8 of the 16 phases each)
line   = 512 CPU clocks = 128 cycles = 128 I + 128 E slots = 64 µs
```

The counter is **phase, not a schedule**: `addrselb = ~time5` in the reconstruction — a decode of the
8-phase ring. Nothing can widen it, and no client can jump it. Therefore:

- **No record exists for a slot.** `design/scheduler.md` §2's two entry kinds and §6's anchors are the
  whole bookkeeping; a slot is an arithmetic position in the counter, never a wire event.
- **An answering instant is one full bus cycle past the assertion, on the CPU clock's own
  4-tick grid.** The flip-flop is clocked on `ICLK8B`, whose edges are one CPU clock apart (every
  fourth phase), so an assertion on that grid is answered 16 ticks (4 clocks) later — the
  zero-wait cycle, whichever slot of the 16-tick window it stood in (#467). That is ADR 0009's
  "round up to 4" and the whole of the wait-state model: the CPU's own cycle has no slot to lose.
  A granted master still waits on the grant, and a contended slot's wait is what study §5.4's "a
  slot's worth of waiting costs 250 ns = two clocks" still costs. The answer may therefore land
  on phase 0, the instant of a video group delivery — the two writers of `MD` share one wire, so
  a reader of a cycle's data takes the record by sequence and never by instant (#467).
- **CPU throughput is capped by the phase** — at most one external access per 4 clocks, 4 MB/s.

## 4. The owner equation (internal slots)

**One rule, no ranking:**

```
internal slot owner = video    if the horizontal display window is open
                      sound    else if SREQ is pending
                      refresh  otherwise
```

Read from the STE reconstruction's enables, which make the `casez` arms mutually exclusive
(`research/memory-bus-slots.md` §7, correction of 2026-11-09):

| Signal | Source | Meaning |
|---|---|---|
| `hde1` | `gstmcu.v:906` (`hde1 <= hde`), horizontal only (`DE <= hde & vde`, `gstmcu.v:907`) | the display window, open on all 313 lines |
| `refb = hde1 \| sreq` | `mcucontrol.v:63` | refresh is selected only when the window is shut and sound is idle |
| `snden = ~hde1 & sreq` | `mcucontrol.v:95` | sound is enabled only outside the window |
| `REF = addrselb & ~refb` | `gstmcu.v:142` | a refresh cycle is an internal slot with nobody else claiming it |

Consequences the code must honour:

1. **No client can enter a window it does not own.** Video cannot take the external slot (the external
   phase's RAS term requires a pending CPU access); the CPU cannot take the internal one.
2. **Refresh is filler, never a preemptor.** The address advances every 2 µs but a row is only *strobed*
   in blanking; a row whose turn fell inside the display window waits for the next blanking slot, which is
   why the memo calls refresh "unused time slots".
3. **Sound lives in blanking**: 48 internal slots per line against ≤3.2 needed, and refresh's share is
   at most **32** of those 48 slots: the refresh address advances one row per 2 µs on the 500 kHz
   tap, and only the *cycles* wait for blanking, so a ten-stage walk is 2.05 ms against the 41256's 8 ms —
   deliberate over-refreshing, which is what the machine's own analysis reports (study §3.4, §5.2).
4. **A wider window costs refresh and sound their slots, not the CPU.** There is no overscan stretch in
   the reconstruction or in either vendored emulator; recorded as a fidelity gap, not modelled as a rule.
5. **Border lines do not hand their window slots over.** `hde` is horizontal, so the window exists on
   all 313 lines and its slots are reserved-and-idle when `DE` is low.

## 5. The clients and their answering instants

| Client | Kind | Demand arrives as | Served at |
|---|---|---|---|
| **Video** | computed | nothing — the chip's own counters | one word per cycle while the window is open; a group delivery on the 4th word |
| **Sound** | answered | `SREQ` (`Sound → System Control Unit`, class 1) | the first blanking internal slot after the assertion, up to 4 words back-to-back |
| **CPU** | answered | a bus cycle (`AS`, `R/W`, `FC`, `A1–A23`, class 2) | one full bus cycle past the assertion on the CPU clock's 4-tick grid — 16 ticks (4 clocks) later — then `DTACK` |
| **Disk DMA / Blitter** | answered | a granted bus (`BGACK`) | their external slots while the grant holds |
| **Refresh** | computed | nothing — the row counter's expiry | the next unclaimed blanking slot |

**The chip never initiates a sound fetch.** It answers `SREQ`; the FIFO, the cadence and the refill
*semantics* are Sound's (#26), and only the *slot* is the System Control Unit's.

**One timetable, three client kinds** — computed, answered-by-wire, answered-by-bus — all resolved
against the same phase counter. There is no second mechanism and no per-line plan: nothing is precomputed
at the line boundary.

## 6. The video fetch buffer — the chip's, why it exists, and why it is not a store

4 words, one group, inside the System Control Unit (owner's ruling, 2026-11-09):

- **Fill:** one word per cycle while the window is open — the fill rate *is* the phase counter's rate.
- **Drain:** one group delivery when the 4th word lands; the four words go out on `MD0–MD15` and the
  `DCYC`+`LOAD` record is appended.
- **Why it sits here:** it makes the counter legible. 16 px per word at the 8 MHz pixel clock is one word
  per 4 clocks, and one internal slot per 4 clocks is what the phase counter gives — the identity the
  whole machine rests on is now visible in one place instead of being an unexplained property of a
  Shifter-side buffer.
- **Why the split does not move it:** it is a *timing* structure, not storage. Its occupancy is a delivery
  instant — filled one word per internal slot, drained as one group — so putting it in `Ram` would move an
  instant into a store that has none, and its 4 000 deliveries a frame are the catalogue's rows, not a
  store's business.
- **Unchanged:** 4 000 deliveries/frame, 16 000 data records, every instant in `crossings.md` §2.
- **Still approximate:** the buffer's occupancy against the Shifter's own latch/staging. That is where the
  honest hedge now lives, replacing "the group is a stated approximation of the buffering".

## 7. The Level 1 / Level 2 seam — retired

The owner's ruling of 2026-11-09: **the machine is bus-aware throughout; there is no Level-1 step.** A
"4 clocks" answer would have been a second path, not a simpler one, because the chip already computes
every instant from the counter. Consequences for the code:

- **No internal-share constant exists.** With no stretch, the share is structurally 1 per cycle and never
  varies; the constant the ticket expected to keep is not needed.
- **Contention is the external slot's**, and it is already the arbiter's business (ADR 0007): a granted
  master holds the external slots, a pending CPU cycle waits for the release.
- `design/validation.md` §7's "Level 1 models none; nothing can fail for a contention reason" is
  corrected — a run can now fail for a contention reason.

## 8. What crosses out, and what never does

Out (exactly the catalogue's rows, no additions): the group delivery (`DCYC`+`LOAD`, one record per four
words), the refill answer (`SLOAD`), `DE` (one class-1 subscriber: Timer B counts the asserting edge, and
Video reads the level), `BLANK`, `IPL0–IPL2` as
one resolved three-lane record, `FDINT`/`DINT`/`BINT` (frame ends and completions), the CPU's `DTACK`/
`BERR`, the register selects (`CS`, `MFPCS`, `SNDCS`, `FCS`, `JOYWE`, `JOYWL`, `N6850`), and the `RDY` →
`BR` relay for disk DMA. `HSYNC`/`VSYNC` go nowhere in the machine.

Never (invisible by construction): the slot decisions, the owner equation, the 8-phase counter, the
DRAM address latch, the refresh counter and its addresses, the fetch buffer's occupancy, the per-word
fetch addresses, the video and sound counters' progress — and, since the split, every byte the stores
hold.

## 9. Counters, anchors, deadlines

**Anchors** (internal register log, one driver, stamped with the chip's clock; ADR 0008 §6):

| Log | Anchor at |
|---|---|
| line counter | each line start (313/frame) |
| video counter | `VBASE`/`VCOUNT`/`LINEWIDTH`/hscroll software writes, the VBL reload, **and one per line start** |
| sound frame pointers (`FBASE`, `FCOUNT`, `FEND`, mode) | software write; frame load |
| refresh row index | each expiry — one in four lines, 78/frame; the payload is the counter's `RA9`…`RA0` (2026-11-30, below) |

The per-line video anchor is the owner's refinement: **addresses are produced by registers**, so a frame
can be understood only if the values that enter the address arithmetic are logged — but the per-word
fetch (16 000/frame) is arithmetic and never logged. The line anchor costs 313 records and makes each
line reconstructible without replaying the frame.

**The video counter is arithmetic on the line phase (#391).** `BeginVideoLine` stores the line base,
`fieldBase + offsetLines * LineWidthBytes()`, where `$FF820F` is an additive word stride (#390: 160 +
2×value colour, 80 + 2×value mono) and `fieldBase` is the video base the counter reloaded with at the
frame (#492: `$FF8201`/`$FF8203`/`$FF820D` are latches the counter reads only at the `FRAME` pulse —
the field's wrap and, a second time, line 310 (50 Hz) / 260 (60 Hz) cycle 60; their write nets
`WVIDBH*` have no other reader, so the value written is invisible
until the next reload (`research/gstmcu-silicon-implementation.md` §5.3, §5.5 step 4). A base
store anywhere inside the field, the top and bottom borders included, is therefore invisible until
the next reload, and a launch's first field counts from whatever the latches hold; the witness is
`check-counters`' base-latch row; mid-frame redirection is the writable counter's job). While `DE`
is open the counter is
`lineBase + 2 * floor((instant − deAssert) / 16)`, clamped to the line's slots — 80 words (160 bytes)
in colour, 40 (80 bytes) in mono (Hatari `Video_CalculateAddress`, video.c:1470-1560; Steem
`UpdateVideoCounter`, mmu.cpp:620-680). Before `DE` it is the base, after `DE` the end value, and on a
blanking line the base. There is no second mutable counter: `HeldAt`/`ReadRegister` and
`AddressFor(AddressSource.Video)` call `VideoAddressAt`, and `DeliverGroup` fetches its four words from
`lineBase + 2 * (4 * groupIndex + word)` without advancing anything. A store to the STE triple
`$FF8205/07/09` masks the reconstructed value to 22 bits (`& 0x3FFFFE`: high byte `& $3F`, bit 0 clear)
and, **before the line's fetch window opens or on a line that never fetches**, moves the counter at
once (`lineBase = written − 2 * slotsAt(instant)`) and persists across the field until the frame's
reload; **inside the display or its right border** the chip delays it to the line's close — the
current line's fetch keeps the old address, the next line starts from the written value, the shift
persists until the frame's reload (`fieldBase`, #492), and a read answers the delayed value (Hatari
`Video_ScreenCounter_WriteByte`/`ReadByte`, `VideoCounterDelayedOffset`; the counter itself reloads
from the base registers twice a field, at the wrap and at line 310/260 cycle 60 — where the colour field also raises `VSYNC` (#538) — see below). The slot-edge floor is pinned by `check-counters` and
the oracle suite's `scn.counter.quantum` (`deltas=4,4,4,4`); the delayed store by `check-counters`'
counter-store row (#492).

**The `FRAME` reload happens twice a field (#492).** Besides the wrap (the VBL line) the counter
takes the base again three lines before the field's end — line 310 at 50 Hz, 260 at 60 Hz, **cycle
60** (`RESTART_VIDEO_COUNTER_CYCLE_STE`: Hatari's intermediate HBL, `Video_RestartVideoCounter` on
`RestartVideoCounter_Line_50/60`, "only in low/med res" — high res has the wrap alone). Taken from
Hatari, per the owner's word after Steem SSE 4.2.0 R10 was read for the same instant (Steem:
`event_start_vbl` at `nLines−3`, `GLU_RELOADVC_50` = 70, cycle 70 on the colour tube and 0 on the
mono one; record `docs/handoffs/the-st-492-after-the-vbl-request.md` §1b). The witness is
`check-counters`' second-reload row: line 310 cycle 59 still walks from the handler's store
(`$057D40`), cycle 61 reads the base (`$067840`), and high res keeps its store through line 500.

**The VBL request is raised at the field's wrap, after the reload (#492).** `VINTB` (level 4) is not
raised at the `VBLANK` window term (`design/beam-raster.md` §4.3): a request there would arrive five
lines *before* the `FRAME` reload and erase the counter store a VBL handler makes — the braindamage
demo's post-3D sections set `$FF8205`/`$FF8207` from `$0c3062` to walk eleven `$050000…$0A0000`
screen buffers, one a field, and a request before the reload leaves the field on the stale base
buffer (the "completely broken" screens). Hatari puts its VBL at HBL 0 and reloads the counter
there; the witness is `check-counters`' wrap row (level 0 inside the 50 Hz `VBLANK`, 4 after the
wrap, and the store that follows stands for the field) and `check-ipl`'s 60 Hz pair.

**The refresh row's anchor was removed, kept, and made to carry the counter — 2026-11-30 (#134).** The
ruling of 2026-11-29 (*"we can write to a simple variable with no trace of what happened in the past, not to
a log"*) took the anchor out, and the owner reverted it the same day: *"not many records a frame, i revert my
ruling, keep the memory refresh records"* — and then asked that the record carry the counter's own value
rather than the four-line index it used to carry. So the row counter is both a field (the walk,
`_refreshRow`, arithmetic on the 2 µs tap) and one anchor in four lines whose payload is `RA9`…`RA0`: the
value that enters the address arithmetic, not a stand-in for it. `check-refresh-walk` asserts the walk, the
tap order and the payload. §12's second half — the slots a line spends are arithmetic — is untouched by
either ruling.

**`nextDeadline`** (ADR 0008 §5) is the minimum over the counters whose expiry **the chip can observe
as another chip's business** — its wakes are exactly the moments it meets the outside world:

```
nextDeadline = min( next video group boundary,      // 4th word of the current group → push to Video
                    next sound slot,                // a refill owed but not yet served → SLOAD to Sound
                    next external slot owed )       // a pending CPU/DMA exchange's answer → DTACK
```

**Refresh is not a deadline.** It is purely internal: it never preempts video, never delays sound, and
nothing outside the chip can observe it, so there is nothing to be awake for. The row counter is
bookkeeping computed on demand — ADR 0008 §5's own rule ("a counter whose expiry changes nothing
observable needs no wake") applied to the one counter that has no wire. The refresh slots a line
consumed are arithmetic over the same anchors; if a debugger wants them, it computes them. The split
changes none of this: `Ram.Refresh(row)` is called by the controller's own logic, at a slot the
controller already owns, and it appends nothing.

The invariant stands: *if `nextDeadline` is set, a queued `Resume` for the chip exists at or before it.*

**Why the field exists at all.** The engine never polls and has no timer wheel: a chip runs until it
suspends, and the scheduler resumes whoever holds the earliest instant. A chip that owns a counter
therefore has to *declare* the instant it next needs to run — otherwise it sits suspended on a
subscription while its own counter expires, and the machine runs past a due instant silently, deterministically,
with a green digest. `nextDeadline` is that declaration, and it does no scheduling: it is a debug-only
number whose only reader is the assertion. It is computed where the logic computes it, cleared when
consumed, and it is the **minimum** of the three because being awake at the earliest one is enough — the
others are recomputed when the chip next runs. It costs nothing in release builds.

## 10. The memory leaf — boundary, not permission

ADR 0005's leaf may substitute **exactly one closed exchange**: one CPU bus cycle and the chip's answer,
with both clocks moved to the answering instant, every record appended in full, no subscription but the
CPU's touched, and a digest stream identical apart from declared display decimation. It is T=1 only and
**off by default**; the owner's position — *"it should only be a very last resort, because it would
really cripple the cpu and memory coroutines logic and readability"* — is a constraint on every future
session. This design defines the boundary; it does not turn it on, and the store split does not reach
it: the leaf inlines the **slot wait**, not just the store's read, which is why a `Ram.Read` that is one
call neither is the leaf nor makes it cheaper to justify (ADR 0014, consequences).

## 11. Open points

1. **The refresh period is derived and now has a source.** The counter is ten stages on sheet 11 on one
   shared clock fed from `REFCLKB`; that clock is a sheet-27 flop clocked by the 500 kHz tap, so it emits one
   pulse per 2 µs while `NAND(HCTR, LC)` permits — `LC` removes one pulse a cycle and nothing more. Ten stages
   therefore walk 1 024 addresses in **2.05 ms**, a 512-row bank in 1.02 ms, four to eight times inside the
   41256's 8 ms, which is the over-refreshing the forum analysis describes (study §3.4, score [13]). What is
   unmeasured is only how many of a line's 32 opportunities are spent, and no instant depends on it.
   The 7.8 µs = 512 rows ÷ 4 ms figure this point used to carry had no supporting clock; the
   reconstruction hard-wires the refresh address to 0 and proves the slot, never the row. With refresh
   off the deadline list (owner's ruling, 2026-11-09, §12), the period only shapes the *budget* — how
   many of a line's blanking slots refresh consumes — and no instant depends on it. A scope on `RAS0`
   with `CAS` suppressed settles the real figure; nothing in the model fails if it is wrong by a factor.
2. **The sound FIFO's depth (4 words) is `inferred`** from Steem with no documentary support; it belongs
   to #26. If it changes, `crossings.md` §2's ≤313 refills/frame gets a dated correction.
3. **Blitter and disk DMA slot occupation** (does a granted burst take every external slot, or one in
   two?) is #29's and #30's, not this chip's.
4. **Absolute timeline fidelity** is unproven by design (`design/validation.md` §7); the overscan cost
   question is the one place where our CPU timing may be optimistic.

## 12. Revision — 2026-11-09 (after acceptance): refresh is not a deadline

Owner's ruling: *"memory only needs to run, ie to synchronize with the system time, when it interacts
with external signals : sample CPU request, sample sound request, push to video. refresh is purely
internal to memory, so nextDeadline should not be concerned by refresh."*

- The deadline list is **three**, not four (§9): a group boundary (push to Video), a refill slot owed
  (`SLOAD` to Sound), an external slot owed (an answer to the CPU or a granted master).
- **Refresh leaves the wake list entirely.** It is bookkeeping computed on demand, not a scheduled
  instant; the row counter is still logged as an anchor, and the slots a line spent on it are arithmetic.
  **Note — 2026-11-30 (#134).** Both halves stand, and the first one survived a round trip: the owner
  removed the anchor on 2026-11-29 and restored it on 2026-11-30 (*"keep the memory refresh records"*,
  §9). What is new is the counter behind it — `_refreshRow`, ten stages on the 2 µs tap, one step every
  64 ticks — so the anchor now stands on a real walk. `check-refresh-walk` asserts the walk.
- The general rule this makes explicit: **a chip needs a wake only where it meets another chip.** Its
  wakes are exactly its crossings — 4 000 group deliveries, ≤313 refills, and its bus answers.
- Consequences: ADR 0011 §5 and its Consequences line revised in place; ADR 0008 §5's deadline list
  corrected; open point 1 above softened — the 7.8 µs figure now only shapes the budget, not any instant.

## 13. Revision — 2026-11-21: three facts the recovered design supplies

The GSTMCU study's new operating section (`research/gstmcu-silicon-implementation.md` §5) reads the
chip's own equations and the two April 1988 timing charts. Three of its findings touch this document;
one opens a question that this document had assumed away.

- **§3's "the internal slot precedes the external one" is now `documented`, not assumed.** `RAS0`'s two
  terms are gated on `TIME0` high (internal, `ADDRSELB`) and `TIME0` low (external, `ADDRSEL`)
  respectively, so the order within every 500 ns window is a property of the phase's polarity.
- **§3's "the phase, not a schedule" gains a hardware anchor for its answering instant.** `DTACK` is the
  output of a flip-flop clocked on `ICLK8B`, so ADR 0009's round-up-to-four is what the silicon does,
  not merely the rule we chose.
- **§6's fill rule now has its strobe, and the question that looked open was a model bug.** `DCYC` — the
  word-load strobe the STE Shifter takes as `LOAD` — is gated on `VIDEN` taken **directly** in the design
  (sheet 21), while `SNDEN` takes the inverted form of the same net (sheet 20); sheet 49 draws the `DCYC`
  pulse in the cycle labelled `video`. So the fill rule stands as written, one word per cycle, strobe at
  phase 1 of the slot, and the reconstruction's `viden = ~vidb` reading has `vidb`'s polarity inverted.
  Recorded as a closure, not an unknown, in the study (§5.2).
- **The refresh row counter is on sheet 11, not sheet 31** (owner's read of both). Sheet 31's block is
  `K500CLK` through an eight-tap divider into `PADC`, i.e. the paddle scan clock; the ten-tap carry chain
  with `Q` outputs printed 1…10 sits on sheet 11 beside the `WLOC*` registers. Ten taps is 1 024 states
  against 512 rows per bank, so §11.1's "10 bits against 512 rows" is no longer a contradiction — what
  remains open is only which tap reaches which `MAL` pin.
- **The pen is a crossing this document did not have.** Sheet 33 (read 2026-11-21) is two free-running
  position counters — horizontal from `M2CLOCK`, vertical from `IHSYNC`+`VDE` — whose values are latched
  into `MF2` banks by the pen input's own edge. So a pen event is an external signal that captures *video*
  state inside the chip: a wake on the pen pin belongs to the same list as the bus answers, and it is the
  one place where the thing that starts the capture is outside the machine's clocks.
- **§4's owner equation is now drawn, not only derived.** Sheet 49's five successive cycles are `video`,
  `cpu`, `sound`, `cpu`, `refresh`, and in the refresh cycle `DCYC`, `SLOAD` and `CAS` all stay high — the
  blanking chain of §4 with the refresh cycle as the one CAS-less access at the end of it — `CAS` is
  asserted in every cycle but that one, which is the memo's "RAS only" drawn rather than argued.

## 14. Revision — 2026-11-29: the disk burst's counter and its direction (#95 §3, ruled for #125)

The DMA controller's burst is performed **here**, not in `U300`: `research/dma-controller-implementation.md`
§4.2–§4.4 puts the 24-bit counter on this chip's sheet 16 (`DMAH`/`DMAM`/`DMAL`), and §3.1's pin census
leaves `U300` no address output and no grant logic. So the register file splits, and the split is the part's:

| register | owner | behaviour |
|---|---|---|
| `$FF8609` (high), `$FF860B` (mid), `$FF860D` (low) | **this chip** | the software's write order is **low → mid → high** — `$FF860D`, `$FF860B`, `$FF8609` — and software reads them back high → mid → low; **22 bits implemented** (writing `$41` to the high byte is `$01`); the counter runs one word at a time during the burst and stops at terminal count — no reload, no wrap, no clear. The address order is witnessed twice: Hatari's `ioMemTabSTE.c` names `$FF8609` / `$FF860B` / `$FF860D` high / med / low and `FDC_DmaAddress_WriteByte` composes the address in that order, and Steem SSE's `iolist.cpp` labels `$FF8609` "DMA high". |

**Ruled, and it is the study's reading — the direction arrives by one register decoded twice.** `$FF8606`
bit 8 is written by software as the transfer's direction, and this chip needs it to choose read or write for
its own memory cycles. No pin between the two packages carries a direction, and `U400`'s decode does produce
a `DMADIRB` term (`research/dma-controller-implementation.md` §4.4's `unknown`). The reading adopted is that
**`U400` latches the direction off the same bus write** — exactly the `$FF8260` precedent, where one register
is decoded by two packages and each keeps its own copy. `$FF8606` is therefore an alias of this chip's own
register 1 (`A1` = 1) rather than a private word of `U300`'s: the two chips listen to one store, which is
why no wire is missing from the symbol.

**The falsifier, as the study states it:** write `$FF8606` with bit 8 toggled while a scope watches the
counter — if this chip's direction follows, the register is duplicated (the reading above); if it does not,
the net exists and is not on the symbol, and the model must grow a wire instead of a second decode. Probe
and arithmetic: `research/dma-controller-implementation.md` §7.5 (the counter's cadence) and §8.

**What this makes observable, and what it does not.** A burst is 8 words at 4 clocks each — 32 clocks,
4 µs — and the counter advances by 16 bytes at each burst and by nothing between them; software reading
`$FF8609/0B/0D` mid-transfer sees the transfer's position, which is the cheapest instrument on the
subsystem. `RDY` is the level `U300` raises for the length of one burst, about every 512 µs on a floppy
(§8's relay row stands). The six class-1 records per burst (`BR`, `BG`, `BGACK` acquire and release) are the
catalogue's; this revision does not decide how they are recorded, only who performs the cycles.

> **Note — 2026-12-05 (#163): the burst is a real transfer, and this chip relays `RDY` into `BR`.**
> The sentence above is now built rather than declared. `Pads.BR` pulls on `RDY`'s behalf (the relay
> adds no wake: this chip is awake for the record), the grant arrives on `Pads.BGI` 28 **through
> `U101`'s `BGO`**, `Pads.BGACK` 26 is held for the burst, and the eight word cycles are performed
> **one per resume** — `PerformDiskBurst`/`ReadDiskBurst` are retired (ADR 0019 §5: a master
> computes at most one bus cycle in a resume). The records are the six the catalogue counts, in the
> manual's order: `BR` → `BG` → `BGACK`, the grant falling where the acknowledge arrives (`G` after
> `A`) and the acknowledge and request falling together at the end. `SourceAt`'s external select is
> live: `IXDMAB` is `!BGACK`, so the slot answers whoever holds the bus. The word data moves through
> the FIFO the two packages share (on the board, `MD0–MD15`); a DMA word is not a record.
>
> **`RDY`'s 4 µs is 128 ticks** — eight word cycles of 16 ticks at 32 MHz, not the 32 the constant
> read (`design/disk-path.md` §3's dated note).

## 15. Revision — 2026-11-30: the two vocabularies at the chip's edge (#133)

The chip had no surface: no file in `Chips/` named a pin, and its register block answered a load out of one
flat byte array. `SystemControlUnit.Surface.cs` and `SystemControlUnit.Phases.cs` are the two vocabularies,
and neither moves an instant — both witness legs are the same committed goldens (`6cc52800…` scripted,
`f1d5aa10…` boot chain, 3 505 087 wakes).
**Correction — 2026-11-30 (#134).** Both moved, and by one mechanism twice over: the anchor's removal was
re-blessed and then withdrawn by the owner the same day (*"keep the memory refresh records"*), and the record
was then made to carry the counter's value instead of the four-line index. So the scripted golden is
`4aaebd97…` (15 112 lines → 15 112, **232** lines' `fold`/`records` moved, first divergent instant 8 192)
and the boot chain `25b324eb…` — whose wake count moved for `#94`'s `LEA`/`PEA` placement on the same day
(3 505 087 → 3 505 393), not for this. The canonical pair moved for both (`01dd3918…`/`f4b8d6ff…` →
`063181c8…`/`29f97fa5…` for the placement → `a1bf6a9c…`/`054b88c3…` for the payload; `tests/680x0/FINDINGS.md`
has the row), with 4 152 459 instructions, 34 335.2 pops a frame and the desktop text first executed at frame
602 unchanged across the payload movement.

- **The pads are §8's crossing list and nothing else.** One member per signal that leaves the package, the
  nets §3.7 names behind the non-obvious ones (`MFPINT`, `VINT`, `HINT`, `DISKINT`, `BINT`, `INTERLACE`,
  `OVERLAP`, `NOSCROLL`/`SCRSEL`), the selects
  (`CS`, `MFPCS`, `SNDCS`, `FCS`, `JOYWE`, `JOYWL`, `N6850`), `DTACK`/`BERR`, the `RDY`→`BR` relay and the
  `TEST`/`ITEST` pair as a labelled `unknown`. §8's **never** list is the boundary: the slot decisions, the
  owner equation, the 8-phase counter, the address latch, the refresh counter, the buffer's occupancy and
  the counters' progress have no pad. A pad reads the engine's wire, never a private field.
- **The register block is the two nets it is** (study §3.5). `HasReadNet`/`HasWriteNet` are the `NoRead`/
  `NoWrite` asymmetry in one place: a load answers a byte only where the drawings put an `R…` twin, and the
  array stays the state — no two-port bank type, per the owner's ruling of 2026-11-29. The STE map is
  `$FF8201`/`$FF8203`/`$FF820D` for the video base (high/middle/low, A23–A0; writing high or middle resets
  the low byte) and `$FF8205`/`$FF8207`/`$FF8209` for the video counter (high/middle/low; all three answer
  the running counter and are writable on the STE). That correction landed in #341; before it the model
  called `$FF8205` `RVIDBHL` (base low) and `$FF820D` `RLOCL` (a line-offset latch), a role error hidden at
  boot because EmuTOS and Xenon II both used a zero low byte. `$FF8207`/`$FF8209` answer the running
  counter since #134 and reached the shifter byte switch in #339 (before that the switch's `$FF8201`
  group omitted them, so a bus read returned the idle `$FF` and Xenon II's raster watcher never saw its
  middle byte); #341 added `$FF8205` to the counter triple and wired all three writes. `check-scu-registers`'s
  bus-path row drives every read net through the guest bus.
- **The eight phases are values of the chip's own clock.** `Time0`…`Time7` are offsets in the 500 ns window —
  one phase apart, each holding a whole slot — and `SlotIsInternal` **is** `TIME0`'s level, because `RAS0`'s
  two terms are gated on `TIME0` high (`ADDRSELB`) and low (`ADDRSEL`). Every strobe is a function of the
  phase its equation names: `RasIsAsserted` on phase 0 of each slot, `CasIsAsserted` on phase 2 (a pure
  decode of `TIME2`, no latch), `DataCycleStrobe`/`SoundLoadStrobe` one phase after `TIME1` (the `CLK`
  sample-and-hold's one latch delay), `AckStrobe` the `ICLK8B` flip-flop — which is why §3's answering
  instant is the silicon's rule and not a model's choice. `TGEN` itself is one macro cell and gets no class:
  its internals are in neither netlist (`chips-silicon.md` §1).
- **Two documented divergences the block exposed, both named and neither invented.** The model keeps
  `$FF8260`–`$FF8265` in the Shifter's own store, so this chip has no copy of `NOSCROLL`/`SCRSEL` to sample
  (§5.3's reload path is not built either); and `DISKINT`, `DINT`, `HDINT`, `EINT3/5/7` have no driver in
  this machine — the disk's completion reaches the MFP's `GPIP5`, which `chips-silicon.md` §4.3 measures as
  not landable yet. Both are pads that answer `false` with their reason in the comment, not levels to invent.
## 16. Revision — 2026-12-01: the chip's two faces, and the campaign closed (#135)

The campaign's third and last session gave the chip the two contracts it still handed on noisily: the
interrupt combiner (§8's first row) and the sound channel (§5's `SREQ`/`SLOAD` pair). Neither is a new
machine — both are register-and-pin contracts, which is why they were one ticket.

- **The combiner is the encoder, and the levels are the manual's.** Nine nets enter sheet 28's encoder
  (`EINT3`, `EINT5`, `EINT7`, `MFPINT`, `FDINT`, `DISKINT`, `HDINT`, `VINTB`, `HINT`) and `BINT` enters the
  package beside them (the study's tenth, on pin 60, which two readers failed to explain), and **six of them
  own a lane**: 7 `EINT7`, 6 `MFPINT`, 5 `EINT5`, 4 `VINTB`, 3 `EINT3`, 2 `HINT` — a 74LS148 on die cannot emit
  two codes, so `ResolveLevel()` *is* the priority and not a table the model reads
  (`SystemControlUnit.Combiner.cs`). The three lanes' levels are §4.3's (MFP 6, VBL 4, HBL 2); the three
  external pins' are their own names, the convention the vendored oracle confirms on the Falcon
  (`hatari/src/scc.c:2277`), and nothing on a 1040STE drives them. **The other four own no lane, and that is
  a finding rather than an omission**: `FDINT`/`HDINT` leave as one NOR, `DINT` = `*DISKINT`, into the MFP's
  `I05` (§3.1's correction of 2026-11-21), and `BINT` is the Blitter's `INT` passed through to `GPIP3`
  (`research/blitter-implementation.md` §4.5) — a lane for any of them would be an interrupt the MFP never
  acknowledged. `check-ipl` asserts one row per input, the encoder's answer over all 64 combinations of the
  six, and the four nets' silence.
- **The sound channel is the memo's, and the counter's clock is the slot.** `SCNTL` (`$FF8901`), base
  (`$FF8903/05/07`), count (`$FF8909/0B/0D`, read only) and top (`$FF890F/11/13`) answer out of the block's
  own cells; `AtSoundBoundary` is `count == top` evaluated continuously, with `SCNTL` bit 0 low **holding**
  the logic in the condition; the pending base/top pair becomes the frame at a boundary, and at once while
  the channel is off; `SINT` is a pulse **15 ticks** wide (the memo's 480 ns is 15.36 of 31.25 ns on
  `Wires.SoundFrameEnd`, released by its own record), and the MFP sees it on `TAI` 128 ticks later.
  `AdvanceSound`'s one-word-a-line grain is gone: `SoundSlot` serves one word per internal slot the address
  path grants while `SREQ` stands outside the window, and asserts `SLOAD` at the slot's +2 phase
  (`check-sound-boundary`). **The detection happens at the slot, not at every instant**: the predicate is
  continuous, but a detection needs the counter to move, and a model that fired on the predicate alone would
  pulse for ever on a channel enabled with `top == count`.
  *(Corrected 2026-12-16 by #372/#373: `SCNTL` stores `& 0x03`; base/top high bytes store `& 0x3F`
  and low bytes `& 0xFE`; the address is 22-bit byte / 21-bit word (`SoundAddressMask = 0x3FFFFE`);
  while stopped the count registers answer the frame base and a base/top write while off reloads
  the counter; a word cycle at an even address `$FF8902–$FF8913` composes the even hole (`$FF` on
  read, store ignored) with the odd register byte; `$FF8900` is the word's high byte, `$FF8901` the
  SCNTL byte. Details in design/sound-path.md's 2026-12-16 correction.)*
- **The page answers its 64-byte block (#291, corrected #374).** `SNDCS` decodes `$FF8900–$FF893F`
  (U401's A1–A6; 64 bytes — Steem `ior.cpp` `ad_byte > 0x3e`, Hatari `ioMemTabSTE` bus-errors from
  `$FF8940`), and **faults on everything outside it**: `$FF8940–$FF89FF` bus-errors on reads **and**
  writes, so EmuTOS's Falcon probe (`check_read_byte($FF8941)`) faults on an STE and
  `has_microwire` comes out 1. Inside the window the sixteen register bytes answer and every other
  byte reads the idle image `$FF` with no fault and an ignored store (no latch) — #291 had
  generalized the "hole" to the whole 256-byte page and the block latched stores out to
  `$FF89FF`. `$FF8920–$FF8925` are Sound.Page's word registers with U401's byte duplication and
  lane-selected reads (#375). The rows are `check-ste-identity`'s and `check-io-widths`' page
  sweep; the block's register list is `design/sound-path.md` §7's.
- **The movement, and it is the fourth shape a fold has.** The combiner moved nothing (the pair stayed the
  blessed one, both witness legs identical). The sound channel moved it with **every count identical** — the
  same records, batches, instructions, bus cycles, pops a frame and desktop frame — because `$FF8901` stopped
  answering the idle image (`0xFF`) and answered `SCNTL` (`0x00` at reset): EmuTOS's monitor detection reads
  that byte (`bios/screen.c`'s `dmaplay`, XORed with `GPIP7`), so the *load's* answer on `MD` changed and the
  guest's own path followed it for one instant — SR 2708 → 2704 at tick 1 506 200, inside `_check_read_byte` —
  before re-converging. The pair moved to `9237fee6…` / `3b63f6b8…` — desktop text executed 602,
  34 335.2 pops a frame, 10 385 890 bus cycles and 88 650 694 records identical, **466 instructions fewer**,
  the divergence at tick 1 506 200 in `_check_read_byte` — and it was blessed on the owner's word of
  2026-12-01, with the witness's own SCU boot chain re-blessed beside it (3 505 393 wakes either side,
  `25b324eb…` → `0d6ecf36…`).
- **Correction — the pen is not this chip's crossing (§13's last bullet).** §13 says "a wake on the pen pin
  belongs to the same list as the bus answers". The silicon fact stands (sheet 33's two free-running position
  counters, latched by the pen's edge), and the crossing is still not this chip's: **the map rules the pen
  out of the model entirely** — the owner's *"we don't emulate the pen and the paddle"* (#131, *Out of
  scope*) — and the ports, the ADC and the pins are **Controllers'** (`$FF9220`/`$FF9222`, `PEN` on `U400`,
  `design/partition-audit.md`'s split, `design/emulator-limitations.md` G5). So no wake is owed here and none
  is built: `Pads` carries no pen member, which is the standing answer rather than a gap.
- **The files are the blocks.** `SystemControlUnit.cs` (the counter, the beam, the event loop, the bus),
  `.Phases.cs` (the eight phases and every strobe), `.AddressPath.cs` (sheet 23's decode and the ten muxes),
  `.Counters.cs` (the three counters and their clocks), `.Surface.cs` (the pads and the register block's two
  nets), `.Combiner.cs` (the encoder) and `.Sound.cs` (the channel) — seven files, each headed with the
  sheets it implements, and `design/chips-silicon.md` §5 is the campaign's own reading of them.

## 17. Revision — 2026-12-01: the disk line's two drivers, and the pair's fifth movement (#140)

The MFP's `GPIP5` is one board line with two sources — the WD1772's `INTRQ` and the ACSI port's `_IRQ`,
NORed into this chip's `DINT` pad and read by the MFP's `I05` (`design/crossings.md` §4,
`design/timers-and-events.md` §7). #135 left the pad named and silent; #140 wires the floppy's half, and the
half that had to land under it was not a chip's: **`$FF8606` bit 3 (`HDCS`) was ignored by the DMA controller**,
so TOS's ACSI probe was writing its command block to the floppy controller. With the port on the device window
(`Disk.cs`'s `AcsiWindow`) and the port's read-multiplexer in the MFP, the level is a device answer rather than
a fabrication, and the boot is EmuTOS's honest probing.

**The pair moved, and it is the fifth shape a fold has** — a machine whose device answer changed, which is
`#125`'s kind: `boot --frames 1400` (the canonical command is longer because an honest boot is), `run.digest`
`f5de0491…` / `run.stream` `ed9ba5d1…`, desktop text first executed at **frame 1 123** (was 602), 8 751 322
instructions (4 151 993), 20 921 735 bus cycles (10 385 890), 30 284 013 digest words (15 299 269), 40 486.2
pops a frame (34 335.2). The witness's chains moved with the guest's polls — `boot-scu-wakes` 3 505 393 →
4 153 287 and `boot-mfp-wakes` 41 217 → 82 962 — because a polling loop that now waits reads `GPIP` while it
waits, and every read is a record this chip sees. Measured, posted and blessed on #140 (owner's word, 2026-12-01, re-measured on the rebased tip).

## 18. Revision — 2026-12-15: the bus cycle's byte lanes, and the two-layer bookkeeping (#340)

The width/lane sweep (#340) drove the CPU bus through this chip and found twelve parent failures: byte
registers at even addresses whose word cycles lost a lane, an MFP even-byte fault that caught word cycles,
and the video counter pair that had read nets but no bus decode. The silicon sheets give the pins and the
nets; they do not state how a 68000 **cycle** maps onto them, nor how this emulator's CPU model represents
a byte. The law below is now written at the top of `SystemControlUnit.cs`'s bus section and beside
`AccessIo`/`AccessShifterOrDma`; the code paths are `PerformBusCycle`, `Access`, `AccessIo`,
`AccessShifterOrDma` and `LaneByte`.

### 18.1 The bus cycle at the SCU boundary

The 68000 has no `A0`: `A1–A23` carry the even address and `UDS`/`LDS` name the byte lane
(`M68000.Pins.cs`: “a word asserts both”; `D15–D8` = even byte, `D7–D0` = odd byte). The assertion group
`M68000.Bus.cs` writes is `[0xFF00]` address high, `[0xFFFE]` the even address (`busAddress & 0xFFFE`),
`[0xFFFF]` the control word (`RW`=0x0100, `size`=0x0010 word / clear byte, low nibble `odd`=0x01,
`FC`=bits 12–14) and `[0xFFFF]` the data word. A long is **two word cycles**, high word first
(`M68000.ReadLongAsync`/`WriteLongAsync`); the protocol's size bit is only byte or word.

| cycle | control word | strobes / lanes | what the SCU does at the boundary |
|---|---|---|---|
| **byte, even address** | `size=0`, `odd=0` | `UDS` only; `D15–D8` | Reconstructs the even byte address (`address \| (lane & 1)`); the chip's even byte is the one reached. A byte read takes the chip read mux's **high** half when the mux returns a whole word (`$FF8A3C` status, not `$FF8A3D`'s SKEW). |
| **byte, odd address** | `size=0`, `odd=1` | `LDS` only; `D7–D0` | Reconstructs the odd address; the chip's odd byte is the one reached, and a byte read takes the read mux's **low** half. |
| **word** | `size=1`, `odd=0` | both strobes; `D15–D8` = even byte, `D7–D0` = odd byte | Two byte accesses, not one value: a word register (`$FF8A00`, `$FF8604/06`) takes both strobes; a block of byte registers (`$FF8000–$FF823F`, Shifter `$FF8260/61` & `$FF8264/65`, PSG `$FF8800/02`, ACIA `$FFFC00/04`) sees the high byte at the even address and the low byte at the odd address (`LaneByte` and the pair branches); a word read composes `(high << 8) \| low`, with a no-read-net byte leaving the idle image `$FF`. |
| **long** | two word cycles | both, twice | The CPU issues the high word at `A` and the low word at `A+2`; each is the word row above. |

**The emulator's low-lane normalization is not a wire.** The 68000 model carries every byte store and
byte load in the low lane of the 16-bit wire value (`WriteByteAsync` sends `0x00xx`; `ReadByteAsync`
returns `(byte)answer`; `M68000.Bus.cs` `BeginCycle`/`EndCycle`). That is our convention; the schematic
has no such bit. The SCU is the boundary that puts the byte back into its lane and takes it out again:
it folds the control word's `odd` bit into the address, selects the lane a byte load asked for when a
chip's read mux returns a word, and splits a word cycle into the two lanes. Both #330 (`tas $FF8A3C` read
SKEW) and #340's twelve parent failures were errors at this seam, not in the chip models.

### 18.2 The oracles behind the mapping

- **Hatari.** `ioMem.c:20–32` states the model: byte-addressed hardware may be written as word/long and
  handlers decompose the access into per-byte calls. `IoMem_bget` (`:442`) sets `SIZE_BYTE`, calls one
  handler and returns `IoMem[addr]`; `IoMem_wget` (`:495`) sets `SIZE_WORD`, calls handler `idx`, then
  `idx+1` only when the handlers differ, and returns `IoMem_ReadWord(addr)`; `IoMem_wput` (`:680`) and
  `IoMem_lput` (`:743`) decompose stores the same way. `ioMemTabST.c:49–158` and
  `ioMemTabSTE.c:94–254` transcribe the per-address widths: `$ff820a` `SIZE_BYTE` (ST :51, STE :97),
  `$ff8260/61` and `$ff8264/65` `SIZE_BYTE` (STE :119–123), `$ff8800/01/02/03` `SIZE_BYTE` (STE :137–140),
  `$ff8604/06` `SIZE_WORD` (ST :74–75, STE :126–127), blitter byte fields `$ff8a3a–3d` `SIZE_BYTE`
  (STE :194–197), MFP odd bytes `$fffa01…` (STE :213), ACIA even bytes `$fffc00/02/04/06` (STE :248–254).
  `PSG_ff8801_WriteByte` guards on `nIoMemAccessSize == SIZE_BYTE` (`psg.c:577–579`) — the odd PSG shadow
  is byte-only. `Video_Sync_ReadByte` (`video.c:5270`) ORs the unused bits of `$FF820A` to 1.
- **Steem SSE.** `ior.cpp:51` `io_read` builds a 16-bit answer from `hibyte`/`lobyte`; `:71` derives `lds`
  and `uds` from `BUS_MASK`; `:629` assembles the blitter word (status high, SKEW low); `:855` requires
  `lds` for the MFP (an even byte faults); `:1094` `io_read_b` picks odd → `d8[LO]`, even → `d8[HI]`;
  `iow.cpp:63` derives write strobes and `:1832` `io_write_b` duplicates a byte into both halves
  (`udb.d8[LO]=udb.d8[HI]=io_src_b`). `device_map.h` is the per-address width list transcribed in
  `tools/validation-harness/io-widths-oracles.tsv` (463 rows with source lines).
- **Where an oracle is coarser than the die, the model stands and the row names the divergence.**
  #340 left nine named notes; **#350's five width/lane rulings (2026-12-15, owner) settled five**:
  U300 byte access now faults (decision 1), PSG `$FF8802` reads float `$FF` while `$FF8800` keeps the
  selected-register read-back (decision 3), `$FF8260/61` read back masked to bits 0–1 (decision 4), and
  the palette stores/reads back 12 bits (decision 5); the idle image stays globally `$FF` (decision 2)
  and is now a ruled divergence, not an open question. **#387 (2026-12-16)** moved the STE void-zero
  video locations (`$FF820B`, `$FF8262/63`, `$FF8266–7F`) to both oracles' law — read `$00`, ignore
  stores (`IsVoidZero`, no stored state) — which retires D3. **#388 (2026-12-16)** forces `$FF820A`'s
  unused read bits 2–7 high (`0xFC | stored`, Hatari `Video_Sync_ReadByte`, Steem `ior.cpp:240-250`)
  and masks the video base high byte to six bits (`$3F`), retiring D2. Two notes remain in
  `check-io-widths`: odd PSG/ACIA aliases, and the `$FF9000`/RTC/port gaps. Full rationale and
  every preserved uncertainty: §19 below.

### 18.3 Two layers, and why transcription alone missed it

The schematic is one net list; the code has two layers:

| layer | where | what it knows | what it cannot see |
|---|---|---|---|
| **1 — chip register contract** | `SystemControlUnit.Surface.cs` (`HasReadNet`/`HasWriteNet`, `ReadRegister`/`WriteRegister`/`HeldAt`) and the other chips' `Register`/`Page`/`RegisterShifter` | state and the drawn `R…`/`W…` nets; answers or stores a **byte** | the bus cycle's size and lane; whether the SCU routes an address here at all |
| **2 — bus decode** | `SystemControlUnit.cs` `PerformBusCycle` → `Access` → `AccessIo` / `AccessShifterOrDma` (`LaneByte`, pair branches) | which address range reaches which chip call, and the lane mapping | the chip's internal latch semantics (it only calls layer 1) |

Every `$FF8207`/`$FF8209` read net existed in layer 1 and answered the running counter, but layer 2's switch
had no cases: the guest got the idle image `$FF` and `check-scu-registers` stayed green (#340's first parent
failure). The Shifter pairs were collapsed by layer 1's indexed `RegisterShifter(index, value)` API into one
value per address; word cycles and lane placement never reached the chip contract. A new register is
therefore added in **both** layers and graded in both: `check-scu-registers` grades layer 1,
`check-io-widths` grades layer 2 through `Machine` (CPU bus → SCU → chip). **Correction to §15's sentence:**
`$FF8207`/`$FF8209` do not answer the idle image at the chip — the chip's read net answers the counter; the
miss was a missing layer-2 route, now added with the video counter pair (`$FF8207`/`$FF8209` rows pass at
the bus). Nothing in the schematic marks which addresses have a bus route: that list is ours to keep honest.

### 18.4 What the sweep changed in layer 2

| block | before | now | proof (parent failure → row) |
|---|---|---|---|
| MFP `$FFFA00–3F` | any even address faulted, including a word cycle | only an even **byte** faults; a word at the even base selects `index \| 1`, low byte register, high byte `$FF` on read | `check-io-widths` byte-fault / word-read / word-write rows; Hatari `IoMem_wget`, Steem `ior.cpp:855` |
| video counter `$FF8207/09` | chip read nets present, bus switch missing → idle `$FF` | read-routed through `ReadRegister`, stores leave it unchanged, word lanes compose | `$FF8207=$34`, `$FF8209=$A0` at `scu.VideoAddress=$0234A8`; `ioMemTabST.c:49–50` |
| `$FF8000–$FF823F` word cycles | one access at the even base, odd byte lost | `LaneByte` splits `high`/`low` over `address`/`address+1`; reads compose; no-read-net byte = `$FF` | `$FF8200` word→`$FF8201=$02`; `$FF820A` word→`$FF820A=$A5`/read `$A5FF`; fold moves on two `$FF8006` word reads |
| Shifter `$FF8260/61`, `$FF8264/65` | word passed whole to one indexed register; odd pair untouched | byte masks to its lane; word writes high to even, low to odd; read composes both | `$FF8260` word→`01`/`01`/`0101`; `$FF8264` word→`05`/`07`/`0507`; STE `SIZE_BYTE` rows |
| PSG `$FF8800–FF` | whole word passed; low byte used; odd shadow shared path | word uses high byte at even port; odd shadow byte-only; word read high lane + `$FF` low | word `$FF8800`/`$FF8802` rows; `PSG_ff8801_WriteByte` guard; Steem `io_read`/`io_read_b` |
| ACIA `$FFFC00–07` | whole word passed; low byte used; word read status low | word uses high byte for even register, odd alias not strobed; word read `$02FF` | word `$FFFC00/04` divisor rows; `ioMemTabST.c:152–158`; `iow.cpp:1832` |

The new harness rows are `check-io-widths` (24 assertions, 9 named notes; 12 FAILs on the parent
`b43f5fd`). The witness re-bless (`scu-scripted.trace.gz` one line, `boot-scu-wakes` 4,043,840 wakes, first
moved at 1) and the boot fold pairs are in `docs/handoffs/the-st-340-after-the-oracle-sweep.md` §5–§7.

### 18.5 Revision — 2026-12-15: the suite moved its laws into data (#348)

`check-io-widths` now carries the table-driven bus-boundary suite beside its #340 rows and #350
rulings. The classification of every oracle-table address lives in
`tools/validation-harness/io-widths-registry.tsv` (132 rows over 1046 byte addresses: the 842 bytes
the 463 transcribed rows expand to, plus the 204 sound-page/port-gap bytes the block sweeps cover;
each row records class, read/write outcome, divergence ids and our law). The named disagreements
live in `tools/validation-harness/io-widths-divergences.tsv` (2 rows after #388: the odd PSG/ACIA
mirrors plus `$FF8900`, and the `$FF9000`/port gaps/`$FFFA30–3F`/RTC family; the five #350 rulings
are decided laws, asserted by #350's rows and this suite's block rows, #387 moved the
`$FF820B`/`$FF8262–63`/`$FF8266–7F` void-zero family to the oracles' `$00`/ignore law retiring D3,
and #388 moved `$FF820A`'s readback to `$FC | stored` retiring D2). The check derives every row's read/write outcome through
`Machine`, enumerates the 19 layer-1 read nets (16 writable, 3 read-only sound counter bytes on the
post-#341 tree), asserts each has a layer-2 route, and adds table-driven block rows for FDC/DMA,
sound/Microwire, ports, palette/Shifter, absent devices and long cycles. No product code changed by
#348.

**Correction to §18.4's video counter row:** the merged #341 (`73042fb`) makes `$FF8205/07/09` the
writable STE video counter triple and `$FF820D` the base-low latch, so §18.4's "stores leave it
unchanged" describes the pre-#341 model; the registry and layer-1 census record the STE law.

## 19. Revision — 2026-12-15: the five width/lane rulings (#350)

The owner ruled the five open width/lane questions on the recommended choices (`1: C1, 2: C1, 3: C2,
4: C2, 5: C2`), **registering the rationale here and in code, and keeping the uncertainties visible**.
They are model laws, not new die measurements; where the silicon evidence is incomplete, the sentence
below says so explicitly.

| # | Ruling | Evidence and mechanism | What remains uncertain / deliberately not ruled | Code and row |
|---|---|---|---|---|
| **1** | **U300 is word-only**: a byte access to `$FF8604/06` and their `A1` aliases `$FF8608/0A/0C/0E` faults (`BERR`). | Hatari marks both `SIZE_WORD` (`ioMemTabST.c:74–75`, `ioMemTabSTE.c:126–127`) and its FDC/DMA handlers call `M68000_BusError` on `SIZE_BYTE` (`fdc.c:4737–4742`, `4824–4829`, `4986–4991`, `5036–5041`); Steem `ior.cpp:286–288` requires the word mask. The study's §4.6/§5.8 calls byte access to the window “a bus error on this family”. EmuTOS uses word accesses (`bios/floppy.c:1597–1608`). | U300's 40-pin symbol has `D0–D15`, `A1`, `R/W`, `FCS`, `CLK` — **no byte strobes and no `BERR` pin**. The chip cannot distinguish byte from word itself; the fault is assumed to be U400's decode. No decap/scope measurement; the existing disk rows now use word stores (`check-io-widths` row 9, `CheckDisk` etc.). | SCU `AccessShifterOrDma` cases `$FF8604–0E` (`size == 0` faults before `Disk.Register`); `design/disk-path.md` §4 note. |
| **2** | **One global idle image `$FF`** for every no-read-net hole, including Hatari STE's `VoidRead_00` video holes (`$FF820B`, `$FF8262–63`, `$FF8266–7F`). | #133's declared law (`NoReadImage = 0xFF`, `SystemControlUnit.Surface.cs` ReadRegister); the drawings put no `R…` net at these addresses. The oracles do not agree on a value: Hatari's generic `IoMem_VoidRead` is `$FF` (`ioMem.c:876–888`), Steem's default `d16 = $FFFF` (`ior.cpp:51–60`), while Hatari STE's `IoMem_VoidRead_00` returns `$00` (`ioMem.c:896–908`, `ioMemTabSTE.c:98,121,124`) and Steem's STE unused video ranges mix `$00`/`$FE` (`ior.cpp:105–113`). | The real floating value is unrecorded; no read net exists. One rule is simpler and keeps all holes consistent. The STE `$00` variant is a named divergence in `check-io-widths`, not a hardware fact. **Superseded for the STE void-zero locations by #387 and sync readback by #388 (2026-12-16):** `$FF820B`, `$FF8262/63` and `$FF8266–7F` read `$00` and ignore stores (both oracles agree; `IsVoidZero`, no stored state), and `$FF820A` reads `$FC | stored` (bits 2–7 forced high). | `SystemControlUnit.Surface.cs` `NoReadImage`/`IsVoidZero`/`ReadRegister`; `check-io-widths` notes. |
| **3** | **PSG `$FF8802` (and data-port aliases) reads `$FF`**; the selected-register read-back stays at `$FF8800`. | Hatari returns the selected register at `$FF8800` (`psg.c:510–514`) but `$FF` from `PSG_ff880x_ReadByte` (`psg.c:531–535`); Steem answers only when `!(ad_byte & BIT_1)` (`ior.cpp:437–467`). The ROM needs the `$FF8800` read-back: `Giaccess` (`bios/sound.c:101–106`) and `set_psg_porta` (`bios/floppy.c:1411–1412`). | The datasheet's read mode names the **data port**, so the two oracles' `$FF` at `$FF8802` is accepted as the family's bus behavior rather than a die measurement; the real part has not been probed. `$FF8800`'s read-back is ROM-backed, not a datasheet sentence. `$FF8900`'s byte-as-SCNTL convenience and the odd aliases stay named. | `Sound.Register` data-port read returns `0xFF`; SCU PSG branch comment; `PsgChecks.TheRegisterFile`; `check-io-widths` row 7. |
| **4** | **`$FF8260/$FF8261` store the full latched byte, but read back masked to bits 0–1 (`& 0x03`)**. | Hatari STE `Video_Res_ReadByte` masks both with `0x03` (`hatari/src/video.c:5310–5327`); only bits 1–0 select Raster/Mode; the scroll pair `$FF8264/65` stays full (and #389 made it one shared 4-bit HSCROLL latch: `$FF8264` raw cell, `$FF8265` effective masked readback). | Storage is kept full (a write of `$FF` latches `$FF`, read-back answers `$03`); the latch itself could be only 2 bits on silicon — not probed. Mode value 3 remains declared approximate. **Not ruled at #350**: `$FF820A` unused bits 2–7 (Hatari ORs them high) and `$FF8262/63` latched vs Hatari void; **#387/#388 (2026-12-16)** moved `$FF8262/63` to void-zero (`$00`, stores ignored) and `$FF820A` to `$FC | stored` readback. | `Video.RegisterShifter` mask; SCU Shifter branch comment; `check-io-widths` row 6; `design/video.md` §4. |
| **5** | **Palette storage/read-back is 12 bits**: every write is masked to `0x0FFF`; byte writes still duplicate to both halves before masking. | The 1040STE's palette is 4096 colours (R 11–8, G 7–4, B 3–0); Hatari masks STE palette writes/reads (`video.c:5402–5426`; ST `0x777`), and in-game STe detection writes `$FFFF` and expects the masked answer. The paint already used 12 bits. | No die-level probe; ST's 9-bit `$777` view is not modelled (the machine is the STE). The old full-16-bit latch was only kept because the model returned what it stored; `$A5A5` now reads `$05A5`, byte `$FF` reads `$0FFF`. `CheckPalette.StepWord` was changed to 12-bit values so its timing raster still has distinct steps. | `Video.RegisterPalette` mask; SCU palette branch comment; `check-io-widths` row 10; `design/video.md` §4. |

**What still stands after #388**: two named notes in `check-io-widths` (odd PSG/ACIA aliases and the
`$FF9000`/`$FF9204–10`/`$FFFA30–3F`/`$FFFC21–3F` gaps/RTC) remain deliberate model choices or
unresolved oracle questions; none is a missing width rule. #387 retired D3 (STE void-zero video
locations) and #388 retired D2 (`$FF820A` readback), both now following the oracles.

**Correction — 2026-12-16 (#370/#371: the PSG's CPU-visible laws).** The PSG's odd aliases `$FF8801`/`$FF8803` are now void — a read floats `$FF`, a store is ignored; the even select/data pair mirrors every four bytes across `$FF8800–$FF88FF` — so the `check-io-widths` divergence **D6** now names only `$FF8900` (SCNTL answered at the byte base) and the ACIA's odd aliases `$FFFC01/03/05/07` (design/input-path.md §2, untouched). The PSG branch no longer ignores address bit 0: the odd byte is not a mirror, and the word cycle at `$FF8800`/`$FF8802` still uses the high byte on the even port (word read high lane = the read latch, low lane `$FF`). The select is a full 8-bit byte (`>= 16` names no register: reads `$FF`, data writes ignored), `$FF8800` answers a read latch (unmasked data byte after a write, masked stored register after a select), and reset seeds `R14` to `$FF`. `R7` bit 6 is port A's direction (`IOA`) and bit 7 port B's (`IOB`) — the model had them swapped, and `Disk.ApplyBoard` now sees an input port A as `$FF`, leaving the drive select unchanged. Witness: `PsgChecks`' register-file, ports and reset rows; `check-sound-oracles`' `psg.*` rows; `check-io-widths` D6 registry row.

## 20. Revision — 2026-12-16: the live beam raster (#403 → #404–#408)

The raster is no longer a per-line plan. `design/beam-raster.md` is the specification: the GSTMCU's
H/V tests and latches (`Chips/SystemControlUnit.Raster.cs`) open and close `DE` live, the field's
line count emerges from the live tests (313 lines of 2 048 ticks at 50 Hz, 263 of 2 032 at 60 Hz, 501
of 896 in high res), the word stream runs the PRELOAD cadence, and the Shifter consumes the `DE`
level from the wire log as its own clock advances. What this moves in this document:

- **§4 and §9's per-line anchors and `BeginVideoLine` address arithmetic** become arithmetic on the
  live line state: `VideoAddressAt(instant)` is the address a line's fetch uses, and `EndRasterLine`
  adds the line's own fetched words (`2 × issued`) plus `$FF820F`'s two bytes per word; the fetch
  address of every line advances by what that line fetched, not by a constant stride (witness 5 of
  `check-beam`).
- **The timing latch** `$FF8260` bit 1 (71 Hz / high-res timing) is a second copy in the SCU beside
  the Shifter's plane latch: `$FF8261` follows the same address, `/RESET` clears the timing latch and
  rounds the sync cell to 60 Hz (`$FF820A` reads `$FC`), while the Shifter's plane latch survives
  (design §4.4, `check-reset` (l)).
- **The sync latch `$FF820A`** answers 60 Hz after reset, and the horizontal table runs the 50/60 Hz
  pairs: a switch over the cycle-376/372 `H=FALSE` test opens the right border to `H=FALSE` at
  `LINE − 52` (tick 1 840), and a switch over the cycle-502 vertical compares opens the bottom
  border (design §4.3, witnesses 1–4).
- **The vertical compares** run at cycle 502 of the line (cycle 220 in high res) and decide the line
  that begins after the compare — the table's line 63 is the first line whose `DE` opens.
- **The tube** (`Chips/Tube.cs`) owns the picture: 1024 × 758 colour / 896 × 555 mono, committed at
  every VSYNC, with `OutOfRange` for the lines the tube cannot show; the Emulator hosts it
  (`TheST.Emulator/View/FrameSnapshot.cs`, `Host/ScreenGeometry.cs`), and no monitor model lives in
  `TheST.Emulator` (design §6.1, the device seam ruled 2026-12-17, #410).
- **The palette journal and the one-delivery hold are gone** (design §5): emission reads the palette
  latch at the pixel's own tick; `PaletteWritesReplayed`/`PaletteWritesDropped` are asserted 0.
- **The witnesses**: `check-beam` (the eleven scripted rows of design §8.2), and the re-based rows
  of `check-video`, `check-counters`, `check-palette`, `check-picture`, `check-geometry`,
  `check-view`, `check-video-oracles` (the `scn.reset.timing` note) and `scripts/validate.sh`.

The rest of this document — the counter, the owner equation, the stores, the clients, the buffer,
the crossings table — stands unchanged.
