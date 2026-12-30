# 12 — Open questions

A reading of an operating system's code is never finished. This chapter is the list of what is
settled, what is not, and where a reader can check either.

## What is settled

- **The bytes.** The reversible C compiles back to the 262 144-byte image, `equal: true`, its
  SHA-256 the image's own. Every statement in this book is a statement of that project.
- **The names of the hardware.** All 89 catalogue register rows, the sixteen palette and sixteen
  blitter halftone words, the vector slots, the PSG and MFP tables and the value sets are declared
  in the machine block, whether or not EmuTOS touches them; the statements spell 189 hardware
  operands and 41 vector slots through those names.
- **The ROM's typed data.** `struct FontHead` and the three placed system fonts, the two 258-word
  offset tables and the version string are declared as views at their addresses, not decoded as
  code. The same holds for the UK keyboard record: `struct KeyTbl _keytbl_uk` and its six tables
  (`bios/ikbd.h`), and for the two dispatch tables and their count words (`bios_vecs`,
  `xbios_vecs`, `bios_ent`, `xbios_ent`). Since #622 the same table carries the data EmuTOS's
  source names and the symbol table does not: the three font glyph tables (`fnt_st_6x6_dat_table`,
  `fnt_st_8x8_dat_table`, `fnt_st_8x16_dat_table`, `bios/fnt_st_*.c`), the four character-handler
  dispatch tables (`bconstat_init`, `bconin_init`, `bcostat_init`, `bconout_init`,
  `bios/chardev.c`), the three VDI blit tables (`solo_tab`, `frag_tab`, `log_op`,
  `vdi/vdi_blit.S`), the OS header words `reseth` and `os_magic` (`bios/startup.S`), the NatFeat
  cookie record `struct NatFeatCookie _natfeat_cookie` (`bios/natfeat.S`, `bios/natfeat.h`:
  magic `0x20021021`, `nfID`, `nfCall`; since #654 the `T` row is a typed record, not a function),
  and EmuCON2's `struct Command cmdtable[22]` with its twenty-two `help_cat` … `help_wrap` arrays
  (`cli/cmdint.c`). The placed data is 483 pieces over 89 372 bytes: 55 named (15 839 bytes) and
  428 `d_…` views (73 533 bytes), no overlap and no gap.
- **The shape of the code.** 1 276 functions, 52 868 statements, 53 218 instructions; the trap
  entries, the two dispatch tables, the boot sequence and the VBL path are recovered and quoted.
- **The stack arguments.** EmuTOS 1.4 is compiled without frame pointers, and the emitter tracks
  the stack pointer's offset through each function and names the argument slots it recognises
  at their entry-relative positions: 94 function heads carry 140 `out`/`inout` parameters and
  1 903 read-only slot locals are declared at first use. Since #623, 1 788 of those slots carry
  the parameter name from EmuTOS's own C signature (`_mfpint(inout u16 num @ sp + 4)`, `_xmalloc`'s
  `u32 amount @ sp + 4;`); #624 adds 27 byte views named `<param>_b<k>` (with the parameter itself
  declared in the head: `_set_dma_addr(in u32 addr @ sp + 4)` with `u8 addr_b1 @ sp + 5;`) and the
  32 slots whose source parameter is called `x`, `n` or `c`, and #690 adds 45 heads (29 on the
  deeper matcher, 16 accepted on the owner's translation-unit ruling) and a third sitting adds 61
  heads (26 `.S` local labels matched by source order and instruction shape, 35 static C functions
  read body by body), and a fourth sitting adds the last 55 C-object heads (the `_dos_sdta` header
  inline copy and the constant-propagation clones `_find_pos`/`_set_mouse_form` included) — so 1 788
  carry a name and 115 keep the positional `arg_XX` form (three assembly entries with a C prototype
  and the folded `_find_pos` clone took theirs in #690's sixth sitting; the stack-delta pass, #724, moved
  a block after an `rts` to its branch's own delta; the cross-run pass, #729, carried the offset
  across a run's boundary, naming `_ide_rw`'s `count` and `need_byteswap`, `_gsx_xline`'s
  `ptscount`, `_ata_identify`'s `dev` and three `_ide_rw_cont` head parameters). #618 raised the count from
  1 200 by fixing the signature reader (35 functions whose brace is on the next line, typedef'd
  types, variadic parameters, implicit `int`), handling a source parameter whose width is one of
  two widths sharing the slot, and matching 25 static C functions to their source by stack
  signature and named calls (`_just_draw`, `_menu_select`, `_win_blt`, `_execute`, …). #623
  matched 79 more sub_ heads — 62 tree-unique static C functions on their stack slots, call
  sets (through inlined statics and source macros), data symbols and strings, 3 through a matched
  caller's callees, and 14 emitted copies of the static inline `strcpy` of `include/string.h`.
- **The source-named constants.** `CookieTag`, `MachineId`, `VideoId`, `MemoryValidityMagic`,
  `Trap2Opcode`, `TosSysvar` and `LineAVar` are enums in the declarations, derived from
  `include/cookie.h`, `tosvars.ld`, `bios/lineavars.S` and the trap entries; the statements spell
  the cookie writes, the memory-validity
  checks, the `TRAP #2` opcode tests and the low-memory system-variable and Line-A addresses with those names
  (chapter 11), and 20 `MCH_`/`VDO_` comparisons spell the machine and video type tests (`MCH_STE`,
  `MCH_MSTE`, `MCH_TT`, `MCH_FALCON`, `VDO_STE`, …). The unnamed entry
  at `0x00E1ECF8` is `_aestrap`, the `TRAP #2` AES entry of `aes/gemdosif.S`; 25 static C
  functions matched by signature and calls took their source names too (`_flopcmd`, `_just_draw`,
  `_menu_select`, `_win_blt`, `_execute`, …).
- **The book's citations.** Every name and address quoted here exists in the project: the guide is
  checked by `analysis-cli check-citations`, zero unresolved rows.


![The residue, measured](schemas/20-residue-census.svg)

*Figure 12.1 — the body stack-slot declarations and what the 115 positional slots are; the 2 generated function names (the shared run_ tails) beside them.*

## What is not settled

- **The unknown bytes.** 88 030 bytes of the image are neither decoded as code nor referenced as
  data — the CFG's `unknownRanges` list them one by one (the `cfg` verb's own listing: 439 ranges,
  82 934 bytes; the 5 096-byte difference is the data-spelled `T` rows the decompiler does not
  seed as code — the three font headers, the version string, the NatFeat cookie, the GEM_MUPB
  record and the five data-only rows #714/#690 stopped: the string literal at `0x00E08C98`, the
  NatFeat name table at `0x00E0A580`, the icon text word at `0x00E3AC28`, the `cli/cmdparse.c`
  message literals behind the `cmdparse.o` marker (a 78-byte d_ view) and the zero tail at
  `0x00E3EC38` — while the `cfg` verb seeds every `T` row). "Unknown" is reachability, not an
  undeclared byte: every one of the 89 372 non-code bytes sits in a placed declaration — 483
  pieces, 55 named (15 839 bytes) and 428 `d_…` views (73 533 bytes), no overlap and no gap. Grouped by the
  nearest `.sym` object marker, 126 object files carry unknown bytes and the largest twelve hold
  48 027 of them (58 %): `desk_rsc.o` 13 754 bytes (the desktop's resource and message text),
  `cmdint.o` 8 258 (the CLI's strings and help), `gem_rsc.o` 4 264 (AES resource text after
  `_gem_rsc_fixit`), the two font glyph sets (`fnt_st_8x16.o` 4 180, `fnt_st_8x8.o` 2 132),
  `nova.o` 3 652 (NOVA graphics-card code for hardware the ST does not have), `deskins.o` 2 195,
  `icons.o` 2 192 (icon blocks), `gemsuper.o` 2 174 (AES dispatch tables), `deskmain.o` 1 910,
  `deskapp.o` 1 714, `vdi_gdp.o` 1 602. By content, the `d_…` views are 295 pieces (69 446 bytes)
  of unreached code, index data and resource blocks, 81 pieces (3 980 bytes) of printable string
  literals and 52 pieces (107 bytes) of zero fill; no in-image pointer table is left, because the
  tables the source names are named (chapter 11). The string literals carry no source name: of
  the 587 printable runs of six bytes or more inside the unknown ranges (11 224 characters), 196
  match nothing in the 406 EmuTOS source files and the rest resolve to a file, not to a symbol.
  `scripts/census-emutos-unknown.py` states every predicate and prints the census; it exits 1
  when a number moves. What remains of the residue is attributed, not named: the generated `.rsc`
  resource blocks (`desk_rsc.o`, `gem_rsc.o`), the unreached code (`nova.o`, `vdi_gdp.o`, the
  printer, serial, SCC and MIDI paths) and the unmatched literals.
- **Unnamed functions.** 61 of the recovered function entries have generated names — 59
  sub_… entries and 2 run_… entries — rather than a symbol: they are code the CFG reached through
  an address in a data table, a jump or a branch, not through the `.sym`. 184 static C
  functions and 26 assembly `.S` local labels matched in #618/#623/#690 and the residue pass
  took their source names (`_just_draw`, `_win_blt`, `_execute`, `_flopio`, `_iorec`, `_vbr_ok`,
  `_call_err`, `_p1_update`, …); the rest are static C functions or assembly local entries with
  no symbol the build carries. #623 named 79 of them (62 tree-unique on slots and calls, 3
  through a matched caller, 14 `strcpy` inline copies), #690 named 45 more — 29 on a deeper
  evidence pass (complete bodies, macro-expanded calls and data, OS-call sugars, distinctive
  constants and instruction shape, the compiler's
  `_get_fdc_reg`/`_fdc_start_dma_read` constant-propagation copies) and 16 object-scoped
  candidates accepted on the owner's translation-unit ruling — and the residue pass named 61
  more: 26 `.S` local labels matched by source order between the globals and the instruction
  shape, and 35 static C functions read body by body (the `gemwmlib` helpers, the `ide` driver,
  `initinfo`, `fsdir`, `gemrslib`, `bdosmain`, `gembind`, `dmasound`, `deskapp`, `deskins`,
  `gemshlib`, vdi_gdp, vdi_text, vdi_textblit, gemgsxif).
  the fourth sitting names the last 55 C-object heads (the IDE driver's remaining five, the desk
  cluster, the VDI/AES and system helpers, the `_dos_sdta` inline copy and the propagation clones
  `_find_pos`/`_set_mouse_form`), and the `cmdparse.o` marker on the `cli/cmdparse.c` message
  literals stops seeding code — no sub_ head remains. The three
  `T`-typed object-name markers on rodata at `0xE08C98`, `0xE0A580` and `0xE3AC28` (a two-byte
  string, a name table, a word ahead of an icon block) stopped seeding code in #714, with the
  `GEM_MUPB` record at `0x00E3EC2C` and the zero tail at `0x00E3EC38`; a sixth marker, `cmdparse.o`
  on `cli/cmdparse.c`'s message literals (the head starts 2 bytes into that view), stopped in #690. The 142 continuation
  heads — runs that start after a gap (a table or an unknown span) — carry their owner's name
  since #622 (`_main_cont`, `meminit_cont`, `_settime_cont`; a second continuation of one
  function is `<owner>_cont_2`), the owner being the function whose branch reaches the run, read
  from the project itself (`scripts/check-emutos-continuations.py`). The 2 remaining run_ heads
  are shared tails reached from more than one function — `run_00E0BEFE` from `_vt52_init`'s
  continuation and `_cursor_off`, `run_00E1B476` from `_cur_replace`, `_linea_hide_mouse`,
  `_vdi_v_hide_c` and `_vdi_v_locator` — so they have no single owner and no owner name.
