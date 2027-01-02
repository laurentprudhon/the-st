# EmuTOS 1.4 and TOS 1.62 — the incompatibility register and the per-image patch plan

Ticket #695 (from the M1 sitting #412, at the owner's ask of 2026-12-28: *"can't we list these
incompatibilities between emutos 1.4 and tos 1.62 in great details in a dedicated design document, so that
we can then try to develop special case patches for the disk images involved ?"*). Measurements dated
2026-12-28, taken on `main` `7ddb7bff` (`00ad9ee0` above it is #690's EmuTOS-names pass: analysis sources and
harness only — the machine, seam, input and page are unchanged). The probe scripts and dumps are kept in
`/opt/data/cache/the-st-wordplus-sitting/`.

The shell boots one of two operating-system families (ADR 0010): **EmuTOS 1.4**, shipped in
`roms/emutos-1.4/` (`etos256uk.img`, `etos256fr.img`, 262 144 bytes, with `.sym` and `.src`), and the
owner's **TOS 1.62** dumps in `--tos-dir /opt/data/cache/tos162-owner` (`tos162uk.rom`, `tos162fr.img`,
identified by `roms/tos-hashes.json`; no `.sym`, anchors in `roms/tos-1.62-anchors.json`).

## 1. The rule

- **An incompatibility is a guest's expectation of what its operating system does**, met by one image and
  not the other: a TOS internal reached through a system vector, a table the guest walks, a ROM header
  field, an OS answer. The emulator answers with the image's own bytes; where the images differ, the
  difference is the guest's environment, not a chip defect.
- **A special-case patch is a change of the media, never of the machine**: a documented byte patch to a
  disk image, identified by its content hash. No branch in a chip, no title check in `MachineHost` or the
  seam, no edited OS ROM. The machine stays faithful; the guest's disk is the guest's.
- **Each failing title gets a dossier** with the guest's own bytes, what each OS answers at the same step,
  and the candidate patch with its price — so a patching session starts with the numbers rather than a
  symptom.

## 2. The register

