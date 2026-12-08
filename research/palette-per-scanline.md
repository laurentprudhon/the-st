# Palette changes inside a scanline — what the model does, and what the references do

Ticket [#178](https://github.com/laurentprudhon/the-st/issues/178)'s session found that the video
crossing is modelled as **four words and sixteen pixels at one instant**, and asked the honest
follow-up: is that simplification *observable*? This file answers it with readings, not opinion. It
was written on `0ff3d60`, **2026-12-06**, from the Hatari 2.6.1-devel sources vendored under
`hatari/`, and from published material cited by URL. It is the brief for the ticket that would close
the gap (§5.3); nothing here changes the model by itself.

## 1. The question, in one sentence

Can software tell the difference between a machine that samples the palette **per emitted pixel** and
one that samples it **once per 16-pixel group** — and if it can, has anyone actually written such
software?

## 2. The model as built — three folds, and which one is which

| fold | where | what it collapses |
|---|---|---|
| **A — the four fetch dates** | `SystemControlUnit.DeliverGroup` (`src/TheST.Machine/Chips/SystemControlUnit.cs:598-612`): four reads, four `MD` records, all stamped with the group's instant; one `LOAD`+`DCYC` record after them | four 500 ns bus cycles → one stamp. The wire's *value* timeline keeps one of the four; the other three are reachable only by sequence (`ValueLog.IndexBefore`, `Video.PaintGroup`) |
| **B — the chunk** | `Video.PaintGroup` (`src/TheST.Machine/Chips/Video.cs:232-330`): sixteen pixels written at the paint instant, each through `Rotate(_palette[colour])` read at that instant | the palette is sampled once per group instead of once per pixel; the sixteen pixels are written at one instant instead of one every four ticks |
| **C — the line preamble** | `DeAssertOffset` = 56 and the paint of group 0 at `DE` | the `DE → LOAD` pipeline (four fetches + reload + 2-px latency, ≈ 48 ticks = 1.5 µs) that precedes the first pixel of a line; `design/video.md` §1 lists it as not modelled |

`design/video.md` §2 (dated 2026-12-06) already records A's correction. This file is about **B**,
which is the one a picture can see.

## 3. The references

### 3.1 Hatari — a whole module, and its own words for the physics

`hatari/src/spec512.c` exists for exactly this. Its header (lines 5-18):

> *"Handle storing of writes to ST palette using clock-cycle counts. We can use this to accurately
> any form of Spectrum512 style images — even down to the way the screen colours change on
> decompression routines in menus!"*
>
> *"As the 68000 has a 4-clock cycle increment we can only change palette every 4 cycles. This means
> that on one scanline (512 cycles in 50Hz) we have just 512/4=128 places where palette writes can take
> place. … the palette can change once every 4 pixels — that's a lot of processing."*

So the reference implementation's own reckoning is **one palette change per 4 pixels** — four times
inside one of our 16-pixel groups — and it says the renderer pays for it ("Speed is a problem, though").

Hatari's *default* path is not that. It keeps one palette per scan line (`HBLPalettes`,
`video.c:3509-3512`) and repairs the boundary by hand:

> *"we consider the palette should be modified on the next line. This is quite a hack, we should
> handle all color changes through spec512.c to have cycle accuracy all the time."* (`video.c:4462-4470`)

and it carries **separate conversion functions** for the pixel-accurate path
(`conv_st.c:821-823`: `low320x32_spec.c`, `low640x32_spec.c`, `med640x32_spec.c`), selected by
`Spec512_IsImage()` (`conv_st.c:678`). The user-facing switch is a **threshold of changes per line**:
`--spec512 <x>`, *"Hatari uses this threshold to decide when to render a screen with the slower but
more accurate Spectrum512 screen conversion functions"*, default **1** (`configuration.c:769`,
`options.c:1401`, `hatari/doc/manual.html`). The manual also warns that the accurate mode *"takes some
extra CPU"* and suggests disabling it when sound matters more than visuals — this machine's own trade,
a quarter of a century later.

### 3.2 Steem

