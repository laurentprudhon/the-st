# The disk path — image model, track, deadlines, registers, drives

STATUS: **design (v1)** — 2026-11-15, ticket #29. Every ruling below is the owner's, quoted from the ticket's
comments; the arithmetic is mine and labelled as such. This document is the deliverable #29 owed; the code is
the build's.

## 1. The image model — sector and track, flux deferred

**Ruled** (owner, 2026-11-15: "*2*"): v1 reads **sector images** (`.st`, `.msa`, `.dim`) and **Pasti `.stx`**.
Flux (`.ipf`, `.scp`, `.hfe`) is a **declared defer**, not a silent gap, with the reversal condition *"a title in
the validation ladder needs it"*.

**Correction — 2026-11-21 (owner: "if .stt is similar to .st we want to add it to the emulate set").** `.stt`
is **added to the emulate set**, but the premise is corrected: it is **not** similar to `.st`, it is in the
**`.stx` family**, and it rides on the STX reader rather than the sector path. Evidence (`counted`, read from the
vendored Steem SSE v4.2.0 R10, not from memory):

- `diskman.cpp:6691–6731` — magic `"STEM"`, version 1, `AllTrackFlags`, `NumTracks`, `NumSides`, then a
  **per-track (4-byte offset, 2-byte length) table**; the loader sets `SectorsPerTrack = 0xff; // Variable`.
  A flat sector dump has none of that.
- `fdc.cpp:1570–1571` — the FDC consumes it as a **per-track byte stream** through the same call as STX:
  `int TrackBytes = disk.GetRawTrackData(side, track); if (TrackBytes) // STT, STX with track image`.

So `.stt` belongs on §2's block-stream track model, next to `.stx`, and costs the STX reader plus a header
parse — **not** the flux/MFM work. It is a small slice of the corpus: 37 PlanetEmu game entries and 11.5 MiB in
TOSEC's `[STT]` bracket, and no host treats it as a first-class format.


The census that bounds it (counted, `research/st-host-registry.md` §2.2): protected containers are **2,104 of
14,001** PlanetEmu game entries (15.0 %); sector-only loses **2,129 (15.2 %)** and the only surviving image of
some titles; `.stx` alone covers **1,444** entries and every preserved-original case in the twenty-title sample,
and it is what Atarimania — the catalogue's spine — actually serves.

**Why the defer is cheap later**: `.ipf` and `.scp` share one architecture — a bit-cell reader plus an MFM
stream — so the flux path is one piece of work for three formats, and the track model below is the layer it sits
on rather than a thing it replaces.

**Priced — 2026-11-28** (`research/floppy-media-and-images.md`). The defer was re-examined against the five
readers' field sets and the twenty-title sample, and it is **re-affirmed**:

- `.st`/`.msa`/`.dim` hold 512-byte sectors only; gaps, ID fields and CRCs are synthesised. `.stx` holds the
  track bytes (an optional Read Track image), each sector's ID/CRC/FDC status, a fuzzy mask, a whole-sector
  read time and a revision-2 timing table, and a per-track length; `.stt` holds the bytes and IDs but no
  timing, fuzzy mask or status.
- The classes the sample documents — Copylock's long sector (Populous, Xenon 2), Dungeon Master's fuzzy sector
  and sector 247, Turrican's overlapping sectors — are expressible in `.stx`. What it cannot express is
  sub-16-byte timing, timing in gaps and ID fields, flux the FDC re-decodes, a **mid-track** density change,
  and per-revolution variation. The study prices the cell reader and names the analogue residue that even flux
  cannot save.
- The named watch list is the study §9.1: **Populous, Speedball 2, Shadow of the Beast, Robocop, Sensible
  Soccer, Xenon 2, Leisure Suit Larry 1, F-19 Stealth Fighter, Turrican, Captain Blood**, plus the Pasti-only
  remainder (Moktar, Jim Power, Game Over II, Navy Moves). Every one has an STX/Pasti rendition; the trigger
  is a title whose *only* preserving master is `.ipf`/`.scp`/`.hfe`.