| # | the guest | fails on | the measured signature | the OS-side difference | ticket | patch |
|---|---|---|---|---|---|---|
| C1 | Spectrum 512 (`spectrum_512_antic_software.st`, handle `1a6a7c18938e6678`, 737 280 bytes; `SPECTRUM.PRG`) | EmuTOS 1.4 UK | `Panic: Address Error`, `misc=33F1 opcode=33E8 addr=00E03DE3 sr=0310 pc=text+$2BA`; deterministic; TOS 1.62 runs | `Kbdvbase` → `kbdvecs.vkbderr`: EmuTOS answers a two-byte `just_rts`, TOS 1.62 answers TOS code; the app's word-offset arithmetic lands odd inside EmuTOS's `_ascii_out` (§3) | #693 | P1 candidate measured in scratch (§3.3): clears the panic and the ROM scan, stops at the app's own Timer D wait (M10, `design/emulator-limitations.md`); P3 zero-patch (TOS 1.62) |
| C2 | 1st Word Plus 2.02 disk 1 (`718297d3b38e787b`; `WORDPLUS.PRG`) | TOS 1.62 UK | halt at `$00171A`: `cpu stuck`, `halted: true`, `pc 0x00171A`, word `illegal`, `sp 0xFFFFFFEE`; 38 952 368 instructions; the same halt on a TOS 1.62 boot with the Spectrum disk in drive A (11 057 618 instructions, frame 2810) | open (#687) | #687 | not yet — cause open (§5) |
| C3 | 1st Word Plus 2.02 (same) | EmuTOS 1.4 UK | the line's tail as dither/noise cells; screen memory holds them (paint = memory, 256 000/256 000); VDI blitter flag off changes nothing | not shown to be an OS difference; its TOS 1.62 comparison waits on C2 | #686 | not this register's |
| C4 | the shell's typed characters | — | UK/NL: identical tables in both families (`e105f5a25ec0`); FR: one position differs (`$1A`) plus the Alt/dead lists (§4) | keyboard-table data | — | note, §4 |
| C5 | any guest reading the ROM header at `$E00000` | both | version word `$0206` (EmuTOS 1.4) vs `$0162` (TOS 1.62) (§4) | ROM header | — | note, §4 |
| C6 | Batman (2 disk) A (`ed91a6e7080774d2.stx`, 511 046 bytes, sha256 `ed91a6e7080774d2715d92e3580fff8f37126ad0f0f1f12edd57a810c2b34c5`; bootable sector checksum `$1234`) | EmuTOS 1.4 UK | black screen, then panic at frame 513: `_proc_stk` SR `2708` PC `00021000`, trace `0200A4 jmp $00021000` → `021000 F409` (LINE-F, vector 11 = `$00E00676` `bsr.s 0xE006E4` = `any_vec`) → `_dopanic`; frame 1500: `pc e13ca2`, 5 899 090 instructions. TOS 1.62 UK runs: BATMAN credits/intro screen at frame ~1 200, frame 1500 `pc 021186`, 20 245 667 instructions | EmuTOS `floprd`'s `set_track` returns early when `track == finfo[dev].cur_track` (`bios/floppy.c:1512`); `cur_track` is EmuTOS's own BSS (0 at `flop_add_drive`, `:362`) and the guest's boot-sector raw-FDC loader left the WD1772 Track register and head on track 1, so Floprd reads track 1 instead of track 0 (§3A) | #703 | P3 zero-patch (run under TOS 1.62); P1 media patch measured in scratch (§3A.3) |
| C7 | Dungeon Master v1.0, 42-Crew crack family: `cc1d523e54f5f246…` (`Dungeon Master (v1.0)(cr 42-Crew).st`) and its two variants `ff0228ad57bfd996…` (`…[cr 42-Crew].st`) and `17e43fdadf282bb1…` (`…[cr 42-Crew][a].st`), each 737 280 B `.st`, 80×2×9, root `AUTO/LOADER.PRG` (identical in the three, `0ab82845`, 257 B) + `JMPTABLE` (142 068 B) + `DMGAME.DAT`/`SEKTOR*` (the two variants also carry `AUTO/42INTRO.PRG`, the cracktro) | EmuTOS 1.4 UK | `Panic: Bus Error` at frame 3000 (after the cracktro is left with Space): `misc=3035 opcode=302b; addr=0cf04e62 sr=2310 pc=00e0f2d0; basepage=108ce; text=46c32 data=486effea bss=6defc; Crash at text+00dc869e` — measured on `cc1d523e` and on `ff0228ad` (identical readings); TOS 1.62 UK runs the same image to the Dungeon Master title | the crack's `AUTO/LOADER.PRG` loads `JMPTABLE` at a fixed address, `lea $0000C000,a4` (loader file offset `0x28`; base page `$C000`, text `$C100..~$3433E`). EmuTOS 1.4 keeps its RAM BSS up to `__ebss = $108CE` (`etos256uk.sym`: `_drvtbl $462C..`, `_run $649C..`) and puts the first process at `p_lowtpa = $108CE`, so the game image overwrites EmuTOS's GEMDOS data (DMD/BCB lists around `$462E`); the next GEMDOS file call walks the corrupted buffer-control-block list in `_getbcb` (`bdos/fsbuf.c:115`, symbol `_getbcb $E0F29A`) and bus-errors. TOS 1.62 keeps its GEMDOS work area elsewhere. Type: application loads below the end of the EmuTOS BSS | #46 | media patch stored (`the-st-software` `patches/dm-v10-42crew-emutos-1.4`, `-42intro-`, `-a-`): the loader's `lea $0000C000,a4` → `lea $00011000,a4` (2 bytes at image offset `$282A`, or `$682A` where the loader sits at `$6800`; no FAT/data change; the loader computes its `Mshrink` size from a4 so the block grows with the move; image `$11100..$39B08` below the loader's stack `$71000`). Results `be4a1451…` / `2a036791…` / `5e166d8e…`; verified on EmuTOS 1.4 and TOS 1.62 at `52b7cb04` (click (252,54) on the gate title enters the game; first gameplay in (9700, 9750] on EmuTOS, (9900, 10000] TOS for `cc1d523e`, (12250, 12500] TOS with the 42INTRO cracktro — Space at 2500). Dossier `the-st-software` `docs/emulation/ticket-46-dungeon-master-42crew.md` |

C1 is the worked dossier; it shows the shape the others will take. C7 was measured in the phase 2 batch 01
§14 pilot on `main` `52b7cb04` (2027-01-02); its dossier is the-st-software `docs/emulation/ticket-46-dungeon-master-42crew.md`.

## 3. C1 — Spectrum 512 under EmuTOS 1.4: the `Kbdvbase` chain

### 3.1 The app's own code

Relocated by GEMDOS: the owner's run had `basepage=$15AF0 text=$15BF0`; the probe run `basepage=$132F0
text=$133F0` — the same code, the same crash, base-independent. Read from the crashed probe
(`debug-disasm` + `debug-mem`; offsets below are from `text`):

| at | words (as read) | instruction |
|---|---|---|
| `text+$29C` | `3F3C 0022` | `move.w #$0022,-(sp)` — XBIOS function 34 = `Kbdvbase` |
| `text+$2A0` | `4E4E` | `trap #14` (XBIOS) |
| `text+$2A2` | `548F` | `addq.l #2,a7` |
| `text+$2A4` | `2040` | `movea.l d0,a0` — `&kbdvecs` |
| `text+$2A6` | `2068 0004` | `movea.l 4(a0),a0` — `vkbderr`, the second long |
| `text+$2AA` | `3028 001C` | `move.w 28(a0),d0` — a word at `+$1C`, taken as an offset |
| `text+$2AE` | `41F0 001C` | `lea 28(a0,d0.w),a0` |
| `text+$2B2` | `23C8 0001 E2CA` | `move.l a0,$01E2CA` — an app global |
| `text+$2B8` | `33E8 0002 0001 E3FC` | `move.w 2(a0),$0001E3FC` — **the fault** |
| `text+$2C0` | `2F3C … 3F3C 0026 4E4E 5C8F 600C` | XBIOS(38) `Supexec` with `text+$2D0` |
| `text+$2D0` | `23F9 0000 0070 0000 0070 4E75` | `move.l $70,$70; rts` — the no-op supervisor stub |
| `text+$2DC` | `2079 … 0C58 6100 66FA 3010 43F0 0000 45D1 3E3C 0006 0C5A 8606 57CF FFFA 4A47 6BE2 23C9 …` | a ROM scan: walks for the word `$6100` (`bsr.s`), reads the displacement word, then looks for `$8606` within seven words |

The panic's `D0=0000301F` is the word read at `text+$2AA`; the panic's `pc=text+$2BA` is the 68000's
address-error saved PC, two bytes past the faulting opcode word `$33E8` at `text+$2B8` (its destination
`$0001E3FC` is an even app-BSS cell; only the **source** `2(a0)` is odd).

### 3.2 What each OS answers at the same step

| the step | EmuTOS 1.4 UK | TOS 1.62 UK |
|---|---|---|
| XBIOS(34) `Kbdvbase` returns | `$00002588` (`_kbdvecs`, in EmuTOS's `.sym`) | `$00000E6E` |
| the nine vector longs there (midivec, vkbderr, vmiderr, statvec, mousevec, clockvec, joyvec, midisys, ikbdsys) | `$E00D70, $E00DA6, $E00DA6, $E16930, $E16878, $E03256, $E00DA6, $E00D40, $E00DA8` | `$E0412E, $E03D08, $E03D08, $E03814, $E10C32, $E03336, $E03814, $E03CC6, $E03CD4` |
| the bytes at `vkbderr` | `4E 75` — `rts` (`just_rts`), the next routine's code from `$E00DA8` on (`70 00 12 38 FC 00 …`) | `4E 75` — `rts`, then TOS's keyboard-error code (`10 29 00 02 B1 FC 00 00 0C D2 66 00 04 12 …`) |
| the word at `vkbderr+$1C` | `$301F` | `$0100` (the low word of a `bsr.w` displacement at `$E03D22`) |
| `a0 = vkbderr+$1C+word` | `$E03DE1` — **odd**, inside `_ascii_out` (`$E03CC6+$11B`) | `$E03E24` — even, in TOS 1.62's keyboard code |
| `word at a0+2` | would read `$E03DE3` → **address error** (odd) | `$0EBD` — read, no fault; the app goes on to the `Supexec` stub and the `$6100`/`$8606` scan |

So the same arithmetic yields an even in-ROM address on TOS 1.62 and an odd address inside unrelated
EmuTOS code on EmuTOS 1.4: the app takes whatever word sits at `vkbderr+$1C` as an offset, and only its
parity decides the fault. The emulator executed EmuTOS faithfully — `_kbdvecs` is EmuTOS's own symbol and
the values read are its own bytes; the same program on a real ST running EmuTOS 1.4 reads the same.

### 3.3 The continuation, measured, and what a patch answers (2026-12-29, #693)

Measured on a probe shell (Release `TheST.Host`, EmuTOS 1.4 UK and TOS 1.62 UK, mono 640 × 400, the
`1a6a7c18938e6678.st` image on a store copy, `SPECTRUM.PRG` double-clicked from the A window): TOS 1.62
UK `text=$12576`, EmuTOS 1.4 UK `text=$133F0`.

**The two cells.** Under TOS 1.62 the app's `text+$2B2` store lands in its own cell (`$01E2CA` at the
probe's base) and holds `$E03E24`: the target of the `bcs.w $0100` at `$E03D22` reached from `vkbderr`
(`$E03D08`) — TOS 1.62's scancode handler (shift state at `$0EBD`, key-tables at `$0EBE`/`$0EC2`/`$0EC6`,
the character pushed to the keyboard buffer). `move.w 2(a0),$01E3FC` reads `$0EBD` — the displacement
word of its first instruction `move.b $0EBD(a5),d1` — and stores it in a cell the PRG never reads back
(one write, no read in the `analysis-cli disasm` of the 8 032 instructions). The app calls the pointer
as `jsr (a2)` at `text+$AE20` from its keyboard-byte loop (`text+$AE08`–`$AECC`: it polls the IKBD ACIA
itself after writing `$16` to `$FFFC00` and replays each byte through the TOS routine, `d0` = byte,
`d1` = its own shift byte `$BEF4`). `$BEF6` is read only at `text+$AE16`.

**The `$6100`/`$8606` scan.** TOS 1.62's `$70` vector is `$E00802`; its first `$6100` is `bsr.w $E01528`
at `$E008D4`, and `$E01528` (a code routine reading `a5`-relative variables, TOS's floppy-VBL work) holds
`$8606` at target+4: the scan finds `$E01528` and stores it at `$BEFA` (measured:
`BEFA=$E01528`). The app's own timer handler (`$B8D4`, installed by
`Xbtimer(3, 0, $46, $B8D4)` — Timer D, data `$46`) calls `jsr $BEFA` every tick. Its VBL handler
(`$B8CA`, installed at `$70`) arms Timer D with `ori.b #$04,$FFFA1D`. In EmuTOS 1.4 the same scan walks
`_int_vbl` ($E0075E) and then the ROM: 21 `$6100` words and no `$8606` within seven words of any target,
so the scan never terminates.

**P1, measured in scratch** (the 737 280-byte `.st`; `SPECTRUM.PRG` is one contiguous run at `$73400`,
text at `$7341C`; three byte runs, no machine or OS change; result `sha256 caefdd35388a7993fab932fe759a639fef7721eeb434996f29b255244fb926aa`, kept in
`/opt/data/cache/scratch-693/spec-p1.st`, not written to the store):

| image offset | text offset | bytes | what it is |
|---|---|---|---|
| `$736C0`–`$736DB` | `$2A4`–`$2BF` | `60 1A` + 13 × `4E 71` | `bra.s $2C0` over the whole `Kbdvbase` chain and the faulting `move.w 2(a0),$C028` (the two relocated longs at `$2B4`/`$2BC` sit in the skipped bytes) |
| `$736F8`–`$73721` | `$2DC`–`$305` | `60 04 4E 71 4E 71 20 3C 00 E0 67 58 60 16` + 11 × `4E 71` + `23 C0 00 00 AE DE` | replaces the ROM scan: `move.l #$00E06758,d0` (EmuTOS 1.4's `_flopvbl`, `.sym`) and stores it at `$BEFA` through the original relocated operand at `$302` |
| `$7E238`–`$7E241` | `$AE1C`–`$AE25` | `3F 00 4E B9 00 E0 88 CA 54 8F` | the app's per-key call becomes `move.w d0,-(sp); jsr $00E088CA; addq.l #2,sp` — EmuTOS 1.4's `_kbd_int(scancode)` (its word argument, its own shift variable `_shifty` at `$1000`; the original `movea.l $BEF6,a2` at `$AE16` is left in place and unused) |

**Witness on P1.** EmuTOS 1.4 UK + P1: no panic; the app clears the screen and stops in its own startup
wait at `text+$5C5E` (`tst.l $BF54; bne.s *`, after `move.l #$1C02,$BF54` at `text+$5C54`) — waiting for
the callback its MFP Timer D handler would run. The-st's MFP Timer D **arms nothing and raises no
interrupt** (arithmetic only, the owner's Q1 ruling: `design/timers-and-events.md` §2/§5, `M10` in
`design/emulator-limitations.md`), so that callback never comes and the editor is not reached by a media
patch on this machine. TOS 1.62 UK, unpatched: the app shows its `SPECTRUM.PRG` window over the dither
and sits in TOS's keyboard path (`$E01126`); its Timer D handler was not reached there either (a `pc`
breakpoint inside `$B8D4` does not fire), the same machine limit under the other OS.

**What is left.** P1 answers the two OS differences (the `vkbderr` chain and the ROM scan) and is the
patch a store record would carry if Timer D were a wake source; with the ruling as it stands the
zero-patch P3 (TOS 1.62) is the only route to the app's window, and a guest that needs Timer D's
interrupt is a machine limitation, not a media one (`M10`). `P2` (parity guard) is not needed: the word
`2(a0)` is never read, so the chain itself must go, and the chain is what P1 removes.

A patched image is a new file with a new content hash (the store is content-addressed: its id is the hash
of its bytes), so the store sees a second entry, never a rewrite of the original.

## 3A. C6 — Batman (2 disk) A under EmuTOS 1.4

Measured 2026-12-28 on `origin/main` `8059c8ad` (the batch brief's merge; sources identical to
`f38da28e` — `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` `dbbe3b03…`). Image
`store/ed91a6e7080774d2.stx` (`Batman (2 disk) A.STX`, 511 046 bytes, sha256
`ed91a6e7080774d2715d92e3580fff8f37126ad0f0f1f12edd57a810c2b34c5`; 82 tracks × 1 side, 10 spt,
bootable sector checksum `$1234`). Commands:
`analysis-cli probe --rom roms/emutos-1.4/etos256uk.img --floppy <image> --frames 1500 --no-digest`
and the same with `--rom /opt/data/cache/tos162-owner/tos162uk.rom`.

Re-taken on the merged trees `fc26612b`, `9e4975d7` and the landed tree `f1cd824a`: the same readings — EmuTOS 1.4
`pc e13ca2`, 5 899 090 instructions; TOS 1.62 `pc 021186`, 20 245 667; P1 under EmuTOS 1.4 `pc 021180`, 19 049
691.

### 3A.1 The guest's own code

The boot sector (track 0 side 0 sector 1, 512 bytes) is loaded by EmuTOS into `dskbufp`
(`_dskbuf` `$001004` in `etos256uk.sym`; `bios/floppy.c:352`) and entered at `$103E`: it self-decrypts
bytes `$68–$199` (XOR chain from `$3A`: `P[i] = C[i] ^ P[i-46]` for `i ≥ 46`) and drives the WD1772
through the DMA's indirect registers (`$FF8604` device window, `$FF8606` mode word; PSG port A at
`$FF8800` selects drive/side; `$FFFA01` is a timing check). It is a raw-FDC loader:

- pass 1: Data register set to 1 and Seek verify (`$14`) to track 1 at frame 347 (mode `$86` selects
  the Data register for the target, mode `$80` the command), Read Sector multiple (`$90`) from track 1
  sector 5 at frame 349, Force Interrupt (`$D0`) — loading `$1FD66`;
- the decrypted layer at `$20040` issues Read Track (`$E0`) at frame 435 and re-enters the boot
  loader body at `$1084` with patched operands (file offsets `$C6–$C9` `lea $FF68`, `$105` sector
  `5 → 8`, tail `$182` `jmp $0001FD66`);
- pass 2 (frames 452–461): Seek verify (`$14`) to track 1, Read Sector multiple (`$90`) from track 1
  sector 8, Force Interrupt (`$D0`), and **leaves the FDC Track register and the head on track 1**.
  The layer at `$1FD66` then decrypts the stage-2 loader at `$20040` (`$20040–$200A4`).

The stage-2 loader at `$20040` (identical under both OSes) is:

| at | words | instruction |
|---|---|---|
| `20040` | `4CF9 FFFF 0005 FF80` | `movem.l $0005FF80,d0–d7/a0–a7` |
| `20048` | `46FC 2700` | `move.w #$2700,sr` |
| `2004C` | `4FF9 0001 0000` | `lea $00010000,a7` |
| `20052`–`20072` | pushes `8, 0, 0, 2, 0, 0, $00021000, 8` | XBIOS Floprd arguments: `count=8, side=0, track=0, sect=2, dev=0, filler=0, buf=$00021000, fn=8` |
| `20076` | `4E4E` | `trap #14` — **XBIOS Floprd(buf=$00021000, filler=0, dev=0, sect=2, track=0, side=0, count=8)** |
| `20078`–`200A4` | `adda.w #$14,sp`; `lea $00021000,a0`; `move.w #$03FF,d0`; keys `76FCD913` / `671039DF`; `eor.l`/`ror.l`/`rol.l` loop | XOR-decrypts 1 024 longs (4 KiB) at `$00021000` |
| `200A4` | `4EF9 0002 1000` | `jmp $00021000` |