Steem is not vendored in this tree, so this is a **secondary citation, not a code reading**: the ST
scene's own reference for the technique (Leonard's 8bit-chip movie page,
<https://atari.8bitchip.info/movpst.php>) names *"Steem or Hatari"* as the emulators to run
palette-raster material on, and explains the physics for the user: *"we have maximum of colors per
horizontal line — what is less than line pixel count, because palette change speed is limited"*. A code
reading of Steem SSE's renderer would be the way to make this a primary claim.

### 3.3 NeoST — the class as a conformance benchmark

A 2025 emulator's README uses exactly this as its acceptance test: *"That planet is a real Atari ST
screen: 512 colours out of a machine that officially does 16, by rewriting the palette mid-scanline.
NeoST renders it pixel-for-pixel identical to the Hatari reference. Spectrum 512 pictures and No
Cooper's med-res overscan come out 0 pixels different."* (<https://github.com/habib256/neost>) So the
class is not folklore: it is the thing emulator authors calibrate against.

### 3.4 The software — pictures, tools, and named titles

- **Spectrum 512** (the paint program, 1987) is the origin of the technique: *"One of these tricks
  involves changing the palette multiple times per scanline (first used on ST by Spectrum-512)"*
  (PCS/PhotoChrome v6 user guide,
  <https://bitbucket-archive.softwareheritage.org/static/80/8007544b-1637-494a-99ad-05543bc8d850/attachments/PCS_UserGuide_v626.pdf>).
- **PhotoChrome** and Spectrum 512 changed the palette *during* scan lines, *"making it possible to
  have more than 16 colours per line"* (MyAtari, Mega STE Love,
  <https://www.exxosforum.co.uk/atari/mirror/myatari/issues/sep2002/megaste.htm>). PCS's default
  output is *"320x199 … with 3 palettes per line"* — i.e. a change every ~107 pixels, three per line,
  and it has a mode that treats the *whole image as one unbroken scanline*.
- **Still produced today**: `png2amiga` (<https://github.com/tinic/png2amiga>) exports standalone TOS
  `.prg` files in an `stf-spectrum512` mode — *"320×199 + blank line, 4 planes, up to 42 + black/line,
  9-bit, timed raster palettes"* — and its strip-palette feature *"issues additional palette MOVEs at
  fixed mid-line copper slots"* on the Amiga side, described as *"in use since 1989"*.
- **Named titles** — from Hatari's own changelog comments (`spec512.c:23-60`), which is a list of what
  broke when its cycle accuracy was wrong: *Spectrum 512* images themselves; *"4-pixel plasma" by TOS
  Crew*; *Nostalgia* demo's Rotofull; DF's *"When Colors Are Going Bang Bang"* in *Punish Your
  Machine*; *Decade Demo* main menu; *Punish Your Machine* main menu; *Oh Crickey…* (ULM hidden
  screen); TEX's *readme.prg* (1987) and *Spectrum Slideshow*; *Froggies Over The Fence* main menu.
  Note the pattern: **demos *and* menus** — cracktro/decompression screens, not only tech showcases.

## 4. What it means for this machine

- **Class 1 — one or two changes per line** (raster bars, sky gradients, a status band): the model's
  group quantisation puts each change on the nearest 16-pixel boundary. Error ≤ 15 px of colour phase,
  which `design/video.md` §6 declares payload.
- **Class 2 — Spectrum 512 / PhotoChrome pictures**: the palette changes **every 4 pixels**, four times
  per group. One snapshot per group means our picture would carry **20 colour blocks a line where the
  real machine carries up to 128 changes**. That is not "off by 15 px": the class is **not
  renderable** by this model.
- Class 2 needs, per group, the palette as it stood at each of the sixteen pixel instants — i.e. B
  undone — and *nothing else*: fold A (four fetch dates) does not affect the colours, and fold C only
  shifts the line by 1.5 µs.

## 5. The three ways to answer, and what each costs

### 5.1 Stamp the four reads at their computed instants (proposed 2026-12-06)

Rejected, and the reason is worth writing down: **a wire's log cannot be back-dated**. `MD` carries
records from two drivers — the fetch and every CPU read (`PerformBusCycle`) — and over the 48 ticks
between the group's first and last fetch the CPU appends its own records (a bus cycle is 16 ticks;
there are ~3 in that window). Stamping the fetch's records into that past would append records whose
instant is older than the newest record already held: `ValueLog.Append` (`ValueLog.cs:95-108`) does not
refuse it, and `SearchBack` (`ValueLog.cs:210-235`) assumes instants are non-decreasing — so `ValueAt`
would silently answer a stale word to the CPU. Forward-dating is the same problem in reverse (the CPU's
reads land between the stamps). **The four dates exist only if the four fetches are four real
scheduled events**, which is fold A undone.

### 5.2 Four fetch wakes — fold A undone

4 000 → 16 000 deliveries a frame, i.e. **+12 000 wakes/frame**. On this host the tree's own figure is
153 ns a pop (6.00 ms of G8 mean over 39 142 pops), so ≈ **+1.8 ms** on a frame whose budget is
6.66 ms and whose current bill is 6.00. It would move the boot pair and the `boot-scu-wakes` golden
(both the owner's to bless) and change nothing in the picture. **Verdict: the budget decides — no.**

### 5.3 Per-pixel palette sampling in the paint — fold B undone

The cheapest complete answer, and the one this file exists to justify:

- `PaintGroup` paints group *k* **one group late** — at group *k+1*'s delivery, or at the line's last
  group, flushed before the frame is committed — and replays **the chip's own journal of palette writes**
  (one entry a write: `instant`, `index`, `value`) for the sixteen pixel instants of the group it is
  painting (`instant − 48 + 4·p`).
- **Nothing moves — no record, no wake, no pair.** The chip does not have to consult the engine's
  channel: `SystemControlUnit` calls `Video.RegisterPalette(index, value, isWrite)` **during the write's
  own bus cycle** (`SystemControlUnit.cs:1164`), so Video has the index, the value and the instant in
  hand and can journal its own writes (one entry a write: ~10 a frame idle, ≤ 939 in a raster demo). The
  paint replays the entries that fall inside the group's sixteen pixel instants. The anchor's payload
  stays `value`, so **the digest and the stream do not change** — anchors *are* in them
  (`Engine.Debug.cs`: *"anchors included…"*), which is why it matters that nothing is added.
- **No extra wakes, and the hot path is untouched**: the paint walks a per-line cursor over the journal,
  so a group with no write in it costs one comparison. (A first sketch had the paint read the palette
  log in the engine — that would have cost 64 000 `ValueAt` calls a frame and moved G8. Retired.)
- **The lag is not an error in the picture.** Painting group *k* at *k*+1's delivery is what makes the
  palette readable *at all* (a pixel's instant is in the future at its group's delivery). The content
  written is the hardware's — sampled at each pixel's instant — so the committed frame is exact; the
  only observer of the 2 µs lag is a host reading `ColourScreen` mid-frame, which the design already
  declares a live raster.
- What it buys: class 2 becomes renderable, and class 1 is exact instead of 16-px quantised.
- What it still needs: a **line-end flush** so the last group of a line is painted before
  `CommitPicture`, and the case it must get right is a palette write inside that last group.

**This is the candidate.** It needs its own ticket, its own row (a `check-video`-shaped bench that
writes colour 7 at pixel offset 4 inside a group and asserts 4 px of the old colour followed by 12 of
the new), and its own measurement of the paint's cost.

## 6. Decided, and open

- **Decided (2026-12-06, #178):** fold A stays. It is unobservable to every other chip (a group's
  instant is at phase 8 of the 16-tick cycle, every other scheduled date at 0, 1 or 2) and its one
  image-visible consequence — a screen write inside a group applied to all four words, ≤ 12 px — is
  declared payload.
- **Landed (2026-12-08, the successor ticket):** fold B, shaped as §5.3 sketched it — the chip journals its
  own palette writes at the write's bus-cycle instant and the paint replays them per pixel, one delivery
  late. No record, no wake, no pair and no picture moved. `check-palette` holds it: the 4-px row, the same
  claim through the bus, a 199-line raster of 80 writes a line (63 680 pixels against arithmetic), and
  `scripts/make-spect512.py`'s own encoded picture as the oracle (0 of 63 680 pixels different). The
  pre-fix tree reads 20 colour blocks a line where the raster writes 80, and 63 116 of 63 680 pixels wrong.
- **Still open:** the *display*'s view of the four fetch dates — the owner's ruling of 2026-12-06 keeps fold A
  in the machine and allows it only as a presentation transform in `src/TheST.Emulator/View/` (#186).
