# #622 — closing state: the residue counted, the source-named data placed, the labels left generated

> **Executed and closed 2026-12-27** on `the-st` `origin/main` `e22d5fc9` (the merge of PR **#653**,
> `Merge #622: EmuTOS fourth pass: run_ continuations, the remaining static C names, byte views and
> the low-memory map`; commits `99b29fd2` and `50946ab7`). This file was the brief for item 5 —
> the unknown data and the 5 298 `L_` labels — and is now the closing state. The record is
> `the-st-622-after-unknown-data.md`; the four earlier items' record is
> `the-st-622-after-emutos-residue.md`. **#622 is done**: all five body items are landed.
>
> **Item 5 in one paragraph.** The data objects EmuTOS 1.4's source defines and the symbol table
> does not carry are named in `EmutosRomData` (37 objects + `struct Command`), each re-verified
> from the source tree: the three font glyph tables, the four chardev dispatch tables, the three
> VDI blit tables, the OS header words, the NatFeat cookie pointers, EmuCON2's `cmdtable` and its
> 22 `help_*` arrays. The placed data is 486 pieces over 84 226 bytes = 54 named (10 759 B) + 432
> `d_` views (73 467 B), no overlap and no gap; the views by content are 297 pieces / 69 450 B
> unreached code, index data and `.rsc` resources, 82 / 3 908 B printable literals, 53 / 109 B zero
> fill, and no in-image pointer table is left. `scripts/census-emutos-unknown.py` prints what
> remains, states every predicate, and exits 1 when a pinned number moves. The 5 298 `L_` labels
> stay generated: 5 298 definitions, 5 310 names (12 only inside `uses(...)`), 0 at a `.sym`
> address. The census did not move (54 521 instructions, 54 171 statements, 1 283 functions,
> 177 918 code, 84 226 data, 82 962 unknown) and `compile --verify` is `equal: true`.

## Next ticket

**#654 — `_natfeat_cookie` is a T-spelled data record decoded as a two-statement function.** Filed
from this sitting once item 5 measured it (it was one of the 7 pointer-table pieces' neighbours):
the cookie at `0x00E0A552` is a `.sym` `T` row, so the decompiler emits two statements from its
12 bytes while its two pointer words are already named `natfeat_cookie_nfID`/`nfCall`; naming the
record needs `EmutosRomData.IsDataSymbol` and moves the CFG census — the one change item 5's
condition forbade. Its brief is `the-st-654-natfeat-cookie.md` (written by this sitting).

The next sitting on this track takes **#654**; the brief is small and self-contained. The parallel
alternatives are unchanged: the guide track in `the-st-software` — **#566** (interactive maps,
follows #574), then #567, #568, #570, #562, #576, #577 — and **#475** (this repo's `book/`: 5
stale bus sentences, docs-only). The Reverse-C notation tickets **#595/#612/#616/#620** and
**#597** are filed without briefs.

## 1. what the tree hands you (re-taken on `e22d5fc9`)

