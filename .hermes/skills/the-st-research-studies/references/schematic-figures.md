# Figures cut from the service manuals

A figure in the book is a **crop of a real drawing**, cut by a script, with the rectangle recorded — never a hand-cropped
screenshot and never a sketch of geometry that nothing in the repository records.

## The sources, and which one to use

| file | what it is | use it when |
|---|---|---|
| `atari-st-hardware/docs/downloads/ste_fsm_1991.pdf` | STE Field Service Manual (P/N C302481-001 Rev A, Aug 1991). **Vector redraw with a text layer**; printed page = PDF page − 5; sheets 1–8 at PDF pages 64–70 | the default: searchable, scalable, and the sheet titles say what is on them |
| `atari-st-hardware/docs/downloads/atari_1040ste_service_manual.pdf` | 1989 pre-production drawing set, image-only scan at ≈100 dpi | cross-checking a designator, or when the redraw is silent |
| `anatomy_atari_st.pdf`, `atari_st_internals.pdf` | books, not drawings | prose and photographs, with their own provenance |

## The recipe

1. **Find the sheet from the text layer, not from its position.** `page.search_for("U400")` returns the real bounding
   boxes; a rectangle eyeballed off a 100 dpi thumbnail landed on the neighbouring chip and cut the one wanted out of
   frame entirely.
2. **Check the page's rotation before trusting a rectangle.** Schematic pages here are stored portrait and displayed
   landscape: `page.rect` is 842×595 while `page.mediabox` is 595×842 and `page.rotation` is 90. Text bounding boxes
   live in **unrotated** space, `get_pixmap(clip=…)` clips in the **rotated** space, and the conversion is
   `rect * page.rotation_matrix`.
3. **Render at 300 dpi and look at the result.** `page.get_pixmap(dpi=300, clip=Rect(x0, y0, x1, y1))`, save the PNG,
   then read the image back: both symbols complete, designators legible, pin names readable. Iterate on the rectangle —
   the first one is wrong about half the time.
4. **Record the rectangle in the tool, not in your head.** `book/tools/crop-schematic.py` holds a `CROPS` list of
   `(output path, pdf page, clip rect, what it shows)`; running it re-draws every figure the book uses and prints, per
   figure, the page, the rect, the pixel size and the source's SHA-256 prefix.
5. **Caption what to read in it.** Name the sheet, the page, the script that cut it — and the detail a reader should
   look at ("read the pin names, not the wires: `A1–A23`, `MAD0–MAD9`, `RAS`/`CAS`"). A caption that only names the
   source wastes a figure nobody can decode.

```python
try:
    import pymupdf
except ImportError:            # older installs expose the same library as fitz
    import fitz as pymupdf

page = pymupdf.open(PDF)[page_no - 1]
clip = pymupdf.Rect(x0, y0, x1, y1)          # rotated page space
pix = page.get_pixmap(dpi=300, clip=clip)     # print pix.width, pix.height and the source hash
pix.save(out)
```

### A crop cut for a reading, not for a figure

Sometimes the crop is not a book figure at all but the instrument for a **reading** the owner has to do: the record's
table says one thing, its dated correction another, and only a sheet settles which. Cut it the same way and keep it —
`design/crops/` with a `README.md` recording the source, its sha256, the page, each rect, the dpi and what each one
shows — because the reading outlives the conversation that asked for it.

- **Text-layer coordinates and clip coordinates are in different spaces on a rotated page.** `page.search_for()` returns
  boxes in the unrotated space; `get_pixmap(clip=…)` clips in the rotated one. A rect taken straight from a search hit
  lands on another part of the sheet, and the same rect at 600 dpi comes back blank — both are the rotation, not a
  missing feature. Calibrate in the space the clip uses: render the **whole page at 100 dpi** (that image *is* clip
  space), read the feature's pixel position off it, and convert with `pt = px × 72 / dpi`; or anchor on a rect a known
  crop already uses and move in that space. Then cut at 600 dpi.
- **Frame the row, not the label.** Put one neighbour pin above and below, and the symbol's edge in frame: a reader
  orienting on a single number cannot tell a pin's row from the net name beside it. A 40 × 30 pt rect is ≈ 330 × 250 px
  at 600 dpi and reads comfortably.
- **A sheet settles a name and a number; it does not settle a direction.** These symbols draw most signals as plain
  lines with a net label and no arrowhead, so a crop can prove `73 LOWP` and `34 FCLK` and cannot prove `in` against
  `out`. Say in the reply which half the crop decides and which half stays the study's or the correction's argument:
  the owner answers the question you actually asked, and a crop offered as proof of direction gets read as one.
