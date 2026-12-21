# A boot-sector guest — the machine's cheapest program, and how to grade it

When the subject is a *chip* and no shipped guest reaches it (a tone, a video mode, a device the desktop
never touches), the cheapest witness is a boot sector: 512 bytes, no filesystem, no linker. This file is
the recipe and the traps.

## 1. The door: the boot checksum

TOS reads sector 0 of drive A into its own buffer and **jumps into it only when the sector's 256
big-endian words sum to `$1234`** (`roms/emutos-1.4/src/bios/blkdev.c`'s `bootcheck` → `regsafe_call`). A
sector that fails the sum is skipped and TOS goes on to mount the volume — which is why a fixture that
leaves it deliberately invalid (`scripts/make-tos-disk.py`'s own docstring) is a fine *non-booting* disk
and a terrible tone test: the machine idles and a row written against it reads silence honestly, for the
wrong reason.

The fixup goes in the sector's **last word** (`$1FE`), computed as `$1234 - sum(words[0..254])`; the guest
code must therefore end before `$1FE`.

## 2. The sector's shape

```
$000  60 1E              BRA.S +$1E   → entry at $020 (the entry make-tos-disk --bootable uses)
$020  the guest          MOVE.B #imm,$FF8800 / $FF8802 pairs, MOVE.W #imm,$FF89xx, loops
$1FE  the checksum word
```

Everything else in the image is zero. A 720 KB image (80 tracks x 2 sides x 9 sectors) is the geometry the
loader's size table and TOS's own floppy path both take, and it is what the boot row already proves; state
the geometry in the generator's own output rather than leaving it implicit.

Write it with a `scripts/`-side generator that keeps the fixture out of the tree (`runs/<stamp>/`), prints
the measured checksum, and writes a companion expectation file (registers, counts, the arithmetic) — the
`make-spect512.py` shape: a reproducible oracle, never a vendored byte. Prove reproducibility by running it
twice and comparing the sha256.

## 3. Watching it happen

The guest runs from TOS's own boot buffer, so the two instants you need are TOS's, not yours:

- `_dskbufp` (`$4C6` in the image's `.sym`) holds the buffer's address (typically `$001004`); the guest's
  entry is `buffer + $20`.
- Poll `PeekLong(0x4C6)` once a frame: the frame at which the buffer's first word is the guest's own first
  word (`$601E`) is **TOS read the sector**; the frame at which `Cpu.PC` falls inside the buffer is **the
  CPU entered it**; the frame at which a register the guest writes holds its value is **the guest ran**.
  Those three numbers are the row's proof, and they separate "TOS never read the disk" from "TOS read it
  and skipped it" from "the guest ran and did nothing observable".
- For a 720 KB image with the shipped EmuTOS the read lands around frame 312 and the jump at 313; the boot
  scan is the end of the ROM's start-up, so allow ~1 200 frames before believing "it never booted".

## 4. Making a *sound*: the arithmetic and the two gates

**The PSG's tone clock.** The channel clock is 2 MHz and its tone counter divides by 16 — a 125 kHz toggle
clock — so a period register of `N` is `125 000 / N` Hz (440 Hz = **284** = `$011C`). The machine's
committed block is 250 kHz and one block entry is one counter step, so a **toggle is `N` entries and a
full period is `2N`** — an easy factor of two to get wrong in either direction.

**Two gates stand between the chip and the mix**, and both are silent when closed:

1. the PSG's own `R7` mixer (a set bit means *disabled*) and `R8` volume; and
2. the **LMC1992**, whose power-up is volume code 0 = **-80 dB with the input selector at 0**: the PSG does
   not reach the mix at all until someone programs it. **Who programs it is the question, and the answer
   is the machine's BIOS, not the fixture.** An STE build of TOS probes `$FF8901` (its `SCNTL` must

**A page that faults its own gaps must still answer a word at a register's base** — TOS 1.62's STE setup is
`clr.w $FF8900`, a read-modify-write of `SCNTL`, so a hole rule that faults every read in `$FF8900-$FF89FF`
faults the boot it is meant to model. Grade the identity with a **second OS**; the recipe is in
`the-st-virtual-chips`' `references/sound-notes.md`, "The page's holes, and the word at a register's base".
   *answer*) and `$FF8941` (the Falcon's data port must *fault*), and on that pair it sets
   `has_microwire` and runs `lmc1992_init` at start-up; the probe is a **boolean** — 1 when the access
   completes, 0 when the 68000 takes a bus error (`bios/vectors.S`) — so "the byte at `$FF8941` reads
   non-zero" is not the question and an I/O page that answers every byte of its window answers it wrong.
   **Write the guest to program only the chip** (the PSG), and grade the mixer after a boot with **no**
   guest at all: `LmcVolume == 40` (0 dB), `LmcInput == 1`, and the transfer count is the BIOS's own. A
   guest that un-mutes the mixer itself makes the fixture's registers the witness and hides a decode whose
   probe answers everything — the tone is then audible for the wrong reason, and the model's defect ships.
   The six words are still worth knowing for reading a captured trace: volume 40, both front faders 20,
   treble/bass 6, input 1.

**The Microwire's three traps.** The registers are `$FF8922` (data) and `$FF8924` (mask) — not the PSG's
`$FF88xx` page, where a typo'd address writes a register that does not exist and every counter stays at
zero. **Each write starts a 512-tick shift and abandons the one before it**: six commands back to back
land only the last. TOS polls the data register for zero between them; a bare-metal guest puts a `DBRA`
wait (~1 000 ticks) after every word. And **the frame is the bits the mask shifts out, of which the last
eleven are the message**: TOS writes `(command << 1) | 1` with the mask at `$0FFE` (`dmasound.c:77`,
`:157`), so the command occupies bits 11..1 of the register and bit 0 is the stop bit (`ENABLE`) the mask
clears. A model that reads `word & 0x7FF` is **one bit low**: the device field shifts off the top, every
frame decodes as device `00`, and the part silently ignores it. Derive the frame from the mask — `$0FFE`
and `$07FF` are both "eleven clocks" and place the command differently — and when a fixture and its row
agree on a frame convention, check that convention against the ROM's own `write_microwire`, because a
fixture written beside the model is the one witness that cannot see the model's mistake.

## 5. Grading it without ears

Read the **period, not the amplitude**. `peak > 0` passes a DC offset; the witness is the distance between
the block's zero crossings, which is `N` entries for a square wave. Compute the crossings from the left
channel (every other entry), the mean distance between them, and compare against `125 000 / N` — a correct
row reads the mean to a hundredth of an entry.

A negative that proves the row grades the *door*: zero the checksum word, re-run, and the machine should sit
at the PSG's reset values for the whole window. Keep both verdicts.

## 6. The rule that catches a wrong guest

A generator and its checker written in one sitting share their mistakes: the guest that wrote one address
byte wrong and the parser that matched that wrong byte agreed, and the row was green over a program that
touched nothing. Always keep one assertion that reads **a counter the machine kept** — Microwire transfers,
PSG toggles, sector reads — because zero there is the only signal that the writes never landed.

## 7. A literal FAT12 fixture disk and a GEMDOS base-page witness

When the witness needs TOS to mount a volume, read sectors and install a process base page, build the disk
as literals in the check (never commit an image) and drive the boot sector directly through the FDC/DMA
registers:

- **Byte order splits at the boundary**: the DOS BPB/FAT fields are little-endian, the 68000 PRG header
  (`$601A`, `tlen` at +2, `absflag` at +26) is big-endian. Keep a separate big-endian writer; a PRG whose
  `$601A` was written little-endian is rejected silently and TOS falls through to the desktop.
- **The FAT copies overwrite the payload.** Sectors 2..4 and 5..7 of a 720 KB image are the FATs, so a
  destination-byte check that compares against a formula payload fails: compare `MemoryView.Dump` against
  the fixture's own sector bytes (`FixtureSector`), and clear the root region so the directory scan meets
  a zero end marker.
- **A boot sector can issue WD1772 Read Sector itself**: write the DMA pointer low/mid/high to
  `$FF860D/$FF860B/$FF8609`, set `$FF8606` to choose CA1/CA2, write the sector count/track/sector through
  `$FF8604`, then `$0080` (spin-up wait) to the command register; leave a `DBRA` delay longer than a
  spin-up plus read. **A `DBRA` displacement is relative to the extension word's address, not the end of
  its word**: a self-loop needs `$FFFE` and the outer loop `$FFF6`, not `$FFFC/$FFF4`; the wrong encoding
  jumps into the middle of the previous instruction and hangs the guest.
- **The base-page witness uses the desktop OS process**: break on `Breaks.MemoryChanges(_run, 4)`, skip
  the partial/zero candidates (`_run` is a long written as two words), and accept the base page whose
  `p_tbase` is a ROM entry (`_ui_start`). At the pause, `p_lowtpa == basePageAddress`, `p_hitpa` ends the
  TPA, `p_xdta == base + $80` (`p_cmdlin`), `MemoryView.Dump(base, 4)` reads `p_lowtpa` back big-endian,
  and `Dump(base, 256)` must equal `machine.PeekBytes(base, 256)` byte for byte. The PD offsets are
  `p_lowtpa` 0, `p_hitpa` 4, `p_tbase` 8, `p_tlen` 12, `p_dbase` 16, `p_dlen` 20, `p_bbase` 24,
  `p_blen` 28, `p_xdta` 32, `p_parent` 36, `p_flags` 40, `p_env` 44.
- **The desktop's breakpoint is a PC range, not an exact word**: batch boundaries have already fetched
  the extension word, and `_evnt_multi` spans only about `$E0` bytes (`_evnt_dclick` follows at `+$F2`).
  A `+$1000` range catches `_shel_get` first; use `[desktop, desktop + $E0)` plus `_gl_apid != 0`.
  Expect `p_xdta` to move to the desktop's own DTA by the time the desktop breakpoint is reached —
  compare the stable base-page fields there and keep the breakpoint snapshot for the byte-for-byte dump.
