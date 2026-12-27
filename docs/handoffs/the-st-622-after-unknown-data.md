# #622 item 5 — after: the residue counted, the source-named data placed

**Verdict: met.** #622's fifth and last item is landed: the data the EmuTOS 1.4 source names and
the symbol table does not carry is named in `EmutosRomData` (37 objects and a `struct Command`),
the residue is counted by one pinned instrument (`scripts/census-emutos-unknown.py`), the guide
and the design are rewritten from its output, and the 5 298 `L_` labels are verified to stay
generated. The ticket is closed. Base `3433ecd2` (the #650 closing brief); branch
`622-unknown-residue`, worktree `/opt/data/the-st-wt/622-unknown-residue`; PR **#653** merged as
**`e22d5fc9`**.

## Commits (two before this record's docs commit)

- **`99b29fd2` — reversec: the EmuTOS source-named data pieces of #622 item 5.**
  `EmutosRomData.cs` gains 37 objects and `struct Command` (20 bytes, `CommandStructText`);
  `Decompiler.V2.cs` appends the struct text for the ROM; the artifact is regenerated
  (`project.json` 3 973 319 B sha256 `10fdda776879fe00cbc5e9bdd473d524c8a7b59748067f3009c51e6f5cc0c8ad`,
  `.gz` 836 683 B sha256 `7b7d3ec1f8a688b9118d4da5e7aff6e2d212606bcae83f8ee32ac860e035aaa1`); pins
  moved together: `CheckEmutosReversible` (sizes and shas), `README.md` (table, the sixth-pass
  bullet, the census paragraph), `TheST.Emulator.csproj` comment, `CheckMachineVocabulary` (a
  #622 item 5 row: piece counts 486 / 54 / 10 759 + 432 / 73 467, the named declarations, the
  source agreement — 21 `ok`, was 20).
- **`50946ab7` — census-emutos-unknown.py, the guide and the design rewritten from the census.**
  `scripts/census-emutos-unknown.py` (standalone, runs the `cfg` verb or takes `--cfg`, pins every
  number, exit 1 on drift); guide ch11's last paragraph, figure 11.1's caption and the ROM table
  (three glyph-table rows, `cmdtable`), ch12's "The ROM's typed data" and "The unknown bytes"
  bullets, schema 21 redrawn; design §5.5.10 sixth-pass paragraph, §9 check rows
  (`check-emutos-reversible` sizes, `check-machine-vocabulary` 21 `ok` and the #622 item 5 row),
  §10 artifact sizes and the named-data sentence.

## Witnesses, before → after

| witness | before (`3433ecd2`) | after (`e22d5fc9`) |
|---|---|---|
| placed data pieces | 433 = 17 named (2 343 B) + 416 `d_` views (81 883 B) | **486 = 54 named (10 759 B) + 432 `d_` views (73 467 B)**, 0 overlap, 0 gap |
| view classes (predicate in the script) | other 300 / 79 094 B; printable 60 / 2 336 B; zero 49 / 101 B; pointer table 7 / 352 B | other 297 / 69 450 B; printable 82 / 3 908 B; zero 53 / 109 B; **pointer table 0** |
| labels | 5 298 / 5 310 / 0 at a `.sym` address | unchanged (re-verified) |
| `cfg` on the ROM | 177 948 / 1 262 / 82 934, 439 ranges, 1 287 functions, reasons 252 / 149 / 38 | unchanged |
| decompiler census | 54 521 / 54 171 / 1 283; 177 918 / 84 226 / 82 962 | unchanged |
| artifact | 3 967 055 B `0eb003f2…`; 835 158 B `f74034e6…` | 3 973 319 B `10fdda77…`; 836 683 B `7b7d3ec1…`; rebuild twice byte-identical |
| `compile --verify` | `equal: true` | `equal: true` |
| `check-reversec` / `check-emutos-reversible` / `check-emutos-step` | 155 / 18 / 18 | 155 / 18 / 18 |
| `check-machine-vocabulary` | 20 | **21** |
| `check-lowering-table` / `check-citations` / `check-st-calls` | 17 / 15 / 48 | 17 / 15 / 48 |
| guide citations row (check-machine-vocabulary) | 14 files, 221 tokens, 29 mentions, 0 unresolved | 14 files, **226 tokens, 58 mentions**, 0 unresolved |
| `check-emutos-continuations.py` / `census-emutos-unknown.py` / `check-layers.sh` | PASS / (new) / PASS | PASS / PASS / PASS |
| Debug + Release build | 0 errors | 0 errors |
| `git diff --stat origin/main -- src/TheST.Machine` | empty | empty |

**The sharpest proof is the census script's re-read of each named piece from the EmuTOS source
tree**, not the piece counts: a view copies the manifest's bytes, so a wrong name compiles green
and `compile --verify` stays equal. `verify_named_data` re-parses `dat_table[]` from
`bios/fnt_st_*.c` and compares the words; resolves every `chardev.c` handler name to its `.sym`
address and compares the 32 pointers; re-reads `solo_tab`/`frag_tab`/`log_op` from
`vdi/vdi_blit.S` and checks entry counts and that pointer order follows the labels' definition
order; checks the header words equal `_main`/`_ui_mupb`; checks the NatFeat magic `0x20021021`
and the `0x7300 rts` / `0x7301 rts` stubs; re-parses EmuCON2's 22 `help_*` arrays and
`cmdtable[]` and compares every string, count word and help pointer. All of that is pinned; a
renamed or misplaced piece reds it.

The bar on the graded tree (`50946ab7`; the merge `e22d5fc9` has an identical tree — `git diff
--stat 50946ab7 e22d5fc9` empty — and the cheap rows re-taken on it read the same: 21 `ok`,
census PASS, shas as above). `scripts/validate.sh` was **not** run end to end: tooling-only
ticket, `src/TheST.Machine` untouched (the owner's ruling).

## What the sitting found beside the ticket

- **The brief's trap was wrong about the 7 pointer-table views** — fixed in the brief's rewrite
  (the closing state) and here: the brief said "B2 `cli/cmdint.c` … the 7 pointer-table views
  (352 B)". Measured by the `.sym` object markers, none of the 7 is cmdint's: `startup.o` 2
  (header words `reseth`, `os_magic`), `chardev.o` 1 (`bconstat_init`…`bconout_init`), `natfeat.o`
  2 (the cookie's `nfID`/`nfCall`), `vdi_blit.o` 2 (`solo_tab`+`frag_tab`, `log_op`). cmdint's help
  arrays sit inside the 2 684-byte `d_00E3DAC4` piece (code + `cmdtable` + help strings + arrays),
  and were named from `cli/cmdint.c`'s own arrays — so all 7 pointer-table pieces and cmdint's 23
  arrays are named, 11 + 23 = 34 objects plus the three font arrays.
- **The printable class has no source name.** 82 pieces / 3 908 B of string literals remain; 587
  runs of ≥ 6 printable bytes in the CFG's unknown ranges (11 224 chars), 196 matching nothing in
  the 406 `.c/.h/.S/.rsc` files; the rest resolve to a file, not to a symbol. Recorded in ch12, no
  literal named.
- **The brief's run-match list differs slightly from the script's**: the brief quoted 416 source
  files, `desk/desktop.rsc` 154 and `cli/cmdint.c` 75; the committed predicate (whole run matched
  verbatim in `.c/.h/.S/.rsc`, sorted path order, 406 files) reads 196 unmatched and
  `desk/desktop.rsc` 149, `cli/cmdint.c` 76. Same classes; the script's numbers are the pinned
  ones.
- **A `T`-spelled data record decoded as a function — filed as `#654`**: `_natfeat_cookie` at
  `0x00E0A552` (`bios/natfeat.S:73-76`, 12 bytes: magic `0x20021021`, `nfID`, `nfCall`) is a
  `.sym` `T` row, so `project.json` carries `u8 _natfeat_cookie() @ 0x00E0A552 { d0 = d2l; d0 =
  *(u8*)(--a1); }` — two statements decoded out of a data record. Its two pointer words are named
  by this ticket (`natfeat_cookie_nfID`, `natfeat_cookie_nfCall`; `_natfeats_inquire()` uses the
  second). Naming the record is a seed change (`EmutosRomData.IsDataSymbol`) that moves the CFG
  census — the one thing item 5's condition forbade. #654 carries the measurement and the scope.
- **Schema 20 (`20-residue-census.svg`) re-checked, unchanged**: its counts are the stack slots
  and the 5 298 labels, none of which moved. Schema 21 was redrawn (the 54 / 432 split, the
  classes, the reachability sentence).
- **No kit or guide defect was found beside the ticket.**

## Traps that turned out real

1. **The brief's attribution of the 7 pointer-table views to cmdint was wrong** — object-marker
   attribution refuted it (above). Trust the `.sym` marker, not the brief's prose.
2. **`struct Command` in a `struct X name[N]` declaration needed the compiler's own view path**:
   the piece census must know the struct's size (20) or it silently drops 440 bytes and reads 485
   pieces / 83 786 B instead of 486 / 84 226 — the script's `STRUCT_SIZES` carries
   `FontHead`/`KeyTbl`/`Command`.
3. **An empty-string help entry shares its literal**: `help_cls[]`/`help_exit[]`/`help_pwd[]`/
   `help_mkdir[]`/`help_rmdir[]`/`help_version[]` point at ONE pooled `""`; a matcher that finds
   each literal's first occurrence and compares addresses gets their array addresses wrong — match
   by the string *content* at each pointer (`census-emutos-unknown.py` does).
4. **`cmdtable` is 22 rows (21 commands + the end marker), not 23**, and it is not 4-aligned
   (`0x00E3DC1A`); the help arrays are 2-mod-4 too (`0x00E3DE5A`). Extents must be exact:
   `cmdtable` ends at `0x00E3DDD2`, where `help_edit`'s strings start.
5. **The guide's citation row counts mentions by unique-lowercase-identifier regex** — adding
   backticked names to ch11/ch12 moved it 221 → 226 address tokens and 29 → 58 mentions; every
   added name must exist in the project text (`fnt_st_6x6_dat_table` etc. do).

## The bar, as it now stands

Stamped `e22d5fc9` (merge of `50946ab7`, identical tree): `cfg` 177 948 / 1 262 / 82 934, 439
ranges, 1 287 functions; census 54 521 / 54 171 / 1 283, 177 918 / 84 226 / 82 962; pieces 486 /
84 226 / 54 named 10 759 B + 432 `d_` views 73 467 B; classes other 297 / 69 450, printable 82 /
3 908, zero 53 / 109, ptr 0; labels 5 298 / 5 310 / 0; artifact `project.json` 3 973 319 B
`10fdda77…`, `.gz` 836 683 B `7b7d3ec1…`; `compile --verify` equal: true;
`check-reversec` 155, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` 21, `check-lowering-table` 17, `check-citations` 15, `check-st-calls`
48; guide row 14 files / 226 tokens / 58 mentions / 0 unresolved; `check-emutos-continuations.py`
PASS (143 heads, 2 shared tails); `census-emutos-unknown.py` PASS; `check-layers.sh` PASS; Debug
and Release 0 errors; `src/TheST.Machine` untouched; `scripts/validate.sh` not run (tooling-only).
Counts are as of `50946ab7`; this record's own docs commit is the next commit on `main`.
