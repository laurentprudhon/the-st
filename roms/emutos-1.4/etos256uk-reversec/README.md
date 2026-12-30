# EmuTOS 1.4 (UK, 256 KB) — reversible C project

The shipped reversible C of the operating system the emulator boots: `src/statements.c`'s
statements and `decl/declarations.c`'s placed data are carried together in `project.json` (the
project document: manifest, declarations, statements, census) and its gzip `project.json.gz` (the
copy embedded in `TheST.Emulator` for the debugger's `debug-emutos` projection).

| file | what it is | bytes |
|---|---|---:|
| `project.json` | the project document in the v2 notation (manifest + declarations + statements + census), sha256 `cc86567fdf7e6c905bee033431039b6133b5597e6c7e16fad07a136133debe32` | 3 977 948 |
| `project.json.gz` | deterministic gzip of `project.json` (mtime 0), sha256 `04b071e56301e86a9689caed00f5acfb3caa199c0ec0151d20343c963c787746`, embedded as `TheST.Emulator.emutos-1.4-reversec.json.gz` | 842 495 |
| `LICENSE.txt` | EmuTOS's own GPL-2 text, verbatim (`roms/emutos-1.4/LICENSE.txt`) | 17 987 |
| `verify` | one command: `analysis-cli compile --verify project.json` | 285 |
| `guide/` | the EmuTOS book, 14 chapters — first steps for a new reader, the machine's silicon, then what the EmuTOS functions do — plus `guide/schemas/` (22 SVG diagrams of the structures and code paths; `guide/README.md`) | — |

## Provenance and the verified facts

- Image: `roms/emutos-1.4/etos256uk.img`, 262 144 bytes, sha256
  `3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0`, based at `0x00E00000`
  (its own `.sym` puts `__text` and `startup.o` at `0x00E00000`, `_main` at `0x00E00030`; its first
  word `602E` is `bra.s` to `_main`). The image is not a PRG: it has no 28-byte GEMDOS header, no
  DATA segment, no symbols appended and no relocation stream. Its first 28 bytes are its own
  start-up code and vector words, decompiled like every other byte; the manifest carries the whole
  image and `compile --verify` compares the rebuilt 262 144 bytes as one `image` segment.
- Names: `roms/emutos-1.4/etos256uk.sym` (1 695 rows; 1 199 in the image range, the rest RAM
  sysvars below `0x00E00000`) — a `T` row inside the image seeds code, a symbol at a recovered
  function entry names the function, a `D` row names the data piece at its address; RAM sysvars
  seed and name nothing in the image. 1 019 of the 1 199 image rows resolved to a recovered
  function entry or data piece; names that are not C identifiers (object-name markers such as
  `startup.o`) are skipped, and the start-up stub's installed handlers at `0xE00074` and `0xE00088`
  are recovered from its `move.l #handler,vector` instructions (the `.S` sources' local labels
  `vbr_ok` and `not_falcon` name them, `_vbr_ok`/`_not_falcon`; the symbol table carries no row).
- The machine's vocabulary: the declarations open with the generated machine block — the
  registers (`d0l`…, `sp`, `sr`), then 14 enums (272 enumerators) generated from the S7 catalogue
  (`src/TheST.Emulator/Analysis/Annotations/HardwareRegisters.cs`, `VectorTable.cs`): every
  `HardwareRegisters` row and its 68000 address (`HW_*`), the 16 palette words and 16 blitter
  halftone words, every interrupt vector slot (`VEC_*`), the PSG register numbers, the 16 MFP
  sources, the MFP register offsets, and the documented value sets (shifter mode, video sync,
  MFP timer prescaler, DMA sample rate/mono, ACIA control, GPIP bits, blitter control, MFP VR,
  trap numbers). The catalogue is the vocabulary — every register row is declared whether or not
  EmuTOS touches it, so any reversible-C program can write the machine's names.
- EmuTOS's own vocabulary (#614, #625, #636): beside the machine block the declarations carry seven
  enums derived from `roms/emutos-1.4/src` — `CookieTag` (the 19 `COOKIE_*` tags of `include/cookie.h`),
  `MachineId` (`MCH_*`) and `VideoId` (`VDO_*`), `MemoryValidityMagic` (`MEMVALID_MAGIC`,
  `RESVALID_MAGIC`, `MEMVAL2_MAGIC`, `MEMVAL3_MAGIC` from `tosvars.ld`), `Trap2Opcode`
  (`TRAP2_VDI_OPCODE`, `TRAP2_AES_OPCODE`, `TRAP2_AES_TRAP_OPCODE` from `vdi/vdi_asm.S`,
  `aes/gemdosif.S`, `aes/gsx2.c`), `TosSysvar` (82 fixed low-memory addresses `tosvars.ld`
  names, `_proc_lives` `0x380` … `_pmmutree` `0x700`, each the linker symbol without its leading
  underscore and upper-cased: `MEMVALID` `0x420`, `RESVALID` `0x426`, `RESVECTOR` `0x42A`,
  `V_BAS_AD` `0x44E`, `P_COOKIES` `0x5A0`; `0x400` carries two symbols, `sysvars_start` and
  `_etv_timer`, so it stays ambiguous and keeps its raw number) and `LineAVar` (the 112
  single-label addresses of the Line-A block in `bios/lineavars.S`, which fixes no address:
  the `.ds` sizes accumulate from the base `_v_planes` `0x20C6`, cross-checked against the `.sym`'s
  116 B symbols over 112 addresses and the source's own offset comments; 117 labelled addresses /
  122 labels, the 5 two-label ones — `0x1D6E`, `0x1E6C`, `0x20C6`, `0x20CA` and the unused
  `0x1F7C` — stay raw, so `V_REZ_HZ` `0x20BA`, `V_LIN_WR` `0x20C8`, `INTIN` `0x20CE`,
  `SEEDABORT` `0x213C`). The statements use them where the value is unambiguous: 19
  cookie-tag references, 7 memory-validity references, 6 `TRAP #2`
  opcode references, 3 machine/video cookie values, 69 of the sysvar names across 267
  statements (268 references: `d0 = *(u32*)RESVECTOR;`, `(*(u16*)VBLSEM)--;`,
  `d4 = *(u32*)abs_l(DSKBUFP);`, `pea(PROC_LIVES);`) and 104 of the 112 Line-A names across 642
  statements (647 references, all `abs_l(…)`: `d4 = *(u16*)abs_l(V_REZ_HZ);`,
  `move_l(*(u32*)abs_l(V_BAS_AD), *(u32*)abs_l(V_CUR_AD));`) — each kept only where the compiler's
  own lowering reproduces the instruction's words, in the address positions the notation has (a
  cast, `abs_l(…)`, `pea(…)`, `lea(…)`); a hex number equal to such an address in a value position
  stays a number. They are generated with the parameter table by `scripts/derive-emutos-source.py`
  into `EmutosSourceNames.cs`.
