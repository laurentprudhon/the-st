# 5 — Input, sound and storage

Three more chips make the machine an Atari ST: the keyboard and MIDI processors, the sound chip,
and the disk controller behind the DMA. This chapter is what each one looks like from the
operating system's side.

## The ACIAs: keyboard, mouse and MIDI

The ST has two MC6850 ACIA chips, each with a control/status register and a data register. The
keyboard ACIA sits at `HW_ACIA_IKBD_ACIA_CONTROL_STATUS` (`$FFFC00`) and
`HW_ACIA_IKBD_ACIA_DATA` (`$FFFC02`), clocked at 7 812.5 baud (the 500 kHz clock divided by 64 —
`ACIA_CLOCK_DIV64` in `MachineAciaControl`). The MIDI ACIA at
`HW_ACIA_MIDI_ACIA_CONTROL_STATUS` (`$FFFC04`) and `HW_ACIA_MIDI_ACIA_DATA` (`$FFFC06`) runs at
31 250 baud **(static)**.

The keyboard ACIA does not talk to the keys directly: a small microprocessor in the keyboard (the
IKBD) reads the matrix, tracks the mouse, and sends compact packets to the ACIA. The ST's side
receives a byte per key press or release, and three-byte packets for mouse movement. EmuTOS's
`_ikbd_writeb` and `_ikbdws` push commands the other way (set the LED, change the mouse mode, set
the repeat rate); `_kbd_int` and `_Initmous` handle what comes back **(static)**.

Both ACIAs raise their interrupt through the MFP's GPIP4 pin — `GPIP4_ACIA_IRQ` in
`MachineMfpGpip` — which is MFP source 6, vector 70 (`$118`). `_int_acia` is the shared handler.


![The KeyTbl struct and the UK tables](schemas/08-keytbl.svg)

*Figure 5.1 — the 30-byte UK keyboard record at 0x00E03F2E: seven pointers, the feature word, and the 128-byte scan-code tables behind them.*

## The PSG: tone, noise and envelope

The sound chip is a YM2149, reached through two bytes: `HW_PSG_REGISTER_SELECT` (`$FF8800`) to
pick a register and `HW_PSG_DATA` (`$FF8802`) to write it. There are sixteen registers, named in
`MachinePsgRegister`: three channels with a 12-bit tone period each (`PSG_R0_CHANNEL_A_TONE_PERIOD_FINE`
through `PSG_R5_CHANNEL_C_TONE_PERIOD_COARSE`), a noise period (`PSG_R6_NOISE_PERIOD`), a mixer
that enables tones and noise per channel (`PSG_R7_MIXER_AND_PORT_DIRECTIONS`), three levels with
an envelope mode bit (`PSG_R8`–`PSG_R10`), the 16-bit envelope period and its shape
(`PSG_R11`–`PSG_R13`), and two 8-bit I/O ports (`PSG_R14_PORT_A_DATA`, `PSG_R15_PORT_B_DATA`)
that the ST also uses for the floppy drive selects and the printer **(static)**.

EmuTOS's console bell and `_dosound`, the XBIOS call that plays a stream of PSG register writes
under timer A, go through these registers; `_giaccess` reaches them one register at a time.

## The STE's DMA sound

The STE adds a second sound path: a DMA channel that streams 8-bit samples from memory at one of
four rates. `HW_DMA_SOUND_STE_DMA_SOUND_CONTROL_SCNTL` (`$FF8901`) starts and stops it (bit 0
enable, bit 1 repeat at the frame end); `HW_DMA_SOUND_STE_DMA_SOUND_FRAME_BASE_HIGH`/`MIDDLE`/`LOW`
set the buffer's start and `…FRAME_TOP…` its end, while `…COUNTER…` report the position reading.
`HW_DMA_SOUND_SAMPMOD_SAMPLE_MODE` (`$FF8920`) picks the rate — `DMA_RATE_6258HZ`,
`DMA_RATE_12517HZ`, `DMA_RATE_25033HZ`, `DMA_RATE_50066HZ` in `MachineDmaRate` — and its
`DMA_MONO` bit selects mono; the LMC1992 mixer is programmed through `HW_DMA_SOUND_MICROWIRE_DATA`
and `HW_DMA_SOUND_MICROWIRE_MASK` **(static)**. The frame-end interrupt is SINT, MFP source 15.

EmuTOS detects the hardware at boot (`_detect_dmasound`), initialises it in `_dmasound_init`, and
exposes it through the XBIOS calls `_locksnd`, `_soundcmd`, `_setbuffer`, `_buffoper` and the
rest **(static)**.

## The disk controller and the DMA

Sectors move between memory and disk through the MFD/DMA chip (the U300). It has one data register
and one control/status register: `HW_FDC_DMA_MFD_DMA_DATA_SECTOR_COUNT` (`$FF8604`) is either the
window onto the floppy controller's own registers or the sector count, depending on bit 4 of the
mode word; `HW_FDC_DMA_MFD_DMA_CONTROL_STATUS` (`$FF8606`) takes the mode on a write (bits for the
FDC's address lines, the ACSI port, the DMA direction, the DRQ gate) and reports the status on a
read. The DMA address is a 24-bit counter in `HW_FDC_DMA_MFD_DMA_ADDRESS_COUNTER_HIGH`/`MIDDLE`/`LOW`
(`$FF8609`/`$FF860B`/`$FF860D`) **(static)**.

Behind that window sit the WD1772 floppy controller (the `_floprd`, `_flopwr` and `_flopfmt` calls
drive it) and the ACSI/IDE hard disk path (`_acsi_rw`, `_ide_rw`, with `_send_ide_command` issuing
the ATA commands and waiting for the drive) **(static)**. `_blkdev_init` reads the partition table
and builds the BIOS parameter blocks the filesystem uses.

## The blitter (STE)

The STE's blitter at `$FF8A00`–`$FF8A3D` copies and combines bitmaps: sixteen halftone words
(`HW_BLITTER_HALFTONE_0` … `HW_BLITTER_HALFTONE_15`), source and destination increment and base
registers, the X/Y count registers, the halftone and logic operation bytes and the control byte
that starts it. `MachineBlitterControl` names the control bits: `BLITTER_BUSY` starts and holds
the run, `BLITTER_HOG` keeps the bus, `BLITTER_SMUDGE` uses the halftone, and the second control
register has `BLITTER_FXSR` and `BLITTER_NFSR` for the fill modes **(static)**.

The XBIOS call `Blitmode` (named `xbios_blitmode` in the reversible C) reports and
sets the mode; the VDI uses the blitter for screen copies when it is enabled.
