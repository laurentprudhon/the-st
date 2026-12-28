# 8 — BIOS and XBIOS

The BIOS (trap #13) is the oldest layer: the device calls that TOS inherited from the 8-bit Ataris.
The XBIOS (trap #14) is the ST's own layer: the screen, the timers, the sound and the machine's
extensions. Both dispatch through the two tables of chapter 7. This chapter is what their
functions do, grouped by what a program asks for.

## BIOS: character devices and disks

The BIOS reaches the character devices (console, printer, auxiliary, MIDI, keyboard) through the
four calls every Atari program knows **(static)**:

- `Bconstat` and `Bcostat` ask whether a character device has a byte to read, or can take a byte
  to write.
- `Bconin` reads a byte, `Bconout` writes one. EmuTOS's implementations are `_bconout0` … `_bconout5`
  (the console, printer, auxiliary, MIDI, keyboard and screen) and `_bconstat0` … `_bconstat5`
  beside them; the console path is `_bconout2`, which sends a character to the screen through the
  VT52 emulator (`_cputc`, `_vt52_init`).
- The console has its own state: `_con_state`, `_conterm` and `_cursconf` for the cursor.

The disk side is the BIOS parameter block and the raw sector calls **(static)**:

- `Getbpb` returns the pointer to a drive's BIOS parameter block; `_getbpb` finds it, and
  `_blkdev_getbpb` builds it for a block device.
- `Rwabs` reads or writes absolute sectors. `_lrwabs` routes the request to the block device
  drivers: `_floprd`/`_flopwr` for the floppy, `_acsi_rw` and `_ide_rw` for hard disks.
- `_drvmap` reports which drives exist, `_mediach` whether a disk was changed, `_tickcal` the
  timer calibration.
- `Setexc` lets a program replace an exception vector; `_setexc` does the work.

## XBIOS: the screen

The screen calls are the ones this book has already met from the hardware side: `_getrez` reads the
Shifter mode (chapter 3), `_physbase` and `_logbase` report and set the screen base, `_setpalette`
loads a palette from memory and `_setcolor` sets one register, and `_setscreen` changes all three
at once (address, resolution, palette). `_initialise_palette_registers` and
`_screen_init_mode` are their boot-time helpers. `_vsync` waits for the next vertical blank by
watching the frame counter **(static)**:

```c
u32 _vsync() uses(_stop_until_interrupt) @ 0x00E0AC6C {
  movem_l_from(0x040C, *(u32*)(--sp));  // 0x00E0AC6C  movem.l d2/d3/a2,-(sp)
  u16 reg_d2 @ d2;
  move_from_sr(reg_d2);  // 0x00E0AC70  move.w sr,d2
  move_to_sr(0x2300);  // 0x00E0AC72  move.w #$2300,sr
  u32 reg_d3 @ d3;
  reg_d3 = *(u32*)abs_l(FRCLOCK);  // 0x00E0AC76  move.l $00000466,d3  ; _frclock (~tosvars.ld:62 _frclock        = 0x466;        /* number of VBL routines processed */)
  lea(_stop_until_interrupt, a2);  // 0x00E0AC7C  lea $FFE13C78,a2
  goto.s L_00E0AC86;  // 0x00E0AC82  bra.s $00E0AC86
L_00E0AC84:
  jsr(a2);  // 0x00E0AC84  jsr (a2)
L_00E0AC86:
  d0 = *(u32*)abs_l(FRCLOCK);  // 0x00E0AC86  move.l $00000466,d0  ; _frclock (~tosvars.ld:62 _frclock        = 0x466;        /* number of VBL routines processed */)
  sr = reg_d3 == d0l;  // 0x00E0AC8C  cmp.l d0,d3
  if (sr.eq) goto.s L_00E0AC84;  // 0x00E0AC8E  beq.s $00E0AC84
  move_from_sr(d0w);  // 0x00E0AC90  move.w sr,d0
  move_to_sr(reg_d2);  // 0x00E0AC92  move.w d2,sr
  movem_l_to(0x040C, *(u32*)(sp++));  // 0x00E0AC94  movem.l (sp)+,d2/d3/a2
  rts();  // 0x00E0AC98  rts
}
```

It reads the old frame count `_frclock`, then loops: while the count is unchanged it calls
`_stop_until_interrupt` (which executes a `STOP` instruction so the processor sleeps until the next
interrupt), and it restores the interrupt mask it found on entry (`move_from_sr`/`move_to_sr`).
The `and`-mask `$2300` raises the priority mask to 3 so the VBL (level 4) can still interrupt **(static)**.
`_vsync` is what a program calls between animation frames.


![struct FontHead — the 90-byte font record](schemas/07-fonthead.svg)

*Figure 8.1 — a font header: its character-offset table points at the glyph data; the system fonts are placed at their addresses in the ROM image.*

## XBIOS: interrupts and timers

The XBIOS exposes the MFP directly **(static)**:

- `_jdisint` and `_jenabint` disable and enable an interrupt source (clearing and setting its bit in
  the MFP's mask registers).
- `_mfpint` installs a handler for a source — the function of chapter 2 and 4 **(static)**:

```c
void _mfpint(inout u16 num @ sp + 4) uses(_jdisint, _jenabint) @ 0x00E0A19E {
  u32 reg_d3 @ d3;
  push(reg_d3);  // 0x00E0A19E  move.l d3,-(sp)
  push(d2l);  // 0x00E0A1A0  move.l d2,-(sp)
  u32 vector @ sp + 6;
  reg_d3 = vector;  // 0x00E0A1A2  move.l 14(sp),d3
  d2 = num;  // 0x00E0A1A6  move.w 12(sp),d2
  d2w &= 0x0F;  // 0x00E0A1AA  andi.w #$000F,d2
  push(d2w);  // 0x00E0A1AE  move.w d2,-(sp)
  jsr(pc + _jdisint);  // 0x00E0A1B0  jsr $00E0A102(pc)  ; _jdisint (bios/mfp.c:43 num &= 0x0F;)
  movea_w(d2w, a0);  // 0x00E0A1B4  movea.w d2,a0
  lea(a0 + 0x40, a0);  // 0x00E0A1B6  lea 64(a0),a0
  adda_l(a0, a0);  // 0x00E0A1BA  adda.l a0,a0
  *(u32*)(a0 + a0l) = reg_d3;  // 0x00E0A1BC  move.l d3,0(a0,a0.l)
  sp += 2;  // 0x00E0A1C0  addq.l #2,sp
  num = d2;  // 0x00E0A1C2  move.w d2,12(sp)
  pop(d2l);  // 0x00E0A1C6  move.l (sp)+,d2
  pop(reg_d3);  // 0x00E0A1C8  move.l (sp)+,d3
  goto.s _jenabint;  // 0x00E0A1CA  bra.s $00E0A156  ; _jenabint (bios/mfp.c:63 num &= 0x0F;)
}
```

The head shows EmuTOS 1.4's frameless calling convention as the reversible C now reads it:
`_mfpint` takes a word argument at entry offset `sp + 4` and writes it back (`inout u16 num`),
and the handler — the long at entry offset `sp + 6` — is read-only, so it is declared as a local
`u32 vector @ sp + 6;` at its first use. The names are EmuTOS's own (`bios/mfp.c`: `void
mfpint(WORD num, LONG vector)`), which is why the head calls the source `num` and the handler
`vector` **(static)**. After the two pushes the same slots are `12(sp)` and
`14(sp)`; the compiler rebases each use to the entry offset and the bytes are the original ones
**(static)**.

`_mfpint` takes the vector number (the source) and the handler; it disables the source, computes
the vector slot at `(16 + source) × 4` — that is, `$40 + source` times 4: the default VR base
`$40` — stores the handler longword there, and tail-calls `_jenabint` to enable it. (The `add.l
a0,a0` twice is the multiply by four.) `_xbtimer` sets a timer's prescaler and reload value, and
`_timeout_gpip` and `_init_system_timer` configure the tick **(static)**.


![_mfpint flow](schemas/15-mfpint-flow.svg)

*Figure 8.2 — _mfpint(num, vector): mask the source, disable it, compute the vector slot at (0x40 + source) × 4, store the handler and tail-call _jenabint.*

## XBIOS: input, sound and the machine

- The keyboard and mouse: `_ikbd_writeb`/`_ikbdws` send IKBD commands, `_Initmous` sets the mouse
  mode, `_kbrate` the key repeat rate, `_kbd_int` the receive handler.
- The sound chip: `_snd_init` initialises the PSG, `_giaccess` reads and writes one PSG register,
  `_dosound` plays a register-write stream under Timer A; `_ongibit`/`_offgibit` toggle the PSG's
  port bits (the printer and drive select lines).
- The STE: `_locksnd`, `_soundcmd`, `_setbuffer`, `_buffoper`, `_buffptr` and `_sndstatus` drive
  the DMA sound, with `_detect_dmasound` and `_dmasound_init` at boot **(static)**.
- The machine: the version and identification calls read the cookies `_cookie_init` created
  (chapter 6), and `_getcookie` looks one up. The `_machine_name` text
  and `_cprintf`/`_kprintf` formatters print the boot banner.