### 3A.2 What each OS answers at the same step

| the step | EmuTOS 1.4 UK | TOS 1.62 UK |
|---|---|---|
| XBIOS Floprd at frame 496 | `finfo[0].cur_track` is EmuTOS's own BSS, 0 since `flop_add_drive` (`bios/floppy.c:362`); the guest's direct FDC writes never change it; `set_track(0)` returns at `bios/floppy.c:1512` **without issuing a Seek** | TOS's driver issues `03/13/17` (Restore/Seek/Verify) at frames 421–424 before its `80` reads |
| the eight Read Sector commands | `80` at frames 496–510 with Track register 1, sector 2–9, drive track 1 | `80` at frames 426–436 with track 0 |
| the bytes at `$00021000` | track 1 sectors 2–9: its first 1 536 bytes are `$E5` (track 1 sectors 1–4 are E5-filled on this image); measured `FFFFFFFF → E5E5E5E5` at frame 503, PC `$E0A2C0` (FDC DMA write) | track 0 sector 2–9 payload `5016E0E4…` at ~frame 430 |
| the decryptor's result | `E5E5E5E5` XOR keys → `F4090529…`; `jmp $00021000` executes `F409` = LINE-F (vector 11; RAM `$2C` = `$00E00676` `bsr.s 0x00E006E4` = `any_vec`) → `_proc_lives` = `$12345678`, `_proc_stk` SR `2708` PC `00021000` → `_dopanic` at frame 513 | `41FA0028…` by frame 460 (valid code) |
| the screen | black from ~frame 400 (the crash); frame 1500 `pc e13ca2`, 5 899 090 instructions | BATMAN credits/intro screen at frame ~1 200; frame 1500 `pc 021186`, 20 245 667 instructions |

