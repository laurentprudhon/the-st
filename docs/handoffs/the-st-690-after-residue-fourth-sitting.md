# #690 — after: the residue after the third sitting — the last 55 C-object heads named, no `sub_` left

**Verdict: Step 1 met; the ticket stays open for Step 2.** The fourth sitting named **55** of the
56 `sub_` heads the third sitting left: all C-object static functions, read one body at a time.
The 56th was not a function — the `cmdparse.o` `T` marker sits on `cli/cmdparse.c`'s three message
literals at `0x00E3E540`; it joined `DataOnlyAddresses` and its fake head and continuation
disappeared. **No `sub_` head remains** (0 `sub_` + 2 shared `run_` tails); body slots
**1 909 = 1 772 named + 137 `arg_XX`** (was 1 676 + 233); `out`/`inout` head parameters stay 156 in
94 heads, read-only `in` parameters are now 25 in 23 heads with 27 byte views. Still open: the 137
`arg_XX` slots (62 in `.S` functions, 53 in continuation bodies, 22 beyond/other), the 428 `d_`
views (73 533 B) and the 551 raw `(sp + 0x…)` accesses. Tooling-only: `src/TheST.Machine` untouched,
no `scripts/validate.sh` end to end.

Base `bde1fd1f` (origin/main when the sitting opened); branch `690-emutos-names-residue`; code
**`04f7b913`**, harness **`7c02d453`**, docs (this commit). The brief for the remainder is
`docs/handoffs/the-st-690-emutos-names-residue.md`, rewritten in the same commit.

## Commits

1. **`04f7b913`** — `reversec(#690): the last 55 EmuTOS C-object heads — no sub_ left, cmdparse.o
   seed filtered`: `STATIC_C_FUNCTIONS` 184 → 239 rows (plus the `0xE07144` row corrected from
   `ata_request_sense` to `ata_identify`), generator 1 074 → **1 129 functions / 1 978 parameter
   rows**; `EmutosRomData.DataOnlyAddresses` gains `0x00E3E540`; regenerated `EmutosSourceNames.cs`
   and artifact (`project.json` 3 978 487 B, gzip 842 707 B), `REBUILD-IDENTICAL`.
2. **`7c02d453`** — `harness(#690): pins for the fourth sitting — 25 ok`: `CheckEmutosReversible`
   artifact and census pins; `CheckMachineVocabulary` sub/slot/pieces/row pins and the
   fourth-sitting row; `scripts/census-emutos-unknown.py` pins and the cmdparse data-only site.
3. docs — README, design §5.5, guide ch 1/7/11/12, schemas 19–22, csproj comment, skill reference
   (`references/emutos-source-names.md` + the profile copy), this record and the brief.

## The 55 names

All static C functions of their object's source, read body by body (evidence in each row comment):

- `bios/ide.c` 5 — `0xE069D0` `check_interface_magic`, `0xE06C26` `check_lun_and_zeroes`,
  `0xE06CA6` `ata_request_sense`, `0xE06DDE` `ide_rw_start`, `0xE07232` `handle_atapi_device`
  (the earlier `0xE07144` row corrected to `ata_identify`, its body being the `DEVTYPE_ATA` branch
  over `ide_read(0xEC, …)`).
- `desk/deskdir.c` 6 — `0xE2FBE2` `user_abort`, `0xE2FC48` `item_exists`, `0xE2FCBA` `d_dofdel`,
  `0xE2FFC4` `d_dofcopy`, `0xE302A0` `d_dofileren`, and the `include/gemdos.h` static-inline copy
  `0xE2FC30` `dos_sdta` (header path row).
