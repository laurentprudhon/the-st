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

## Photographs and screenshots

The same rule as a drawing — a figure is sourced and reproducible — with a narrower set of allowed sources.

- **A photograph comes from the owner's own hardware, credited to him, or from a document already in the tree whose
  licence allows the reuse.** An unattributed image from the web is never a figure, however good it is: the book's whole
  claim is that a statement can be checked back to its source, and a picture is a statement. Ask him to shoot the machine
  (case front, keyboard, drive, back panel) — he acts as our eyes for schematics already and a phone camera beats a scan.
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

## Pitfalls

- **Commit the PNG.** The reader has no PyMuPDF and no reason to run the script; the script exists so the figure can be
  re-derived and audited, not so it can be generated at read time.
- **A figure path is a link, not a citation.** `](figures/x.png)` carries no backticks, so a path check written for
  `` `research/…` `` never sees it. When a figure family is added, add its directory to the checker's internal prefixes
  and resolve it relative to the chapter's own directory.
- **Two similar customs on one sheet** (a GSTMCU beside a Shifter) is the case that catches a bad rectangle: crop wide
  enough to hold both complete symbols, then let the caption say which is which.
- **A crop that clips wiring at the edge is acceptable; one that clips a symbol is not.** Say in the caption that it is
  a detail of the sheet, so a reader does not read a cut net as a missing connection.
- **The figure-manifest check only fires where a `MANIFEST.json` exists.** `scripts/check-book-sources.py` globs
  `*/figures/MANIFEST.json` and then compares that directory's images against it, so a part directory holding images
  with *no* manifest passes — and a tool that crops without writing an entry leaves a figure with no provenance record
  at all while `scripts/verify-book.sh` reports green. Look at the directory, not the gate:
  `ls book/part-*/figures/MANIFEST.json` beside the images (2026-11-28: `book/part-2/figures/2.2-sheet4-gstmcu-and-shifter.png`,
  drawn by `crop-schematic.py`, had no entry and the gate was green).
- **Never draw a board layout yourself.** Positions of packages on the PCB are recorded nowhere in the tree; a
  generated placement sketch would be unsourced geometry. Crop the sheet, or add a sourced position table first.