- **A reading that conflicts with the table is two findings, not one.** A name the table calls illegible and the sheet
  prints is a table cell to fix; a pin the table tags `VSS` and the sheet ties to ground with its neighbours is a
  second cell; a direction is a register row's question until a drawing with an arrow or a net-level argument closes
  it. Fix the cells, land the row in the record's open-questions section, and let the appendix print both.

## Photographs and screenshots

The same rule as a drawing — a figure is sourced and reproducible — with a narrower set of allowed sources.

- **A photograph comes from the owner's own hardware, credited to him, or from a document already in the tree whose
  licence allows the reuse.** An unattributed image from the web is never a figure, however good it is: the book's whole
  claim is that a statement can be checked back to its source, and a picture is a statement. Ask him to shoot the machine
  (case front, keyboard, drive, back panel) — he acts as our eyes for schematics already and a phone camera beats a scan.
- **A fetched photograph is judged at the size you will ship, never by its title.** Open the rendition you saved and
  read it: a Commons title, a thumbnail in the search result and a flash-lit case all agree on "1040 STE" while the
  badge is washed out at the 1920 px rendition. If the picture cannot show the thing the chapter argues (a legible
  model badge, a port, a chip), then the caption changes to what it *does* show — and to what it is — or the figure
  changes; the claim never does. Say so in the reply rather than shipping a caption the pixels contradict. **When no
  licensed picture meets the request's own criterion, ship the honest caption and carry the caveat in the commit
  message and the reply** — the owner named the source, so the miss is his to overrule, not yours to paper over, and
  the commit is where the next session learns why the figure's `alt` no longer promises the detail.
- **A thumbnail width you ask for is not the width you store.** Wikimedia refuses sizes off its own list (HTTP 400,
  "Use thumbnail sizes listed on …"), and when it accepts a nearby width it may serve a different one: take `iiurlwidth`
  plus the API's own `thumburl`, and record `stored_width`/`stored_height` **measured from the saved bytes** (JPEG SOF,
  PNG IHDR) with the file's sha256 — a provenance entry that repeats the requested width is a claim nothing can check.
- **The machine's own photographs are few, and the badge is the detail that fails.** Commons' 1040 STE pictures are one
  photographer's two — the case alone and the case with its SC 1224 — and in both the flash washes the badge's last
  glyph out at any rendition, so a request for "a legible STE badge" cannot be met from there however long one searches.
  Search before promising such a figure, and say in the reply that the owner's own camera is the remaining source
  rather than iterating over the same two files.
- **A scanned book in the tree is not a licence to republish it.** `anatomy_atari_st.pdf` and its neighbours are research
  sources; a crop from one is a copyright question the owner answers, not a sourcing detail to decide alone.
- **Screenshots are captured, never collected.** Write a script under `book/tools/` that runs an emulator living in this
  tree (Hatari and NeoST are vendored, GPL) against a user-supplied TOS image, with every setting recorded in the script,
  and let the caption name what produced the image and when. A capture of real hardware is captioned as hardware, with
  its date.
- **Do not capture this project's own emulator until it has a screen.** A figure showing a walking skeleton is a promise,
  not a picture: the chapter waits and says what the reader will see.
- **A diagram of a documented set beats no figure** (a connector table drawn deterministically from `pins/*.md`),
  provided the caption says it shows what exists, not where things sit on the case — physical order is sourced geometry
  or it is not claimed.

## Diagrams the book draws itself

A block diagram, an address-space map, a signal chain: the picture the prose needs and no document contains. The rules
are the crop's rules — reproducible, declared, captioned — plus one of its own: **the diagram's data lives in the
chapter**.

1. **Two fenced tables in the chapter, and nothing else.** A `blocks` table (id, title, detail) and an `edges` table
   (from, to, group, the wires, a short on-figure label). `book/tools/draw-blocks.py` reads them out of the markdown,
   lays them out on a grid, writes the SVG beside the chapter, prints the table it drew, and writes the
   `MANIFEST.json` entry. Editing the prose moves the picture or the script fails — a hand-drawn diagram drifts on the
   first edit and nobody notices.
2. **Layout is presentation, so it lives in the script** (`LAYOUT`, column widths, gap), not in the tables: a block
   with no cell is an error rather than a guess.