| bullet | the tree today |
|---|---|
| the residue census | `scripts/census-emutos-unknown.py` prints it and pins it (exit 1 on drift); the pattern is `scripts/check-emutos-continuations.py` |
| pieces | 486 pieces, extent 84 226 = image − code, 0 overlap, 0 gap; 54 named (10 759 B) + 432 `d_` views (73 467 B) |
| view classes (predicates in the script's docstring) | other 297 / 69 450 B; printable 82 / 3 908 B; zero fill 53 / 109 B; pointer table 0 |
| named pieces, verified from the source tree | fonts `fnt_st_{6x6,8x8,8x16}_dat_table` (`bios/fnt_st_*.c:14`, 1 152 / 2 048 / 4 096 B + a 2-byte `d_` tail each); `bconstat_init`/`bconin_init`/`bcostat_init`/`bconout_init[8]` (`bios/chardev.c:30-43`); `solo_tab[4]`/`frag_tab[32]`/`log_op[16]` (`vdi/vdi_blit.S:1019/1031/1127`); `reseth`/`os_magic` (`bios/startup.S:82/94`); `natfeat_cookie_nfID`/`nfCall` (`bios/natfeat.S:73-76`); `struct Command cmdtable[22]` + 22 `u32 help_*[N]` (`cli/cmdint.c:72-140`, new 20-byte `struct Command`) |
| labels | 5 298 definitions, 5 310 names, 0 at a `.sym` address — stay generated |
| the 28-byte delta | the four `T`-spelled data symbols (`_fnt_st_*`, `_version`), not the source map: 82 934 (cfg) − 82 962 (decompile) |
| attribution of the unknown ranges | 255 markers (157 T, 95 B, 3 D), 160 in the image over 159 objects, 126 carry unknown bytes, top twelve 48 027 B (58 %) |
| printable runs | 587 runs of ≥ 6 printable bytes (11 224 chars), 196 unmatched in the 406 `.c/.h/.S/.rsc` source files; the rest resolve to a file, not a symbol |
| artifact | `project.json` 3 973 319 B sha256 `10fdda776879fe00cbc5e9bdd473d524c8a7b59748067f3009c51e6f5cc0c8ad`; `.gz` 836 683 B sha256 `7b7d3ec1f8a688b9118d4da5e7aff6e2d212606bcae83f8ee32ac860e035aaa1`; rebuild twice byte-identical; `compile --verify` `equal: true` |
| witnesses on `50946ab7` (identical tree to the merge) | `cfg` 177 948 / 1 262 / 82 934, 439 ranges, 1 287 functions, reasons 252 / 149 / 38; census 54 521 / 54 171 / 1 283, 177 918 / 84 226 / 82 962; `check-reversec` 155, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-lowering-table` 17, `check-citations` 15, `check-st-calls` 48; guide citations row 14 files / 226 address tokens / 58 mentions / 0 unresolved; continuations PASS; census PASS; layers PASS; Debug and Release build 0 errors; `src/TheST.Machine` untouched |
| the guide and the design | ch11's last paragraph, figure 11.1 caption and table rows, ch12's typed-data and unknown-bytes bullets, schema 21 redrawn; design §5.5.10 sixth-pass paragraph, §9 rows, §10 artifact sizes |

**What item 5 settles for the next sittings.**

- A `d_` view copies the manifest's bytes, so a name is only a fact when the source re-derives
  it: every named piece has a second reading in `scripts/census-emutos-unknown.py` (the array
  compare, the pointer-to-`.sym` compare, the label-order rule) and a pinned row in
  `check-machine-vocabulary`. Never rename a view without one.
- The brief's trap 9's convention: names by the object — `fnt_st_6x6_dat_table`, not `dat_table`.
- `struct Command` (20 bytes: `u32 name; u32 synonym; u16 minargs; u16 maxargs; u32 func; u32 help;`)
  is the third ROM struct beside `FontHead` and `KeyTbl`.
- A `T`-spelled data record is invisible to this pass without moving the CFG: see **#654**.

## 2. residue (not #622's)

- **#654** — `_natfeat_cookie` (0x00E0A552) decoded as a function; seed change, censuses move.
- **#475** — this repo's `book/`: 5 stale bus sentences (docs-only).
- Reverse-C notation tickets filed without briefs: **#595**, **#612**, **#616**, **#620**, **#597**.
- The guide track in `the-st-software`: **#566**, #567, #568, #570, #562, #576, #577.
- What no source names and this ticket does not name: the generated `.rsc` blocks (`desk_rsc.o`,
  `gem_rsc.o`), the unreached code (`nova.o`, `vdi_gdp.o`, the printer/serial/SCC/MIDI paths), the
  196 unmatched printable runs, and the string literals with no source name. The brief's
  "Candidates, not a plan: the pointer words" (1 751 in-image longwords in unknown ranges) was a
  measurement for the owner's Q3 decision and is still open — item 5 did not seed from them.