**Correction that came with this ruling**: `research/archive/software/01-boot-sector-and-disk-format.md`
described `.ST` as raw MFM with IAM/IDAM, `.MSA` as "monochrome MFM, 16 spt, 4 MB", `.DIM` as side-by-side MFM
and `.STX` as a raw sector dump. All four were wrong; corrected on `main` (`f8a41df`).

## 2. The track — an ordered block stream

**Ruled** (owner: "*1*"): a track is a sequence of typed blocks — `gap(n)`, `sync(A1A1A1)`,
`IDAM(track, side, sector, size, crc)`, `gap`, `DAM + data + crc`, `gap` — with fuzzy masks attached to data
bytes. The FDC walks it with a **byte clock**; the track is circular with an index pulse.

A **sector index** (offset per sector ID) is kept as a **cache over the stream, never as the truth**.

Three reasons, all structural: STX is already a block stream, so a sector list would discard gap blocks the file
carries; the WD1772's **Read Track** command returns gaps and IDAMs, which is a copy from a stream and a
synthesis from a list; and ADR 0008 already gives this chip a DMA byte cadence, so the model and the scheduler
agree instead of needing a second source of truth.

Consequence: the FDC carries a byte position and a rotation/index model, and "sector not found" is a **real
timeout**, not a lookup miss.

## 3. The byte clock and the deadlines

**Ruled** (owner: "*1*"): **the sector period is the only resumable deadline**; byte cadence and command
duration are **arithmetic**.

The arithmetic, all consistent with this ticket's own DCYC figure:

| quantity | value | derivation |
|---|---|---|
| track length | **6,250 bytes** | standard MFM double-density track |
| rotation | 300 RPM = 5 rev/s = **200 ms/rev** | drive spec |
| byte rate | **31,250 B/s → 32 µs/byte** | 6,250 × 5; 256 CPU cycles at 8 MHz |
| sector read | **16.4 ms** | 512 bytes × 32 µs |
| DCYC answers | **312 per frame** | 31,250 ÷ 50 frames = 625 bytes/frame, one answer per 2 bytes |
| seek | `steps × step_rate` | WD1772 rates: **6 / 12 / 2 / 3 ms** per step (corrected 2026-11-28 — the datasheet's `r1 r0` field in order, `research/standard-parts-implementation.md` §4.2) |

So the FDC's byte position is `(now − sector_start) × 31,250 B/s`, computed on demand; a DRQ or a DCYC answer
costs no wake; the chip wakes **once per sector boundary** plus the burst's wakes.

**The six-wake arithmetic, confirmed on paper** (derived, not measured): one sector read is one ownership
transfer — three wakes to acquire `BR`/`BG`/`BGACK`, three to release — so **6 wakes per sector**, and the
512-byte stream between them is DCYC answers, which are computed. Worst case with the disk streaming
continuously: 6 × 9 sectors × 5 rev/s = **270 wakes/s**, against a frame budget measured in milliseconds. The
measurement that would confirm it is a real sector read in the emulator, which belongs to the build.

Rejected, and why: byte-cadence-as-deadline would be **512 wakes per sector** (31,250/s) against a perf chain
currently measuring a 3.56 ms/frame ring; command-duration-as-deadline cannot interrupt a read mid-sector and
invents DRQ timing; two deadlines give one device two sources of truth about which byte is in flight.

> ### Correction — 2026-11-21 (U300 study, `research/dma-controller-implementation.md` §4.2, §4.3)
>
> **"One sector read is one ownership transfer" is wrong, and the six-wake figure with it.** The DMA controller
> buffers **sixteen bytes** and asks the bus for one **burst** of eight words when a FIFO fills
> (`$FF8609`'s counter answers, `RDY` to the GSTMCU's pin 135), so a 512-byte sector is **32 bursts**, not one
> transfer: 6 records each is **192 records a sector**, and continuous streaming costs **39 bursts and 234
> records a frame** (625 bytes ÷ 16 × 6) where `design/crossings.md` §5 carried "~60".
>
> The byte cadence below is unchanged and so is the ruling: the chip does wait on the FDC for the whole 16.4 ms,
> and the sector period stays the only *resumable* deadline — the 32 bursts are a cadence inside it, computed
> from the transfer position rather than scheduled. What changes is the **wake accounting**: the 270 wakes/s
> above is a floor by a factor of 32 (≈ 8 640/s while streaming), and the FDC's 32 µs byte clock is what makes
> the bursts cheap (4 µs of bus time each, §4.2's table).

> ### Correction — 2026-11-28 (media study, `research/floppy-media-and-images.md` §4, §8)
>
> **The 32 µs byte clock is a nominal default, not a constant.** A preserved image can carry a different
> cadence: STX's `ReadTime` for a whole sector, its revision-2 table for each 16 bytes, a track image longer
> than 6 250 bytes, an IPF density description, an SCP per-revolution index time. The byte position must be
> computed from the track's own cadence where the image supplies one, and from 32 µs where it does not.
> The sector period stays the only *resumable* deadline and the burst arithmetic is unchanged.

> ### Note — 2026-12-05 (#163): `BurstTicks` is 128, and nothing times a burst with it
>
> The 4 µs the burst's eight word cycles take is **128 ticks** on the 32 MHz timebase (a tick is
> 31.25 ns), and `Disk.BurstTicks` read `32` with a comment that called it "4 µs at 125 ns": both
> halves were right and the unit was wrong, because 32 ticks is 1 µs. It was invisible while the
> burst was computed behind a silent `BR`, and the constant's second victim was `check-disk`'s row,
> which asserted the constant against the interval it timed. After #163 the burst is a real transfer
> and the controller waits on the **acknowledge's release** rather than a date, so the constant is
> the design's figure — eight word cycles of one bus cycle each — and `check-disk` asserts that
> shape instead of the constant.
>
> ### Note — 2026-11-28, #128: which cadence the model uses, and what it leaves open
>
> The correction above is built: `Chips/Floppy.cs` computes a byte's instant as
> `index + offset × RevolutionTicks / TrackLength` (`ByteInstant`) and the byte under the head as its
> inverse, `(now − index) × TrackLength / RevolutionTicks` (`BytePositionAt`), and the search's start,
> every DRQ position (`elapsed × TrackLength / RevolutionTicks`), the 24 µs completion and the next
> command's search start all go through them. On the ST's own 6 250-byte track both are exactly 32 µs
> — 6 250 × 1 024 = 6 400 000 ticks — so every existing assertion and the boot digest are unchanged
> by construction; on a preserved 6 283-byte track a byte is 1 018.6 ticks and the four instants move
> with it. `check-cadence` asserts them against the arithmetic, not against a tolerance, and the
> write-to-read inhibit's ±22-byte guard is the one place that stays a nominal estimate, because it
> never becomes an instant a byte is read at.
>
> **The cadence is the track's, not the block's.** §2.2's `Block.ByteTicks` exists so a rewritten
> sector on a long track can keep its own rate, but a mixed track then has no single divisor; one
> teachable rule beats a per-block table until an image demands one. This is the ticket's model
> choice, not a hardware fact: the hardware has one cadence per track and a write that disagrees with
> it is a splice, not a rate.
>
> **The write keeps the part's clock, and that is the boundary of this change.** The chip's own
> oscillator lays down 6 250 bytes a revolution whatever the track holds: a Write Sector's window is
> 531 bytes = 543 744 ticks, and a Write Track normalises a longer source at the index. On a
> 6 283-byte track those 531 part-bytes cover 534 track bytes, so the written range runs at 1 024
> ticks a byte among neighbours at 1 018.6 — §2.2's **local mixed rate**. Deferred, with owners: the
> window's *byte count* on a long track (531 track bytes today against `ceil(531 × 6283 / 6250) =
> 534` in §5.1), the per-block rate a mixed track's read would need, and the drive's own
> `NextInstantOf`, which still answers the nominal clock — the same assumption this note removes from
> the controller, one layer down (recorded on #120, not fixed by #128). A sector *write* on a long
> track is the mixed-rate case, not a cadence case, and none of the three moves a byte on a
> 6 250-byte track.

> ### Note — 2026-11-28, #129: the drive's clock is the track's too, and the span is the one piece left
>
> The third deferral above is closed. `DiskDrive.NextInstantOf` — the last `index + offset × 1 024` in
> the disk path — now answers `index + offset × RevolutionTicks / TrackLength`, the same expression as
> the controller's `ByteInstant` and the exact inverse of the drive's own `BytePosition`
> (`design/disk-drive-model.md` §4). On a 6 283-byte track the pair was 7 164 ticks apart at sector 3's
> gate and 30 022 at offset 5 582; it is now an inverse over every offset of the track, to the tick the
> boundary's integer division truncates. `WindowOf` no longer re-derives the instant the controller
> handed it, so a Write Sector's gate opens where the head reaches gap 2. The nominal track is
> unchanged by construction (6 250 × 1 024 = 6 400 000): `check-drive` 89, `check-write` 70 and the
> boot digest (`f8d39bf1…`, frame 602) are byte-identical, and `check-cadence` grew from 24 to 30
> assertions to hold the new rows.
>
> **Still open, and now the only piece of the mixed rate: the window's span on a track longer than
> 6 250 bytes.** The gate's 543 744 ticks sweep 533.80 track bytes there; the model declares 531, and
> §5.1 step 2 asks for `ceil(531 × 6283 / 6250) = 534`. That is the owner's ruling owed on #129 — keep
> the part's 531 track bytes, or scale the range to 534 and take the block's own rate to the track's
> 1 018.6 ticks a byte; both are one commit, and the instant half landed under either.
>
> **Closed 2026-11-28, #129.** The owner ruled *scale the span*: the gate is a time window, so its 543 744 ticks
> stay the part's on any track and the bytes those ticks cover are the head's — `ceil(531 × Length / 6 250)` =
> **534** at 6 283. `DiskDrive.WindowOf` returns that range, `DiskMedia.Replace` marks its two ends as the
> write's splice (the content's own 1 024-tick rate and §2.2's local mixed rate are unchanged, since the
> content is still the part's 531 bytes), and `check-cadence` asserts it on the 6 283-byte literal: the sector
> still reads its 512 bytes at their own offsets while the splice sits three cells past the sector's field.
> Neither oracle had an opinion — Hatari's Write Sector is a stub (`fdc.c:7211`) and Steem stores a write as
> sector bytes in a ghost overlay (`disk_ghost.cpp:156`) — so the ruling rests on the gate being a time window
> and on §5.1 step 2's own sentence.

## 4. The register file — Disk owns it, Sound is a client

**Ruled** (owner: "*1*"): Disk owns `$FF8600`–`$FF860F`; Sound (#26) reads the counters through Disk's
interface. The file lives where the silicon is — `U300` is inside this chip per the partition — so the ticket's
"stated once, here or there, and not twice" is satisfied by the partition itself.

The deadline ruling is what makes it cheap: **the three counters are arithmetic, not state**. Nobody advances
them; they are computed from the transfer position. Sound's access is therefore a *read of a computed value*,
and ownership reduces to "who owns the computation".

| register | kind |
|---|---|
| control, command, sector count, sector number, track, side, DMA address | **value logs** (append-only records of what the CPU wrote) |
| `$FF8609` / `$FF860B` / `$FF860D` (address counters) | **arithmetic** (computed on read) |
| status | **computed** from FDC state + transfer position — so the write-1-to-acknowledge quirks live in the status *read path*, not in a stored flag |

> ### Correction — 2026-11-21 (U300 study, `research/dma-controller-implementation.md` §3.5, §4.4)
>
> **"The file lives where the silicon is" needs a second home, because the silicon has two.** `$FF8604` (the
> device window or the sector count) and `$FF8606` (mode on a write, status on a read) are **U300's** — the chip
> decodes `A1` and `R/W` and nothing else, which is why it can distinguish exactly two registers. The three
> address bytes are **not**: the 24-bit counter is the GSTMCU's (`DMAH/DMAM/DMAL`, sheet 16; only 22 bits
> implemented), decoded by U400 and never seen by U300, which has no address pins and cannot drive a memory
> cycle at all.
>
> The ruling above stands at the *virtual chip* level — both halves are inside Disk's address space and Disk
> owns the computation — but a model that keeps the pointer inside the DMA controller is modelling a pin that
> does not exist, and the SCU has to be told the address and the direction for every burst it performs.

> ### Correction — 2026-11-29 (#95 §3, ruled): how the direction reaches U400, and where the counter lives
>
> **The question.** `$FF8606` bit 8 is the transfer's direction, and `U300` owns the bit. The GSTMCU needs it
> to choose read or write for its own memory cycles, but **no pin between the two packages carries a
> direction** — `U300`'s forty pins are named and complete (`research/dma-controller-implementation.md` §3.1)
> — while `U400`'s decode does produce a `DMADIRB` term (that study, §4.4's `unknown`).
>
> **Ruled, and it is the study's reading: `U400` latches the direction off the same bus write.** `$FF8606` is
> decoded by *both* packages, each keeping its own copy — the `$FF8260` precedent, where one register is
> decoded twice and no wire exists between the decoders. That is why the address is an alias of U400's own
> register 1 (`A1` = 1) rather than a private word of `U300`'s: the store that loads U300's mode word loads
> the GSTMCU's direction latch on the same cycle, and the symbol is complete after all.
>
> **Falsifier, as the study states it:** a write to `$FF8606` with bit 8 toggled while a scope watches the
> counter — if U400's direction follows, the register is duplicated; if it does not, the net exists and is
> not on the symbol, and this ruling is wrong in a way the model must then grow a wire for. The counter's own
> cadence (the burst's 16-byte jumps, §4.4) is the second half of the same probe. Neither has been measured:
> this is a T3 reading adopted because the alternative needs a pin the part does not have.
>
> **And the counter is U400's, in the model as in the silicon.** `$FF8609` (high), `$FF860B` (mid) and
> `$FF860D` (low) are the GSTMCU's 24-bit DMA pointer (22 bits implemented), written low → mid → high and
> read back high → mid → low; `design/system-control-unit.md` §14 carries the ruling and the order's two
> witnesses. The DMA controller answers `$FF8604`/`$FF8606` (and their `A1` aliases) and moves bytes; the
> system control unit answers the counter and performs the burst's eight word cycles. The virtual chip
> `Disk` owns both halves as one address space — that is the partition's convenience, not a pin.

> **Ruled — 2026-12-15 (#350 decision 1): U300 is word-only.** A byte access to `$FF8604`/`$FF8606`
> (and their `A1` aliases `$FF8608`/`$FF860A`/`$FF860C`/`$FF860E`) now raises `BERR` at the SCU decode
> before `Disk.Register`; a word cycle is the only valid access. Evidence: Hatari's `SIZE_WORD` rows
> (`ioMemTabST.c:74–75`, `ioMemTabSTE.c:126–127`) and its FDC/DMA handlers' explicit `M68000_BusError` on
> `SIZE_BYTE` (`fdc.c:4737–4742`, `4824–4829`, `4986–4991`, `5036–5041`); Steem `ior.cpp:286–288` requires
> the word mask; the study's §4.6/§5.8 records the byte-access bus error as documented; EmuTOS uses word
> accesses (`bios/floppy.c:1597–1608`). **Uncertainty kept:** U300's 40-pin symbol has `D0–D15` and `A1`
> only, no byte strobes and no `BERR` pin, so the chip cannot tell byte from word itself — the fault is
> assumed to be U400's decode, not a measured silicon fact (no decap/scope). The model's layer 1
> (`Disk.ReadRegister`/`Register`) still takes a byte/index; the width rule lives in layer 2
> (`SystemControlUnit.AccessShifterOrDma`), and the disk harness rows now use word stores. Full ruling
> and the other four decisions: `design/system-control-unit.md` §19.

### 4.7 The double strobe — Atari's anomaly, modelled (#95, 2026-12-09)

Atari's ACSI/DMA Integration Guide, Ch. 3 ("Quirks and Idiosyncrasies"):

> *"It is possible to get a double strobe from the DMA chip if the DMA Mode Control Register is not written
> to immediately after the DMA Data Port."*

Read as the state machine it describes: **U300's strobe is armed by a device-window write and re-armed only by
the mode register** (`$FF8606`). Write two bytes through the window with no mode write between them and the
second is pulsed twice — one byte handed over, two strobes delivered. Atari's own workaround is the "long
write": the mode word and the next byte in the low half of the same instruction, so the re-arm is never missed.

**Ruled to be modelled** (owner, 2026-12-09, on `#95`), against the study's own suggestion of a labelled
`unknown` (`research/dma-controller-implementation.md` §5.7 item 7) — because the rule can be pinned by rows,
and a rule in a table is a sentence nobody will ever test. The model's shape:

- `Disk._modeArmed` is true at power-on, set true by a write to the mode register (`$FF8606` and its `A1`
  alias), and set false by any write through the window (`$FF8604`, its aliases, the sector count, the ACSI
  face — all of them are data-port writes);
- a window write that arrives with the arm standing is delivered to `U301` **twice at the same instant**;
  `Disk.DoubleStrobes` counts them.

Three rows in `check-disk` pin it: a mode write before each byte is one strobe each (Atari's shape), two bytes
with no mode write between them double the second, and a doubled command byte is delivered twice — which the
part's no-queue rule turns into a refusal when a command is still running, the only other place the doubling
can show.

**What this rule is not.** It is a reading of one sentence, and the *width* of the trigger is the guess: the
model doubles every window write, because the die's armed state cannot be observed per register. What would
falsify the width — never the fact — is the study's §7.7: scope `FDCS` and `CA1`/`CA2` while writing two
command bytes with no mode rewrite, then again with Atari's long write: the first should show a repeated
strobe, the second must not. Nothing in the boot reaches it today (TOS rewrites the mode before every device
byte it writes, and the machine has no floppy medium in the boot), so `#98`'s real disk images are the corpus
that would feel a wrong width first.

## 5. The drives — literal pins

**Ruled** (owner: "*1*"): literal pins, and let the FDC time out.

- **Unselected drive**: outputs released — `RD` idles high, `IP`/`TR00`/`WPRT` undriven.
- **Selected drive with no image**: motor spins, `IP` at 300 RPM, `TR00` per head position, `WPRT` per the tab,
  `RD` silent → the sector search runs to its timeout and reports **record not found**.

Why: the stub contract is "answer the boot poll without hanging and without a bus fault, and report no disk",
and the only way to know the real design does that is to let the FDC's own timeout produce the error rather
than special-casing the empty drive. A title polling `IP`/`TR00` while waiting for a disk then sees what a real
ST with an empty drive shows.

> ### Correction and ruling — 2026-11-28 (`research/floppy-drive-mechanics.md` §4.3; `design/disk-drive-model.md` §2.1, §2.3, §5.3, §8.1)
>
> The second bullet's "no image" is **not** the same state as a drive with **no disk**. The TEAC FD-235HF
> specification (§12.2(1)) says the spindle **does not rotate at any condition while no disk is installed**;
> a real empty drive has no index pulses and `READY` is false.[104] The rule above is right for
> **`DiskWithoutImage`** — a blank or unformatted cartridge is present, the motor spins and the FDC's search
> times out — and wrong for **`NoDisk`**, where the visual would show a spinning empty drive.
>
> The drive model therefore has **two states**: `NoDisk` (motor off, no index, `READY` false) and
> `DiskWithoutImage` (motor on, index, blank media, FDC record-not-found). **Ruled 2026-11-28:** `NoDisk`
> gives **no index**; the FDC's four-revolution search cannot count, and **TOS's timeout ends the poll** — the
> model does **not** synthesize an index. The write path (two capabilities; **sector in place, raw new file**;
> the user-settable write-protect tab) and the visual contract are in `design/disk-drive-model.md` §2.3, §5.3, §6.

### 5.1 The stub contract (#10 takes this before the real design exists)

The stub models **no pins**. It answers the boot poll with the FDC's "record not found" status, never asserts
`BERR`, never blocks, and says in its own comment that it is a stub — so a later session does not mistake the
immediate answer for the modelled timeout.

### 5.2 The selects are PSG port A's pins, and `R7` bit 6 gates them (#740)

`Disk.ApplyBoard` reads `Sound.PortA`: bits 1/2 are the drive A/B selects and bit 0 the side select,
all active low (`research/standard-parts-implementation.md` §6.1; `disk-drive-model.md` §7's side
row). Those pins are the PSG's port A, and the port drives them only while its direction bit `R7`
bit 6 (`IOA`) is set — an input port floats high through its pull-ups, which reads as "no drive
selected". So a guest's `R7` write with bit 6 clear (`$3E`, a plausible "tone A on, noise off"
mixer value) deselects the drive at that instant; EmuTOS's `set_psg_porta` only rewrites `R14`, so
the disk stays lost until the guest writes `R7` with bit 6 set again (`$7E`). The polarity (1 =
output) is Steem's, EmuTOS's and the datasheet's; Hatari ignores the direction bits. Full sourcing
in `design/sound-path.md` §3.3's 2027-01-02 note; witnesses in `check-disk` and `check-sound`.

### 5.3 The floppy timeout inside a `--pexec` child — the critical-error alert (#742)

A GEMDOS floppy read that times out (the drive deselected — §5.2 — or a drive that never answers)
reaches TOS's critical-error path: EmuTOS 1.4's `criterr_handler` (`aes/gemdosif.S`) calls `_eralert`
→ `form_alert` directly, not through the AES trap, and draws "Drive A: is not responding. Please
check the disk drive, or insert a disk." with Cancel/Retry buttons. What the machine does next was
measured 2027-01-02 on the #740 fixture (a guest that writes `R7 = $3E` and then calls GEMDOS
`Fopen`/`Fread` on `A:\REFER.DAT`):

