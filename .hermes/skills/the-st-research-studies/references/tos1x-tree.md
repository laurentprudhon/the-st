# Reading the TOS 1.62 tree (`th-otto/tos1x`, pinned `7c6680d`)

The tree that licenses `file:line` citations about real TOS: its build is byte-identical to the shipped ROM.
Clone it read-only into the scratch directory (`git clone --depth 1`), never into the repository — it carries no
licence and is Atari-derived. Cite member paths bare (`bios/startup.S:1399`); `tos1x/…` is not a citation form,
because the book's checker already treats `bios/`, `bdos/`, `aes/`, `vdi/`, `common/`, `desk/`, `system/`, `glue/`
and `listings/` as trees it names and never resolves.

## Where things are

| member | what it holds |
|---|---|
| `bios/startup.S` | the OS header, `_main` and the whole boot, both trap entries and their dispatcher, the AUTO routine |
| `bios/*.S` | the BIOS/XBIOS functions: character devices, floppy, clock, memory test, NVRAM, printer |
| `bdos/` | GEMDOS (C): files, memory, `Pexec`, and `osinit.S` — the vector takeovers and the trap 1 entry |
| `aes/` | the window manager, and `jbind.S` where the trap-2 doors and `_grptrp` live |
| `vdi/` | drawing; `aes/gsx2.S` is the AES's own VDI wrapper |
| `desk/` | the desktop, a program inside the same image |
| `common/` | the system variables (`vars.S`), their exported labels (`tosvars.S`), the shared structs (`ostruct.h`) |
| `system/` | patches applied to a released image (`tos14fx2.S` names `_trap14vec equ $0b8`) |
| `glue/` | the build's glue and the per-version maps (`tos162uk.map`) |

## The header, in offsets (`bios/startup.S:114-165`)