3. **Audit the geometry arithmetically before shipping it.** A generated diagram fails exactly where a script cannot
   see: a label printed across a box border, a wire crossing a block it does not belong to, the legend sitting on a
   block, two labels colliding. Test them — label rects against block rects, each wire's segments against every block
   except its two ends, legend against blocks — and make the failures exit non-zero. Two wires between the same pair of
   blocks need separate lanes; labels sit at the middle of the wire (always a gap) and are nudged off it when lanes
   share a pair.
4. **Keep the on-figure label short and let the table carry the signal names.** A wire labelled with six signals
   overflows any sane gap; the table's `wires` column is where the names belong.
5. **The groups are the book's own vocabulary**, taken from `design/crossings.md`'s rows (bus, memory, video, sound,
   interrupt, select, input, grant, storage) — so the legend teaches the same grouping the prose uses.
6. **Read it back with a vision pass, then trust the arithmetic.** The vision read catches composition (is this
   readable, is the legend doing its job); it also invents defects that are not there. A geometry check that passes and
   a picture that reads is the bar; a picture that "looks fine" with a failed audit is not. **The cheapest renderer is
   the browser the harness already drives**: start `python3 -m http.server` in the chapter's `figures/` directory, open
   `http://127.0.0.1:<port>/<figure>.svg`, set the device metrics to the figure's own width and screenshot it —
   `file://` URLs are blocked by the browser's policy, which reads as "the page is blocked", not as a broken figure.
   A throwaway venv with `cairosvg`
   (`python3 -m venv <scratch>/svgvenv && <scratch>/svgvenv/bin/pip install cairosvg`, then
   `cairosvg.svg2png(url=<figure>.svg, write_to=<scratch>.png, scale=1.6, background_color="white")`) is the fallback
   when no browser is available. To inspect one label, render at `scale=3.0` and pass the region in original-image
   pixels. When the pass says
   something spatial ("the label sits left of the wire"), settle it from the file: `grep` the `<text x=` and the path's
   `M<i>x</i>,<y>` — both read `x="260"` there, and the report was wrong.
7. **A to-scale map reads its own `bands` table.** An address-space map is a `bands` fence (start, end, what, kind,
   note) that the same tool draws as a proportional bar: proportion *is* the claim, so the scale comes from the largest
   end address and nothing is invented. Two shapes it imposes: bands of a few kilobytes come out a few pixels tall, so
   their labels are pushed apart down the page with a leader line from each band's centre and the canvas grows to hold
   them; and the axis labels are computed from the step (`$(mb << 20)`), never typed — a typed ruler reads `$100000`
   for 16 MB. A window of 16-byte registers cannot be drawn to scale: those stay a table, and the caption says so.
