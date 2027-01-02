# The Video chip — the shifter, the screen, and what it never records

Implementation-facing companion to ticket [#27](https://github.com/laurentprudhon/the-st/issues/27) and
[ADR 0012](../../docs/adr/0012-the-shifter-commits-a-screen.md). Decisions live in the ADR; this file is
the shape the code takes, so #10 and #12 have nothing left to interpret. Engine rules assumed: ADR 0003
(a chip owns its clock), ADR 0004 (wires are append-only logs), ADR 0006 (subscriptions), ADR 0007
(no priority table), ADR 0008 (two write shapes, anchors not samples, a wake only where a chip meets
another chip), ADR 0011 (The System Control Unit owns the slot and the group delivery).

Rates are `design/crossings.md`'s. Group arithmetic is `design/system-control-unit.md`'s. The Microwire ownership is
`research/ste-super-hires.md`'s.

> ### Correction — 2026-11-11 (ticket #31, owner's ruling)
>
> The virtual chip this file calls *Memory* is the **System Control Unit**, and the DRAM and the TOS
> ROMs are no longer members with pins: they are plain data structures (`Ram`, `Rom`) inside it —
> stores with no timeline, no record, no subscription and no wake. Every statement below about the
> counter, the owner equation, the clients, the beam, the buffer or the leaf stands unchanged; only
> the name and the store boundary moved. Owner's words: *"GSTMCU is too cryptic when you want to
> understand the machine, what about keeping only three letters of the name : SystemControlUnit ?"*
> See [ADR 0014](../docs/adr/0014-the-stores-are-data-structures.md) and `design/system-control-unit.md`.

## 1. What the chip is

**Members (inside Video):** the plane shift registers and their reload logic, the **pixel counter**,
the palette latch (absorbed `U511`), the pixel pipeline (absorbed `U500/U501`, a fixed two-pixel
latency), the register file (`$FF8240–$FF825F`, `$FF8260`/`$FF8261`, `$FF8264`/`$FF8265`), and **the
virtual screen**.

**Not members, and not Video's:** the 4-word fetch buffer and every fetch decision (the System Control Unit's, ADR 0011);
the Microwire shift and `$FF8922`/`$FF8924` (**Sound's** — the pins are on the Shifter, the timeline is
the audio one; `SREQ` precedent, owner's ruling 2026-11-05 and on #27, 2026-11-11); the `DE → LOAD`
pipeline (`U304/U306`, the System Control Unit's); the analog tail (`U403`, `U405`, the DACs, the filters).

**There is no fourth resolution on this board.** Super Hi-Res is the TT's; the `MWE`/`MWD`/`MWK` pins
are the Microwire link (`research/ste-super-hires.md`).

## 2. What arrives, and what Video takes

| Arrives as | Wire | Rate | How Video treats it |
|---|---|---|---|
| **group delivery** | `LOAD`+`DCYC` | 4 000/frame | **subscription** (class 1): the only thing that starts the shifter |
| **payload** | `MD0–MD15` | 16 000 records/frame | sampled **by sequence, from the group record backwards** — four records, never subscribed (the correction below) |
| display window | `DE` | 400 records (200 asserting + 200 releasing) / 200 assert counts | **level read** at each group delivery in the build (`ValueAt`), which is one wake fewer than a subscription and is what `BLANK` gets; the design's "subscription" wording is the same information, not a different rate. Owner's ruling of 2026-11-13 fixed the record count (`crossings.md` §2) |
| blanking | `BLANK` | 313 records | **level read at the pixel's instant**: `BLANK` asserted paints nothing |
| register writes | `CS` on the Shifter | ~10 idle → 939 in a raster demo | **subscription**, one per write |
| palette latch strobe | `LATCH` | — | internal: the palette record's instant *is* the load instant |

**Video takes exactly two subscriptions and two level reads and declares no `nextDeadline`.** The
subscriptions are the group delivery and the `CS` writes; the level reads are `DE` and `BLANK`, the first
at each group delivery and the second at the pixel's instant. Every iteration is ended by
a read or a write (ADR 0008 invariant 3), so there is nothing for the assertion to catch; its output is
phase and its state changes on deliveries, selects and levels.

> **Correction — 2026-12-06 (ticket #178, the desktop witness).** The payload row above said "sampled at the
> delivery instant", and the build read the four words as *the last four `MD` records at or before the group's
> instant* (`IndexAtOrBefore(instant) - 3`). That is wrong whenever anything else drives the bus in the same
> 500 ns: `MD0–MD15` is the **data bus**, and every CPU read — and an interrupt acknowledge — writes a record
> on it too (`SystemControlUnit.PerformBusCycle`). The group's four records are then not the last four at the
> instant, and the paint shifts its planes by the intruder's position: measured on the blessed tree, **29.8 %
> of the desktop's window (19 074 of 64 000 pixels)** was painted from another record's data, stable across
> runs and different between two trees that differ only in how many bus reads the guest performs.
>
> The four words are a **sequence** question, not an instant question: the System Control Unit writes the four
> words and then the group record in one step, so the four records immediately before the group record are
> always the fetch's, whatever shares the instant. `ValueLog.IndexBefore(seq)` is that read, and
> `check-picture` (`#178`) is the row that says the paint is the screen, pixel for pixel, at two bases —
> 128 000 pixels, green, and red when the base loses `A16` or the group's words are taken from the wrong index.
> The fix moves **no record**: `run.digest`/`run.stream` are unchanged (998610ee… / e2b4fd2b… on the #177 tip),
> and only the picture moves (`68e13082…` → `ccdf5c1b…`).

> **Correction — 2026-12-08 (ticket #186, the four fetch dates).** The fold above is a fact about the
> **machine** and stays one: a wire's log cannot be back-dated (`research/palette-per-scanline.md` §5.1 —
> the CPU appends its own `MD` records inside the same 48 ticks), and making the four fetches four real
> scheduled events would cost ~12 000 wakes a frame (§5.2). What a reader of the bus is owed is not another
> machine but an honest **drawing**: `TheST.Emulator`'s `FetchTimelineProjection`
> (`src/TheST.Emulator/View/FetchTimeline.cs`) projects a span of `MD` and group records into four lanes a
> group, each carrying **both** the instant it is drawn at and the instant the machine stamped it at — the
> group's, for all four — with `Computed` true exactly when the two differ. `FetchStamps.Recorded` is the
> default (four rows on the group's one stamp, because that is the only one of the two the machine said);
> `FetchStamps.Fetched` draws `group − 48, − 32, − 16, 0`, which is four bus cycles of 16 ticks and stays
> arithmetic on the fetch buffer — the projection never asks the machine a question about a drawn instant.
> The four words are the four `MD` records immediately before the group record, by **sequence**
> (`IndexBefore`, the same read the paint performs); a view that took "the records at the instant" would
> redraw #178's 29.8 %. A prefetching line's 21st group (`$FF8265 ≠ 0`) is drawn like the twenty others,
> delivered at the window's close; the group record's payload byte names the group's index and not the
> line, because `index | line << 8` wraps above line 255 on a 313-line raster (`SystemControlUnit.LineNow`
> is the line's own accessor). Nothing in `TheST.Machine` moved — the pair `6ab0d3ca…`/`7e1efb50…`, the
> picture `ccdf5c1b…`, `instructions` 6 207 381 and `batches` 21 803 865 are identical — and `check-view`
> is the row family that keeps the drawing honest (88 assertions, 8 of them #186's).

**Per-line work is `DisplayBytes / 4` deliveries** — 20 on a low-res line, 20 in medium (80 words),
10 in mono. Nothing here is precomputed at the line boundary. *(The `40` this line carried until
2026-11-21 was a slip: a mono line is 40 words, i.e. ten groups — see the corrections section at the end.)*

## 3. The shifter, one chunk at a time

```
tick      = 1/32 MHz = 31.25 ns                 (ADR 0001's master clock)
pixel      = 4 ticks low (8 MHz) · 2 medium (16 MHz) · 1 mono (32 MHz)
group      = 4 words = one iteration = one write into the screen (4 000 a frame)
chunk      = the group's pixels: 16 low · 32 medium · 64 mono
line       = 2048 ticks = 512 cycles
visible    = cycles 28…448 = 420 cycles = 1 680 ticks = 52.5 µs
```

- **One iteration consumes one group, and a group is four words in every mode.** The part's buffer is a
  16 × 4 array — the study's **IR**: each `LOAD` pushes a word in at the top and discards the oldest, and
  every fourth word the whole 64 bits are transferred into the shift path (the study's **RR**,
  `research/gst-shifter-implementation.md` §3.3: "always after every 4 `LOAD` pulses, regardless of the
  resolution"). The group is the buffer's depth, not the display mode, so the model writes **one chunk a
  group — 4 000 a frame** — whatever is on screen.
- **The mode is the wiring, and the pixel count falls out of it.** The same four rows are chained four
  16-bit shifts wide in low res (a 4-bit index), two 32-bit ones in medium — the four words are two
  plane-pairs, pixels 0–15 from words 0–1 and 16–31 from words 2–3 — or one 64-bit one in mono (a 1-bit
  index), "the bits that no longer line up … masked away by the palette stage" (§3.3). The clock mux is
  the other half (§3.5: 8, 16 or 32 MHz), so a group buys **16, 32 or 64 pixels** and a colour group
  covers the same 32 columns either way. That is the RTL's `rdelay` (four `LOAD`s ⇒ one reload,
  `shifter_video.v:83,106`) read through the mode.
- **The reload is an AND, not a constant**: four `LOAD`s *and* sixteen pixel clocks since the last reload
  (§3.4). A delivered group spans 16, 32 or 64 clocks, so the counter has always wrapped by the time the
  fourth word lands — which is why the group rate is 4 000 a frame in every mode — and a line whose word
  count is not a multiple of four leaves its tail in the buffer, which is the mechanism under `#130`'s
  edge reloads.
- **The pixel counter is state** (owner's ruling, Option B). It counts pixels within the 16-pixel
  window, is enabled at `DE`'s edges, and on the last reload of a mid or mono line it is loaded with 31
  or 63 instead of wrapping (`gstshifter.v:292-295`). It is what makes three hardware behaviours real:
  the **1–2 words left unloaded** at the `DE` edges under hard scroll (`shifter_video.v:110-111`), the
  **overshoot** that decides where the next line's first pixels sit, and the **336-pixel opening**
  (write `$FF8265 > 0`, then `$FF8264 = 0`: the shift registers are already loaded, so the line starts
  16 pixels early).
- **The counter is anchored once per *delivered* line** (§8) and carried across lines by the derivation —
  that is the whole cost of Option B. *(Corrected 2026-12-02, #130: see the block at the end of this section.)*

> **Correction — 2026-12-02 (ticket #130, the low-res path).** The counter's **edge reloads** are modelled and
> the other two effects are not yet. `Video.PixelPhase` is the phase the counter holds when `DE` opens: the
> `$FF8264` offset (`1`–`15`) when no prefetch loaded the buffer, `0` otherwise. A non-zero phase misses the
> window's first and last reload, so those sixteen pixels each are palette colour 0 — the "starts sixteen pixels
> late and ends sixteen short" row of the book — and `check-video` counts 576 of the window's 640 columns carrying
> the fetched colour against the unscrolled control's 640. The **overshoot** that decides the next line's first
> pixels and the **336-pixel opening** (`$FF8265 > 0`, then `$FF8264 = 0`) stay `by ruling (payload)`: they move
> pixels, not an instant, and the 0–15 px shift itself is a value.
>
> `$FF8265 ≠ 0` is modelled as the count it asks for — 21 deliveries a line, 4 200 a frame — delivered at the
> instant the window closes rather than as the `PRELOAD` group the controller issues before `DE`:
> `DeAssertOffset` is 56 ticks and a group is 64, so the group cannot be issued a whole group before the window
> inside the same line. The `PRELOAD` instant is therefore a model choice, not a hardware reading, and the shift
> it would buy is payload besides.

> **Correction — 2026-12-06 (ticket #178, the palette inside a chunk).** §3's "one iteration = one chunk = one
> write into the screen" is exact for the *content* and a **simplification of the timing**: the sixteen pixels
> are written at one instant with the palette read once, where the machine emits a pixel every four ticks and
> samples `$FF8240–$FF825F` **at each one**. That is what the register table below means by *"the value applies
> from the next emitted pixel"* — and it is not modelled. The consequence is measured against the references
> in `research/palette-per-scanline.md`: for software that changes a colour once or twice a line the error is
> ≤ 15 px of colour phase (payload, as §6 says); for **Spectrum 512 / PhotoChrome style images**, which change
> the palette every **4 pixels** — four times inside one chunk — the model collapses twenty changes a line into
> one per chunk and **cannot represent the picture at all**. The fold in the *fetch* (four words on one
> `MD` stamp, §2's correction) is not what causes this and undoing it would not fix it; the fix is a paint that
> samples the palette per pixel, sketched in that file's §5.3 with its cost.
>
> **Correction — 2026-12-08 (ticket #185, the palette per pixel).** Fold B is **undone in the paint**, and
> nothing else moved: no record, no wake, no pair, no picture. The chip keeps its **own journal of palette
> writes** — one entry a store, `(instant, index, value)`, appended in `RegisterPalette`, which the System
> Control Unit now hands the write's own bus-cycle instant (it already hands the MFP's counters and the
> keyboard's registers theirs) — and the paint of a chunk **replays the entries that fall inside the chunk's
> own pixel instants**, `instant + ticks·p` (four ticks a pixel in low res, two in medium, one in mono),
> each pixel taking the word whose instant is at or before its own.
> That is §4's table read literally: *the value applies from the next emitted pixel*.
>
> Three consequences of the shape, each with its reason:
>
> - **The paint runs one delivery late.** A chunk's pixel instants are in the future when its group is
>   delivered, so group *k* is painted when group *k+1* arrives, and the last chunk of a line at the next
>   line's first delivery — earlier, before `CommitPicture`, for the picture's last chunk. The lag is where the
>   model *writes* the pixels, never what colours they get: the committed `Frame` is exact, and the only
>   observer of the 2 µs lag is a host reading `ColourScreen` mid-frame, which §5 declares a live raster.
> - **The replay is a cursor, not a scan.** A chunk with no write in it — every chunk of a GEM desktop — costs
>   one comparison, then the loop the per-chunk paint always ran, so the hot path does not move.
> - **A row's palette starts at `DE`.** When the row's first group is delivered the latches are copied into
>   the paint's running palette and the journal's cursor is dropped to the head: every write before the row's
>   first pixel is already in that snapshot (a write in the left border is the row's, its first pixel being
>   the first emitted after it), and every write after it is replayed in order.
>
> **Bounds**: `PaletteJournalCapacity` is **128**, the line's own count of places (`hatari/src/spec512.c`
> says 512 ÷ 4), and a line that carries more writes than places loses its oldest unconsumed entry and counts
> it (`PaletteWritesDropped`) rather than painting a colour it silently invented. A Spect-512 picture writes
> 80 a line and drops none.
>
> The rows that keep it honest are `check-palette`'s (§5.3's 4-px row, the same claim through the bus, a
> 199-line raster of 80 writes a line compared pixel by pixel, and the encoder's own picture as the oracle):
> 13 assertions, the raster's 63 680 pixels among them. On the pre-fix tree the same rows read 12 of 320
> pixels wrong, a split on a chunk's edge, 20 colour blocks a line, and 63 116 of 63 680 pixels different.

## 4. The register file

| Register | Owner | Behaviour |
|---|---|---|
| `$FF8240–$FF825F` | Video | 16 words, **4 bits per channel**, R at 11–8, G at 7–4, B at 3–0. Atari's own wording: *"the least significant bit is added above the old most significant bit"* — the RTL's `0321` rotation (`gstshifter.v:236-237,257-263`) is that serial order. The value applies **from the next emitted pixel** — modelled since #185: each pixel samples the latches at its own instant (§3's correction of 2026-12-08). Since #350 decision 5, storage and read-back are masked to 12 bits (`$0FFF`; a byte write still duplicates to both halves first, so `$07` → `$0707` and `$A5A5` reads `$05A5`) |
| `$FF8260` | **both** | one write, two latches: the System Control Unit's timing mode (`mde1`/`mde0`) and Video's plane mode (`shmode`); the full byte is stored, but since #350 decision 4 the read-back is masked to bits 0–1 (`& 0x03`) |
| `$FF8261` | Video | plane mode only — the documented trick that lets software make the two disagree; storage full, read-back masked to bits 0–1 since #350 decision 4 |
| `$FF8264` / `$FF8265` | Video | one shared HSCROLL value, 0–15 (`value & 0x0F`, written by either address; #389). `$FF8264`'s own byte cell reads back raw; `$FF8265` reads the effective masked value, and a word read composes the cell above the effective value (`$0303`). `$FF8265`'s last write also asks for the prefetch group (a **System Control Unit** count rule, §6). The latch is **late**: a write at or before `DE` opens on a line with a display (or on a line with none) changes it at once, a write after `DE` opened waits for the next line's boundary (#538, Hatari's `Video_HorScroll_Write`) |

**The video address counter (`$FF8205/07/09`, #391).** Read and write as the line-phase arithmetic:
the line base is `VideoBase + offsetLines * LineWidthBytes()` (`$FF820F` additive word stride, #390) and
the counter steps one word (2 bytes) per 500 ns slot (16 ticks) while `DE` is open, floor at the slot
edge, clamped to the line's slots (80 words colour, 40 mono). Reads answer `VideoAddressAt(Clock)`;
writes mask to 22 bits (`& 0x3FFFFE`) and re-anchor the line base. `DeliverGroup` fetches from the same
base and group index and never advances a counter field. Full law: `design/system-control-unit.md` §9.

**Every one of these writes is `Write`, never `WriteAndWait`.** With no per-pixel record the palette has
no reader inside the machine: its only consumer writes pixels at instants strictly later than the
write's, so the instant on the register record *is* the ordering — and since #185 the paint reads the
chip's own **journal of writes** (src-side state, not a wire record: one entry a store, consumed by the
paint as a cursor), never the engine's channel. A CPU read-back is a class-2 exchange answered from the latch.

**Declared approximate, with reversal facts:** the `$FF8260` data-bus serialisation (the Shifter reads
bits 8–9 of the bus, so a word write takes the high byte), and **value 3** (GLUE reads it as high res,
the Shifter *stops* — Troed's 4-pixel hardscroll). Both are cycle-exact demo territory (D3); modelling
them adds a data-bus-lane dependency and a "stopped" state that nothing in the skeleton exercises.

> **Correction — 2026-12-15 (#340).** The first half of that sentence — the data-bus serialisation — is
> now built at the SCU boundary: a word write at `$FF8260`/`$FF8264` puts the high byte in the even
> register and the low byte in the odd one (`$FF8261`/`$FF8265`), and a word read composes both halves;
> a byte access still reaches one register. Hatari STE lists the four as `SIZE_BYTE`
> (`ioMemTabSTE.c:119–123`) and `IoMem_wget` decomposes the word into the even and odd byte handlers;
> Steem `ior.cpp:71`/`:1094` does the same through `uds`/`lds`. **Value 3** (the stopped Shifter) stays
> declared approximate. The video counter's read-only pair `$FF8207`/`$FF8209` (`ioMemTabST.c:49–50`,
> `ioMemTabSTE.c:94–96`) is also routed through the SCU bus switch now; it had a chip read net but no bus
> case, so only the bus answered the idle image. `$FF820A`'s word write uses the high byte and a word
> read composes the sync byte above the void `$FF820B` low byte (`$00`, #387). **#388 (2026-12-16):** the
> sync read-back ORs unused bits 2–7 high (`$FC | stored`, Hatari `Video_Sync_ReadByte`,
> `hatari/src/video.c:5270`; Steem `ior.cpp:240-250,332-350`), so `$FF820A=$02` reads `$FE` and the word
> `$FF820A` reads `$FE00`; the video base high byte `$FF8201` stores six bits (`& $3F`, Hatari
> `DMA_MaskAddressHigh()`; Steem `iow.cpp:955–980`). Mapped in design/system-control-unit.md §18.

> **Added — 2027-01-02 (#741: what a read of the video base bytes answers).** `$FF8200–$FF820F`
> read as their byte nets name, on both oracles:
>
> | access | answer | source |
> |---|---|---|
> | byte `$FF8201` | base high latch, stored masked to six bits (`& $3F`) | Hatari `IoMem_ReadWithoutInterception` (`ioMemTabSTE.c:88`) + `Video_ScreenBase_WriteByte` (`video.c:5109–5119`); Steem `ior.cpp:180-181` (`Mmu.uVBase.d8[B2]`) |
> | byte `$FF8203` | base middle latch | Hatari (`ioMemTabSTE.c:90`); Steem `ior.cpp:183-184` (`d8[B1]`) |
> | byte `$FF820D` | base low latch — **on STE**; cleared to `$00` when `$FF8201` or `$FF8203` is written | Hatari `Video_BaseLow_ReadByte` (`video.c:5283–5292`: 0 on ST, stored on STE); Steem `ior.cpp:258-260` (`uVBase.d8[B0]` on STE) |
> | byte `$FF8205` / `$FF8207` / `$FF8209` | the running video counter's high / middle / low byte | §4's counter law (#391) |
> | byte `$FF820A` | `$FC | stored` | #388 above |
> | byte `$FF820F` | line-width latch | `ioMemTabSTE.c:102` |
> | byte `$FF8200/02/04/06` | no read net — the idle image `$FF` | `HasReadNet` (the even addresses are not the odd base registers; the base is `$FF8201`/`$FF8203`/`$FF820D`) |
> | word `$FF8200/02/04/06/0C/0E` | the even byte's answer in the high lane, the odd byte's in the low lane | the #340 lane law: e.g. with base `$0F8000`, word `$FF8200` reads `$FF0F`, word `$FF8202` reads `$FF80` |
>
> The base bytes are **read/write latches, not write-only**: what a guest writes is what a guest
> reads back. (Measured 2027-01-02 on HEAD with a --pexec guest: `_v_bas_ad` `$44E` = `$0F8000`,
> `$FF8201` = `$0F`, `$FF8203` = `$80`, `$FF8205` = the counter high `$0F`; the earlier note "the base
> bytes are write-only on the board" and the `$00`/`$FF`/`$0F` reading recorded in FINDINGS §33.1 do
> **not** reproduce — the latch answers its store. The model's `HeldAt`/`ReadRegister` was already
> this.) **A guest should still read the base from `$44E` (`_v_bas_ad`)**, where TOS keeps its own
> shadow of the picture it draws into: that is portable across TOS versions and the board's write
> order on ST/STE (`Video_ScreenBase_WriteByte` clears the low byte on STE writes), and it is what
> the reference fixture does. Witnesses: `check-scu-registers`' base-read-image rows (unit sweep
> and bus path).

> **Decisions 4 and 5 — 2026-12-15 (#350).** The owner ruled the two remaining Video width/lane
> questions on the recommended choices:
> - **Decision 4 (`$FF8260/61` read-back).** The mode pair stores the full latched byte, but a read-back
>   masks to bits 0–1 (`& 0x03`): Hatari STE `Video_Res_ReadByte` does the same
>   (`hatari/src/video.c:5310–5327`), and only bits 1–0 select `Raster`/`Mode`; a word read composes
>   both masked lanes (`$FF` in `8260`/`$FE` in `8261` reads `$0302`). The scroll pair `$FF8264/65`
>   was unchanged at #350; **#389 (2026-12-16)** made it one shared HSCROLL latch (`value & 0x0F`
>   written by either address, `$FF8264` raw cell / `$FF8265` effective readback; Hatari
>   `Video_HorScroll_Write`/`Read_8264`/`Read_8265`, video.c:5342-5348,5842-5848,5870-5950; Steem
>   `shifter.cpp:465-485` has the same shared low nibble, with its word-addressed even-byte-zero read
>   kept as an oracle split). **Uncertainty kept:** the latch may be narrower than the stored byte on silicon
>   (not probed), and **not ruled at #350**: `$FF820A`'s unused read bits 2–7 still returned stored low
>   where the oracles force high, and `$FF8262/63` remained modelled latches where Hatari STE voids
>   them. **#387 (2026-12-16)** made `$FF820B`, `$FF8262/63` and `$FF8266–7F` void-zero locations
>   (read `$00`, stores ignored, no stored state); **#388 (2026-12-16)** forces `$FF820A`'s bits 2–7
>   high on read (`$FC | stored`) and masks `$FF8201` to six bits.
> - **Decision 5 (palette read-back).** The 1040STE palette is 12 bits; `RegisterPalette` now masks
>   storage, journal and read-back to `$0FFF` after the SCU's byte duplication (`$07` → `$0707`,
>   `$A5A5` → `$05A5`, byte `$FF` → `$0FFF`). Hatari masks STE writes/reads to `$FFF`
>   (`hatari/src/video.c:5402–5426`; ST `$777`); the paint already used 12 bits. **Uncertainty kept:**
>   no die-level probe; ST's 9-bit view is not modelled. The old 16-bit latch was why the timing
>   raster used `StepWord() = step * 0x0101`; it now generates distinct 12-bit words
>   (`CheckPalette.StepWord`). The full rulings and their evidence are in
>   `design/system-control-unit.md` §19.

> **Design — 2026-12-16 (#392, superseded the same day).** The register table above is the *intended*
> two-latch split; the code still reads one byte. The design that makes the table true — and replaces
> the raster with the live GSTMCU/Shifter state machine, the beam canvas and the monitor faces — is
> **`design/beam-raster.md`** (tickets #403 → #404–#408; owner's rulings recorded there). The earlier
> slice design ([§Raster timing revision](#raster-timing-revision--2026-12-16-392-design)) and its
> evidence `research/raster-midframe-design.md` remain as the record of what was ruled out.

## 5. The virtual screen

**Two formats, visible parts only — no blanking, borders included, 16-bit 0RGB per pixel:**

| Mode | Screen | Columns | Rows | Size |
|---|---|---|---|---|
| colour (low 320×200, medium 640×200) | the PAL colour raster | **840** | **284** | 477 120 B |
| mono (640×400 picture) | the SM124 raster | **736** | **501** | 737 472 B |

> **Amended — 2026-12-08, on the owner's instruction: "like for the colour monitor, I want borders (black)
> in the monochrome monitor raster".** The mono buffer is the raster, not the picture: 736 × 501, the
> 640 × 400 picture at column 16, row 66, and the border `*BLANK` frames it with — 16 ticks before `DE`,
> 80 after the last pixel, 66 blanking rows above and 35 below (34 + the sync line). The width is
> `*BLANK`'s window in high res: **asserted at clock 184** (`research/gst-shifter-implementation.md` §4.2)
> and **released at clock 0, which is declared** — that study leaves the mono release unstated, and any
> value inside clocks 0–3 is indistinguishable once the picture has to fit inside the window. The border
> is painted, not cleared: **always black**, at each row's first group, whatever `$FF8240` holds —
> Atari's specification sentence, *"In monochrome mode the border color is always black"*, is what makes
> the inverse bit a picture switch and not a border one, so a TOS screen is white with black text on a
> black surround while colour 0 reads `$0FFF`.

### 5.1 The two physical sizes — public constants of the chip

The host scales the picture, so the chip publishes **the physical display area of the two monitors it was
built for**, from Atari's own specification sheet (Atari Corp (UK), issue 1-302/985, 1985):

| Constant | Monitor | Display area | CRT |
|---|---|---|---|
| `ColourMonitor` | SC1224 | **216 mm × 160 mm** | 12", 305 mm diagonal, dot trio 0.385 mm |
| `MonochromeMonitor` | SM124 | **210 mm × 130 mm** | 12", 305 mm diagonal, paper white |

```csharp
// Video's two reference monitors — the host scales the screen onto one of these areas.
// Source: Atari Corp (UK), "SM124 / SC1224 Monitors", issue 1-302/985, 1985, §PHYSICAL.
public static readonly MonitorSize ColourMonitor     = new(WidthMm: 216, HeightMm: 160); // SC1224
public static readonly MonitorSize MonochromeMonitor = new(WidthMm: 210, HeightMm: 130); // SM124
```

What they mean, and the numbers the host derives from them (`derived`, #603): the display size is the
**active picture's** — border and blanking are overscan outside it (design/beam-raster.md §6.2, §6.6) —
so the host maps the **Display rectangle** onto 216 × 160 mm / 210 × 130 mm and the face cells come out
per axis (colour 0.3375 × 0.33037 mm, mono 0.328125 × 0.29332 mm):

| | picture in the Display rectangle | mm per face column × row | Pixel aspect (w : h) | Picture aspect |
|---|---|---|---|---|
| colour, low res | 320 × 200 (in 640 × 484.3 face cells) | 0.3375 × 0.33037 | 2 cols × 2.42 rows = **0.675 × 0.800 → 0.844** | **1.35 : 1** |
| colour, medium | 640 × 200 | same | 1 col × 2.42 rows = **0.3375 × 0.800 → 0.422** | 1.35 : 1 |
| mono | 640 × 400 (in 640 × 443.2 face cells) | 0.328125 × 0.29332 | 1 col × 1.108 rows = **0.328 × 0.325 → 1.010** | **1.615 : 1** |

- **The Display rectangle maps onto the display area; borders and blanking are outside it**: the picture
  fills 216 × 160 mm (colour) / 210 × 130 mm (mono), and the host draws face cells at the per-axis ratio —
  square-pixel output would make the 320 × 200 picture 1.6 : 1 and stretch it 18.5 % wider than the
  SC1224's 1.35 : 1 (and the medium picture 3.2 : 1, 2.37× wider).
- The SM124's 210 × 130 mm is 1.615 : 1 against the **picture** — 640 × 400, not the 896 × 555 face it sits
  in; its cells are 11.86 % wider than tall (PAR 1.010), and its border is the raster's blanking plus
  unscanned glass.
- Both monitors are 12-inch, 305 mm diagonal; the alternatives of the era (SC1435 14", SM144/SM147) are
  listed in §10 as not modelled.


```
colour columns = 52.5 µs × 16 MHz = 840      (52.5 µs = cycles 28…448; 16 MHz = the max colour pixel rate)
colour rows    = 39 upper border + 200 display + 45 lower border = 284   (the frame's last 29 lines are blanked)
```

Reproduced by the derivation and true of the tube: the last 29 lines of the 313 are vertical blanking
and are **absent** from the buffer — they are not black rows, they are not rows.

**The write rule, one sentence:** *while the line is visible, Video writes every column of it — fetched
pixels inside `DE`, **palette colour 0** outside it — and writes nothing while `BLANK` is asserted.*

- **The border is written, not cleared.** Atari's *Engineering Hardware Specification*: *"Palette color
  0 is also used to assign a border color while in a multi-plane mode. In monochrome mode the border
  color is always black."* So a mid-frame write to `$FF8240` recolours the surround line by line,
  exactly as it recolours pixels, and there is no clearing pass at frame start.
- **In mono the border is black, always, and it is painted**: the raster's 736 × 501 carries the 640 × 400
  picture at column 16 / row 66 and black everywhere else. Bit 0 of colour 0 is the inverse-video switch for
  the *fetched pixels* only, so the border does not follow the palette (Atari's "in monochrome mode the
  border color is always black").
- **A group covers 32 columns in both colour modes, and the pixel is what changes**: the low-res pixel is
  2 columns at the 16 MHz reference (16 pixels → 32 columns) and the medium one is a single column
  (32 pixels → 32 columns), so the window's 640 columns are the same 640 whatever `$FF8260` says. The
  SM124 writes 64 columns a group in its own raster, one a pixel.

- **Column = `(instant − blank release) / ticks per pixel`**, so a chunk's position is arithmetic on
  the instant it is written at — no offset table, and border tricks land where the beam says.
- **A mode change mid-frame re-geometries, it does not reallocate**: the two buffers are allocated once
  at start-up, and the mode selects which one a chunk lands in.

> **Added — 2026-12-08 (#180, the build): the mono buffer is painted, and a group is four words in every
> mode.** Five sentences the paint had to decide, each measured by a `check-video`/`check-picture` row:
>
> - **A group is four words, and the mode decides how many pixels that buys.** The IR→RR transfer is always
>   64 bits (`research/gst-shifter-implementation.md` §3.3, ijor's own sentence), so a mono line is **ten
>   groups of 64 ticks = 64 pixels** and a colour line twenty — sixteen pixels each in low res, thirty-two
>   in medium — and 400 × 10 = 200 × 20 = 4 000 deliveries a frame in either mode. The "40 groups a line" in
>   §8 and in the SM124 table of the first #180 slice counted the memory slots, not the `LOAD`s; corrected
>   there and in the chip's constants.
> - **One group writes sixty-four pixels into `_mono`** at column 64 × its index, row = line − 66, bit
>   15 − (pixel % 16) of each of the group's four words — most significant bit first, word 0 carrying
>   pixels 0–15.
> - **The mono buffer has a border, and it is painted**: 736 × 501 with the picture at column 16 / row 66
>   (see the amendment below the table — the owner asked for the colour raster's shape, and a border that is
>   *written* is also what makes a `DE`-closed line show black rather than last frame's pixels).
> - **The palette is bypassed and colour 0's bit 0 selects inverse video** — TOS writes `$FF8240` =
>   `$0FFF` in high res, so the boot's picture is the inverse of its screen RAM bit for bit; `check-picture`
>   compares all 256 000 of them.
> - **Each raster has its own committed picture and its own stamp**: 840 × 284 at 641 024 ticks in colour,
>   736 × 501 at 448 896 in high res, copied whole at the last group of the last active line.

## 6. Scroll

Three things carry the name, and they belong to two chips:

| Register | Chip | Effect on Video | Effect on System Control Unit |
|---|---|---|---|
| `$FF820F` `LINEWIDTH` | The System Control Unit | none | the line-to-line address step: extra **words** added to the normal line fetch — stride = base (160 colour, 80 mono) + 2 × value (#390; values 3..255 are ordinary word counts) |
| `$FF8265` (prefetch) | Video (the offset) / System Control Unit (the count) | offsets the shift by 0–15 px | **one extra group per line** while its last write's low nibble is non-zero: 21 deliveries/line, 4 200/frame |
| `$FF8264` (no prefetch) | Video | offsets the shift by 0–15 px (the same shared HSCROLL value; a write here does not clear the prefetch flag) | none; with the prefetch off the display starts 16 px late and ends 16 px short — the counter's unloaded words produce it |

- Video models **one** shared `HSCROLL` value (0–15, #389) and applies it when shifting out: a write
  to either `$FF8264` or `$FF8265` stores `value & 0x0F`; `$FF8264` also keeps its own byte cell
  for readback, `$FF8265` reads the effective value (Hatari's split; Steem's word-addressed lane
  stays an oracle split).
- The prefetch is **the System Control Unit's count**, not Video's work: the last `$FF8265` write's
  low nibble being non-zero ⇒ one more group per line. G5's **4 000/frame stays exact** because GEM
  does not scroll.
- The three counter effects are **modelled** (Option B), not approximated: they are pixels in the
  screen, which is exactly what makes the screen worth committing.

## 7. What crosses out, and what never does

**Out:** nothing of Video's own on the hot path — the chip appends no record per pixel, per chunk or per
group. Only its register writes enter the log (palette, mode, scroll: ~10 a frame idle, ≤ 939 in a
raster demo) and its **line-start counter anchor** (§8).

**Never (invisible by construction):** the shift registers' contents, the pixels of a chunk, the
pixel counter's inner steps, the palette lookup, `LATCH`, the mono inverter.

**Host-facing, and not wires:** the screen and its three callbacks (§9).

## 8. Records, anchors, deadlines

**Anchors** (internal register log, one driver, stamped with Video's clock — ADR 0008 §6):

| Log | Anchor at |
|---|---|
| palette | every write (16 words, value + index) |
| plane mode, timing mode, pixel offset, MW state | every write |
| pixel counter | **each visible line start (284/frame)** — the value the next line begins with, which is what carries `pix_cntr` across lines |

Every other instant of the counter is arithmetic. The palette and the mode are logged on every write
because a write is precisely what changes them (ADR 0008 §6's "a register that changes only on a
software write is logged on every write").

> **Correction — 2026-12-02 (#130).** The counter's anchor fires at each line the window actually delivers — 200 a
> frame, not the 284 visible lines this table said: the 39 upper and 45 lower border rows carry no delivery to
> anchor at, and an anchor added for them would be a record nothing reads, which moves the boot pair for no claim.
> The payload stays the display row the line starts.

**`nextDeadline`: absent**, deliberately. ADR 0008 §5 already excludes Video (driven by deliveries,
selects and levels; its output is phase). Nothing new here.

**Rate test (G5):** 4 000 group deliveries/frame — 4 200 on a line whose `$FF8265` is non-zero (GEM does not
scroll, so the unscrolled rate stays exact) — 4 000 chunk writes in low res (8 000 medium, 16 000 mono), 200
counter anchors, ≤ 939 register writes in the worst raster demo.

> **Corrected — 2026-12-08 (#180).** The deliveries are 4 000 in *either* raster: a mono line carries ten
> groups of four words, not forty (see §5's added block), and 400 × 10 is 200 × 20. The parenthetical
> "8 000 medium, 16 000 mono" counted *words*: the model's `ChunkWrites`/`GroupWrites` are one per delivery,
> so a mono frame is 4 000 of each, while G5's census — which samples the machine frame, 1.428 mono rasters —
> reads 5 715 groups and 1 143 `DE` records a frame on the mono boot. That 1.428 is #184's number, not a
> rate defect.

> **Closed — 2026-12-08 (#184).** The sentence above said the block still turned over on `Ticks.Frame` and
> that the 1.428 rasters were "#184's number". They no longer are: `Sound` commits its block on
> `SystemControlUnit.RasterNow.LineTicks × Lines` and takes the origin from `FrameStart`, so a mono block is
> **3 507** entries on the 448 896-tick frame and a colour one 5 008 on 641 024 (`design/sound-path.md` §2.3's
> dated note, `check-view`'s SM124 row). The 1.428 stays a fact about G5's *census* — it samples the machine
> frame, and 1.428 mono rasters fit in one — which is the harness's denominator, not the block's.

## 9. The output-stage seam

- **The screen is Video's state, written by Video, at the instants Video runs.** The host does not
  derive pixels from logs; it reads the screen. What it does with it — scaling, window, blit path,
  refresh cadence — is #12's.

> **Added — 2026-12-06 (#161, the build).** There are two screens, and the distinction is load-bearing.
> `ColourScreen` is the raster **in flight**: the beam writes it row by row from line 39's first group to
> line 238's last, so a reader between those instants sees one picture's bottom under the next one's top.
> `Frame` is the **completed** picture, copied whole at that last group (477 120 bytes a frame) and stamped
> with its raster frame's first tick — the counterpart of Sound's published block, and what the Emulator's
> frame snapshot carries (ADR 0018 §1, `design/sound-path.md` §2.3). The "frame complete" callback below is
> fired at the same instant, so a host that listens to it and reads `Frame` gets a whole picture; a host
> that reads `ColourScreen` at its own frame boundary gets a mixture on 399 of every 626 frames — and the
> reason is the definition of a frame itself:
> A frame is the GSTMCU's vertical-sync period in the silicon — 313 lines, 641 024 ticks, 20.032 ms, 49.92 Hz
> (`research/gstmcu-silicon-implementation.md` §5.3) — and since #173 (the owner's 2026-12-06 ruling) it is
> the machine's frame too: `Ticks.Frame` is 641 024, the picture's stamp and the block's are equal for ever,
> and a host's boundary is the raster's own frame end. ADR 0001's 640 000-tick / 312.5-line idealisation is
> withdrawn.
>
> **And it is the colour raster's picture only.** `Frame` is 840 × 284, the low/medium-res raster. High res
> drives the SM124's **736 × 501** raster — the 640 × 400 picture inside its black border — on its own
> document clock (~71 Hz, palette bypassed),
> and the model paints none of it (§10.4): the frame snapshot carries the raster with its own geometry and no
> picture, so a mono machine is never handed the colour buffer at another size.
>
> **Corrected — 2026-12-08 (#180).** The last clause is no longer true: the model *does* paint the SM124's
> raster, 736 × 501 with the 640 × 400 picture at column 16 / row 66, and `Frame` follows the raster the
> Shifter is driving (640 × 400 was the picture; 736 × 501 is the buffer, §5's amendment). The sentence that
> still holds is the one that matters: a mono machine is never handed the colour buffer at another size —
> each raster has its own buffer and its own stamp.

- **Three host callbacks, fired from Video's own run:** *group written* (4 000/frame), *line complete*
  (200/400), *frame complete* (50/s). They are **not wires**: no record, no subscription row, no
  ordering, and a host that ignores all of them changes nothing in the machine.
- **Video's business stops at the digital pixel**: 0RGB in a 16-bit word (1 bit replicated in mono, with
  the inverse-video bit applied). The analog tail and the synchronisation to the host's display are the
  host's.
- **Determinism still holds, as an argument and now also as a check.** The screen is written only from
  record-driven state at instants the machine already decided, so two identical digest streams still
  paint identical screens. The check is a debug-only falsifier (§10.3): re-derive one line per frame
  from the logs and compare it with what the screen holds.

## 10. Open points

1. **The 52.5 µs visible window is `derived`** from the timing tables (blank asserted at cycle 448,
   released at 28 — hardware overview §6.3, Hatari's model), not read off a scope. If it is off, the
   840→832/848 and the picture's centring move; M1 is the check.
2. **The border colour at the extreme edges is `derived` too**: colour 0 is documented, but *where*
   colour 0 takes over from the fetched pixels (the exact `DE` edge within a chunk) is settled by the
   pixel counter, and a demo that hard-scrolls is the only thing that would prove the last pixel.
3. **The screen-versus-derivation falsifier is not in the gate yet.** `design/validation.md` gains no row
   from this ticket; the debug re-derivation is written with #10 and reported, never gated (frames are
   still never compared).
4. ~~**Mono timing under the fixed 50 Hz time base.**~~ **Closed — 2026-12-08 (#180).** The SM124's raster is
   its own and the model drives it: **501 lines of 896 ticks (28 µs, 71.2 Hz), 400 active from line 66, ten
   groups of four words, `DE` at clock 4, 448 896 ticks a frame** (`SystemControlUnit.Mono*`), selected by
   `$FF8260 & 3 == 2` and read at every scheduling decision. The vertical split is Atari's own — the SM124
   service manual **MT-9 (483-303A) p.9**'s timing chart, corroborated by **MT-21 (483-351A) p.10**: 66 above,
   400 active, 34 below, plus the one-line sync interval = 501 — and the candidates the two reference
   emulators hold are recorded beside it: **Hatari 34/400/67** (it reverses the two blanking intervals, and
   looks like a transcription error) and **Steem 61/400/40** (right orientation, five or six lines out). The
   chart's intervals are 66 × 28 µs = 1.848 ms against 1.855, 34 × 28 = 0.952 against 0.956, 400 × 28 = 11.200
   against 11.245 — the small excess is the chart's rounding at the 35.7 kHz line rate. **The origin is stated
   because it is the caveat**: line 0 here is the VSYNC line, which is what the chart's first interval counts
   from, and the colour path already makes the same choice (39 of 313, where Hatari's colour equivalent is 63).
   `VsyncLines = 19` is **declared, not read**: the chart prints the sync's *position* (a one-line interval),
   no source in this repository gives its width in high res, and the colour raster's 19 is carried over as a
   model choice. **The falsifier is the manual's own kind**: a scope capture of a real ST in high res — VSYNC
   edge, first and last active line, next VSYNC, with the HBL numbering aligned to it.
   Two consequences this ticket did **not** take, both #184's: the sound block still turns over on
   `Ticks.Frame` (5 008 entries), so on a mono boot the block and the picture drift (1.428 rasters a machine
   frame), and G5/G6's catalogues are colour-frame rates — the mono boot reads 5 715 groups, 1 143 `DE`
   records and 214 `_frclock` ticks per 150 frames, all of them 1.428 × the colour figure. The mono boot has
   its own pair (`1c6a5bce…` / `2bd41d9b…`, desktop 776, 6 080 058 instructions at 1 400 frames) and it can
   never share the colour one.

   > **Closed — 2026-12-08 (#184).** The first of the two consequences is taken: the block turns over on the
   > **raster's** frame (`RasterNow.LineTicks × Lines`, origin `FrameStart`), so the drift is gone and the
   > snapshot's `NamesSameFrame` is true on both tubes. The mono pair quoted above was #183's; #184 re-cut
   > nothing in it except the digest — `3497 941d…` / `914d81a2…`, desktop 776, 6 080 058 instructions, so the
   > record stream is byte-identical and only the fold moved (`design/sound-path.md` §8.3's dated note).
5. **`$FF8920`/`$FF8921` (SAMPMOD)** is decoded inside the Shifter in the reconstruction and listed as
   the System Control Unit's in `design/subsystems-spec.md` §1. It is Sound's business (#26), recorded here so the
   Microwire ruling does not look like it left a hole.
6. **`$FF8260`'s second subscriber is a source conflict, not a doubt**: the reconstruction decodes
   `A[15:1]`, so it cannot tell `$FF8260` from `$FF8261`; the hardware overview, Hatari and Atari's own
   "two registers" wording all say they differ. Two registers are modelled; the reconstruction's shared
   decode is the divergence, and a scope on `U401.18` (`CS`) would settle it.
7. **The physical constants are the 1985 pair** — SM124 and SC1224, both 12"/305 mm. Later European
   bundles shipped the **SC1435 (14")** and **SM144/SM147**, whose display areas are not in the
   specification sheet we hold; adding one is a constant plus its source, not a design change, and the
   host picks by machine variant (this machine is fixed, so the pair above is the default).
8. **How much of the display area the border occupies is `derived`**, not measured: the 216 × 160 mm is
   the monitor's usable area, and the mapping assumed here is "the whole visible raster fills it". A
   photograph of a real SC1224 with a calibration grid, or M1 against a screenshot, would prove the
   picture's fraction of the area. If it is wrong, only the mm-per-pixel rows of §5.1 move — the aspect
   of the *buffer* (1.35 : 1) does not.

## Interlace — not modelled (ruling, 2026-11-21)

The GSTMCU carries a real `INTERLACE` net, and it is not a display mode: `$FF820A` bit 0 selects internal or
external (genlock) sync, and the net is the field-parity/strobe that path needs. No ST or STE interlaces —
the machine cannot, which is why every emulator ignores the bit and why the reconstruction ties it off.
`research/gstmcu-silicon-implementation.md` §5.6 has the evidence; this document records the consequence: our
core does not model interlace, `$FF820A` bit 0 is stored and ignored, and no test depends on it.

## Overscan — deferred, not in v1 (ticket #301, 2026-12-13)

The window this document fixes — `DE` at 3 windows and one slot, twenty groups, 200 active lines from 39 —
is a **constant of the raster**, and `$FF820A`'s sync selector is stored and ignored. That is why no border
trick has any effect here: the only two instants that can open or close `DE` are computed from `Raster`'s
numbers (`SystemControlUnit.cs:667–688`), and nothing software writes can move them.

Overscan — fullscreen, border removal, sync scrolling — is the one large *visible* behaviour the model does
not carry, and it is **a deferral with a ticket, not an exclusion**: [#301](https://github.com/laurentprudhon/the-st/issues/301)
records the mechanism, what Hatari and Steem SSE each model and how, a tentative design (the raster becomes
the line; the window becomes a per-line plan patched mid-line by a register write; the colour buffer widens
to the 16 MHz line's 1 024 columns), and the question that must be ruled before it is built — the
provenance of the GLUE state-machine comparison table, which neither vendored emulator documents.

Two boundaries this document keeps while the deferral stands:

1. **The cost half is not part of the ticket.** ADR 0011 §2.3's *"a wider window costs refresh and sound
   their slots, not the CPU"* stays a recorded fidelity gap: no emulator models CPU contention, and the
   deferral may not invent the rule the ticket's picture half does not need.
2. **Two tiers of gap, not one.** For a **border-only** trick the program runs and only looks boxed: the
   model paints the true 320 × 200 window and the extra picture the program fetched falls outside the
   buffer. But **sync-scrolled** screens scroll by *mixing line lengths*, so the picture's position is a
   function of how many bytes each line fetched — with one constant line length it cannot move at all, and
   the scroll is the game (Enchanted Land, Leavin' Teramis; #301 carries the titles and their evidence).
   Cropped is wrong look; immobile is wrong behaviour, and only the first is cheap to defer.

## Corrections from the U401 study — 2026-11-21

`research/gst-shifter-implementation.md` studied the video chip itself (no decap, no Atari drawing; the
service manual's 84-pin symbol, ijor's reverse engineering of the earlier ST Shifter, Atari's register
wording and the board article). Three of its findings land on this document.

1. **The group is four words, not sixteen pixels.** The old `§3`'s `chunk = 16 pixels` was the *low-res* case of a
   two-microsecond grid: the chip transfers four words into a 64-bit shift path on every fourth `LOAD`, so
   a group is 16 pixels in low res, **32 in medium and 64 in mono**, and a line carries 20, 20 and **10**
   groups respectively. The frame total of 4,000 deliveries (16,000 chunk writes) is unaffected — 200 colour
   lines × 20 and 400 mono lines × 10 are the same number. `§2`'s per-line sentence is corrected above.
2. **The palette's four bits are weighted 1-8-4-2.** `§4` describes the field as `R at 11–8` and calls the
   RTL's rotation "that serial order", which is right but understated: Atari's own register table gives the
   order as *"0 3 2 1 encoding the values 1 8 4 2"*, so register bit 11 carries weight 1 and bit 10 weight 8.
   Two consequences the model must keep: an ST program's `$0777` is **14/15** red here, not full; full red is
   `$0F00`; and a one-step fade is `$888, $111, $999, $222…`, not `$111, $222, $333…`.
3. **A palette write lands inside its own cycle.** `§4`'s "the instant on the register record is the
   ordering" stands, and now has its mechanism: the palette registers are **asynchronous transparent latches**
   gated by `CS`, not edge-clocked flip-flops, which is what makes a mid-line palette change (Spectrum 512)
   land on the pixel the write covers rather than at a group boundary.

Two claims stay as they were, now with a source: the `$FF8260` duplication (`§10.6`) is confirmed from the
Shifter's side — the board article states two registers at that address, one in each chip — and the sound
DMA's split (counters in the System Control Unit, FIFO and byte split in the Shifter) is confirmed by the
same article. The sound FIFO's **depth** stays `unknown`/T3: four words is Steem's figure and no source
states it.

## Raster timing revision — 2026-12-16 (#392, design)

> **Superseded — 2026-12-16 (the owner's ruling).** The whole accuracy ladder is built at once: the
> specification is **`design/beam-raster.md`** (tickets #403 → #404–#408). The slice plan of §R5 and the
> opening questions of §R6 are **withdrawn** — Q1 and Q3 are moot once the field's line count is
> emergent and there is no next-line slice; Q2 follows the oracles; Q4 keeps per-address readback
> cells; Q5 defers nothing (the stopped Shifter and mismatched planes are in). The two-latch split,
> the `/RESET` rule (the GSTMCU's timing and sync latches clear, the Shifter survives) and the
> 50/60/71 tables in this section still hold as background; the model that carries them is the beam
> raster, not the immutable line plan described below.

> **Design only:** no product code, no `Raster`/`RasterNow` edit, no TSV `ours` edit. Evidence, conflicts and
> the owner's five open questions are in `research/raster-midframe-design.md`. The five rows it answers are
> `tools/validation-harness/video-oracle-scenarios.tsv:7,8,11,12,14` on the suite branch `video-oracle-suite`
> (commit `6871c31`, cherry-picked clean on `origin/main` for the measurement); `scn.reset.regs` (`:10`) is
> `ours-right` and stays so. Tickets are cut only after the rulings in §R6.
>
> **Amended — 2026-12-16, #387–#391 landed:** the suite now reads 8 divergences (the 30 `oracles-right`
> rows are fixed); `$FF820A`'s readback forces bits 2–7 high (`$FC | stored`, #388), so `scn.reset.regs`'s
> `ours` is `820A=FC 8260=02 8265=01` (still `ours-right`), and D2/D3 are retired (registry: D6/D8). The
> `820A=00` values below name the **stored** SYNCSEL cell; its readback is `$FC` when clear.

### R1. The shape — a closed table, two latches, one immutable plan per line

A frame is a field whose vertical layout and per-line list are planned; **each line's plan is captured at its
start and held to its end**. The implementation shape:

```csharp
// The three raster configurations: one closed table, no geometry constant lives anywhere else.
// Slot: (lineTicks, lines, firstActive, active, deAssert, groups, groupTicks, lineBytes)
public readonly record struct RasterConfig(
    int LineTicks, int Lines, int FirstActive, int Active,
    int DeAssert, int Groups, int GroupTicks, int LineBytes)
{
    public int DisplayTicks => Groups * GroupTicks;
    public int FirstBlank   => FirstActive + Active;   // VBL starts here; VSYNC on line 0 (19 lines, declared)
    public int FrameTicks   => LineTicks * Lines;
    public static readonly RasterConfig Colour50 = new(2048, 313, 39, 200, 56, 20, 64, 160);
    public static readonly RasterConfig Colour60 = new(2032, 263, 10, 200, 40, 20, 64, 160);  // FirstActive: R6 Q2
    public static readonly RasterConfig HiRes71  = new(896,  501, 66, 400, 16, 10, 64,  80);
}

// TimingConfig: the GSTMCU's timing latch (mde1/mde0) and the sync bit (SYNCSEL, $FF820A bit 1) — never a plane latch.
public RasterConfig TimingConfig => (_timingMode & 0x02) != 0 ? RasterConfig.HiRes71
                                 : (_sync50 ? RasterConfig.Colour50 : RasterConfig.Colour60);

// One line: captured in BeginLine, read-only until EndLine.
public readonly record struct LinePlan(int Line, long Start, RasterConfig Geometry, byte TimingMode, byte PlaneMode);
```

| field | `Colour50` (PAL) | `Colour60` (NTSC) | `HiRes71` |
|---|---|---|---|
| line ticks (32 MHz) | 2048 | 2032 | 896 |
| CPU clocks / line | 512 | 508 | 224 |
| lines per field | 313 | 263 | 501 |
| first active line | 39 | 10\* | 66 |
| active lines | 200 | 200 | 400 |
| `DE` assert (ticks into line) | 56 | 40 | 16 |
| `DE` span (ticks) | 1 280 (20 × 64) | 1 280 (20 × 64) | 640 (10 × 64) |
| line bytes | 160 | 160 | 80 |
| frame ticks | 641 024 | 534 416 | 448 896 |
| frame (32 MHz ideal) | 49.92 Hz | 59.88 Hz | 71.29 Hz |

\* a model choice: both oracles shift the top 29 lines up (Steem `GLU_NTSC_TOPSCANLINES` 34 vs `GLU_PAL_TOPSCANLINES`
63; Hatari `VIDEO_START_HBL_60HZ` 34 vs 63); the drawings' compare constants are G11 `read` — R6 Q2.

**Who selects what:**
- *Timing geometry* ← `_timingMode` (bit 1 set = high res, so value 3 selects `HiRes71`) and `_sync50`
  (`$FF820A` bit 1). A plane latch never selects geometry.
- *Pixel law* ← `_planeMode` (the Shifter's latch; written by `$FF8260` **and** `$FF8261`).
- `SystemControlUnit.RasterNow` returns the current plan's `Geometry`; `Video.Mode` reads `_planeMode`;
  `Video.Raster` (which buffer a chunk lands in, which picture is committed) reads the plan's geometry family.
  So `$FF8261 = 2` under a colour timing gives `Mode = Mono`, raster still `Colour` (`scn.mode8261.shifter`),
  while `$FF8260 = 3` gives timing high res — 501 lines, `raster=Mono` (`scn.mode3.raster`).
- The paint asks `SystemControlUnit.LineNow`/`FrameStart`; the three absolute-grid sites (`Video.cs:477`, `:497`,
  `:736`) go, and `SystemControlUnit.LineAt` survives only as the instrument for a raster that never changed.

**Vertical layout per field, horizontal geometry per line.** A field's `FirstActive`, `Active`, `FirstBlank`,
`Lines` and the 19-line VSYNC are fixed by the config captured at its line 0 (`_field`). A mid-field write changes
the *next line's* `LineTicks`, `DeAssert`, `Groups` and latches; never the field's line count nor a VBL/VSYNC
already scheduled. The field wraps when `_line >= _field.Lines`, and `FrameStart`/the picture stamps move to the
new field's line 0. `Ticks.Line` and `Ticks.Frame` stay the ADR 0001 PAL reference for instruments; no raster
arithmetic reads them.

**Coexistence with #301 (overscan):** the line plan *is* #301's vehicle. #301 makes the display window (`DeAssert`,
`DisplayTicks`, `Groups`) a per-line field patched at a write's instant and widens the colour buffer; this design
fixes that field per config and freezes it for the line. There is one raster description — `LinePlan` — not two.

### R2. Write timing — one rule, both latches

**Rule: a store is visible at once as a value (readback), and takes effect in the plan of the *next* line whose plan
has not been captured; the plan of a line already begun never changes.**

- *before `DE` / during active display / in HBL* — the line in flight keeps its plan (its `DE`, its group instants,
  its 20 or 10 deliveries); the next line captures the new timing and/or plane value. The same rule for the
  timing latch and the plane latch.
- *at a line boundary* — the last store before `BeginLine` wins; a store at the boundary instant itself is ordered
  by the engine's existing batch order (bus records at a chip's wake are drained before that wake's own events).
- *at a frame boundary* — a store on a field's last line changes the next field's line 0, whose capture also fixes
  that field's vertical layout (`Lines`, `FirstBlank`, VSYNC).
- *within-line effects* — Hatari re-plans the current line when the write lands before `DE` (`Video_Update_Glue_State`,
  `ShifterLines[HblCounterVideo]`) and rounds the Shifter's latch to the next 4 CPU clocks (`video.c:1930-1975`,
  `M68000_SyncCpuBus_OnWriteAccess`); Steem applies shift-mode changes at their cycle (`ShiftModeChangeAtCycle`)
  and gives the GLU 2 cycles and the Shifter 4 (`glue.cpp:237-238`). Those same-line effects, the 4/8/16-pixel
  rounding, the 8-pixel stopped-Shifter shift and the two-pixel output latency are **declared deferrals** in slice 1
  (R6 Q3).
- *no backdating, as an invariant*: `NextEvent`, `HandleEvent`, `GroupInstant`, `EndLine` and the paint read
  `_plan`/`_field` and nothing live. The present failure — `NextEvent` re-reading `RasterNow` after a `$FF8260` write
  gives `lineStart + 896` behind clock 1032 — cannot occur: line 100 keeps `LineTicks = 2048` until `EndLine`.

### R3. Two latches and `/RESET`

| state | owner | written by | cleared by `/RESET` |
|---|---|---|---|
| `_timingMode` (`mde1/mde0`) | System Control Unit | `$FF8260`, at the SCU's own bus decode (the `$FF8606` precedent) | **yes → 0** |
| `_sync50` (`$FF820A` bit 1) | System Control Unit | `$FF820A` store | the cell clears — R6 Q1 |
| `_planeMode` (`shmode`) | Video | `$FF8260` and `$FF8261` (`& 3`) | **no** — the Shifter has no reset pin |

- `$FF8260` writes both latches; `$FF8261` writes the plane latch only. A word write at `$FF8260` decomposes into
  the even and odd bytes in order, so its last byte wins the plane latch (`SystemControlUnit.cs:1522-1553`).
- **Readback stays #350 decision 4's cells**: `$FF8260`/`$FF8261` answer their own stored byte masked `& 0x03`
  (word read `$0302`), while `Mode` and the paint read the single plane latch — R6 Q4.
- `/RESET` (the asserting edge, `ApplyReset`, `SystemControlUnit.cs:460`) clears the `$FF820A` cell as today **and**
  `_timingMode` → 0. Video is untouched, so `scn.reset.regs` stays `820A=FC 8260=02 8265=01` (`ours-right`;
  stored SYNCSEL cell `00` reads back `$FC` after #388).
- **After `/RESET`, which raster?** Register-true: `$FF820A` cleared to `00` (bit 1 = 0 = 60 Hz) selects
  `Colour60` → **263 lines × 2032 ticks**, colour timing, plane latch still `2`. The suite row `scn.reset.timing`
  records both oracles at 313, but Steem's reset sets `FREQ_IDX_60` (`reset.cpp:281-296`) and Hatari's
  `Video_Reset_Glue` pokes `IoMem` without running its state machine (`video.c:907-922`) — R6 Q1. Recommend 263;
  a PAL default would leave the stored `820A` cell at `00` (readback `$FC`, bit 1 clear) while the raster runs 50 Hz.
- **Value 3**: timing decodes bit 1 → `HiRes71` (in slice B; `scn.mode3.raster`). The Shifter's stopped state
  (clock mux off; Troed's 4-pixel hardscroll) stays **declared deferred** (R6 Q5): plane latch stores 3, `Mode`
  answers Low as today.
- A plane `2` under a colour timing (`$FF8261 = 2`): `Mode = Mono`, `Raster = Colour`; what a mono pixel law paints
  into the colour line's 20 groups is **deferred rendering** — the row asserts only `shifter=high`.
- Monitor-config readback forcing (Hatari's `bUseHighRes` → 2) is a host fact, not a latch: unmodelled.

### R4. 50/60 Hz — the constants that become per-configuration

- `_sync50` (from `$FF820A` bit 1; bit 0 stored and ignored by the Interlace ruling) selects `Colour50` vs `Colour60`
  whenever the timing latch's bit 1 is clear. On a store, the next line adopts the new config's line length and
  `DE`; the field's line count, `FirstBlank`, VSYNC and layout stay those captured at line 0; the field after is
  the new config.
- Per configuration: every `Raster` field (`SystemControlUnit.cs:27-49, 143-174`), `FirstBlank`, VSYNC width
  (19, declared on every raster), `FrameTicks`; in code also `Video.FrameTicks`/`MonoFrameTicks` (`Video.cs:82-94`),
  `Ticks.Frame`/`LinesPerFrameRounded` (`Clocks.cs:36-50`) wherever the consumer meant "the raster's frame".
- Consumers: SCU scheduler and refresh cadence; Video's buffer family/group law/stamps (the colour stamp comes
  from `FrameStart`, as the mono one already does, `Video.cs:911`); Sound's block (`Sound.cs:1100` already reads
  `RasterNow.LineTicks × Lines`); harness rows `check-video`, `check-counters`, `check-palette`, `check-picture`,
  `check-geometry` (host scaling reads pixel geometry, not field length); G5/G6's catalogue (4 000 groups per
  *field* stays exact; its per-second rate is not); trace goldens and boot folds only if a scripted leg or the
  boot moves — an owner bless if the pair moves.

### R5. Slices, each with its witness

| slice | lands | witness | folds |
|---|---|---|---|
| **A — the two latches and the reset split** | SCU `_timingMode` from `$FF8260` at its bus decode; Video `_planeMode` from `$FF8260`/`$FF8261`; `Mode` reads the plane latch; `ApplyReset` clears the timing latch; the `reset_mode_timing` scenario stores `$FF8260` through the bus (its direct `RegisterShifter` call reaches one latch only) | `scn.mode8261.shifter` → agree; `scn.reset.timing` → colour lines (313 or 263, R6 Q1); `scn.reset.regs` unchanged | none expected |
| **B — the configuration table and the sync bit** | `RasterConfig` (three rows), `_sync50`, timing value 3 → `HiRes71`, `LinePlan` captured at `BeginLine`, `_field` at line 0, `RasterNow` = plan geometry | `scn.mode3.raster` → agree (`lines=501 raster=Mono`); `scn.sync.60hz` → agree (`00=263 02=313`); `check-video`/`check-counters` re-based; G5/G6/G8 on the PAL boot unchanged | if R6 Q1 = 263 moves the boot: bless first |
| **C — the plan is immutable; the paint asks the plan** | scheduler and paint read `_plan`/`_field` only; `Video.cs:477,497,736` → `LineNow`/`FrameStart` | `scn.mode_switch_midline` → agree (`switch=ok`); the refusal rows below | none expected |

**The refusal test (slice C).** On a colour line, at tick `100·2048 + 1000`, store `$FF8260 = 2`: no assertion fires
in Debug; line 100 still delivers its 20 groups and releases `DE` at `+56+1280`; line 101's plan is `HiRes71`
(896 ticks, 10 groups, `DE` at 16); `NextEvent` for the line is the same value before and after the store. The same
shape at a field's last line for `$FF820A`, and inside a mono line for `$FF8261` (timing untouched).

### R6. The owner's open questions (rulings before any slice ticket)

1. **After `/RESET`: 263 or 313 lines?** Register-true → 263 (cleared `820A=00` selects 60 Hz; Steem's reset sets
   NTSC; Hatari's reset bypasses its state machine). The suite records 313 for both. Recommend **263** and
   correcting that oracle column; alternative: a PAL default in the timing selector (keeps the row, makes
   `820A=00` and the raster disagree). Gates slice B's fold measurement.
2. **The 60 Hz vertical split**: the oracles' common 29-line upward shift (`FirstActive` 10, `FirstBlank` 210,
   bottom 53) or the model's own 39/45 held (`FirstActive` 39, `FirstBlank` 239, bottom 24)? Recommend the shift;
   the drawings' compares are G11 `read`.
3. **Is the next-line write rule acceptable for slice 1**, with all same-line effects deferred?
4. **`$FF8260`/`$FF8261` readback when they disagree**: keep #350's per-address cells (recommended; no row moves)
   or answer the single Shifter plane latch at both addresses (the archive's sentence)?
5. **Value 3**: confirm the timing side (bit 1 → `HiRes71`) lands in slice B and the stopped-Shifter plane state
   and mismatched-plane rendering stay deferred.

### R7. What does not move

- `scn.reset.regs` stays `ours-right` (`820A=FC 8260=02 8265=01` after #388; stored SYNCSEL `00`).
- The 30 fixed rows (#387–#391) and the oracle-split rows are unchanged; the five rows move only with their slice.
- #387/#388 retired D2/D3 (`$FF820A` reads `$FC | stored`; `$FF8262/63` are void-zero, `io-widths-divergences.tsv`
  now records D6/D8); `design/system-control-unit.md` §18/§19 were amended by those tickets.
- No bless, no `EXPECT_DIGEST`/`EXPECT_STREAM` edit, no TSV `ours` edit in this session.

### R8. Deferred, with the owner

| deferral | owner |
|---|---|
| within-line timed writes (store before `DE` / during display affecting the same line, per-cycle plane changes, the 4-clock rounding, the 4/8-pixel shifts, the two-pixel pipeline) | a follow-up ticket, cut after R6 Q3 |
| overscan / border opening / the window as a counter function | #301 (this design's `LinePlan` is its vehicle) |
| interlacing and `$FF820A` bit 0 | the Interlace ruling (stored and ignored) |
| value-3 stopped Shifter; mismatched-plane rendering | R6 Q5 / a follow-up ticket |
| monitor-config readback forcing; HBL palette-resolution masks | not modelled (host fact; palette per pixel is #185) |