`$00` `bra.s _main` (two bytes, `60 2E` in a 1.62 image) · `$02` the version word (`$0162`) · `$04` `reseth` →
`_main` · `$08` `os_beg` (= `Sysbase`) · `$0C` `os_end` · `$10` `os_res1` · `$14` `os_magic` → the MUPB descriptor
(`GEM_MUPB_MAGIC`, end of GEM's BSS, `gemstart`; `:126-127`, `:167-172`) · `$18` `os_date` · `$1C` `os_conf` =
`(country << 1) | PAL`, so the country byte sits at `$1D` and the PAL bit is bit 0 of that same low byte
(`btst #0,_os_conf+1(pc)`, `bios/startup.S:260`) — "bit 0 of `os_conf` at `$1C`" and "the byte at `$1D`" are one
field, not two documents disagreeing, so a citation may use either wording · `$1E` `os_dosdate` · `$20` `os_root` · `$24` `os_kbshift`
· `$28` `os_run` (a pointer to a pointer to the basepage) · `$2C` `os_dummy` (zero; the source's comment names `$30`
as where `_main` should start). Fourteen fields end at `$30`, which is where `bra.s` lands — the arithmetic that
proves the table is complete. The boot asks "is GEM in this ROM?" by comparing `GEM_MUPB_MAGIC` at `_os_magic`
(`:492-497`) and then reading that descriptor's words into `_end_os` and `_exec_os`.

## The traps

- `_xbiostrap` (`:1399`) loads the XBIOS table and branches into `biosxbios` (`:1413`); `_biostrap` (`:1409`) loads
the BIOS table and falls in. One handler, two tables.
- The frame is documented in the handler's own comment (`:1367-1390`): arguments, function number at `6(sp)` /
`6(usp)`, return at `2`, `SR` at `0`. The handler pops `SR` and the return address into the save area
(`_savptr`, set at `:530`), tests `SR` bit 13 to choose the user stack (`:1428-1434`), then pops the function
number — so **the caller cleans up its arguments but not the function word** (both `Pexec` calls push 16 bytes and
clean 14, `:853-866`).
- The walk (`:1435-1444`): bounds check against the table's first word, `lsl.w #2`, `move.l 0(a0,d0.w),d0`, then
`bpl` — a **negative entry is not an address but a pointer to a system variable**, which is how a program redirects
a BIOS call. An out-of-range number returns itself in `D0`.
- Trap 2 is a door, not a function number: GEMDOS's `__osinit` (`bdos/osinit.S:46-50`) writes its own entry into
`$84` and `ground_it` into `$88`; `ground_it` (`:98-127`) answers `D0 = 0` (terminate), `115` (the VDI's
`_GSX_ENTRY`), `-1` (return that entry's address) and passes anything else to the old vector. The AES takes the
vector again and answers `200` (`CRYSTAL1`) and `201` (`CRYSTAL2`) — `aes/jbind.S:42-43`, handler `_grptrp` at
`:432-460`. The VDI call itself is `_gsx2` (`aes/gsx2.S:58-66`): build a five-pointer block (`contrl`, `intin`,
`ptsin`, `intout`, `ptsout`), put its address in `D1`, `D0 = 115`, `trap #2`.

## The labels that are not what their names say

`clrscr` (`:486`), `initexc` (`:635`), `initauto` (`:647`), `initvbl` (`:667`) and `initcon` (`:675`) are **`dbf`
loop labels inside a routine**, not the routines. `initauto` fills the seven **auto-vector** entries with `just_rte`;
the AUTO folder is a separate routine, `_auto`, with `autopath` = `\AUTO\` at `:2131` and the scanner at `:2138-2198`.
A chapter that reads a loop label as a routine prints a boot step the machine does not take — open the label's own
`dbf` before describing what it does.

## The keyboard tables (`bios/keytbl.c`)

One `#if OS_COUNTRY == CTRY_x` block per country — US, DE, SG, SF, FR, UK, ES, IT, SE in one block with FI and NO,
PL, CZ, NL — and each block holds three `uint8_t const keytblnorm|keytblshift|keytblcaps[128]`. The names are generic
(not per language) because a build carries one country; the address in each block's own comment is per version
(`306…`, `104…`, `106…`, `162…`, `404…`), so the 1.62 address is the one to cite.

- **`SZET` is the German `ß` written as a macro**: `0xe1` under `#if TP_82` (TOS 2.x) and **`0x9e` for 1.62**. Resolve
  it before parsing, or the block reads one value short.
- **`DEADMIN` / `DEAD(i)` are defined at the top of the file and never used by a 1.62 block**, and `bios/chardev.S`
  composes nothing: 1.62's accented characters are key positions that print their own code. The dead-key composition
  lists are EmuTOS's addition, so a chapter must not hand TOS a mechanism only the clone has.
- `_curkeytbl` is set to `_keytblnorm` at `bios/chardev.S:2778`, and the decoder switches that pointer between the
  three tables on Shift and on the Caps latch — the state machine to quote, not the three arrays alone.
- The SE/FI/NO block is written `#if (OS_COUNTRY == CTRY_SE) | (OS_COUNTRY == CTRY_FI) | (OS_COUNTRY == CTRY_NO)`, so
  a single-country regex misses it.
- These tables are the same 128-byte shape EmuTOS ships, and several are **byte-identical across the two trees**
  (US, UK, DE, ES, IT) — dedupe by content before counting tables, and do not present a shared ASCII layout as a
  difference between the systems.

## The boot, in order (`bios/startup.S`)

`_main` (`:189`) — mask interrupts, `RESET` — the cartridge signature `$FA52235F` at `$FA0000` (`:205-209`) — the
warm-boot magic `$31415926` at `resvalid` and the three conditions on `resvector` (`:217-250`) — the memory test
(`:252-455`: pattern then bank walk, `st_ramsize_done`) — the system variables and the GEM question (`:486-540`) —
the STE's microwire sequence for volumes and treble, under a `TOSVERSION >= 0x106` guard (`:540-585`) — the vectors
(`:616-673`: `any_vec` with the exception number added into the address's top byte as `$2000000`, 61 vectors from
vector 2, the cartridge check skipping the pass, the named vectors, the VBL queue) — console table, MFP, IKBD reset
and its bounded `$7FFF` wait (`:675-696`) — cartridge applications with `d0 = 2` (`:695-698`) — `\AUTO\` — `Pexec(5)`
then `Pexec(4)` into GEM (`:853-870`).

## Traps of the tree itself

- **`config.mak` is not the shipped build.** It defaults to `TOSVERSION=104`, `COUNTRY=de`; one tree builds 1.04,
  1.06 and 1.62, and its README lists what differs. Take the version from the shipped bytes (`60 2E 01 62`) or from
  the provisioning ADR, never from the build switch.
- **A conditional table slot is settled from the shipped image, not from the flag and not from the map.** The trap
  tables carry `#if TP_*` / `#if ALTRAM_SUPPORT` arms, and the map answers a different question than the one the
  chapter asks: a symbol in `glue/tos162uk.map` means the routine was **linked**, never that the table calls it. Both
  worked cases went the opposite way from the map's reading — `_dmaread` is in the map and XBIOS slot 42 is
  `bios_unimpl`, `_xmxalloc` is in the map and GEMDOS `$44` is `ni`. Read the artefact instead: take the table's
  address from the map's symbol for the table, read its **count word** (`$E009D8` holds `$0041` = 65 for the 1.62 UK
  XBIOS table), then read the **vector word** at each slot (four bytes an entry for BIOS/XBIOS; six for GEMDOS's
  `funcs`, whose address is `$E2A5DA`) and compare it with the stub's own address (`bios_unimpl`, the `ni` entry) — a
  slot equal to the stub is dead whatever its `#if` arm says. **Do not count the table's `dc.l` lines**: one
  `#if`/`#else` pair is one slot, and the arithmetic `dc.w (table_end-table)/4` includes it, so 66 lines are 65
  entries. Print that number once, and correct every copy of it in the same commit.
- **Labels are reused across versions**, so a `#if TOSVERSION >= …` block is part of the claim: what 1.62 does is
  what the block gives when the switch is closed for the shipped version.
- **A label's comment can be stale** — `os_dummy`'s comment asks whether `_main` starts at `$30`; the arithmetic
  answers it, and a chapter should print the answer, not the question.
