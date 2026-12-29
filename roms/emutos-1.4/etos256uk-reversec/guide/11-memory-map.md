# 11 — The memory map

This is the one chapter that quotes addresses throughout. Everything here is a cell the code has
been seen to write or read, or a declaration the reversible C places at that address; the table is
the map of the 256 KB EmuTOS 1.4 UK ROM and of the low RAM it shares with the machine.

## Low memory: vectors and system variables

The 68000 reads its initial stack pointer and program counter from the bottom of RAM, and every
exception reads its handler from a slot four bytes later (chapter 2). The low page below `$400` is
the vector table; between `$400` and `$600` sit the system variables TOS and EmuTOS share —
the ones the code annotates with their name and address in every comment **(static)**:

| address | name | what it holds |
|---|---|---|
| `$420` | `_memvalid` | the checksum the boot writes to mark memory valid |
| `$42E` | `_phystop` | the top of physical RAM |
| `$432` | `_membot` | the bottom of the TPA (free memory) |
| `$436` | `_memtop` | the top of the TPA |
| `$44E` | `_v_bas_ad` | the current screen base address |
| `$452` | `_vblsem` | the VBL routine gate |
| `$456` | `_vblqueue` | the queue of VBL routines |
| `$45A` | `_colorptr` | the palette to load at the next VBL |
| `$462`, `$466` | `_vbclock`, `_frclock` | the VBL and frame counters |
| `$4A2` | `_savptr` | the BIOS/XBIOS register save block pointer |
| `$59E` | `_longframe` | non-zero when the processor pushes long exception frames |
| `$5A0` | `_p_cookies` | the cookie jar pointer |
| `$649C` | `_run` | the current process descriptor |

