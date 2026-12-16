# The Atari STE demo scene's programming techniques — what an emulator has to carry

*Research note, 2026-12-16 (ticket #392's design session; web survey commissioned by the owner after the raster design landed).*
*Question: which hardware-visible programming techniques the Atari STE demo scene built on — starting with overscan — and what an emulator must model to run them.*
*Scope: the 1040STE (a colour monitor, 50 Hz default, 4 MB typical), its stock chips: the GSTMCU, the GST Shifter, the blitter, the DMA sound path and the MFP. Non-display peripherals (IKBD, joysticks, paddles) are out of scope.*
*Method: web sources from the scene and the reference emulators — the 1991 ST Connexion tutorials, Delta Force's fullscreen article, SYNC/Troed's scanline wiki, Aldabase's fullscreen history, the modern toolkits (Lockstep, atarist-overscan), Hatari's compatibility list and release notes — read against the repository's studies and the two vendored emulators.*
*Labels: `documented` (a scene article or emulator code says so), `derived`, `inferred`; the emulator notes are T3 by the campaign's rule.*

## 1. Executive summary — the eight families

| family | what the scene does | what the emulator must model | § |
|---|---|---|---|
| **1. The cycle-exact raster** | every trick below is a register write at a chosen cycle of a line | the GLUE horizontal/vertical state machines at cycle resolution: 512/508/224-clock lines, 313/263/501-line fields, `DE`/`BLANK`/sync edges, per-line plan, and the CPU's round-to-4 bus slot | 2 |
| **2. Border opening (overscan)** | 50/60 Hz and high/low switches inside the line open the bottom, top, right and left borders | timed writes **inside** a line that change the current line's state — not only the next line's plan — on the GLUE timing latch and the Shifter plane latch | 3 |
| **3. Sync scrolling** | lines of different lengths make the screen start at a fractional address | a per-line display width and the video address as the sum of the lines' fetched bytes, not one constant stride | 4 |
| **4. The STE's own scroller** | `$FF8264/$FF8265` HSCROLL, `$FF820F` LINEWID, writable counter/base-low, prefetch | LINEWID as an additive word stride, the 4-bit shared scroll latch, the prefetch's extra fetch and 16-pixel early start, the base-low byte, writable `$FF8205/07/09` | 5 |
| **5. The Shifter pipeline** | shifts of 4/8/12/16 pixels, stabilisers, mode-3 stopped shifts, reload misses | the IR/RR shift registers, the 4-`LOAD` + 16-clock reload, IR carry across lines, the 2-pixel latency, the stopped clock for value 3 | 5 |
| **6. Colour** | palette writes inside a line (Spectrum 512), per-HBL palette splits, 4096-colour STE palette | palette sampled per emitted pixel (already built, #185) and the STE's 12-bit weight order | 6 |
| **7. Blitter and bus** | HOG blits inside the raster, per-line sliced blits, bus contention | cycle-exact blitter bus occupancy, the halted-CPU stall, NFSR/XCOUNT corner cases, non-HOG restart | 7 |
| **8. DMA sound and timers** | double-buffered DMA frames, Timer A event counting, end-of-frame interrupts, Microwire | the DMA sound path (built), sample-rate switching, Timer A event mode, the `GPIP`/`SINT` end-of-frame line, Microwire/LMC1992 | 8 |

`derived` The single sentence that organises the list: on the ST/STE a "video mode" is not a mode but a continuous state machine, and the scene's whole art is to change its inputs at a chosen cycle, so an emulator that only reads a mode latch once per line can render normal TOS screens but cannot run the demos this note is about [17][123][128].

## 2. The foundation: a cycle-exact raster

`documented` A 50 Hz scanline is 512 CPU cycles (64 µs), a 60 Hz one 508 cycles, and a high-res one 224 cycles; a field is 313, 263 or 501 lines respectively [17][124][14].
`documented` The 68000 and the MMU share the memory bus on a four-cycle beat: the CPU makes one access and the video/sound fetch takes the other, and an external access that does not begin on the beat is delayed until it does [123][131].
`documented` That is why a border write costs 8 or 16 cycles and lands on cycle 0 or 376 exactly, and why missing by four cycles shuts the border [131][130].
`documented` The GLUE is two state machines that test equality against fixed cycle numbers: `H` (the horizontal window), `DE = H AND V` (the display window), `BLANK` and the sync pulses, and the vertical counter steps once per line [123][17].
`documented` The ST's horizontal machine is the table of cycle tests (`4 IF(71) H=TRUE`, `52 IF(60)`, `56 IF(50)`, `164 IF(71) H=FALSE`, `372`/`376`, `450`/`448 BLANK`, `LINE-50`/`LINE-10` HSYNC); the STE's differs because `PRELOAD` was added for hardware scroll, and it checks for high res earlier, which broke some early ST border routines on the STE [17].
`documented` The vertical machine tests at line 34 for 60 Hz and at line 47 or 63 for 50 Hz (two GLUE generations), ends the window at 234/247 or 263, and starts vertical blank at 258/308 [17][123].
`documented` `$FF820A` bit 1 selects 50 Hz (`1`) or 60 Hz (`0`), bit 0 selects internal or external sync (the genlock path); `$FF8260` exists twice, in the GLUE and in the Shifter, and `$FF8261` reaches the Shifter only [14][18][123].
`documented` In the high-res timing the line clock is the 71 Hz one (224 cycles, 501 lines), selected by the GLUE's copy of the mode register [123][124].
`documented` The video counter `$FF8209` is readable and gives the beam's position within the line: a wait loop reading it, `NOT.B` and a shifting instruction whose cost is `8+2n` cycles locks the following code to the same cycle every frame — the basis of every stable fullscreen [130][138].
`documented` The alternative beam lock is the processor's `STOP` instruction with interrupts masked (a "full-sync" frame of exactly 160 256 cycles), and that is what the modern `Lockstep` toolkit's four-border frame uses, with `STOP` also hiding the VBL entry jitter [131].
`documented` Timer B is the MFP counter clocked by `DE`'s falling edge (so it counts only display lines), the HBL interrupt fires once per line from HSYNC (but TOS's own handler masks it, so demos install their own vector), and the VBL is the vertical-sync edge [123][130].
`documented` Interrupt latency matters: the MFP's path from a `DE` edge takes roughly 28 CPU cycles, and entering an HBL handler takes at least about 44 cycles, which is why palette changes in HBL handlers appear inside the left border [17][123].
`documented` "Wakestates" — four power-on phases of the GLUE against the MMU, shifting every cycle number by 0–3 cycles — exist on the STF only; the STE combines GLUE and MMU in the GSTMCU, so it has no wakestates [17][131].
`documented` Sync tricks can only be written to two-cycle precision (with `EXG`+`MOVE`-class instructions), so a two-cycle-granular raster is enough for the known effects [17].

**What the emulator needs (§2):** a GLUE state machine with the observed cycle thresholds, a line length chosen at the point the machine chooses it, `H`/`V`/`DE`/`BLANK`/sync as functions of the current mode and frequency (not constants of a struct), a 2-cycle or finer write instant, the MFP's `DE` edge and the HBL/VBL latches, and the CPU bus aligned to a 4-cycle beat shared with the video fetch [17][131][123].
`derived` The tree's present model has the line length and `DE` as two constant structs (`Raster.Colour`/`Raster.Mono`) chosen per call, and the #392 design of 2026-12-16 replaces them with a three-row table and an immutable per-line plan whose stores take effect on the **next** line — enough for the five CPU-visible oracle rows and **not** enough for the techniques in this note, which are all within-line [design/video.md §Raster timing revision].

## 3. Opening the borders — overscan

`documented` **Lower border** (Alyssa/Exceptions, 1987, shown in the Super Neo Demo Show and explained in the B.I.G. Demo): switch to 60 Hz at the end of line 199, before the vertical machine's line-263 test can close the window, then return to 50 Hz — the machine then displays roughly 47–50 more lines of screen memory [128][130][123].
`documented` The same trick at 60 Hz uses `eor.b #2,$FF820A` to dodge the line-234 test (Leavin' Teramis by Thalion displays its message in the lower border at either frequency) [123].
`documented` A second 60 Hz switch at the end of the normal lower border opens two more lines, to 276 visible lines (it does not work on the newer Atari colour monitors) [128][130].
`documented` **Upper border** (XXX International, July 1988): the same frequency switch ~29 lines above the usual screen start (at line 34 in the 60 Hz frame), done from a VBL wait, an MFP timer, or HBL counting from the VBL [128][123][130].
`documented` The ST's older GLUE starts the 50 Hz window 16 lines higher (line 47 against 63), which is why the same routine yields 249 or 271 lines depending on the machine [123][17].
`documented` Opening both top and bottom gives 274–277 lines of low-resolution graphics [128][130].
`documented` **Right border** (Exceptions' Amiga demo, March 1988): switch to 60 Hz at the cycle the 50 Hz window would close (`376`, or `372` at 60 Hz) on every line, so the end-of-window test is skipped and the Shifter keeps decoding — a 204-byte line, ~41 additional pixels [128][124][123].
`documented` At 50 Hz this 204-byte line is stable on the ST; at 60 Hz it needs stabilisation, and at medium resolution two extra words shift every second line 16 pixels left (the "right border is two words too long in med res") [124][125][128].
`documented` **Left border** (TNT Crew, 1988): switch to high resolution at the start of the line (cycle 0 or 4) to make the GLUE assert `H` early, then switch back to low/medium so the picture appears on RGB — a 186-byte line at 50 Hz, 184 at 60 Hz [128][124][130].
`documented` The STE's GLUE has a `PRELOAD` state that fetches scroll words before `H` is set: in high res it exits after four cycles (one word) and in low res after sixteen cycles (four words), matching raised-`DE` timings to the ST's [17].
`documented` Disrupting `PRELOAD` at cycle 4 or 44/48 yields the STE's "+20" left-border line and "+6"/"+4" variants [17].
`documented` **Fullscreen** (Flying Egg/Omega, Dec 1988, unstable; Level 16's Union demo, Jan 1989, the first stable one): all four borders open, ~413 × 274 visible pixels (Delta Force's article quotes 416 × 276), with screen memory of `160 + 230 × 276 = 63 640` bytes and the first line used for synchronisation [128][130][123].
`documented` **The stabiliser** (after the left border was opened): an extra switch to high resolution for about twelve cycles at a position that is a multiple of 4 (position 108 hides it at the picture's right edge), or a switch to medium resolution, resets the Shifter's IR/RR state so the next line is not shifted; without it every second line shifts left and the picture trembles from VBL to VBL [127][130][128].
`documented` At position 108 the stabiliser shows 12 black pixels followed by 16 pixels with displaced bitplanes, and on the STF it delays `BLANK` by 2 µs, showing 16 pixels further right than usual [127].
`documented` A "shifter reset" at the start of a VBL (a sequence of resolution switches while `DE` is off) clears the shift registers after an overscan ends [127].
`documented` **Line-length catalogue**: mixing the frequency and resolution mode tests gives lines of 0, 54, 56, 80, 158, 160, 162, 184, 186, 204, 206 and 230 bytes; the 0-byte line (no `DE`) and the 14-byte line (high-res switch at cycle 32) exist and disrupt sync [17][124].
`documented` A "0-byte line" is made by switching to 60 Hz before the 50 Hz window opens (and can fail depending on the GLUE/MMU power-on phase); it is not recommended [124][17].
`documented` **Medium-resolution fullscreen** (Flix/Delta Force with New Mode, Punish Your Machine, 1991) reaches 800 × 262 × 4 colours: the left border and the stabiliser run in low resolution, the picture and right border in medium, because in medium res every second line would otherwise shift 16 pixels [128][17].
`documented` **STE 224-byte overscan without a stabiliser** (and in medium resolution): a hi/lo switch at cycles 504/4 removes the left border; the Shifter shows the picture 8 pixels left of where an ST's would be, and the rightmost 8 pixels need handling [135][134].
`documented` **STE 16-pixel left border** (Bellman/DHS, Tyranny, 1993): store a non-zero value to `$FF8265` (the prefetch scroll register) and immediately zero `$FF8264` (the no-prefetch register); the Shifter still fetches the next 16 pixels early but no longer shifts them, so they appear in the left border — 336 × 200, with no beam sync, but hardware scrolling cannot then be used [128][132][18].
`documented` **Resolution-mixed screens**: per-line low/medium splits (The Pawn's static text/picture split; more recent demos split a low-res column and a medium-res column; horizontal + vertical splitting in Defence Force's VibeCoding and DHS's Double Rez Trouble) are listed by Hatari as the hardest remaining compatibility cases [134][14].
`documented` **The hidden 400-line colour mode** (czietz, 2018; STF only so far): write `$FF8260 = 2` (GLUE goes to high-res timing: 71 Hz, 501 lines) then `$FF8261 = 0` (the Shifter, which sees the byte write on the data bus, goes back to low-res planes) — 320 × 400 in 4 colours or 160 × 400 in 16, with TOS's mono-reset check bypassed; the reverse mix gives 1280 × 200 monochrome [137].
`inferred` The 400-line mode is the clearest proof that the GLUE timing latch and the Shifter plane latch must be modelled separately, which is the two-latch split designed in #392 [137][design/video.md §R3].

**What the emulator needs (§3):** timed writes **within** the line to `$FF820A`, `$FF8260`, `$FF8261` that change the current line's `H`/`DE` test from the write's cycle onward [17][127].
The Shifter's IR/RR reload and its reset belong to the same requirement [125].
The render target must cover the longest line and the opened borders, and the STE's `PRELOAD` must be modelled [128][137].
`derived` The present model and the #392 design (next-line write rule; `DE` and groups constants of a config; a 840 × 284 colour buffer and a 736 × 501 mono buffer) can show the standard rasters but not a border trick: #301 (overscan deferred) and the #392 design's within-line deferral are the two tickets this family waits on [design/video.md §Overscan, §R6].

## 4. Sync scrolling (hardscroll, pseudo hardware scroll)

`documented` **The principle** (Carebears' Cuddly Demos, July 1989, and independently Omega and ST Connexion): the address the display starts a line at is the sum of the fetched bytes of the lines before it; mixing lines of different lengths (160 normal, 186 left overscan, 204 right overscan, 230 fullscreen) over the first lines of the frame makes the 256-byte-aligned screen base act as if it had a low byte — the "hardscroll" on an ST whose video base can only step by 256 bytes [128][18][130].
`documented` The early routines used up to 20 lines of mixed lengths; later ones used fewer — ULM's 5-line scroller and Paulo Simoes's 4-raster-line hardscroll over 162-byte lines are the extremes [128][134][17].
`documented` **4-bit sync scrolling** (Alien/ST Connexion, Punish Your Machine, 1991): after the high-res switch that opens the left border, switch to medium resolution and wait 0/4/8/12 cycles before returning to low resolution; the Shifter's decoding is delayed by a multiple of 500 ns, shifting the picture by 4-pixel steps — it does not work on some STEs [128].
`documented` The sync-scroll lines are "unstable" by construction (lines over 160 bytes leave a word in the Shifter's IR buffer; right overscan at 60 Hz and medium res shift every second line), which is why sync-scrolled screens show distorted content in their top lines — usually hidden by setting the palette to black there [125][126][128].
`documented` Sync scrolling needs the beam lock: the line-critical code must be cycle-constant, and the code often reads the video counter (`$FF8209`) to lock; a lock that reads `$FF8209` alone drifts when the STE's base-low byte changes, which Lockstep's `SyncConfig(base_aware=True)` corrects for STE hardware scrolling under overscan [130][131].
`documented` The STE replaces the trick with real hardware: `$FF8264`/`$FF8265` hold a shared 4-bit fine-scroll value (0–15), `$FF820F` LINEWID holds the extra words per line (a word stride: the next line is `2 × LINEWID` bytes past the fetching window's normal stride), `$FF820D` is the base-low byte and the counter `$FF8205/07/09` is writable so the display can be redirected mid-frame [14][18][133].
`documented` With those, a virtual screen can be wider and taller than the display: a word-aligned window onto a large playfield, scrolled a pixel at a time by HSCROLL and a line at a time by the base address, or split into strips by reloading the registers on each HBL [14][133][136].
`documented` The two scroll registers differ in prefetch: `$FF8265` (non-zero) makes the Shifter fetch one extra block of words at the start of the line and starts the display 16 pixels earlier, so LINEWID is normally programmed one fetch smaller; `$FF8264` shifts without the extra fetch and without the 16-pixel head start [18][14][133].
`documented` Atari's own warning: a `$FF8265` transition from non-zero to zero can make the STE display the wrong screen address, and Atari recommended setting these registers in an HBL routine rather than in the VBL [18].
`documented` On the STE the horizontal hardware scroll works in medium resolution and in monochrome as well (Hatari's and Steem's changelogs each record medium/high-res scroll support and monochrome-scrolling demos) [135][134].

**What the emulator needs (§4):** a line's fetched byte count as state (not a constant stride); the video address advanced by the line's actual fetched words; the STE's `$FF820F`/`$FF8264`/`$FF8265`/`$FF820D` and writable counter; and the prefetch's extra fetch and early start [14][133][17].
`derived` Ticket #390 already targets `$FF820F` as an additive word stride, #389 the shared 4-bit HSCROLL value, and #341 made the counter/base-low the STE's; what is still missing for this family is the per-line address arithmetic on mixed line lengths and the 16-pixel head start of `$FF8265` [design/video.md §6; research/gst-shifter-implementation.md §4.7].

## 5. The Shifter's own pipeline

`documented` The Shifter holds four 16-bit **IR** input registers loaded one word per `LOAD`, and four **RR** rotating registers that shift out the planes; each time four words have been read and `DE` is active, IR is copied to RR, and RR is emptied when no data arrives (in low/medium res the empty bits are zeros, i.e. colour 0) [125][17].
`documented` Every `LOAD` shifts one word in and discards the oldest; the reload needs **four loads and sixteen pixel clocks**; because the IR registers persist across lines, a line with an extra word starts the next line already partly loaded and shifts it left by 4 (one word), 8 or 12 pixels — the 4-8-12-0 sequence [125][126][17].
`documented` A change of resolution immediately changes how RR is chained: an all-zero or all-ones fill, the mono inverse bit (bit 0 of colour 0) fed in, and the RGB pin switching to MONO — which is why a momentary high-res switch shows a black line on a colour monitor [125][17].
`documented` The pipeline's latency is about two pixels (16 cycles plus 2 from `LOAD` to the first RGB value), and the `DE`/`LOAD` alignment (LOAD 4 cycles after DE rises, stopping 4 cycles after DE falls) is part of the machine [17].
`documented` **Mode 3** (`$FF8260 = 3` or `$FF8261 = 3`): the Shifter's clock mux outputs nothing, stopping the pixel machinery; Troed/SYNC's 4-pixel hardscroll (2015) uses a short stop (about 8–32 cycles, typically at cycle 68) and a return to low/medium to displace the following lines by 4/8/12 pixels — the technique Hatari added in 2015 and Steem lists as "4bit hardscroll" [135][128].
`documented` "Every other 16 pixels background" is a reload that did not happen (the IR→RR copy fails), colour 0 shifted out for 16 pixels; in high res it is every fifth group [17].
`documented` The Shifter's registers are sampled on a 4-CPU-cycle rounding for resolution changes, and the timings of a mid-line switch differ between STF and STE and by exact position (`Video_WriteToShifterRes`'s comment, Hatari's stopped-state shifts) [135][125].

**What the emulator needs (§5):** the IR/RR register pair as state with the four-`LOAD`/16-clock reload and its carry across lines; a per-4-clock latch sampling; the stopped-clock state for mode 3; and the 4/8/12-pixel shifts as a consequence of that state, not a lookup. `derived` This is the largest gap for demo fidelity: the current Video chip paints a group of four words in one chunk and only knows the per-chunk colour-0 miss (the `PixelPhase` rows), not the IR carry and not the stopped clock [design/video.md §3; research/gst-shifter-implementation.md §3.4].

## 6. Colour at line and pixel granularity

`documented` The palette registers are transparent latches: a write is visible to the pixel pipeline during its own cycle, which is what makes mid-line palette changes land at the pixel the write covers — the mechanism behind **Spectrum 512** pictures (a palette change every 4 pixels, up to 80 a line) [research/gst-shifter-implementation.md §4.4; Hatari's spec512 conversion].
`documented` Hatari had to add **spec512 in medium resolution** for demos such as "Best Part Of The Creation" in Punish Your Machine and Paradox's "HighRes Mode" demo [135].
`documented` Per-scanline palette splits come from VBL/HBL/Timer B handlers changing palette entries; because the HBL handler enters ~44 cycles into the line the change appears in the left border, and demos hide the seam there [123][134].
`documented` The STE palette is 12-bit (4096 colours) with the new bit placed above the old most-significant bit (`0321` weights 1-8-4-2), so an ST program's `$0777` is 14/15 red and full red is `$0F00` [14][18][research/gst-shifter-implementation.md §3.6].
`documented` A palette write to colour 0 also flips the high-res inverse bit through its second latch copy, which is why the mono border is always black [research/gst-shifter-implementation.md §3.6][125].

**What the emulator needs (§6):** palette sampled at each emitted pixel with the write's cycle (built by #185), the 12-bit STE mask (built by #350), and — for the demo forms — a paint that sees the Shifter's actual pixel stream rather than a four-word chunk (§5) [design/video.md §3].

## 7. Blitter and bus contention

`documented` The STE blitter is a word-granular block copier with one source (halftone/masks and logic ops), no line drawing and no XOR fill; a masked 16-colour bob costs four passes (one per plane), and a 16-bit word read or write costs 4 cycles on the shared bus [129].
`documented` A blit with `HOG` stops the CPU for its whole duration; a small HOG blit stalls the CPU by a deterministic `4 · accesses + 8` cycles, which the Lockstep toolkit places between the border writes of a fullscreen frame — about 80 000 cycles a frame of in-raster blitter throughput under full overscan on the STE [131].
`documented` Arnaud Carré's 4 KiB intro draws 64 × 64 bobs in fullscreen by slicing each bob into vertical strips: the blitter runs inside the 364- and 112-cycle gaps between the border writes, with 28 cycles of setup and 60 cycles per bob line (or 12 cycles per 16×N strip with the "vertical blitter"), all generated by a C program that counts every cycle [129].
`documented` The blitter's precision corner cases matter: Hatari's changelog records XCOUNT=1/NFSR=1 handling, the non-HOG restart by a RMW instruction such as `TAS`, cycle-exact bus counts for CPU and blitter, and suspending/resuming the blitter after every memory access [135].
`documented` Disk DMA and the blitter interrupt the CPU's bus access, so timed overscan code disables or avoids them (the ST Connexion article's warning) [123].
`documented` The STE video counter is writable and takes effect immediately — Hatari notes a write made while the display is on must handle the live window, and the ST Connexion article warns it should be reloaded during blanking [14][135].

**What the emulator needs (§7):** a cycle-exact blitter that owns the shared bus for the length of its accesses (per-access suspension, CPU stalled in HOG mode, the restart behaviour), and a CPU bus whose alignment accounts for the video/sound/blitter slots [129][135][131].

## 8. DMA sound and interrupt tricks

`documented` The STE DMA sound plays 8-bit signed samples from a frame described by a start and end address at 6.25/12.5/25/50 kHz, mono or stereo, with mode 1 (once) or mode 3 (repeat); the start/end registers are double-buffered ("holding" registers loaded at end of frame), the FIFO is four words deep, and the "DMA sound active" line goes idle when the frame ends [14].
`documented` The end-of-frame signal feeds MFP Timer A in event-count mode (counting frame repetitions), and also appears XORed with the mono-detect input on MFP `GPIP` 17 for interrupt-driven drivers, with the interesting edge depending on monitor type; Microwire writes to `$FF8922`/`$FF8924` drive the LMC1992's volume, tone and mixing [14].
`documented` The Microwire transfer is 16 bit-times at about 1 Mbit/s per write, the mask register gates which bits clock out, and another write to the mask mid-transfer aborts it; reading the register returns a snapshot of the shift in progress [14][research/lmc1992-implementation.md].
`documented` Because the sound DMA takes internal memory slots in blanking, an opened left/right border mirrors into fewer blanking slots for sound and refresh (the design memo's slot budget) — a demo doing fullscreen with DMA music trades both [research/gstmcu-silicon-implementation.md §5.2].

**What the emulator needs (§8):** the sound path already built (requester/FIFO/byte split, frame repeat, double buffering, sample clock) must expose the end-of-frame line to Timer A and to `GPIP` 17 with the right edge polarity, and must run the Microwire abort/snapshot; the MFP's Timer A event mode is the dependency (the repo's timers/MFP tickets own it) [design/sound-path.md; design/timers-interrupts.md].

## 9. What the scene does not ask for, and what is not on an STE

- `documented` **True interlace does not exist on the ST/STE**: the GLUE emits whole-line syncs only, so the 200-line field is repeated; the "400-line" outputs are either the timing/plane mismatch of §3 or a scrolling window, not even/odd fields [128][137][17].
- `documented` **Wakestates are an STF property** (GLUE and MMU independent phases); the STE's GSTMCU closes them, so an STE-only model needs no wakestate dimension — though STF demos still contain the detection code [17][131].
- `documented` **External sync / genlock** (`$FF820A` bit 0) is stored and controls the `INTERLACE` output, and is not a display mode; the genlock path needs a clock lock the machine cannot do without a hardware mod [research/gstmcu-silicon-implementation.md §5.6; design/video.md §Interlace].
- `documented` **Hardware speed-up mods** (16/32 MHz bus, 64 MHz Shifter new video modes) are not stock machines and out of scope [134].
- `documented` **TT/Falcon modes** (e.g. the TT Shifter's 64-pin modes, TT/F030 LINEWID as a word register `$FF8210`) are not this board [research/gst-shifter-implementation.md §5.10; 14].

## 10. What the reference emulators had to add — the same list from the other side

Hatari's compatibility list and release notes read as a checklist of exactly the techniques above: 4-pixel hardscroll by stopping the Shifter (`$FF8260 = 3`, plus `$FF8261`), the STE 224-byte overscan (in medium res too) and its 8-pixel shift, STE hardware scroll in medium/high res and monochrome, `$FF8205/07/09` read/write with scroll/prefetch/linewidth taken into account, spec512 in medium res, resolution splits (low/medium mixes), 60 Hz bottom-border removal, bottom-border timing, stopped-shifter shifts and the (STF) wakeup states — with fixes named for specific demos (Digiworld 2, Punish Your Machine, Save The Earth, Tyranny-class tricks, Reservoir Gods' Mind Rewind, VibeCoding, Double Rez Trouble) [134][135].
`documented` Hatari still lists "content missing / glitches compared to real HW" for horizontal and vertical resolution-splitting demo screens, and its manual says `--video-timing` selects the STF wakeup state precisely because it changes where border removals must be written [134].
`inferred` That is the strongest external evidence that the family list in §1 is complete in kind: two decades of emulator fixes track the same techniques, not new ones.

## 11. The gap against this tree — what "we need to emulate" means for the-st

`derived` The model as it stands on 2026-12-16 has a solid base: the 8-phase slot grid and round-to-4 bus, the video fetch and group delivery, mode 0/1/2 paints, per-pixel palette writes (#185), the 12-bit STE palette (#350), the writable video counter/base-low (#341), the blitter, the DMA sound path, the MFP, and the two raster geometries; the #392 design adds the two mode latches, the three-row configuration table and an immutable line plan [design/video.md §Raster timing revision; design/system-control-unit.md §3–§4].

What the scene needs that the model does **not** yet carry, ordered from the foundation up:

| # | missing capability | the techniques it unlocks | our ticket(s) |
|---|---|---|---|
| G1 | **within-line timed writes**: a store to `$FF820A`/`$FF8260`/`$FF8261` changes the **current** line from its cycle onward (not only the next line's plan); the GLUE horizontal state machine's cycle tests | left/right/top/bottom border opening, all four borders, stabilisers, 0-byte/54/80/158/184/204-byte lines, sync scroll, 4-bit sync scroll, mode 3 shifts | #301's mechanism, plus the #392 design's deferred within-line slice (its R8 row and Q3) |
| G2 | **a dynamic window and render target**: `H`/`DE`/`BLANK` as functions of the line state; the render buffer sized to the opened area (colour up to ~416 × 276, med-res fullscreen ~800 × 262, STE 336 × 200); per-line widths | fullscreen, top+lower overscan, STE 16-pixel trick, resolution-split screens | #301 (overscan), plus host raster/buffer work |
| G3 | **the Shifter's IR/RR pipeline**: four-word IR, reload on four `LOAD`s + 16 pixel clocks, IR carry across lines, 2-pixel latency, stopped clock at mode 3, 4/8/12-pixel shifts | left-overscan shifts, stabilisers, shifts of 4/8/12/16 px, 4-pixel hardscroll, every-other-16-px artefact | new ticket after the #392 ruling |
| G4 | **sync scrolling (line-length mixing)**: a line's fetched byte count as state and the video address advanced by the sum; address = base + lines' bytes; STE base-aware lock | hardscroll on STF; mixed-length lines in a frame; STE hardware-scroll + overscan screens | #390 (`LINEWIDTH` stride) and new |
| G5 | **STE hardware scroll completion**: shared 4-bit HSCROLL, prefetch extra fetch and 16-px head start, `$FF820F` additive word stride, `$FF820D`/writable counter, split screens via HBL reloads | smooth horizontal/vertical scrolling, virtual playfields, 336×200 / 656×200 windows, The Pawn-style splits | #389 (HSCROLL readback), #390 (LINEWIDTH), #392 (latches); plus the prefetch/early-start slice |
| G6 | **cycle-exact blitter bus occupancy**: per-access suspension, HOG stalls CPU, restart behaviour (TAS), XCOUNT/NFSR corners | in-raster blits, bob-heavy fullscreen intros, HOG timeout demos | blitter bus timing ticket |
| G7 | **DMA sound interrupt surfaces**: Timer A event count from end-of-frame, `GPIP` 17 XOR edge, `SINT` pulse, double-buffer load at end-of-frame, rate switches; Microwire abort/snapshot | DMA music with frame counting and interrupt-driven loops; LMC tricks | sound/timers tickets (Timer A event mode) |
| G8 | **the hidden modes and the latch disagreement**: GLUE high-res timing with Shifter colour planes (400-line colour), reverse mix (1280 × 200 mono), per-line mode mixes | the "secret" 400-line colour mode, resolution-split screens | the #392 latch split (its R3) |

`derived` The 2026-12-16 design (#392) should be read as **G0**, a prerequisite rather than a demo-fidelity implementation: it makes the two latches real, gives the three configurations and the line plan, and reduces the present oracle rows to agree; its next-line rule is deliberately the conservative first slice [design/video.md §R2, §R5].
`inferred` If demo fidelity is the target (the owner's question), the within-line rule is not an optional refinement but the next foundation: every family in §3–§5 is built on it. The design already names it as deferred in R8 and asks for the ruling (R6 Q3); this note's evidence says the ruling should be "yes, and the slice that matters" for a demo-fidelity goal [design/video.md §R8].

## 12. A proposed cut (for the owner, not tickets)

| slice | acceptance (one witness) |
|---|---|
| **S1 — within-line GLUE/Shifter**: timed store changes the current line from its cycle; mode latch per latch; `H`/`DE`/`BLANK` recomputed | a right-border opener from `neilrackett/atarist-overscan` or Lockstep's `OverscanFrame` loses its right border; a mid-line colour→mono write paints the remainder of the line, no assertion [131][132] |
| **S2 — window and render target**: dynamic display window and buffer bounds | the same demo's open borders show pixels outside 320 × 200 (compare to its `VERTICAL`/`FULL` baseline) [132] |
| **S3 — Shifter pipeline**: IR/RR, reload, carry, mode 3 stop, 4/8/12 shifts | 4-pixel hardscroll (Troed/SYNC class) and the 4-bit sync-scroll shift; a left-overscan line shows the expected shift [128][135] |
| **S4 — mixed line lengths and sync scroll**: line byte counts, address sum, STE base-aware lock | a 4- or 5-line hardscroller (e.g. Punish Your Machine / Lockstep sync) moves the screen without changing the base [128][131] |
| **S5 — STE hardware scroll completion**: prefetch/early start, LINEWID stride, write-counter, HBL reload splits | an STE hardware-scrolled screen with HSCROLL 0–15 and a 16-pixel-left-border trick [128][133] |
| **S6 — blitter bus**: HOG stall, per-access bus, restart | an in-raster bob demo matches the `4·accesses + 8` stall and a fullscreen intro's frame budget [129][131] |
| **S7 — sound interrupt surfaces**: Timer A event count, GPIP17 edge, double-buffer | a DMA track looping by frame counts and an interrupt-driven DMA driver [14] |
| **S8 — hidden modes**: GLUE/Shifter disagreement modes | the 400-line colour mode's picture, and a low/medium split screen [137][134] |

## 13. What is still unknown, and what this note does not settle

- `documented` The scene's own record says its model of the GLUE is imperfect: the scanline wiki calls itself "incomplete" and says it likely contains errors, and the exact internal Shifter state at arbitrary mid-line cycle positions is not published [17][125].
- `documented` Some techniques' portability is machine-revision dependent: the 0-byte line fails "once out of twenty" power-ons, the left-overscan shift sequence appears only in some power-on phases, 4-bit sync-scroll does not work on some STEs, the 400-line colour mode is confirmed on STF and not yet on STE [124][126][137].
- `inferred` Which of these the owner wants for the-st is a scope ruling, not a technical unknown: the model is a teaching artefact (the book's Part 2B video chapter), and the fidelity ladder above is a cost ladder — S1 and S2 buy the whole border family, S3 the Shifter's subtle shifts, S4–S5 the scroll family [design/video.md; book/].
- `inferred` The one measurement that would settle the remaining Shifter margin is a logic-analyser capture of `LOAD`/`DE`/the RGB pins during a stabiliser at 108 and during a mode-3 stop, on a 1040STE — a board experiment of the kind `design/emulator-limitations.md` records.

## Sources

[14] https://atari-wiki.co.uk/index.php?title=Introduction_to_the_STE — Atari Wiki — Introduction to the STE (HSCROLL, LINEWID, base, counter, palette, DMA sound, Microwire)
[17] https://temlib.org/AtariForumWiki/index.php/ST_STE_Scanlines — AtariForumWiki — ST STE Scanlines (Troed/SYNC and contributors: GLUE/Shifter state machines, sync line lengths, wakestates)
[18] https://temlib.org/AtariForumWiki/index.php/Atari_STE_FAQ_compiled_by_The_Paranoid_/_Paradox — Atari STE FAQ (The Paranoid/Paradox) — STE registers and scrolling pitfalls
[123] https://alive.atari.org/alive9/ovrscn1.php — Alive 9 — Overscan Techniques, part I (Alien/ST Connexion, ST Magazine 51–52, 1991)
[124] https://alive.atari.org/alive11/oscan2a.php — Alive 11 — Overscan Techniques, part II: left and right overscan
[125] https://alive.atari.org/alive11/oscan2b.php — Alive 11 — Overscan Techniques, part II: the internal structure of the Shifter
[126] https://alive.atari.org/alive11/oscan2c.php — Alive 11 — Overscan Techniques, part II: shifts of the usable screen
[127] https://alive.atari.org/alive11/oscan2d.php — Alive 11 — Overscan Techniques, part II: stabiliser and shifter reset
[128] https://aldabase.com/atari-st-fullscreen-demos-history — Aldabase — Atari ST Fullscreen demos history (chronology of overscan techniques, 1987–2015)
[129] https://arnaud-carre.github.io/2024-09-08-4ktribute — Arnaud Carré — Graphics Tricks from Boomers (STE blitter in fullscreen, cycle-counted)
[130] https://pub.dss.in.tum.de/brandt-research/fullscreen.txt — Flix of Delta Force — "Fullscreen"-Programming on the Atari ST
[131] https://github.com/tcriess/lockstep — Lockstep — cycle-exact tooling for full-sync Atari ST code (four-border frame, beam lock, blitter stall, sync config)
[132] https://github.com/neilrackett/atarist-overscan — neilrackett/atarist-overscan — STE overscan examples (vertical, fullscreen, hardware scrolling, any-ST timer routine)
[133] https://bus-error.nokturnal.pl/article8-Hardware-scrolling-stuff-and-a-trick-for-Falcon-TC-mode — Bus Error — Hardware scrolling stuff (STE LINEWID, HSCROLL, base-low arithmetic)
[134] https://www.hatari-emu.org/doc/compatibility.html — Hatari — Atari Software Compatibility List (STE demos, known video glitches)
[135] https://hatari.tuxfamily.org/doc/release-notes.txt — Hatari — release notes (video/blitter fixes that track the demo techniques)
[136] https://github.com/jayoung99/Atari-STE-Hardware-Phase-Scrolling — jayoung99 — Atari STE Hardware Phase Scrolling (HBL/Timer B raster splits, hardware scroll)
[137] https://www.atari-forum.com/viewtopic.php?t=34108 — Atari-Forum — "The SECRET VIDEO MODE in an ST: 400 lines in COLOR (and with 72 Hz)!" (czietz, 2018)
[138] https://temlib.org/AtariForumWiki/index.php/Fullscreen_programming_on_the_Atari_ST — AtariForumWiki — Fullscreen programming on the Atari ST (Flix's article copy)