The emulator executed EmuTOS faithfully: `cur_track` is guest RAM and `set_track`'s early return is
EmuTOS's own logic. The FDC's Track register and the drive both read 1 because the guest's raw loader
put them there; the same guest on real hardware with EmuTOS 1.4 has the same stale cache.

### 3A.3 What a patch would have to answer

- **P3 (zero patch).** Run the image under TOS 1.62 — the page's boot-image selector already offers
  it. Measured: the credits/intro screen from frame ~1 200 (see §3A.1/§3A.2). Cross-OS status recorded
  here; the `#695` §6 (c) shape.
- **P1 (media patch, measured in scratch).** Make the guest's boot-sector loader leave the head and
  the FDC Track register on track 0 before the stage-2 Floprd, so EmuTOS's zero cache agrees with the
  hardware. The patch touches only the boot sector (two file copies: track 0 image at `$16C` and the
  descriptor payload at `$1930` = `TrackData $C0 + DataOffset $1870`), no machine or OS ROM change:
  - **decrypted-code site.** The loader body is reused twice; the layer at `$20040` re-enters it at
    `$1084` with sector immediate `$105` patched `5 → 8` and its tail `$182–$189` patched to
    `jmp $0001FD66`. The shared `clr.w $FF8240` at plaintext `$17C–$181` (`42 79 00 FF 82 40`) is
    replaced by `bsr.s $18A` + two NOPs (`61 0C 4E 71 4E 71`); a 32-byte trampoline at plaintext
    `$18A–$1A9` does `clr.w $FF8240; move.w #$0080,(a3)` (re-arm mode = command register);
    `moveq #$28,d0; dbf d0,$`; reads the sector immediate at PC-relative `$105`; if it is 8 (pass 2)
    writes `move.w #$0003,(a2)` (FDC Restore, rate 3); `rts` to `$17E` → tail `$182`. Pass 1 (value
    5) skips the Restore, so the layer's track-1 read is undisturbed. Plaintext delta:
    `$17C–$181` `42 79 00 FF 82 40 → 61 0C 4E 71 4E 71`;
    `$18A–$199` `00 × 16 → 42 79 00 FF 82 40 36 BC 00 80 70 28 51 C8 FF FE`;
    `$19A–$1A9` `00 × 16 → 10 3A FF 69 0C 00 00 08 66 04 34 BC 00 03 4E 75`.
  - **stored-sector delta.** Plaintext `$68–$199` is the boot code's XOR chain, so the stored sector
    is re-encrypted with the same recurrence; 35 stored bytes differ in `$17C–$1FF` (the changed
    plaintext plus the checksum word `$1FE–$1FF`, `77 26 → C8 2B`, sum kept `$1234`). The `.stx`
    changes 70 bytes in two runs: `$2E8–$36B` (image copy) and `$1AAC–$1B2F` (payload copy). Patched
    copy `sha256 253d7245256b5180bb3739654446e19f60b507f7a7d32422b21c5b13744a2904`, kept in
    scratch with its script (`/opt/data/cache/scratch-702-703/batman-p1.stx`, `patch-bat-boot.py`);
    not written to the store.
  - **witness.** EmuTOS 1.4 UK + P1: FDC Restore `$03` at frame 465, Floprd `$80` reads at frame 496
    with T0 S2–S9, drive track 0; frame 1500 `pc 021180`, 19 049 691 instructions, and the frame-1 500
    picture is byte-identical to TOS 1.62's unpatched frame-1 500 picture (225 230 non-zero bytes;
    the frame-1 200 picture differs only in the intro animation's phase). TOS 1.62 UK + P1: credits/
    intro still reached, frame-1 200 picture byte-identical to the unpatched TOS run; frame 1500
    `pc 021182`, 20 371 684 instructions.
