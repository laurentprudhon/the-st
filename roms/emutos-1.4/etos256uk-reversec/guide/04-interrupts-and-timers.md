# 4 — Interrupts and timers

The processor cannot watch the screen, the keyboard and the disk at once; the chips around it do,
and they **interrupt** it when something happens. This chapter is the interrupt path: the lines
from the chips to the processor, the MFP 68901 that most of them pass through, and the handlers
that run in response.

## The MFP 68901

The Mostek 68901 (the MFP) is a peripheral chip with two jobs: eight parallel I/O pins (GPIP) and
sixteen interrupt sources, four of them timers. Everything is on odd addresses of `$FFFA01`–`$FFFA2F`;
the machine's vocabulary names each register (`HW_MFP_GPIP`, `HW_MFP_AER`, `HW_MFP_DDR`,
`HW_MFP_IERA`/`HW_MFP_IERB`, `HW_MFP_IPRA`/`HW_MFP_IPRB`, `HW_MFP_ISRA`/`HW_MFP_ISRB`,
`HW_MFP_IMRA`/`HW_MFP_IMRB`, `HW_MFP_VR`, `HW_MFP_TACR`/`HW_MFP_TBCR`/`HW_MFP_TCDCR`, the timer
data registers and the USART stub).

An interrupt source raises a bit in the pending register; the same numbered bit in the enable and
mask registers (`IER` and `IMR`) decides whether it reaches the interrupt line. The sources are
named in `MachineMfpSource` (`MFP_SOURCE_0_CENTRONICS_BUSY` … `MFP_SOURCE_15_SINT_STE_SOUND_FRAME_END`);
the 16 rows of the catalogue give each source its bit, its line and its vector. The MFP pulls
level 6 of the processor's interrupt priority lines, and answers the acknowledge cycle with a
vector byte computed from `VR`: `(VR & 0xF0) + source`, so source *n* is vector `$40 + n` — slot
`$100 + 4n` — in EmuTOS's default configuration **(static)**.

The timers are the clock of the operating system. Timer A, B, C and D count down a reload value at
a prescaler chosen by their control register; the prescalers are the `MachineMfpTimer` values
(`MFP_TIMER_STOPPED`, `MFP_TIMER_DIV4`, `MFP_TIMER_DIV10`, `MFP_TIMER_DIV16`, `MFP_TIMER_DIV50`,
`MFP_TIMER_DIV64`, `MFP_TIMER_DIV100`, `MFP_TIMER_DIV200`, `MFP_TIMER_EVENT_COUNT`). Timer C is
the 200 Hz system tick (one interrupt every 5 milliseconds); Timer A and B are the general-purpose
timers XBIOS exposes **(static)**.

## Setting the MFP up

`_mfp_init` does two things on boot: it clears the register file from `GPIP` up to the USART
control register, and it writes the vector register **(static)**:

```c
void _mfp_init() @ 0x00E0A0E8 {
  a0 = 0xFA01w;  // 0x00E0A0E8  movea.w #$FA01,a0
  goto.s L_00E0A0F4;  // 0x00E0A0EC  bra.s $00E0A0F4
L_00E0A0EE:
  *(u8*)a0 = 0b;  // 0x00E0A0EE  move.b #$00,(a0)
  a0 += 2;  // 0x00E0A0F2  addq.l #2,a0
L_00E0A0F4:
  sr = a0 == 0xFA2Dw;  // 0x00E0A0F4  cmpa.w #$FA2D,a0
  if (sr.ls) goto.s L_00E0A0EE;  // 0x00E0A0F8  bls.s $00E0A0EE
  *(u8*)HW_MFP_VR = 0x48b;  // 0x00E0A0FA  move.b #$48,$00FFFA17  ; MFP VR (vector base bits 7-4 (default $40 in EmuTOS mfp_init; vector = base + selected source), bit 3 S = software EOI mode (clearing S clears in-service) ; VR: vector base $40 (source n -> vector 64+n), S bit 3 = True (software EOI); bits 0-2 unused)
  rts();  // 0x00E0A100  rts
}
```

`$48` is the value the vocabulary calls `MFP_VR_DEFAULT_BASE` (`$40`) with `MFP_VR_SOFTWARE_EOI`
(`$08`) set. `_mfpint` is the XBIOS call that installs a handler for a source **(static)**:
disables the source, computes the slot from the source number, stores the handler's longword
there, and enables it again.

## The vertical blank

The screen is drawn sixty (or fifty) times a second, and between one field and the next the video
chip raises the vertical blank interrupt — autovector level 4, slot `$70`. EmuTOS's handler is
`_int_vbl`. It does not do the work itself: it counts the frame, walks the queue of VBL routines
programs have installed, and loads the palette if a new one was requested **(static)**.

```c
u32 _int_vbl() uses(_blink, _detect_monitor_change, _flopvbl) @ 0x00E0075E {
  (*(u32*)FRCLOCK)++;  // 0x00E0075E  addq.l #1,$00000466  ; _frclock (~tosvars.ld:62 _frclock        = 0x466;        /* number of VBL routines processed */)
  (*(u16*)VBLSEM)--;  // 0x00E00762  subq.w #1,$00000452  ; _vblsem (~tosvars.ld:56 _vblsem         = 0x452;        /* if > 0, the VBL routine is executed */)
  if (sr.mi) goto L_00E00802;  // 0x00E00766  bmi.w $00E00802
  movem_l_from(0x7FFF, *(u32*)(--sp));  // 0x00E0076A  movem.l d0/d1/d2/d3/d4/d5/d6/d7/a0/a1/a2/a3/a4/a5/a6,-(sp)
  (*(u32*)VBCLOCK)++;  // 0x00E0076E  addq.l #1,$00000462  ; _vbclock (~tosvars.ld:61 _vbclock        = 0x462;        /* number of VBL routines executed */)
  jsr(_detect_monitor_change);  // 0x00E00772  jsr $FFE0AD90
  jsr(_blink);  // 0x00E00778  jsr $FFE0C1F6
```

The first line increments `_frclock` before the semaphore test, so the frame counter advances even
when the VBL routine is held off; `_vblsem` is the gate a program can lower while it changes the
queue. Farther down, `_int_vbl` takes the palette pointer `_colorptr`, clears it, and copies the
sixteen words it points at into the Shifter's registers starting at `HW_SHIFTER_PALETTE_0` — the
palette request XBIOS programs use instead of writing the hardware mid-frame **(static)**. Then
it walks the queue of VBL routines and returns.


![The vertical blank path](schemas/14-vbl-chain.svg)

*Figure 4.1 — the VBL interrupt: vector 0x70, _int_vbl's frame counters and semaphore, and the queue of handlers it walks.*

## The horizontal blank and the other levels

Level 2 is the horizontal blank, `_int_hbl`; the STE's sound frame end and the MFP's own timer C
tick come through the MFP at their source vectors (`VEC_MFP_SOURCE_5_TIMER_C_VECTOR`). The
processor's interrupt mask in `sr` decides which levels are accepted at any moment: EmuTOS raises
the mask to `$2700` around critical sections and lowers it to let interrupts in **(static)**.