- Typed data the ROM carries: `struct FontHead` (EmuTOS's own font header, 90 bytes packed) with
  the three placed font headers `_fnt_st_6x6`, `_fnt_st_8x8`, `_fnt_st_8x16`; the two
  `u16[258]` character-offset tables `_off_6x6_table` and `_off_8x8_table`; and
  `u8 _version[4]` (`"1.4\0"`). Those four symbols are spelled `T` in the `.sym` (the whole ROM is
  one text section) and were previously decoded as bogus one- or two-instruction functions; the v2
  emitter knows their addresses from `EmutosRomData` and declares them as views. The same table
  carries the data EmuTOS's source names: `u16 bios_ent` (12), `u32 bios_vecs[12]`,
  `u16 xbios_ent` (142), `u32 xbios_vecs[142]`, and the UK keyboard record `struct KeyTbl
  _keytbl_uk @ 0x00E03F2E` (30 bytes, `bios/ikbd.h`) with its three 128-byte scan-code tables
  `_keytbl_uk_norm`/`_shft`/`_caps` and three 1-byte alternates.
- The data the source names that the symbol table does not (#622 item 5). `EmutosRomData` carries
  the objects the EmuTOS 1.4 source defines and the `.sym` has no row for, each verified against
  the source tree by `scripts/census-emutos-unknown.py`: the three font glyph tables
  `u16 fnt_st_6x6_dat_table[576]` / `fnt_st_8x8_dat_table[1023]` / `fnt_st_8x16_dat_table[2048]`
  (`bios/fnt_st_*.c:14 static const UWORD dat_table[]`, word for word; each followed by a two-byte
  `d_` tail that is the next object's first word), the four character-handler dispatch tables
  `bconstat_init`/`bconin_init`/`bcostat_init`/`bconout_init[8]` (`bios/chardev.c:30`, the
  pointers equal the `.sym` addresses of the handlers in source order), the three VDI blit tables
  `solo_tab[4]`/`frag_tab[32]`/`log_op[16]` (`vdi/vdi_blit.S:1019`, `1031`, `1127`; the pointer
  order follows the labels' definition order), the OS header words `u32 reseth` and `u32 os_magic`
  (`bios/startup.S:82`, `94`: `_main`, `_ui_mupb`) and the NatFeat cookie record
  `struct NatFeatCookie _natfeat_cookie` (`bios/natfeat.S:73-76`, `bios/natfeat.h:16`: magic
  `0x20021021` and the two stub pointers `nfID`/`nfCall`; #654 replaced the two `u32` words with
  the 12-byte struct and stopped the `T` row seeding a bogus two-statement function), and
  EmuCON2's `struct Command cmdtable[22]` (`cli/cmdint.c:140`: 21 commands and
  the end marker, 20 bytes a row) with its twenty-two `u32 help_*[N]` arrays (`cli/cmdint.c:72-131`:
  the string addresses and the NULL terminator). The piece census: 483 placed pieces, extent
  89 372 (= 262 144 − 172 772, 0 overlap, 0 gap) = **55 named** (15 839 B) + **428 `d_` views**
  (73 533 B). The `d_` views by content: 295 pieces / 69 446 B mixed code-like or index data,
  81 pieces / 3 980 B printable, 52 pieces / 107 B zero fill, and no in-image pointer table is
  left. 5 291 `L_` branch-target labels stay generated: none sits at a `.sym` address.
  `scripts/census-emutos-unknown.py` prints the census and exits 1 when a pinned number moves.
- The data `T` rows that are not code (#714, and the cmdparse.o marker in #690). `EmutosRomData`
  stops six `T` seeds whose bytes are data: the string literal `" "` (`bios/initinfo.c:66`) at
  `0x00E08C98`, the NatFeat name table `NF_NAME`, `NF_STDERR`, `XHDI`, `NF_SHUTDOWN`, `BOOTSTRAP`,
  `NF_CONFIG` (`bios/natfeats.c:37-42`) at `0x00E0A580`, the empty icon text word the built-in icon
  blocks share at `0x00E3AC28`, the three `cli/cmdparse.c` message literals `"more than one
  redirection"`, `"no filename for redirection"`, `"error in quoted field"` (`cmdparse.c:29/62/68`)
  at `0x00E3E540` (the `cmdparse.o` marker) and the zero tail after `__etext` to the 256 KB image
  end at `0x00E3EC38` — five data-only sites that stay `d_` views (the tail takes the `D` row's
  name, `u8 __data[5064]`) — and declares the GEM memory usage parameters block `struct GemMupb
  _ui_mupb @ 0x00E3EC2C` (`bios/endrom.c:26`, `include/biosdefs.h:36`: magic `0x87654321`, `gm_end`
  `_end_os_stram`, `gm_init` `_ui_start`; a fifth ROM struct beside
  `FontHead`/`KeyTbl`/`Command`/`NatFeatCookie`). The six heads — `sub_00E08C98`, `sub_00E0A580`,
  `sub_00E3AC28`, `sub_00E3E540`, `_ui_mupb`, `__etext` (1 266 `ori.b #$00,d0` over the zeros) —
  are gone; a name-based filter was rejected because the markers on real code (`processor.o`,
  `ide.o`, …) must still seed.
- Census: 53 218 instructions (tier 1 24 515, tier 2 28 218, tier 3 485: 90 OS-call sugars over
  440 instructions and 45 machine idioms over 45) in 52 868 statements and 1 276 recovered function
  entries; data 89 372 bytes (the complement of the 172 772 code bytes); 88 030 CFG bytes unknown
  (neither decoded code nor referenced data), listed with address and reason by
  `analysis-cli cfg roms/emutos-1.4/etos256uk.img --base 0x00e00000 --symbols
  roms/emutos-1.4/etos256uk.sym` (the stub's `movec` at `0xE00070` is not a 68000 instruction).
  189 hardware-register operands and 41 vector-install slots are named by the vocabulary
  (`HW_*`, `VEC_*`).
- Register-alias locals (#595): 1 873 single-width data-register pairs (937 word, 850 long, 86
  byte) in 943 functions gain one `u8|u16|u32 reg_dN @ dN;` declaration before their first mention
  and every mention in the function spells the name (push/pop and index mentions included); a
  register at two widths, a mention of unknown width, or a named lowering the compiler refuses (the
  dynamic bit register of `btst`/`bset`, 3 pairs) stays raw.
- Frameless functions (#604), source names (#614), the third pass (#618), the fourth pass
  (#622), the fifth pass (#623), the notation pass (#624), the residue pass (#690), the
  stack-delta pass (#724), the cross-run pass (#729) and the sixth residue sitting: 94 function heads carry 140 `out`/`inout`
  parameters at their entry-relative stack slots, 23 carry a read-only `in` parameter (25 `in`
  parameters, 27 `<param>_b<k>` byte views), and 1 903 body slot locals are declared at first use;
  2 043 stack-slot declarations in all. The emitter tracks the stack-pointer offset along the
  run's own edges — a branch target and the fall-through — across
  `push`/`pop`/`addq`/`lea`/`pea`/`link`/`movem` (#724, `SpDeltaFlow`; the compiler lowers a
  declared slot by the same table), so an argument read as `14(sp)` after two pushes is rebased to
  its entry offset and a block reached by a branch after an `rts` starts at the delta that branch
  carries; a join of two different deltas leaves the offset unknown, and since #729 one
  whole-image fixpoint carries it across the runs' edges too (a shared tail's interior block and
  every `<owner>_cont` continuation, head-relative to the continuation's own base). 1 788 of the
  1 903 slot locals (and 123 of the 140 head parameters named at their own width) carry a name — the
  parameter name of EmuTOS's own C
  signature (`_mfpint(inout u16 num @ sp + 4)`, its handler local `u32 vector @ sp + 6;`,
  `_xmalloc`'s `u32 amount @ sp + 4;`, `_super`'s `cx` and `pcrys_blk` at `a6 + 8`/`+ 10`) or a
  byte view of one (#624: 27 slots named `<param>_b<k>`, the parameter declared in the head, e.g.
  `_set_dma_addr(in u32 addr @ sp + 4)` with `u8 addr_b1 @ sp + 5;` …; a 1-byte parameter is
  passed in a 2-byte promoted slot, `b_b1 @ sp + 5`) — and the 32 locals whose source parameter is
  called `x`, `n` or `c` take that name now that the flag letters are ordinary identifiers
  (#624). The
  generator reads 1 132 C function signatures from the tracked tree (893 symbol-named functions
  plus 239 static matches; 1 981 parameter rows) and 8 continuation slot rows. #618 fixed the signature reader (brace on the
  next line, typedef'd types, variadic parameters, implicit `int`), names a source parameter
  whose width is one of two widths sharing a slot (`_disk_rw`'s `rw` and `count`), and leaves a
  sub-word view inside a named parameter raw. #622 read
  the last unread signature, the function-pointer return
  `LONG (*lookup_builtin(WORD argc, char **argv))(WORD, char **)` (`cli/cmdint.c:168`), and named
  its two arguments. #623 matched 79 more `sub_` heads: 62 by stack slots, the functions their
  body calls (through same-file inlines and the source macros), referenced data symbols and
  string literals, unique across the 1.4 tree; 3 resolved through a matched caller's callees;
  14 the emitted copies of `include/string.h`'s static inline `strcpy` (byte-copy loop, two
  pointer slots). #690 named 45 more heads: 29 on a deeper evidence pass (complete bodies,
  macro-expanded calls and data, OS-call sugars, distinctive constants and instruction shape, the
  compiler's constant-propagation copies of `get_fdc_reg` and `fdc_start_dma_read` included) —
  the clock's BCD helpers and `_monstersetdt`, the floppy driver's `_switch_density`,
  `_convert_drive_and_side`, `_set_fdc_reg`, `_get_fdc_reg`, `_fdc_start_dma_read`, `_dummy_seek`,
  `_set_track`, `_decode_error`, the conout cell helpers, the VDI and AES helpers (`_vdi2ste`,
  `_get_color`, `_trnsfont`, `_calc_width`, `_ev_rets`, `_get_sub`, `_w_nilit`) and `_nop` — and
  the 16 object-scoped candidates accepted by the owner's ruling (unique inside the object's `.c`
  source at the evidence depth): `_fdc_start_dma_write`, `_ata_request_sense`, `_create_chain`,
  `_find_mpb`, `_build_vwk_chain`, `_hwblit_raster`, `_setup_width_height`, `_make_header`,
  `_path_changed`, `_select_drive`, `_gsx_xline`, `_gr_setup`, `_menu_fixup`, `_fl_free`,
  `_build_selected_path`, `_get_key`. A third sitting named 61 more, read body by body against
  the source: 26 assembly `.S` local labels matched by their source order between the global
  symbols and the instruction shape (`_vbr_ok`, `_not_falcon`, `_cache_done`, `_not_68030`,
  `_resetvec`, `_call_bzero_a0_a1`, `_bus_detected`, `_sync_data_cache`, `_detect_cpu`,
  `_detect_fpu`, `_buggy_jit_save_registers_before_bus_error`, `_any_vec`, `_emulate_movep`,
  `_movep_write_byte`, `_movep_read_byte`, `_movep_check_prot`, `_fail_natfeat`, `_fix_trap`,
  `_scrn_clip`, `_p1_update`, `_bit_blt`, `_get_fringe`, `_s_xy2addr`, `_d_xy2addr`, `_norm_blt`,
  `_call_err`) and 35 static C functions (the seven `gemwmlib` helpers `w_setup`, `w_getxptr`,
  `w_setsize`, `w_setcolor`, `get_pwin`, `w_obadd`, `w_adjust`; the `ide` driver's
  `ide_device_type`, `wait_for_not_BSY`, `ide_put_data`, `get_disk_size`, `wait_for_not_BSY_not_DRQ`,
  `set_cylinder`, `ide_select_device`, `ide_read`; `initinfo`'s `set_margin`, `pair_start`,
  `pair_end`, `set_line`; `gemrslib`'s `get_ciconblkptr` and `rs_sglobe`; `bdosmain`'s `xgetver`
  and `freetree`; `gembind`'s `gem_if0` and `gem_if`; `dmasound`'s `write_microwire`; `deskapp`'s
  `app_revit`; `deskins`' `install_window_icon`; `gemshlib`'s `set_default_desktop`; `vdi_gdp`'s
  `Isin`; `vdi_text`'s `act_siz`; `vdi_textblit`'s `scaleup`; `gemgsxif`'s `gsx_setmb`; `fsdir`'s
  `namlen` and `contains_wildcard_characters`). The four
  twin pairs resolved to distinct functions by their bodies (`_ide_device_type`/`_get_disk_size`,
  `_get_ciconblkptr`/`_rs_sglobe`, `_w_getxptr`/`_w_adjust`, `_gem_if0`/`_gem_if`), and
  `0xE040D0`'s `byteswap` lead stayed rejected — its body is `VALID_PARTITION`. A fourth sitting
  named the last 55 C-object heads body by body: the IDE driver's remaining five
  (`_check_interface_magic`, `_check_lun_and_zeroes`, `_ata_request_sense`, `_ide_rw_start`,
  `_handle_atapi_device`, with `_ata_identify` corrected from the earlier row), the console
  (`_getch`, `_constat`), serport (`_put_iorecbuf`, `_get_iorecbuf`, `_write_scc`), ikbd
  (`_handle_mouse_mode`, `_convert_scancode`), disk (`_VALID_PARTITION`, `_internal_inquire`), fsdir
  (`_dopath`, `_match`), the desk cluster (`deskdir`'s `_user_abort`, `_item_exists`, `_d_dofdel`,
  `_d_dofcopy`, `_d_dofileren`; `desksupp`'s `_bios_conis`, `_bios_conout`, `_bios_conws`,
  `_user_input`, `_file_exists`; `deskins`' `_ins_posdisk`, `_insert_icon`; `deskmain`'s
  `_do_viewmenu`; `deskact`'s `_gr_extent`; `deskapp`'s `_setup_iconblks`), the VDI and AES helpers
  (`_set_color`, `_bios_conws`, `_crunch_queue`, `_pixelread`, `_gchr_key`, `_set_mouse_form`,
  `_dis_cur`, `_bit_blt`, `_get_drive`, `_bb_set`, `_readfile`, `_find_pos`, `_sh_draw`), the
  system helpers (`_icd_clock_begin`, `_unlink_mdblock`, `_pgfix01`, `_usrio`, `_atari_setphys`,
  `_numconv`, `_sprintf_outc`, `_getjar`, `_get_nflops`, `_replace_line`) and the header
  static-inline copy `include/gemdos.h` `dos_sdta` at `0xE2FC30`. Every `sub_` head now carries a
  source name; 115 body slots keep the positional `arg_XX` name: the #623 residue less the 32
  flag-named and 23 byte-view slots #624 named, the 45 heads #690 named, the 61 of the third
  sitting, the 55 of the fourth, the 10 of the fifth (seven owner parameters reached through a
  continuation branch at a fixed stack delta — `_ata_request_sense_cont`'s `buflen`/`buffer`,
  `_flopfmt_cont`'s `track`/`side`, `_fs_input_cont`'s `pisel`/`pbutton`, `_ob_sst_cont`'s `pth` —
  and three inline-header rows read from the object's own `.c` definition: `_set_ctrl`/`_get_ctrl`'s
  `pt`, `_set_all_files`'s `target`; `_ide_rw_cont`'s `count` is a named head parameter, 123 of
  140), the `_gsx_xline` slot that #729 moved back to its source type (`ptscount`) and the 7 of the
  sixth sitting (three assembly entries with a C prototype — `_run_calibration`'s `loopcount`,
  `_psetup`'s `p`/`codevalue`, `_normal_blit`'s `vars`/`src`/`dst` — and the clone `_find_pos`'s
  folded `pos`)
  (assembly functions without a C signature, continuation bodies —
  a run that starts after a gap is named after the function that branches into it, `<owner>_cont`,
  a second continuation of one function being `<owner>_cont_2` — and accesses beyond the parameters
  or in named functions). 239 unnamed static C functions and 26 assembly labels carry their source
  names (`_flopcmd`, `_vkprintf`, `_just_draw`, `_menu_select`, `_win_blt`, `_execute`, `_flopio`,
  `_iorec`, …). The 142 continuation heads take their owner's name (proven by the branch site in
  the project; `scripts/check-emutos-continuations.py`); 2 `run_` heads remain, shared tails
  reached from more than one function (`run_00E0BEFE`, `run_00E1B476`): with `_aestrap` and every
  `sub_` head source-named, 2 generated names remain (the two `run_` tails). 20 `MCH_`/`VDO_`
  references spell the machine-type comparisons from `bios/machine.c`,
  `bios/bios.c`, `bios/serport.c`, `bios/sound.c`, `bios/memory2.c`, `bios/floppy.c` and
  `cli/cmdmain.c`. 557 raw `(sp + 0x..)` accesses remain where the stack pointer's motion is not
  statically known (a computed adjustment, an `unlk`), where the slot lands inside the 4-byte
  return-address frame, or where the access width clashes with a named parameter, down from 1 863;
  #729 gave back `_ide_rw`'s `count`/`need_byteswap`, `_gsx_xline`'s `ptscount`, `_ata_identify`'s
  `dev` and `_ide_rw_cont`'s three head parameters; #724 named `_fm_keybd`'s
  `pnew_obj` at `sp + 14` (the block after the `rts` at `0xE2077C`) and moved the five
  `_disk_inquire` parameters from `out arg_14..arg_22 @ sp + 20..34` to `inout unit/blocksize/`
  `deviceflags/productname/stringlen @ sp + 4/6/10/14/18`, `_linea_blit`'s `info` and
  `_gsx_graphic`'s `tographic` to `inout @ sp + 4`; since #729 a block entered only from another
  run takes the caller's delta (a shared tail's interior block, a continuation's head as its base
  and an interior block head-relative to it), so `_ide_rw`'s blocks reached from `_ide_rw_cont`'s
  branch at `0xE07BF8` name their slots again.
- Round trip: `analysis-cli compile --verify project.json` exits 0, `equal: true`, the rebuilt
  image's sha256 is `3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0` (the
  image's). Two decompiles are byte-identical; a statement changed in the project is reported at
  its address with the expected and actual words.

## Rebuilding

`scripts/build-emutos-reversec.sh` regenerates `project.json`, `project.json.gz` and `LICENSE.txt`
from the ROM and its `.sym`/`.src` (`analysis-cli` built, python3): rebuilds are byte-identical
(`git diff --exit-code`). `scripts/derive-emutos-source.py` regenerates `EmutosSourceNames.cs`
(the parameter table, the seven source-derived enums, the low-memory sysvar and Line-A tables, the
function rename and the constant rewrites) from the tracked EmuTOS source tree and `.sym`/`.src`; the generated file is committed
and `check-machine-vocabulary` grades it against the source tree. The decompile runs on the v2 emitter (`decompile` since #553); the
legacy emitter and `--notation old` were deleted by the #669 contraction (`design/analysis-toolchain.md`
§5.5.13). `README.md`, `verify` and
`guide/` (the 22 SVG diagrams in `guide/schemas/` included) are documentation and the gate, not generated.
`scripts/check-emutos-continuations.py` is the continuation witness over `project.json`: it prints
the 142 `<owner>_cont` heads with the branch sites that prove their owner and the 2 shared `run_`
tails, exiting 1 on any unowned continuation. `scripts/census-emutos-unknown.py` is the residue
census: the CFG's unknown ranges by reason, the piece census and the content classes of the `d_`
views, the source-named pieces re-read from the EmuTOS source tree, the ranges attributed to their
object file, the printable runs matched against the source (587 runs of >= 6 printable bytes in the
unknown ranges, 196 matching nothing in the 406 `.c`/`.h`/`.S`/`.rsc` files) and the label counts —
each number pinned, exit 1 on drift.

The debugger resolves a PC through this project with the seam's `debug-emutos` projection
(`design/analysis-toolchain.md` §8): `{"function":…, "line":…, "address":…, "statement":…}` — one address per statement and one line per statement, the line in
`project.json`'s `statements` (i.e. `src/statements.c` when the project is unpacked with `init`).

## Licence

EmuTOS 1.4 is **GNU GPL v2** (`LICENSE.txt`, from the EmuTOS source archive); this project derived
from its image inherits GPL-2 and stays under it (the owner's ruling, 2026-12-20: *the reversible
C version should stay under GPL v2*). The 18 PAL images and their `.sym`/`.src` are GPL-2 as well
(`roms/README.md`); the `original.image` hex in the manifest is the image itself.