- **`boot --pexec` (the #719 VBL-queue stub):** `Fopen` returns a handle (the directory sits in
  GEMDOS's buffer from the load), the `Fread` trap never returns, the alert is on the screen and
  the machine spins inside EmuTOS's keyboard-queue flush `fq()` — `$E24354` → `dq()` at `$E2432C`
  — because the AES process pointer `rlr` (`$00C7B2`) is 0 in the VBL-interrupt context and `fq()`
  dereferences it (`aes/geminput.c:272–276`). `cpu_state=running`, `stuck_frames=0`, no panic,
  frames keep completing and the post-trap witness word stays 0.
- **Launched from the desktop** (Disk A → `A:\*.*` → double-click `REFER.PRG`): the same guest
  draws the same alert, and the machine then sits in the AES's normal event wait —
  `stop_until_interrupt` at `$E13CA2`, the same PC and SR (`$2300`) an idle desktop has — with the
  pointer alive. It is a modal alert waiting for a human to answer it, not a deadlock in the
  machine model.

So the emulator's critical-error path is **not** the bug: it is EmuTOS's AES critical-error code
running in a context it was not entered through. Calling `Pexec(0)` from inside a VBL handler is a
property of the `--pexec` door, not of a real ST (the desktop calls Pexec from the desktop process,
not from the VBL handler); a real machine shows the alert and the user answers it. The harness names
the `--pexec` state in `run.state` and fails `boot` with the alert in its failure text instead of
running out of frames; `check-pexec` reproduces it (`R7 = $3E`, `Fread` witness stays 0).

## 6. The loader seam (#12)

**Ruled** (owner: "*1*"): the loader **normalises every format to the block stream**; the FDC has one input
type. `.stx` is read directly; `.st`/`.msa` are expanded into a synthetic block stream using the standard layout
(9/10/11 sectors per track, standard gaps and IDAMs). **Ruled 2026-11-28:** the loader also keeps each format's
**writer** (`IMediaStore`) so a sector write goes back to the source **in place** and a raw write can create the **new file**; `design/disk-drive-model.md` §5.3.
**Ruled 2026-11-28:** the loader sets `MaxTrack = max(81, image's highest track)`; `BeyondDocumentedDrive` is true when the image declares 82/83, and the extra annuli are visible and flagged; a plain image stays 81.

For `.st`/`.msa` the gaps are a **fiction, but an honest one** — those formats carry no gap information, so any
gap is a default rather than a loss. The expansion must therefore mark the image **`gaps: synthetic`** versus
**`gaps: as-dumped`**: a protection that inspects inter-sector gaps passes on a real disk and fails on a
synthesised one, and without the flag that failure looks like an emulator bug rather than a property of the
file. It is the same distinction the catalogue carries for renditions (`own-scan` / `archived-scan-degraded`),
so the two layers agree instead of inventing separate vocabularies.

### 6.1 The loader's provenance contract (2026-11-28, study §10.3)

The loader hands the FDC a block stream **and its provenance**, because a failed check on a synthesised track is
a property of the file, not a bug:

| flag | values | why the FDC model needs it |
|---|---|---|
| `gaps` | `as-dumped` / `synthetic` | a gap check passes on a real disk and fails on a synthesised one |
| `fdc-status` | `from-image` / `recomputed` | STX's CRC/RNF/deleted flags are data; a sector image's are arithmetic |
| `fuzzy` | `mask` / `none` | a check that reads five times needs five different values |
| `timing` | `measured` / `nominal` | a long sector, or a whole-track rate |
| `geometry` | `declared` / `inferred` | a `.st`'s size is a guess; a `.stx`/`.stt`/`.dim` header is not |
| `provenance` | `preserved-original` / `cracked` / `unknown` | a crack's clean CRC is not evidence about the original |

The loader must **never repair a preserved track**: no recomputed CRC over a bad one, no renumbering a 247, no
gap synthesis when a track image exists.

**The source is the disk for a sector write; a raw write is copy-on-write (ruled 2026-11-28).** The loader
opens the image **read-write**; a `WriteSector` updates the track map and the source file in place; `Flush` on
eject/exit. A `WriteTrack` raw creates a **new** `.stx`/`.stt` file and the original is **unmodified**; a
`.st`/`.msa`/`.dim` source is auto-converted to a new `.stx` (the full track image). The **write-protect tab** is
a media property the end user can set or clear; a protected disk refuses both paths; the tab persists in the
tiny `<image>.wpt` sidecar (the new file gets its own `<new>.wpt`; the original's is untouched); a read-only
directory falls back to the session; the file's read-only bit is a host failure, reported separately. A written
track's provenance updates: its gaps/IDs are `as-dumped`, its FDC status `recomputed`, and its fuzzy mask `none`
in the written range. The read/write asymmetry — what the
machine can read but not write — is `design/disk-drive-model.md` §2.3 and the study §6.6.

## 7. What this document does not decide

- **The flux path** (`.ipf`, `.scp`, `.hfe`) — deferred with its reversal condition stated in §1, and
  **re-priced 2026-11-28**: the named watch list and the residual classes are §1's.
- **The host file picker** (#12) — this document fixes the machine-side interface only.
- **`BERR` on a valid TOS access** — the stub must never assert it; the real design's behaviour on an invalid
  access is not settled here.
- **The `BR`/`BG`/`BGACK` wiring** — #23 owns the inventory; until it lands every net defaults to tristate,
  which reports a conflict rather than a wrong value.
- **The six-wake confirmation as a measurement** — §3 confirms it arithmetically; a real sector read in the
  emulator is the measurement, and it belongs to the build.

## 8. What would reopen this

| falsifier | reopens |
|---|---|
| a title in the validation ladder needs `.ipf` or `.scp` | §1 — the flux path becomes v1 work. **Priced 2026-11-28** (`research/floppy-media-and-images.md`): every preserved-original title in the ten-title sample has an `.stx`/Pasti master; the condition fires only when a title's *only* preserving master is `.ipf`/`.scp`/`.hfe` |
| a real sector read shows more than 6 wakes per transfer | §3 — the burst's wake accounting |
| a protection fails on a synthesised-gap `.st` that passes on the same game's `.stx` | §6 — the loader's default layout |
| the perf chain shows the disk's arithmetic dominating a frame | §3 — the deadline choice |