- **Generated labels.** 5 291 branch targets keep the emitter's `L_…` names; none of them sits
  at a `.sym` address (a `T` row there would have named the entry), so no label is a
  source-named loop or branch target. Naming them is a reading of the surrounding code, not a
  machine fact; none of them is claimed here.
- **Stack slots the machine code does not settle.** 557 raw `(sp + 0x…)` accesses remain in the
  statements: a slot addressed after a stack pointer change the analysis cannot know statically
  (an `unlk`, a computed adjustment), or a word of the trap frame below `sp + 4` (the return
  address and the selector the processor pushed, not C arguments). They stay raw rather than
  guessed; a later pass can name the ones whose function's prologue it can follow.
- **The names of the arguments.** The 115 remaining `arg_XX` slots are positions, not meanings:
  59 belong to assembly entries (no C prototype), 44 to continuation bodies (`<owner>_cont`), and
  12 lie beyond the parameters or are runtime helpers, header inlines and width mismatches — the
  #623 residue less the slots #624, #690 and the later sittings named. Reading each body may still suggest a
  name; that is a later pass, not a machine fact. #622 read the last unread C signature
  (`LONG (*lookup_builtin(WORD argc, char **argv))(WORD, char **)`, `cli/cmdint.c:168`), which
  named `_lookup_builtin`'s two arguments; #624 gave the bare flag letters back to the program
  as ordinary identifiers (`x`, `n`, `c`, `v`, `z` are only flags as `sr.c`, `sr.v`, `sr.z`,
  `sr.n`, `sr.x`) and spelled a byte inside a parameter `<param>_b<k>` with the parameter
  declared in the head (`in u32 addr @ sp + 4`, its bytes `addr_b1`..`addr_b3`; a 1-byte
  parameter occupies a 2-byte promoted slot, so `u8 b @ sp + 4` has `b_b1 @ sp + 5`).