8. **A chain gets its own layout, and its shape is a straight line.** A grid of groups draws a board; a flow — source →
   selector → request → arbitration → lanes → acknowledge → vector — wants one column, one row per stage, and the chapter
   asks for it with a ```layout fence whose single cell names the layout (`GEOMETRY` in the script holds both grids: the
   fence is the chapter's, the cells are the script's, and a block with no cell is still an error). Two constraints come
   from the drawing code rather than from taste: `route()` bends once, so a **back edge** or a side box would cross the
   spine and the geometry audit fails it — put a stage's side inputs into its own `detail` sentence instead; and draw the
   **time order of one event**, which is linear even where the machine's graph loops (the acknowledge goes out and the
   vector comes back inside the same walk).

### Timing diagrams: waveforms from a grid and a segment table

`book/tools/draw-timing.py` draws the second family — a bus cycle, a handshake, a counters' cadence — from three fences
in the chapter: `grid` (`clocks | step_ns | window | slot`, one row), `signals` (`row | lane | from | to | level |
pitch | count`, one row per segment) and `figure` (`title | note`, one row). Read the tool's docstring before writing a
fence pair; the rules it enforces are the ones below.

- **`from` and `to` are clocks, not pixels or grid steps, and an edge must land on a quarter clock.** At 8 MHz a clock
  is 125 ns; a **state** is half of it (62.5 ns) and the grid's step is a quarter (31.25 ns), so a four-clock bus cycle
  is `0…4`, its eight states are `S_k = k/2 … (k+1)/2`, and `S_k` begins at grid step `2k`. The tool's `step_ns` is that
  quarter — call it a **step**, never a phase, because the manual's *phase* is the high or low half of a clock; a
  caption or docstring that calls 31.25 ns a phase is off by two, and the grid's own error message should say "quarter
  clock" for the same reason. An edge between quarters is fatal and the script writes no figure — which is the feature:
  a waveform that cannot say which edge it is describing is not a claim.
- **`level` is assertion, not voltage.** `1` draws the signal in its active state, so a lane whose polarity matters says
  so in the prose (`R/W` drawn high is a read), and a lane *carrying a value* — the function code, an address field —
  gets **one lane per bit**, because one lane for a multi-bit code can only show that something is valid, never what.
  A caption that claims "111 in the middle cycle" must be visible as three lanes with `FC0` rising there. **A value
  lane must also be continuous over the cycles it spans**: a lane that breaks at every cycle boundary dips to the
  code's `000` between them, so a caption reading `101`/`111`/`110` is contradicted by the gaps the fence drew — hold
  the bits that do not change and pulse only the one that does.
- **One row per lane, several segments per row.** A repeated segment (a strobe per cycle) is another row of the same
  `lane` and `row`; the same lane on two rows is a fatal defect, as is two segments of one lane overlapping and a
  `pitch × count` running past the line.
- **`window` and `slot` are the memory controller's structure, not the CPU's.** Pass `—` for both when the picture is
  the processor's own cycle; the grid validation otherwise insists that `clocks` is a whole number of windows, so a
  five-clock cycle cannot be filed under a four-clock window. The axis label says which it is.
- **An inserted clock needs a visible cause: the answer moves late, not long.** A wait state is `DTACK` *not* asserted
  by the falling edge that ends `S4`, so the picture shows the device's window **opening after** its earliest legal
  phase (2.0 in a no-wait read, 3.0 with one wait) and everything after it sliding a clock right — the data, the
  negation, the line's end. Drawing an on-time `DTACK` and holding it longer draws a five-clock cycle whose fifth
  clock nothing causes, and a second reader will say exactly that: the **assertion** is the claim, a window's width is
  not. Keep the grid's count honest with it (`5` for a four-clock cycle plus one wait, never `4` with blank clocks
  after it, and never a note saying the cycle "could be longer").
- **Draw the operation at its own width.** A read-modify-write is byte-only — one strobe, one data lane — so a fence
  that asserts `UDS` and drives both data halves draws a cycle no 68000 issues; look up the operation's width rule in
  the source before copying the neighbouring figure's lane list.
- **A generator that draws one figure per chapter is extended, not worked around.** When a chapter needs four
  diagrams, teach the tool the pairing its sibling already has — the nth `grid` with the nth `signals` and the nth
  `figure` row, one file per figure (`<stem>.svg` for one, `<stem>-<n>.svg` for several) — and hold the figures it
  already draws to byte-identical regeneration (`sha256sum book/*/figures/*.svg` before and after) so a chapter in
  another part cannot move silently. Never hand-draw the second picture to avoid the edit.

## A drawn diagram: a table in the chapter, a script, and a geometry audit

Not every figure is a crop. A block diagram or an address-space bar is *drawn*, and then the same rule applies: the
picture must be derived from the text and must be checkable.

- **`book/tools/draw-blocks.py` is the tool.** It reads a fenced table out of the chapter — `blocks` + `edges` for a
  component diagram, or `bands` for a proportional address-space bar — writes the SVG beside the chapter, prints the
  table it drew, and writes the figure's own `MANIFEST.json` entry. Layout lives in the script (it is presentation); the
  blocks, the wires and their purpose groups live in the chapter, so a wire added to the prose either appears or the
  run fails.
- **Generated geometry fails where a script cannot see it**, so the tool audits itself before writing: a label that
  strays onto a box, a wire crossing a block it does not belong to, two labels overlapping, the legend sitting on a
  block. Every one of those is arithmetic on the rectangles, and every one of them happened while building 2.1's
  diagram. A diagram that ships with one of those is a diagram nobody read.
- **Draw proportion, not a table.** A to-scale bar earns its place because it shows how much of the space a window is;
  an address list of sixteen-byte registers cannot be drawn to scale, so it stays a table and the caption says why.
- **Labels carry short forms; the table carries the wires.** A drawing cannot hold `MD0–MD15 with DCYC and LOAD` in a
  64-pixel gap: give the edge table a `label` column with the two-word form and keep the full list in the table.

## Pitfalls

- **A figure nobody embeds is a figure nobody sees.** SVGs drawn and `MANIFEST.json` entries written, and no
  `![…](figures/…svg)` line in the chapter: the checker validates the paths that exist, not the references that are
  missing, so the gate stays green while the chapter shows four fences and no pictures. Grep the chapter for each
  figure's own file name after a drawing run, and let the second read's row be `not found` when the chapter does not
  show what its fence drew.
- **The manifest writer sorts; append-then-write reorders a chapter's entries.** A tool that appends an entry and
  re-serialises the list rewrites that chapter's `MANIFEST.json` into a different order every redraw, which reads as a
  spurious diff in a neighbouring part's commit. `entries.sort(key=lambda e: e.get("file", ""))` before writing makes
  the file a set again, and a redraw of an untouched chapter then produces no diff at all.
- **The tool's evidence label is `derived`, never `documented`.** A generated figure is the chapter's tables mapped
  onto a grid — arithmetic, not a primary source — so a caption or an opening paragraph that calls it `documented` is
  a wrong source about the book's own apparatus. Say `derived` and name the manual figure whose shape it follows.
- **A caption is a claim, and it is read as one.** The `figure` fence's `title | note` is audited like prose: a note
  that says "one wait state" over a fence drawn without one, or "110 on either side" over a fence whose codes are
  `101`, is a defect the geometry audit cannot see. Re-read every note against the segments after the last edit.
- **A placeholder's alt text and its request id are claims, and both go with the picture.** The alt text inside `![…]`
  is written for the *request* ("a 1040STE with its badge legible"), so a photograph that lands without its alt text
  rewritten tells a reader — and a screen reader — something the pixels do not show, and the id left in
  `figures/REQUESTS.json` outlives the figure and gets re-requested. Land the image, its caption, its alt text and the
  removed request in one commit.
- **Commit the PNG.** The reader has no PyMuPDF and no reason to run the script; the script exists so the figure can be
  re-derived and audited, not so it can be generated at read time.
- **A figure path is a link, not a citation.** `](figures/x.png)` carries no backticks, so a path check written for
  `` `research/…` `` never sees it. When a figure family is added, add its directory to the checker's internal prefixes
  and resolve it relative to the chapter's own directory.
- **Two similar customs on one sheet** (a GSTMCU beside a Shifter) is the case that catches a bad rectangle: crop wide
  enough to hold both complete symbols, then let the caption say which is which.
- **A crop that clips wiring at the edge is acceptable; one that clips a symbol is not.** Say in the caption that it is
  a detail of the sheet, so a reader does not read a cut net as a missing connection.
- **A provenance check that keys on the presence of a manifest cannot catch a missing manifest.** The figure check
  must walk **every** `*/figures/` directory and treat an absent `MANIFEST.json` as "nothing is recorded", or a part
  that gains an image and no manifest passes in silence — which is exactly the drift the check exists for. The same
  rule for the tools: whatever writes a figure writes its entry (`fetch-figure.py`, `crop-schematic.py` and
  `draw-blocks.py` all do, merging into an entry a human may have enriched). Prove it fires by dropping a stray image
  into a figures directory and watching the gate fail.
- **A shared draw script gains a feature without moving the figures it already draws.** Hold the hashes
  (`sha256sum book/*/figures/*.svg`), re-run the tool on every chapter that carries a fence, and require identical
  bytes: folding one global grid into a table of named layouts is safe exactly when the existing figures come back with
  their old hashes and `git diff --stat` shows only the new one.
- **A figure's white label background is sized by a character-width estimate** (`len(line) * 5.9 + 10`), and the
  collision audit uses the same number. Where a wire is visible between letters the estimate is tight for that font,
  not the rect missing — widen the constant once rather than moving the label, which would take the wire out of the
  middle of the gap it belongs in.
- **Never draw a board layout yourself.** Positions of packages on the PCB are recorded nowhere in the tree; a
  generated placement sketch would be unsourced geometry. Crop the sheet, or add a sourced position table first.
- **A tool the book's own docs invoke by path is committed executable.** The usage lines in a script's docstring and in
  the handoff's command block call `book/tools/<tool>.py …` directly, so a `100644` file fails `Permission denied` for
  the next session that follows the documentation — and the failure looks like a missing tool. `chmod +x` it in the
  commit and confirm with `git ls-files -s` reading `100755`.
- **Verify the SVG's own text when no vision pass is available.** The emitted file is the ground truth: parse its
  `<text x="…" y="…" font-size="…">` elements and test each label's box pairwise and against the canvas edges. It is
  the same collision test the block audit runs, applied to the labels the script placed by formula — a figure that
  passes the block audit while its ruler or legend silently runs off the frame is exactly what the vision pass is
  usually catching.