- `desk/desksupp.c` 5 — `0xE34F4A` `bios_conis`, `0xE34F60` `bios_conout`, `0xE34F7C` `bios_conws`
  (emitted `_bios_conws_2`, the duplicate of `vdi_esc.c`'s `bios_conws` at `0xE1745C`),
  `0xE3504C` `user_input`, `0xE356F4` `file_exists`.
- `bios/serport.c` 3 — `0xE0AE4C` `put_iorecbuf`, `0xE0AE7A` `get_iorecbuf`, `0xE0B0AE`
  `write_scc`; `bios/ikbd.c` 2 — `0xE082DE` `handle_mouse_mode`, `0xE08436` `convert_scancode`;
  `bios/disk.c` 2 — `0xE040D0` `VALID_PARTITION` (the standing `byteswap` false lead),
  `0xE04148` `internal_inquire`; `bdos/console.c` 2 — `0xE0E994` `getch`, `0xE0E9F0` `constat`;
  `bdos/fsdir.c` 2 — `0xE0F50E` `dopath`, `0xE0F73A` `match`; `desk/deskins.c` 2 — `0xE3383A`
  `ins_posdisk`, `0xE33902` `insert_icon`; `vdi/vdi_fill.c` 2 — `0xE176F8` `crunch_queue`,
  `0xE17740` `pixelread`; `vdi/vdi_mouse.c` 2 — `0xE1AE9C` `set_mouse_form`, `0xE1B36E` `dis_cur`.
- `cli/cmdmain.c` `0xE3B58C` `get_nflops`; `cli/cmdedit.c` `0xE3BA14` `replace_line`;
  `cli/cmdutil.c` `0xE3E66C` `getjar`; `bios/clock.c` `0xE02D6A` `icd_clock_begin`;
  `bios/screen.c` `0xE0AA08` `atari_setphys`; `bdos/fsio.c` `0xE11152` `usrio`;
  `bdos/kpgmld.c` `0xE120A8` `pgfix01`; `bdos/osmem.c` `0xE123E0` `unlink_mdblock`;
  `util/doprintf.c` `0xE134DC` `numconv`; `util/string.c` `0xE13D64` `sprintf_outc`;
  `vdi/vdi_col.c` `0xE169EE` `set_color`; `vdi/vdi_esc.c` `0xE1745C` `bios_conws`;
  `vdi/vdi_input.c` `0xE18A64` `gchr_key`; `vdi/vdi_raster.c` `0xE1B83C` `bit_blt`;
  `aes/gemfslib.c` `0xE20E5E` `get_drive`; `aes/gemgsxif.c` `0xE234AE` `bb_set`;
  `aes/geminit.c` `0xE237BE` `readfile`; `aes/gemobed.c` `0xE25088` `find_pos` (constant-propagation
  clone, `str` folded to `D.g_tmpstr`); `aes/gemshlib.c` `0xE273AE` `sh_draw` (`clear` flag folded);
  `desk/deskmain.c` `0xE2B3E2` `do_viewmenu` (jump table at `0xE2B40E`); `desk/deskact.c` `0xE2D89C`
  `gr_extent`; `desk/deskapp.c` `0xE2E482` `setup_iconblks`.

## The 56th head: the cmdparse.o marker

`0x00E3E540` (`cmdparse.o`) is the address of three `cli/cmdparse.c` message literals —
`"more than one redirection"`, `"no filename for redirection"`, `"error in quoted field"`
(`cmdparse.c:29/62/68`). The seeded head decoded 30 statements of garbage and its continuation
`sub_00E3E540_cont` was a second fake. `DataOnlyAddresses` now holds the address; the bytes become
the view `u8 d_00E3E53E[78] @ 0x00E3E53E` (the view starts two bytes before the marker) and
`parse_line` spells the raw address. Functions 1 277 → 1 276 and continuations 143 → 142 follow.

## Witnesses, before → after

| witness | before | after |
|---|---|---|
| `sub_` heads / `run_` tails | 56 / 2 | **0 / 0 named + 2 `run_`** (`check-machine-vocabulary` row `sub 0, run 2`) |
| body slots | 1 909 = 1 676 + 233 | **1 909 = 1 772 + 137** (62 `.S`, 53 continuation, 22 beyond/other, 0 unnamed `sub_`) |
| head params | 156 out/inout in 94; 21 in in 19 (23 views) | 156 in 94; **25 in in 23 (27 views)** |
| generator | 1 074 functions, 1 877 rows, 184 static, 26 `.S` | **1 129, 1 978, 239, 26**; `FunctionRenames` 266 |
| census | 53 248 instr / 52 898 stmts / 1 277 funcs / 172 838 code / 89 306 data / 88 035 unknown | **53 218 / 52 868 / 1 276 / 172 772 / 89 372 / 88 030** (delta 5 096) |
| pieces | 485 = 55 named 15 839 + 430 views 73 467 | **483 = 55 + 428 / 73 533** (other 295/69 446, printable 81/3 980, zero 52/107) |
| labels / continuations | 5 298 defined / 5 310 names / 143 cont | **5 291 / 5 293 / 142** |
| artifact | 3 981 231 B `d707456d…` / gzip 843 107 B `7fb86553…` | **3 978 487 B `843cbd7e…` / gzip 842 707 B `0c4b2980…`** |

Green on the branch: `check-machine-vocabulary` **25 ok**, `check-citations` 22 ok,
`check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, `check-reversec` 185 ok,
`check-lowering-table` 17 ok, `check-st-calls` 48 ok, `scripts/check-emutos-continuations.py` PASS,
`scripts/census-emutos-unknown.py` PASS, `scripts/check-layers.sh` PASS, `compile --verify`
`equal: true`, the four Rick Dangerous `./verify` `equal: true`, `REBUILD-IDENTICAL` over two
`scripts/build-emutos-reversec.sh` runs, `src/TheST.Machine` diff empty.

## What the fourth sitting taught (in `references/emutos-source-names.md`)

- A jump-table switch (`do_viewmenu`) leaves no call edges in `uses()` — decode the signed-word
  table from the raw ROM and read each case.
- An earlier name can be wrong in the first slot: `0xE07144` was `ata_identify`, not the
  `ata_request_sense` its reused signature suggested.
- Header static-inline copies (`include/gemdos.h` `dos_sdta`) are rows with the header path.
- A `T` marker on string literals is recognised from the bytes; the merged view can start before
  it (`d_00E3E53E[78]`).
- Duplicate source names in two objects take the emitter's address-order suffix
  (`_bios_conws` / `_bios_conws_2`); `TryFunctionName` returns the raw base name for both.
- Adding signatures with `in` parameters grows the byte-view counts — re-measure every pinned count.