- **P2 (stage-2 patch).** Not measured: P1 is reachable and verified, so changing the stage-2 loader
  to force EmuTOS's `set_track` to seek is unnecessary.

The owner's ruling of 2026-12-29 stored the P1 patch record and offline script in the-st-software
`patches/batman-a-emutos-1.4/` (main `798b275`): `patch.json` (both `.stx` copies, 14 runs, 70 bytes,
result sha256 `253d7245…`), `apply.py`, and the README; the patched image is a derived copy keyed by that
hash and the original store file is untouched. No machine change and no OS ROM change.

## 4. The differences the two OSes show, measured

- **Keyboard tables** (`research/keyboard-layouts.json`, §5/§8 there):
  - UK and NL: one layout in both families — `emutos-uk`, `tos162-uk-a/b`, `tos162-nl` all carry
    `e105f5a25ec0`; 0 positions differ from the machine's QWERTY.
  - FR: `emutos-fr` is `18c4c2259c94`, `tos162-fr` is `df0051f2f3ec`; they differ at position `$1A` in all
    three columns: EmuTOS `norm $01, shift $02, caps $01` (dead-key markers) plus an Alt pair list
    (`1A→5B`, `1B→5D`, `28→5C`, `2B→40` = `[ ] \ @`) and two dead lists; TOS 1.62 `norm $5E` (`^`),
    `shift $B9` (`¹`), `caps $5E`, no Alt list and no dead list.
  - The two Swedish TOS 1.62 images differ from each other in six shifted keypad positions, and
    `1.62-cz` prints no code above `$7F` except `§` (§8 there) — outside the shell's four images, noted
    for completeness.
  - Consequence for the resolver: the join reads the image's own tables, so typing `^`, `¹`, `[`, `]`,
    `\`, `@` on the French image resolves differently under the two OSes (on EmuTOS FR they are Alt/dead
    entries, on TOS 1.62 `^` and `¹` print from position `$1A`; the others have no position in either
    column and take the position rule). `boot --type --tos` still refuses by name
    (`tools/validation-harness/BootCommand.cs:423`), so no typed TOS row has measured this yet.
- **ROM header** (`$E00000`, first long): EmuTOS 1.4 `60 2E 02 06 00 E0 00 30 …` — version word `$0206`;
  TOS 1.62 `60 2E 01 62 00 E0 00 30 …` — `$0162`. A guest that reads the header to pick a TOS-internals
  layout (as C1 does through the vectors) sees two different numbers.
- **AES desktop identity** (`design/validation.md` §3.1): EmuTOS's `_gl_apid` is the AES's id for its
  client desktop, TOS 1.62's desktop is the AES's own application inside the ROM and `_gl_apid` stays 0
  by construction, the witness being `_thedesk`; the frame counts to the desktop are 789 (EmuTOS) and
  759 (TOS 1.62) at `--frames 1400`.
- **Kbdvbase** (C1, §3.2): the RAM address returned (`$002588` vs `$000E6E`), the vector contents (EmuTOS's
  `just_rts` vs TOS code) — the one measured incompatibility so far.

## 5. C2 — 1st Word Plus under TOS 1.62 (open)

Measured, not yet explained (#687 owns the search): launching `WORDPLUS.PRG` from `DISK A` under TOS 1.62
UK mono halts the CPU at `$00171A` — `status.cpu: "stuck"`, `debug-cpu` `halted: true`, `pc 0x00171A`, its
`next` decoded as an illegal opcode, `sp 0xFFFFFFEE` with the stack top four longs `$FFFFFFFF`, and the
`$1700` window read as repeating `$26000000 $171A`; 38 952 368 instructions; EmuTOS 1.4 runs the same disk
to its editor. The same halt signature was seen on a TOS 1.62 boot with the Spectrum 512 disk still in
drive A (11 057 618 instructions, frame 2810, white screen; booting again after ejecting the disk reached
the desktop).

What this buys the register: the halt is not one program's jump to a bad pointer — two different guests
reach the same `$171A`/`illegal`/`$FFFFFFEE` state — so the cause is likely a shared TOS 1.62 path (or its
exception vectors) under this machine. A patch to the 1st Word Plus disk is only sized once #687 names the
instruction that jumps there; a patch to the TOS image is not on the table (§6).

C3 (#686, the 1st Word Plus line tail under EmuTOS) is not in this register until a screen-memory reading
says the two OSes draw it differently; its TOS 1.62 comparison is blocked by C2.

## 6. The per-image patch plan

**Identity.** The store is content-addressed: a file's 16-hex handle is a prefix of the hash of its bytes
(`SpoolStore`), and a write-back renames the file to its new hash. A patched image is therefore a *new*
entry; the original is never rewritten in place. The spool's sidecar keeps the display name; a patched
copy wants its own name and its parent's hash beside it.

**A patch record** (checked in as data, one file or one array under a documented path — the owner picks):

| field | meaning |
|---|---|
| `source_sha256` | the image the patch applies to (full hash; the store handle is its 16-hex prefix) |
| `case` | the register's row (`C1` …) |
| `format`, `size` | as the loader identifies them (`.st`, 737 280 bytes) |
| `patches[]` | `{offset, original, patched}` — the original bytes are checked before writing, so a wrong or already-patched image is refused by name |
| `reason` | one sentence, naming the OS difference it works around |
| `witness` | the row or record that grades it (a check name, a seam scenario, a dated record) |
| `date`, `author` | provenance |

**Applying it.** Three shapes, the owner's ruling (§7):

- **(a) offline script.** A `scripts/` tool reads the record, verifies the source hash and the original
  bytes, writes a patched copy into the store (new hash, new handle), and the page lists it. Nothing
  automatic; the owner inserts it as he does any disk. *Recommended first*: it keeps the host free of any
  title knowledge, and the patch table stays reviewable data.
- **(b) host-side at upload/insert.** The host reads the table and offers the patched image beside the
  original (`Spectrum 512 — patched`); automatic, but it is title-specific behaviour entering the host,
  and the page must say what was changed (a silent byte change on a disk is what a store must not do).
- **(c) no patch — the other OS.** Where the title runs under the other image (C1 under TOS 1.62), the
  selector already does it; the register records the cross-OS status per title so this stays a choice.

**Rules that do not move.** The machine stays faithful; patches live in the media or in data about media;
no chip gains a conditional, no `MachineHost` verb grows a title table; an OS ROM is never patched (the TOS
image is the owner's file, and the EmuTOS image is the project's reference guest).

**Witness per patch.** (1) a pure check of the table: every record's `source_sha256` matches the image it
names, every `original` matches the bytes at `offset`, and the patched output hashes to the recorded new
hash; (2) the seam scenario on a probe shell with a copy of the store: EmuTOS 1.4 UK mono runs the patched
image past the C1 panic to `SPECTRUM.PRG`'s window; (3) the record's before/after (the panic screen, the
window).

## 7. Open questions for the owner

- **Q1 — where the patch table lives and who applies it:** (a) an offline script and an uploaded patched
  copy (recommended), (b) the host applying it at upload/insert with a page badge, or (c) no patches —
  use the other OS where it runs.
- **Q2 — how a patched image is listed:** under its own name with the parent hash beside it and the
  original entry untouched (recommended), or replacing the original in the selector.
- **Q3 — when a title works under TOS 1.62, is that the answer or is a patch preferred?** (Recommendation:
  both; the register carries the cross-OS status and the choice stays visible.)
- **Q4 — may a patch ever touch an OS image** (the EmuTOS ROM, a TOS 1.62 dump)? Recommendation: no — the
  project's premise is that the images answer for themselves; C2 is a machine/OS-boot search, not a ROM
  patch.

## 8. What to measure next, in order

1. **C2** — what is at `$00171A` in TOS 1.62, what jumps there, and why the same signature appears at boot
   and on a launch (#687 owns; the register takes its answer).
2. **C1 — done (#693, 2026-12-29)**: the post-chain behaviour, the scan's target and P1's bytes are
   measured in §3.3; P1 reaches the app's Timer D wait and the-st's Timer D is arithmetic only (M10),
   so P3 (TOS 1.62) is the only route and a media patch is not stored.
3. **C3** — the writer of the 1st Word Plus line tail (#686 owns).
4. **Every further title from the sitting** — same dossier: the guest's code, both OSes' answers at the
   same step, the parity of the fault, the patch candidate.
5. **C7 — done (#46, 2027-01-02, `52b7cb04`)**: three patch records stored (`patches/dm-v10-42crew-*`);
   patched EmuTOS 1.4 and TOS 1.62 both reach the Dungeon Master gameplay; rows `b01-0023…0028`.

## 9. Instruments and reading list

- **Probe shell (the sitting's recipe):** a Release `TheST.Host` on another port with a copy of the store
  and `--tos-dir /opt/data/cache/tos162-owner`; the seam client in
  `/opt/data/cache/the-st-wordplus-sitting/seam-client.py` (env `SEAM_PORT`, `SEAM_TOKEN`); `monitor mono`,
  `boot-image tos162-uk` or `emutos-uk`, `power off` / `disk-insert 0:<handle>` / `power on`; the desktop
  is driven by `pointer` posts (mono at zoom 1: one count = 1 host px in x, 1.108 in y, `screen-geometry`);
  `pause` then `debug-disasm <addr>:<n>` (a command, needs the host pause), `debug-mem <addr>:<len>` (a
  projection whose argument field is `arg`), `debug-cpu`, `debug-state`, `debug-break mem:<addr>|pc:<addr>`
  and `debug-poke <addr>:<hex>` (both need pause or a condition).
- **The images' own material:** `roms/emutos-1.4/etos256*.sym` (`_kbdvecs`, `_ascii_out`, `_keytbl`),
  `roms/emutos-1.4/etos256uk.src`, `roms/tos-1.62-anchors.json`, `roms/tos-hashes.json`, the ROM header read
  at `$E00000`; `research/keyboard-layouts.json` + `.md` §5, §8; `design/validation.md` §3.1;
  `design/emulator-limitations.md`; `docs/adr/0010-tos-image-provisioning.md`.
- **Tickets:** #693 (C1), #687 (C2), #686 (C3), #685 (the seam Shift, not an OS difference), #412 (the
  sitting), #695 (this document).