- **The low memory variables.** They are named since #625: the declarations carry `enum TosSysvar`
  — 82 names for the addresses `tosvars.ld` names once (the linker symbol without its leading
  underscore and upper-cased; `0x400` carries two symbols and keeps its raw number) — and the
  statements address them by those constants (`reg_d0 = *(u32*)RESVECTOR;`, `(*(u16*)VBLSEM)--;`,
  `*(u16*)abs_l(BOOTDEV) = d0;`), 69 of the 82 names used across 267 statements. The name is a
  constant, not a declared object: no byte is added to the rebuilt ROM, and the `tosvars.ld`
  symbol stays in the annotation beside each statement. The Line-A block (`lineavars.S`) is
  named the same way since #636: `enum LineAVar` carries 112 names accumulated from the block
  base `_v_planes` `$20C6` (the source fixes no address; its labels are offsets), 104 of them
  spelled across 642 statements (`reg_d4 = *(u16*)abs_l(V_REZ_HZ);`); the four addresses two labels
  share keep their raw number.
- **The guide's coverage.** Part II walks the main paths — boot, trap dispatch, BIOS, XBIOS,
  GEMDOS, the filesystem, VDI and AES — through the functions that carry the system's weight; the
  ROM also holds the printer, serial, RTC, SCC, MIDI and network-adjacent code (the Atari
  portfolio of interfaces EmuTOS reimplements) whose routines are named in the project but not
  narrated here.

## Where to look

- `roms/emutos-1.4/etos256uk-reversec/project.json` — the declarations and statements themselves;
  `README.md` beside it records the measured census, the hashes and the rebuild recipe.
- `roms/emutos-1.4/etos256uk.sym` and `.src` — EmuTOS's own symbol table and source-line map.
- `roms/emutos-1.4/src/` — the upstream EmuTOS 1.4 source tree (GPL-2).
- `analysis-cli` — `decompile`, `compile --verify`, `excerpt`, `check-citations`, `cfg`.

## What would close the gaps

The next sitting's work is in the order of value: seed the computed-pointer tables so the unknown
bytes become declarations and the unnamed functions get callers; name the recovered helpers where
the code's own strings and error messages identify them (`_desk_busy_on`, the printer and serial
routines); and extend this guide one chapter per chip the machine still has unread.
