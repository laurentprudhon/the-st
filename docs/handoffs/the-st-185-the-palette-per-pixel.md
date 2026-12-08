# the-st — next: #185, the palette per pixel — the paint that can show a Spectrum 512

> **Executed 2026-12-08.** This brief has been carried out; what landed, what moved and the witnesses
> are `docs/handoffs/the-st-185-after-the-palette-per-pixel.md`. The next session starts on #186:
> `docs/handoffs/the-st-186-the-four-fetch-dates.md`.

**Repo**: worktree `/opt/data/the-st-wt/185-palette` off `origin/main` (`020346a` at writing),
**2026-12-06**, host `870297b033e658`.
**Ticket**: [#185](https://github.com/laurentprudhon/the-st/issues/185). **Readings**:
`research/palette-per-scanline.md` (in the tree). **Design**: `design/video.md` §3's correction block
(2026-12-06).
**Blocks**: nothing. **Unblocks**: the Spectrum 512 / PhotoChrome class, and the preview of #165's blit.

## 0. Before anything — the bar, and the two rulings this ticket lives under

```bash
git worktree add /opt/data/the-st-wt/185-palette -b 185-palette origin/main
cd /opt/data/the-st-wt/185-palette
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
ln -sfn /opt/data/the-st/research/vendor research/vendor
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
```

Measured on `5ff922b` (and re-measure — `main` moves daily): pair **`6ab0d3ca… / 7e1efb50…`** (blessed
at `cdfcc52`), picture **`ccdf5c1b…`**, screen `2a63c182…`, `frames_to_desktop` 786, `instructions`
6 207 381, **G8 6.00 ms of 6.66**.

The rulings of 2026-12-06, the owner's, verbatim in intent:

1. **Fold A stays in the machine.** The four `MD` words keep one stamp. The four fetch *dates* are to be
   recovered **in the display the Emulator project shows** to a reader of the bus — a presentation
   transform, never a machine record. Separate ticket (§4).
2. **The 4-word fetch buffer stays in the System Control Unit** (the ruling of 2026-11-09,
   `design/system-control-unit.md` §6). Nothing here moves it.

**This ticket must not move the G8 measurement, the boot's pair, or the boot's picture.** §3 says why it
does not; if any of the three moves, something other than the paint moved.

## 1. What is wrong, in one paragraph

`Video.PaintGroup` writes the sixteen pixels of a group at one instant, each through
`Rotate(_palette[colour])` read at that instant — one palette snapshot per 16-pixel chunk. The machine
emits a pixel every four ticks and samples `$FF8240–$FF825F` **at each one** (the rule `design/video.md`
§4's table states: *"the value applies from the next emitted pixel"*). A colour store is a bus cycle, so
software changes a colour every 4 pixels — Hatari needs a whole module for it (`hatari/src/spec512.c:5-18`,
*"the palette can change once every 4 pixels … 128 places"*). One or two changes a line is ≤ 15 px of
phase (payload); a Spectrum 512 picture is **four** changes inside a chunk, i.e. the class cannot be
shown at all (`research/palette-per-scanline.md` §4).

## 2. The design — and the two wrong turns already retired

**The shape:** `Video` journals **its own palette writes**, one entry a write (`instant`, `index`,
`value`), and the paint of a group replays the entries that fall inside the group's sixteen pixel
instants.

- **Where the journal comes from**: `SystemControlUnit` calls `Video.RegisterPalette(index, value, isWrite)`
  during the write's own bus cycle (`SystemControlUnit.cs:1164`), so the chip has the index, the value
  and `Clock` **at the write's instant**, and it already writes the anchor there (`Video.cs:384-398`).
  One append a write — ~10 a frame idle, ≤ 939 in a raster demo.
- **The paint runs one group late.** Group *k* is painted when group *k+1* is delivered (and at the line's
  end for the last group, **before `CommitPicture`**), because at *k*'s delivery the sixteen pixel
  instants (`t_k … t_k+60`) are still in the future — their palette cannot be read yet. The lag is where
  the model *writes* the pixels, not what colours they get: the committed frame is exact, and the only
  observer of the 2 µs lag is a host reading `ColourScreen` mid-frame (a live raster by design).
- **The per-pixel replay is a cursor, not a scan.** The journal is ordered; each painted group consumes
  the entries up to `t_k + 60`. The common case — no write in the group — is one comparison, so the paint
  does not get slower where it is hot.
- **The line start** snapshots `_palette`, so a write in the left border (before `DE`) applies to group 0
  without a special case; `RowStart` resets the journal and its cursor.
- **Bounds**: a line can carry 80 writes in the Spect-512 case (4 a group × 20). A fixed array of 128
  entries per line and a documented overflow rule (drop the oldest, count it, report it) is enough.

**Two wrong turns, recorded so the next session does not repeat them:**

1. **Stamping the four fetches at `instant − 48 … instant`** (the "make the log look right" idea) is
   *impossible*: `MD` has two drivers and the CPU appends records inside that 48-tick window, so the
   back-dated appends would break the log's non-decreasing instants — `ValueLog.Append` accepts them,
   `SearchBack` assumes order, and the CPU's `ValueAt` would read a stale word. Forward-dating fails the
   same way. **The four dates exist only as four scheduled fetches**, which is fold A's reversal and the
   owner ruled against it.
2. **One anchor log per colour register** (my first sketch) is *unnecessary*: the paint does not have to
   consult the engine's channel at all — the chip performs its own writes and can journal them. So the
   anchor's payload stays `value`, **no record changes, the pair does not move**, and no per-register log
   is created. (Anchors *are* in the digest — `Engine.Debug.cs`: *"anchors included"* — which is why this
   distinction matters.)

## 3. Why nothing moves (the three invariants to prove)

| invariant | how it is proven |
|---|---|
| the boot pair is unchanged | `boot --frames 1400` before and after: `digest 6ab0d3ca…`, `stream 7e1efb50…`, `instructions`, `batches` identical |
| the boot's picture is unchanged | `--frame-out` before and after, `sha256` equal (`ccdf5c1b…`); the desktop writes no colour inside a group, and the two palette writes it makes (frame 4, colour 7 at 686) are single instants that do not survive into the last frame |
| G8 does not move | same harness, quiet host, alternating pairs, the row not re-tuned: `scripts/validate.sh`'s G8 line, `frame_mean_ms` and the `pops`/`bus cycles` rows quoted. Expected delta ≈ 0 because the paint's hot path gains one comparison |

If G8 *does* move, report the number and stop — the tree's budget is not the owner's to re-cut for a paint
that was supposed to be free.

## 4. Not this ticket: fold A in the display

The owner's ruling: the **Emulator project's display** (a reader of bus activity) may show the four fetch
dates. That is **#186**, a **presentation transform in `src/TheST.Emulator/View/`**, not a machine record: the view
sees the four `MD` records at one stamp and the group record, and draws them at
`group − 48, − 32, − 16, 0` with the fold marked (a lane, a colour, a note). It must never write into the
machine, and `check-view` is the row that keeps the Emulator's surface honest (ADR 0016 §2). #186; do not
touch it here.

## 5. The test — how to get a Spectrum 512 picture on the screen

### 5.1 The row that proves the paint (no guest, no image)

A `check-video`-shaped bench, because a pixel's palette is the paint's business:

- write colour 7 at pixel offset 4 **inside** a known group (through the bus, from the bench's program,
  or — labelled as a paint test, not a bus test — by calling `RegisterPalette` at the instant the bench
  reaches);
- assert the committed picture shows **4 px of the old colour followed by 12 of the new**; today it shows
  16 of one or the other;
- falsifier: the pre-fix tree (16 px), and a mutation that samples the palette at the group's instant
  instead of per pixel.

### 5.2 The row that proves the *class*: a synthetic rainbow

A Spectrum-512-class workload needs no asset — only a change every 4 pixels:

- a bare-metal 68000 program (a **Bench**, not a boot: a palette-raster program needs no OS, no GEM, no
  disk — the stub ROM's vectors are enough), synced by a counted delay to the first active line (39 ×
  2 048 ticks) and then writing one colour register every 4 pixels — 80 a line, 199 lines;
- the expected picture is arithmetic (colour index = the step number), so the check compares
  `Video.Frame` pixel by pixel — 63 680 assertions, reported as one row with the first mismatch named;
- `--frame-out` writes the PPM; that file is the thing to *look at* (convert to PNG for review), and
  `View.FramePicture` is what the Emulator's window would show.

### 5.3 The conformance row: a real picture

Three routes, in order of cost:

1. **Our own encoder** (`scripts/` has Python already, and `make-tos-disk.py` shows the house style):
   take a PPM, cut each line into runs of 4 px, quantise each run into a palette (the PCS default is
   **3 palettes a line**; a real Spect-512 picture uses more), emit the 4-plane bitmap + the per-line
   palette table + the expected RGB. ~150 lines, no external dependency, and it *is* the oracle.
2. **`png2amiga`** (<https://github.com/tinic/png2amiga>) exports TOS `.prg` files in an
   `stf-spectrum512` mode from a PNG. Lifting its payload (bitmap + timed palette list) gives a real
   picture without owning the code of its player; read its Python first, and record the licence.
3. **Hatari as the reference renderer**: run the same image under our vendored `hatari` with
   `--spec512 1` and diff its frame against ours. That is the strongest statement available — the same
   claim NeoST's README makes ("0 pixels different").

**Do not** ship a copyrighted Spectrum 512 image in the tree: generate fixtures, name the tool, and keep
the source image out of the repository (`runs/`).

### 5.4 The display

`boot --frame-out` and the bench both hand the picture out as a P6 PPM; that is the review artefact
(convert to PNG, look at it). The Emulator's `View.FramePicture` (`src/TheST.Emulator/View/FrameSnapshot.cs`)
is the same pixels for a window; no new host surface is needed for this ticket.

## 6. Traps that are real

1. **The paint must not outrun the palette.** If the last group of a line is painted without the line-end
   flush, its 16 px keep the previous values — and `check-picture` would catch it as 16 px of a stale
   colour, not as a crash.
2. **The journal is per line.** A write in the left border belongs to the *next* group's line; a write in
   the right border belongs to nothing on this line (it sets the palette for the next line's group 0).
   `RowStart`'s reset is where that is decided, and the `$FF8264`/`$FF8265` edge groups are where it is
   tested.
3. **A bench's palette write is not a guest's.** Calling `RegisterPalette` from the harness skips the
   decode and the bus cycle; say which shape each row uses, and keep at least one row through the bus.
4. **`ColourScreen` is live.** A reader mid-frame sees the one-group lag; the committed `Frame` does not.
   Quote the committed one.
5. **Do not touch `check-video`'s 74 rows or `check-picture`'s 10.** Their counts are quoted baselines; a
   new bench (`check-palette`) is the home for these rows.
6. **No new engine reads in the paint.** If the implementation needs `ValueLog.ValueAt` per pixel, it has
   missed the journal and will move G8.

## 7. Done when

- the 4-px row is green and red on the pre-fix tree (the falsifier recorded);
- the rainbow bench's 63 680 pixels compare equal, and its PPM is in `runs/<stamp>/`;
- `check-picture` green; the boot pair **and** picture **unchanged**; G8 inside 6.66 with the number
  quoted against the same pop count; the CPU corpus 317 500/317 500;
- the conformance row (5.3, route 1 or 2) compared against Hatari with the count of differing pixels
  quoted — zero is the target, "the first mismatch at (x, y)" is the honest fallback;
- `scripts/validate.sh` PASS; a comment on #185 with the rows and the numbers; the after-record; and the
  brief stamped.