The exact addresses above are the ones the code's own comments carry (`_; _vblsem (~tosvars.ld:56
_vblsem = 0x452; …)`). Since #625 the reversible C spells them by name: the declarations carry
`enum TosSysvar` (82 names: the addresses `tosvars.ld` names once, the symbol without its leading
underscore and upper-cased; `0x400` has two symbols and stays a number), and the statements
address them through those constants — `reg_d0 = *(u32*)RESVECTOR;`
for the reset vector, `a1 = *(u32*)SAVPTR;` for the save-block pointer, `(*(u16*)VBLSEM)--;` for the
VBL gate, `*(u16*)abs_l(BOOTDEV) = d0;` where the instruction encodes the long absolute form. The
names live in the declarations, not at a ROM address: no image byte is added (`compile --verify`
reproduces the image). The annotation beside each statement keeps the `tosvars.ld` symbol and line.

The Line-A variable block is named too, since #636: `enum LineAVar` carries 112 names of the
`bios/lineavars.S` block, whose labels are offsets from the block base `_v_planes` at `$20C6`
rather than fixed addresses — `V_REZ_HZ` `$20BA` (-12, horizontal resolution), `V_LIN_WR` `$20C8`
(+2), `INTIN` `$20CE` (+8), `V_CUR_AD` `$20A4` (-34), `SEEDABORT` `$213C` (+118) — and the
statements spell them the same way: `reg_d4 = *(u16*)abs_l(V_REZ_HZ);`,
`move_l(*(u32*)abs_l(V_BAS_AD), *(u32*)abs_l(V_CUR_AD));`, 104 of the 112 names across 642
statements (647 references). An address two labels share keeps its raw number, as `$400` does:
`$20C6` (`line_a_vars` and `_v_planes`), `$20CA` (`_local_pb` and `_CONTRL`), `$1E6C` (`_mdata` and
`_GCURX`) and `$1D6E` (`_mouse_cdb` and `_m_pos_hx`) stay `0x20C6`… in 73 statements. The
annotation beside each statement keeps the `lineavars.S` label and line.

## The ROM image

The image is a single 256 KB segment placed at `0x00E00000`. Its parts, by the order they appear
**(static)**:

| address | what |
|---|---|
| `0x00E00000` | the entry point — a short branch to `_main` |
| `0x00E00030` | `_main`, branching to `run_00E0004E` |
| `0x00E0004E` | the boot routine: supervisor mode, SCU memory configuration, stack, handler vectors |
| `0x00E00074`, `0x00E00088` | the illegal-instruction and bus-error handlers installed by the boot |
| `0x00E00748` | `_int_hbl`, the horizontal blank handler |
| `0x00E0075E` | `_int_vbl`, the vertical blank handler |
| `0x00E00808` | `_int_timerc`, the MFP timer C tick |
| `0x00E00BB2` | `_biostrap`, the BIOS trap #13 entry |
| `0x00E00BC0` | `_xbiostrap`, the XBIOS trap #14 entry |
| `0x00E00D14` | `_int_acia`, the keyboard/MIDI ACIA interrupt |
| `0x00E0111E` | `_biosmain`, the BIOS main loop |
| `0x00E0173E`, `0x00E01740` | `bios_ent` (the count, 12) and `bios_vecs[12]` (the BIOS dispatch table) |
| `0x00E0183A`, `0x00E0183C` | `xbios_ent` (the count, 142) and `xbios_vecs[142]` (the XBIOS dispatch table) |
| `0x00E03F2E` | `struct KeyTbl _keytbl_uk`, the UK keyboard layout record; its three 128-byte scan-code tables start at `0x00E03F4C`, followed by three 1-byte alternate tables |
| `0x00E068B4` | `_font_init`, loading the ROM's system fonts |
| `0x00E08BFE` | `_kbd_init`, the IKBD set-up |
| `0x00E09E2C` | `_machine_init` |
| `0x00E0A0E8` | `_mfp_init` |
| `0x00E0A19E` | `_mfpint` |
| `0x00E0ABE2` | `_physbase` |
| `0x00E0AC24` | `_getrez` |
| `0x00E0AC6C` | `_vsync` |
| `0x00E0AD0C` | `_screen_init_mode` |
| `0x00E1325C` | `_xmalloc` |
| `0x00E133E4` | `_cookie_init` |
| `0x00E13C34` | `_trap1`, the GEMDOS trap entry |
| `0x00E145B8` | `_off_6x6_table`, the 258-word 6×6 character offset table |
| `0x00E147BC` | `_off_8x8_table`, the 258-word 8×8 character offset table |
| `0x00E149C0` | `struct FontHead _fnt_st_6x6` |
| `0x00E14A1A` | `fnt_st_6x6_dat_table`, the 6×6 font's 576-word glyph table (a two-byte view separates it from the next header) |
| `0x00E14E9C` | `struct FontHead _fnt_st_8x8` |
| `0x00E14EF6` | `fnt_st_8x8_dat_table`, the 8×8 font's 1 024-word glyph table |
| `0x00E156F8` | `struct FontHead _fnt_st_8x16` |
| `0x00E15752` | `fnt_st_8x16_dat_table`, the 8×16 font's 2 048-word glyph table |
| `0x00E16754` | `_version`, the four bytes `"1.4\0"` |
| `0x00E167F4` | `_GSX_ENTRY`, the VDI entry |
| `0x00E2C1B6` | `_deskmain`, the desktop |
| `0x00E3B7B8` | `_cmdmain`, the command shell |
| `0x00E3DC1A` | `cmdtable`, EmuCON2's 22-row command table (`struct Command`, 20 bytes a row) and its twenty-two `help_*` arrays from `0x00E3DE5A` |

Between those named landmarks the image is 89 306 data bytes and 172 838 code bytes, and every
data byte sits in a placed declaration: 485 pieces, no overlap and no gap — **55 named** (15 839
bytes) and **430 `d_…` views** (73 467 bytes) **(static)**. The names come from the ROM's own
symbols (`_fnt_st_6x6`, `_off_6x6_table`, `_version`), from EmuTOS's own source where the image
confirms it (`bios_vecs`, `xbios_vecs`, `_keytbl_uk`, the three font glyph tables
`fnt_st_6x6_dat_table`, `fnt_st_8x8_dat_table` and `fnt_st_8x16_dat_table`, the character-handler
dispatch tables `bconstat_init`, `bconin_init`, `bcostat_init` and `bconout_init`, the VDI blit
tables `solo_tab`, `frag_tab` and `log_op`, the OS header words `reseth` and `os_magic`, the
NatFeat cookie record `_natfeat_cookie` (`struct NatFeatCookie`: magic `0x20021021` and the two
stub pointers `nfID`/`nfCall`), the GEM_MUPB record `_ui_mupb` (`struct GemMupb`: magic
`0x87654321`, `_end_os_stram`, `_ui_start`), EmuCON2's `cmdtable`
and its twenty-two `help_cat` … `help_wrap` arrays), and where the bytes carry no source name the
declaration is a `d_…` view at its address. What the CFG's own list calls unknown — 82 934 bytes
in 439 ranges — is reachability, never an undeclared byte: the `d_…` views cover every one of
them **(static)**.


![What the 256 KB image is made of](schemas/21-rom-partition.svg)

*Figure 11.1 — the image partition: 172 838 code bytes and 89 306 data bytes, declared as 55 named pieces (15 839 bytes) and 430 `d_…` views (73 467 bytes); the CFG's 82 934 unknown bytes are bytes no code path reaches, not undeclared ones.*

## The machine's registers

The hardware is not in this map as numbers: it is in the `MachineRegister`, `MachineVector` and
value enums at the top of the declarations (chapter 1). Every row of the S7 catalogue is there —
the Shifter's palette and base bytes at `$FF8240`…, the MFP at `$FFFA01`…, the PSG at `$FF8800`,
the DMA/FDC at `$FF8604`/`$FF8606`, the ACIAs at `$FFFC00`…, the STE sound and blitter — each at
the 68000 address the CPU computes (`$FFFFxxxx` sign-extended, low 24 bits `$00FFxxxx`). The
vectors are `MachineVector` slots `$00`–`$3FC`; the traps are `MachineTrapNumber`
(`TRAP_GEMDOS` = 1, `TRAP_AES_VDI` = 2, `TRAP_BIOS` = 13, `TRAP_XBIOS` = 14).

Beside those machine enums the declarations carry EmuTOS's own constants, also derived from the
source tree: `CookieTag` (the 19 cookie tags, `COOKIE_CPU` = 0x5F435055 = `_CPU`, `COOKIE_MCH`,
`COOKIE_VDO`, …), `MachineId` (`MCH_ST`, `MCH_STE`, `MCH_MSTE`, …), `VideoId` (`VDO_ST`,
`VDO_STE`, …), `MemoryValidityMagic` (`MEMVALID_MAGIC`, `RESVALID_MAGIC`, `MEMVAL2_MAGIC`,
`MEMVAL3_MAGIC`), `Trap2Opcode` (`TRAP2_VDI_OPCODE`, `TRAP2_AES_OPCODE`,
`TRAP2_AES_TRAP_OPCODE`), `TosSysvar` (82 low-memory addresses of `tosvars.ld`, `MEMVALID`
`$420`, `RESVECTOR` `$42A`, `V_BAS_AD` `$44E`, `P_COOKIES` `$5A0`, …; `$400` has two names and keeps
its raw number) and `LineAVar` (112 addresses of the `bios/lineavars.S` block, accumulated from
its base `_v_planes` `$20C6`: `V_REZ_HZ` `$20BA`, `V_LIN_WR` `$20C8`, `SEEDABORT` `$213C`, …; the
four two-label addresses keep their raw number). The statements use them where
the source makes the value unambiguous, so the cookie jar writes in `_fill_cookie_jar` read as
`COOKIE_CPU = …`, the memory-validity checks as `MEMVALID_MAGIC`, and a system-variable access as
`reg_d0 = *(u32*)RESVECTOR;` or `*(u32*)abs_l(DSKBUFP)` **(static)**.

The keyboard record is a struct: `struct KeyTbl _keytbl_uk` at `0x00E03F2E` (30 bytes, seven
pointers and a feature word, `bios/ikbd.h`), with the six tables it points at placed separately
(`_keytbl_uk_norm[128]`, `_keytbl_uk_shft[128]`, `_keytbl_uk_caps[128]` and the three 1-byte
alternates). `_get_keytbl` returns its address.

## Reading the map

Three places tell you where a byte is **(static)**:

- `declarations` — every placed object: `u8 d_00E0A580[56] @ 0x00E0A580;` is a 56-byte view at
  that address (the NatFeat name table); `struct FontHead _fnt_st_6x6 @ 0x00E149C0;` is the 90-byte
  font header; the enum block is the hardware.
- the `@ 0x…` of every function head — `_trap1` at `0x00E13C34`, and so on.
- `analysis-cli cfg` — the CFG's coverage report, with every unknown range listed by address and
  reason.

And one place tells you whether a number is what it says: `analysis-cli compile --verify` rebuilds
the image from these declarations and statements, byte for byte.
