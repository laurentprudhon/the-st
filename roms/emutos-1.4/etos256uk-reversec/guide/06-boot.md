# 6 — From reset to the desktop prompt

This is the second half of the book: what EmuTOS's own functions do, in the order the machine runs
them. It starts at the reset vector and follows the boot to the point where the desktop takes over.

## The first instructions

The 68000 fetches its initial stack pointer and program counter from `$000` and `$004` and starts
executing at whatever address the ROM's vector has put there. In EmuTOS the ROM begins with a
two-byte branch over its own header to `_main`, which branches to the real boot routine. That
routine is small and dense **(static)**:

```c
u32 _main_cont() @ 0x00E0004E {
  move_to_sr(0x2700);  // 0x00E0004E  move.w #$2700,sr
  sr = *(u8*)HW_SCU_MEMORY_CONFIGURATION_RCONFIG < 0x0Cb;  // 0x00E00052  cmpi.b #$0C,$00FF8001  ; Memory configuration (RCONFIG) (bits 3-2: bank size code (00 = 128 KB, 01 = 512 KB, 10 = 2 MB, 11 undecoded); bits 1-0 stored but unused (both banks share the size on the GSTMCU); low nibble stored (& 0x0F))
  if (sr.lt) goto.s L_00E00060;  // 0x00E00058  blt.s $00E00060
  *(u8*)HW_SCU_MEMORY_CONFIGURATION_RCONFIG = 5b;  // 0x00E0005A  move.b #$05,$00FF8001  ; Memory configuration (RCONFIG) (bits 3-2: bank size code (00 = 128 KB, 01 = 512 KB, 10 = 2 MB, 11 undecoded); bits 1-0 stored but unused (both banks share the size on the GSTMCU); low nibble stored (& 0x0F))
L_00E00060:
  lea(abs_l(0x1000), sp);  // 0x00E00060  lea $00001000,a7  ; __low_stram_start (~emutos.ld:106 __low_stram_start = .;)  ; _shifty (~bios/lowstram.c:53 UBYTE shifty; /* reflects the status up/down of mode keys */)  ; _stktop (~emutos.ld:96 _stktop = .;)  ; lowstram.o (-)
  vector_install(VEC_ILLEGAL_INSTRUCTION_VECTOR, 0x00E00074);  // 0x00E00066  move.l #$00E00074,$00000010  ; illegal instruction vector (vector 4 ; subscribes handler at $E00074 to source illegal opcode (and the absent MOVE from USP forms))
  u32 reg_d0 @ d0;
  reg_d0 = 0;  // 0x00E0006E  moveq #$00,d0
}
```

Read it piece by piece **(static)**:

- `move.w #$2700,sr` raises the interrupt mask to 7 and sets the supervisor bit: nothing can
  interrupt the processor while it sets up.
- The comparison against `$0C` reads the SCU's memory configuration byte
  (`HW_SCU_MEMORY_CONFIGURATION_RCONFIG`) and, if the machine is a plain ST whose bank size code is
  below that, writes `$05` — the 512 KB/2 MB bank configuration the GSTMCU needs.
- `lea $1000,a7` puts the stack at the start of low ST RAM, below the ROM's variables.
- `vector_install(VEC_ILLEGAL_INSTRUCTION_VECTOR, 0x00E00074)` puts the ROM's handler for illegal
  instructions into vector 4 — the handler at `0x00E00074` in turn installs a bus-error handler at
  `0x00E00088`, and both return the machine to a known state if the software is a cartridge.
- The routine returns 0 in `d0` (named `reg_d0` in the excerpt, its one use in the function).


![From reset to the desktop](schemas/02-boot-flow.svg)

*Figure 6.1 — the boot sequence: reset vectors, _main, the boot body, meminit, machine detection, _cookie_init and _biosmain, ending in the desktop or the shell.*

## Memory and machine detection

`meminit` (at `0x00E00158`) sizes the RAM: it writes and reads back patterns above the 512 KB
boundary, finds the top of memory, and fills in the system variables that describe it (`_phystop`
at `$42E`, `_membot` at `$432`, `_memtop` at `$436`). `memdone` finishes the check and hands on.

A little later `_machine_detect` and `_machine_init` decide *which* Atari this is — an ST, an STE,
a Mega STe, a TT — by reading the machine's identification bytes and testing for the STE's SCU
and DMA sound. The results live in the RAM flags the rest of the system tests: `_has_ste_shifter`
(the flag `_physbase` read in chapter 3), `_has_blitter`, `_has_dmasound`, `_has_nova` and the
cookie jar **(static)**.

## The system set-up

With memory and machine known, the boot installs the platform:

- `_mfp_init` (chapter 4) clears the MFP and sets its vector base; `_init_system_timer` starts the
  200 Hz Timer C tick, so `_int_timerc` begins firing.
- `_init_acia_vecs` and `_kbd_init` set up the keyboard and MIDI ACIA interrupts and start the
  IKBD.
- `_screen_init_mode` writes the Shifter's mode and base registers for the boot resolution and
  fills the palette (`_initialise_palette_registers`); `_set_screen_shift` prepares the screen
  offsets.
- `_cookie_init` creates the cookie jar in RAM **(static)**:

```c
u32 _cookie_init() @ 0x00E133E4 {
  lea(abs_l(0x74E0), a0);  // 0x00E133E4  lea $000074E0,a0  ; cookie.o (-)
  clr_l(*(u32*)a0);  // 0x00E133EA  clr.l (a0)
  u32 reg_d0 @ d0;
  reg_d0 = 0x14;  // 0x00E133EC  moveq #$14,d0
  *(u32*)abs_l(0x74E4) = reg_d0;  // 0x00E133EE  move.l d0,$000074E4
  *(u32*)abs_l(P_COOKIES) = a0;  // 0x00E133F4  move.l a0,$000005A0  ; _p_cookies (~tosvars.ld:106 _p_cookies      = 0x5a0;        /* pointer to cookie jar */)
  rts();  // 0x00E133FA  rts
}
```

The jar is a zero-terminated list of (tag, value) longword pairs; `_cookie_add` and `_cookie_get`
fill it with what the machine detected (the _MCH, _VDO, _SND, _FDC tags and the rest), so programs
can ask the system directly instead of probing the hardware **(static)**.


![The cookie jar](schemas/09-cookie-jar.svg)

*Figure 6.2 — the cookie jar: _p_cookies points at a zero-terminated list of (tag, value) pairs; a tag is four ASCII bytes such as _CPU, _MCH or _VDO.*

## From the BIOS to the desktop

`_osinit_before_xmaddalt` and `_osinit_after_xmaddalt` finish the operating system's own memory
and process tables. Then `_biosmain` starts the BIOS main loop — the BIOS service dispatcher — and
the GEMDOS trap (`_trap1`), the XBIOS trap (`_xbiostrap`) and the AES entry are all live. If an
AUTO folder program or `COMMAND.PRG` exists, the desktop runs; if not, the machine waits at the
GEMDOS prompt. `_deskmain` is the desktop's own loop, and `_cmdmain` the command shell's.

The version string the boot prints, `_version` at `0x00E16754`, is the four bytes `"1.4\0"`
**(static)**. Chapters 7 to 10 follow the calls a program can make from this point.
