# #572 — chapters 4–5 and 15: the after-record

> **Landed 2026-12-27** on `the-st` `origin/main` `9a5eb94e` (the brief's base was `13fda083`; the
> guide builder #565 and the figure kit #571 landed in between, so the precondition passed at the
> start of the sitting). The guide work is `the-st-software` `5f9eb9f` (chapters 4 and 5, the
> rebuilt page) and `f49ee5a` (the two README line counts), merged with the siblings' tip at
> `c0512a9`, PR **#30** merged as `0e3ca5b` (`Merge #572: Chapters 4, 5 and 15: the machine, the
> memory map and the boot chain, with four figures`). Ticket **#572** (map #549, handle D4) is
> done; the closing brief is `the-st-572-chapters-4-5-15.md`.

Chapter 4 opens on the machine's address space before any register appears (1 MB of RAM
`$000000`–`$0FFFFF`, the chips above it — `$FFFF8xxx` video and sound, `$FFFFFAxx` the MFP,
`$FFFFFCxx` the keyboard port — the interrupt vectors in low memory), then takes the disk, the
envelope, the packed game, the unpacker, the loader, the body and the protected original in
their old order. Chapter 5 hands the reader its three bases once in the opening (body image
`0x00CB04`, loader `0x0157D4`, the hardware above the RAM with the vectors `$70`/`$118`/`$134`)
and ends the workspace paragraph with the screen pages' ends and the stub's position in the
0x300-byte hole between them. Four figures are declared as the figure kit's fences and rendered
by `analysis-cli guide build` as inline SVG; every claim, every table row and the code excerpt
are kept, and chapter 15 was read after the rewrite and left unchanged (64 lines).

The hardware table of chapter 5 was kept as the table and not folded into 4·1 or turned into a
fifth plate — the brief left that to the session: 4·1 draws the shape of the space, the table
keeps the register-level detail chapter 5 is the one chapter for.

## commits

- `the-st-software` `5f9eb9f` — `revivals: the guide's chapters 4 and 5 carry their four figures
  (#572)`: the two chapters and the rebuilt `rick-dangerous-guide.html`.
- `the-st-software` `f49ee5a` — `revivals: both READMEs quote the guide's 2 927 lines (#572)`:
  the two README count lines the rewrite falsified.
- `the-st-software` `c0512a9` — `Merge origin/main (#573, #575) into 572-chapters-4-5-15`:
  #575 landed before the PR opened and #573 before the merge, so the page was rebuilt on the
  merged markdown and the README counts moved to 3 163.
- `the-st-software` PR #30 merged as `0e3ca5b` (`Merge #572: Chapters 4, 5 and 15: …`).
- `the-st` docs commit `bfc38ff4` on `origin/main` — this record and the brief rewritten as the
  closing state (docs only, two files; the source content address below is unchanged).

## the bar, before and after

| witness | before (`the-st-software` `752ea77`) | at #572's landing (`0e3ca5b`) |
|---|---|---|
| guide files / lines (`wc -l *.md`) | 17 / 2 556 | 17 / **3 163** (04: 281 → 417, 05: 104 → 147, 15: 64) |
| `guide build` | 2 613 772 B, sha256 `48169b71…`, figures 0, files 16, lines 2 548 | **2 737 449 B**, sha256 `783fec62…`, **figures 4** (11 on the page with #573's 4 and #575's 3), files 16, lines 3 091, clean |
| `guide check` | clean, 0 svgs | clean: 0 failures, 127 hrefs, 0 external, 141 ids, 61 srcs, 62 data URIs, 22 banned rules, 0 tokens, **svgs 11** |
| `check-citations` (four projects, store, ledger) | 17 / 219 / 0 / 332 / 0 unresolved | 17 / **272** / 0 / **404** / **0 unresolved**, `gaps: []` |
| banned-token grep over `guide/*.md` | 0 | **0** |
| `scripts/guide-check.sh <guide>` | — | clean (same JSON as `guide check`) |
| `the-st` source content address (`git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum`) | `d0bb9834…` | `d0bb9834…` (unchanged; no `the-st` source edit was owed) |

Two numbers need their tree said out loud. On the branch alone — `f49ee5a` on `97c41c6`, before
#573 and #575 landed — the guide was 17 files, 2 927 lines and the page was 2 690 999 B, sha256
`2a4e16fa…`, 7 figures. `0e3ca5b` is that branch plus #573's `flip_screen` fix and #575's
chapters. **The merged page is byte-identical to a fresh `guide build` of the merged markdown**
(`783fec62…` both ways), which is the proof that git's textual merge of two generated pages did
not leave a page that disagrees with its own chapters.

After the later landings the same witnesses on `the-st-software` `f539092` (all four chapter
tickets on `main`): 17 files, 3 437 lines; page 2 810 386 B, sha256 `a44e8d8f…`, 16 figures;
`guide check` clean (128 hrefs, 145 ids, 16 svgs, 0 tokens); `check-citations` 17 / 275 / 0 /
449 / 0 unresolved. The two READMEs on `main` quote 3 437 lines — `#574`'s session updated them.

## the figures, read back from their renders

Each render was opened in a browser, its SVG read beside the fence rows that declared it.

- **4·1 — the machine as this book needs it (`blocks` + `edges` + `layout`, `kind = map`, 3 × 3
  grid).** Rendered boxes: Motorola 68000 (`runs the programs: 32-bit registers, 24-bit
  addresses`), 1 MB of RAM (`$000000 to $0FFFFF`), TOS in ROM (`trap #1 GEMDOS, trap #13 BIOS,
  trap #14 XBIOS`), the interrupt vectors (`low memory: $70 the vertical blank, $118 the
  keyboard, $134 Timer A`), Shifter (`$FFFF8xxx`), MFP (`$FFFFFAxx`, Timer A), PSG YM2149
  (`$FFFF8xxx`), keyboard processor (`through the ACIA at $FFFFFCxx`), the floppy (`368 640
  bytes, four files`). Rendered wires, eight, with their labels: the bus (68000→RAM), the ROM
  (68000→TOS), the video registers, the sound registers, VBL (Shifter→MFP), the keyboard and
  MIDI (keyboard processor→MFP), vectors (MFP→vectors), the disk (floppy→TOS). Legend: the CPU
  bus, the display fetch, the sound path, interrupts, input links, the disk path.
- **4·2 — the game in memory while it runs (`bands`, ruler `0x10000`).** Six bands drawn to
  scale over 0–`$080000`: the body's destination `$00CB04–$043E4C` (226 120 B), the loader as
  loaded `$0157D4–$04CFA2` (227 278 B: stub, unpacker, packed stream), the workspace
  `$063800–$080000` (116 736 B), both screen pages (`$070000–$077D00`, `$078000–$07FD00`,
  32 000 B each) and the stub `$077F00–$077F64` (100 B) labelled out of the hole between them.
  The loader band paints over the destination band from `$0157D4` to `$043E4C`: the overlap is
  the picture's point. The note reads `the copy at 0x00CB04 covers the loader at 0x0157D4; the
  stub runs from 0x077F00, between the two screen pages`.
- **4·3 — the boot chain (`blocks` + `edges`, no `layout`: the blocks stack, `kind = sequence`,
  12 boxes, 11 wires).** Rendered boxes top to bottom: power-on → TOS boot → `AUTO\RICK.PRG` →
  Mshrink, Cconws, Pexec → RICK.DAT's stub (`loaded at 0x0157D4, entered at 0x0157F0; prints
  THE MEDWAY BOYS`) → the unpacker (`227 278 bytes`) → the loader (`starting at 0x0157F0`) →
  the cracktro and a key (`Cconws` / `Crawcin`; t for the trainer) → the stub (`25 longwords,
  100 bytes, copied to 0x077F00`) → the copy (`226 120 bytes from 0x015C5A down to 0x00CB04`)
  → `jmp 0x00CC04` → `game_main` (chapter 6). Wires: reset, the boot disk, TOS runs it, Pexec
  loads it, the stub expands it, 227 278 bytes, Cconws, a key, 0x077F00, in place, 0x00CC04;
  legend: the memory interface, a control step, the disk path.
- **5·1 — the body image's layout (`bands`, ruler `0x10000`).** Seventeen bands in address
  order: `game_header_block` (256 B), font_8x8, tiles_level_a, tiles_level_b, level_maps (47,
  8 144 B), macro_tile_table, title_logo_gfx (32 000 B + 768), entity_sprite_frames (256 ×
  336 B), the three 5 120 B banners to `$0367DA`, code and its tables `$0367DA–$043E4C`
  (17 640 B of instructions, 132 functions), the hole `$043E4C–0x063800`, the workspace
  `0x063800–$080000`, the two screen pages and the stub. The header's 6-byte tail to
  `0x00CC0A` and the gap between the two pages are visible as they are, not invented over.

## what the session found beside the ticket

- **Fixed in `5f9eb9f` — chapter 4 said the loader's 100-byte stub «runs in supervisor mode, the
  68000's privileged mode, in which the program can write anywhere».** The 25 longwords the
  loader copies to `0x077F00` are `0x015838`–`0x01589C`; decoded, the code is
  `26DA 5381 6600FFFA` (`move.l (a2)+,(a3)+` / `subq.l #1,d1` / `bne`), `4A87 6700001A`
  (`tst.l d7` / `beq`), three `33FC 6606 0003Exxx` (`move.w #$6606`, the trainer patches) and
  `4EF9 0000CC04` (`jmp $00CC04`) — no `sr` write and no `Super` call. The stub that calls
  `Super` is the packer's `rick_dat_entry` (`project/rickdat/src/statements.c`, `gemdos_super(
  clr())` before the unpack and `gemdos_super(saved)` after it), which chapter 4's unpacker
  section already names. The paragraph now says what lets the stub write where it does: it
  runs above the image, and the 68000 has no memory protection. Figure 4·3's row for that stub
  carried the same word and was fixed with the sentence.
- **Fixed in `5f9eb9f` — the brief's 5·1 row «code and its tables to `0x063800`» cannot be
  sourced.** The image is 226 120 B from `0x00CB04` and ends at `$043E4C` (chapter 4's own
  number, and the checker's `imageLength`); 0x063800 is where the workspace starts, 129 460
  bytes further. The band stops at `$043E4C`; the bytes between are drawn as one `hole` band
  and the caption names them (`the 129 460 bytes between there and the workspace are the one
  stretch of the map this chapter has no table for`).
- **Fixed in `f49ee5a` and `c0512a9` — the two README count lines** (`2 556` → `2 927` on the
  branch, `3 163` on the merged tree; `#574`'s session then moved both to `3 437`).
- **Dropped, not invented — the brief's 4·2 row «the stack above».** Neither chapter nor
  declaration names a stack address; the one stack the boot chain touches is TOS's, borrowed by
  `rick_dat_entry`'s `Super(0)` and handed back by `Super(saved)` — a value of the run. No row
  was drawn for it.
- **Chapter 15 is unchanged.** Read after the rewrite: its pointers name chapters 2, 3, 10 and
  13, none rewritten; the three settled findings, the three static ones, the sound section and
  the evidence section are all still true. The one question the rewrite raises — what sits
  between the image's end and the workspace — is a gap of the map, not a claim or a behaviour,
  so it was named in chapter 5's caption rather than forced into chapter 15's two lists (which
  both grade claims and behaviour, and are headed by *(static)* and «no live run has reached
  these»). Adding it there would have mislabelled it.
- **No new ticket**: no defect was found in a sibling chapter; every finding above was fixed in
  this branch.

## traps that turned out real

1. **A label on an edge between two horizontally adjacent blocks has about 60 px** (the 64 px
   gap less the audit's padding): `the vertical blank` and `the three vectors` made
   `guide build` fail `figure-geometry` with «has no free place in the drawing». `VBL` and
   `vectors` fit; the long wording belongs in the caption.
2. **An end address outside the body image must be written `$…`, never `0x…`.** The band rows'
   ends `0x043E4C`, `0x04CFA2`, `0x080000`, `0x077D00`, `0x077F64`, `0x07FD00` came back as 15
   `check-citations` gaps («resolves nowhere»); rewritten with `$` the count went 287 → 272
   address tokens and 0 unresolved. The checker reads every `0x…` token, fences included.
3. **The siblings land every few minutes, and the page is a generated file they all rewrite.**
   #575 merged before this branch's PR opened and #573 merged before the PR's merge call; each
   time the page was rebuilt on the merged markdown and `guide check` re-run. A clean textual
   merge of two generated pages is not proof — the proof is that the merged page equals a fresh
   `guide build` of the merged markdown (`783fec62…` both ways).
4. **The browser session is shared across sittings.** A screenshot was taken of a sibling's
   built guide (their chapters 8–9 figures) because another session's `browser_exec` navigated
   the default session mid-look; `session="572"` fixed it. Name the session when reading figures
   back.
5. **A brief's row can be arithmetically impossible** — see the 5·1 band above: the row to
   `0x063800` is 129 460 bytes past the image's end. Check a band's end against the image
   length before drawing it.

## the bar as it now stands

`the-st-software` `0e3ca5b` (this ticket's landing): `guide build` 2 737 449 bytes, sha256
`783fec626b3dbb534cb6b1c559b7cf2a6d52a1eecbc47748065fd7aff43b4c20`, 17 files, 3 163 lines, 11
figures, clean; `guide check` clean, 0 failures, 11 svgs, 0 banned tokens (22 rules), 127 hrefs
all in-page or the one download; `check-citations` 17 files, 272 address tokens, 0 pairs, 404
mentions, 0 unresolved; banned-token grep 0; `the-st` sources `d0bb9834…` unchanged.

`the-st-software` `f539092` (`origin/main` after #574): 17 files, 3 437 lines; page 2 810 386
bytes, sha256 `a44e8d8fc393621761aa5d903e0b9b127c2f0c3fa9c935cef9a31dffa2633e0a`, 16 figures;
`guide check` clean (128 hrefs, 145 ids, 16 svgs); `check-citations` 17 files, 275 address
tokens, 449 mentions, 0 unresolved.
