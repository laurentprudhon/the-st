#!/usr/bin/env python3
"""make-tone-disk.py — a floppy whose boot sector programs the PSG and spins: the witness M1's sound row
does not have (#252).

**Why a disk.** Nothing in this tree makes a sound: the PSG is modelled and `check-audio` grades the ring,
the resampler and the gain — all headless, all silent — and the only audible path EmuTOS has is the IKBD's
key click, which no chip here models. A boot sector is the shortest guest that makes a tone: TOS reads
sector 0 of drive A, and a sector whose 256 big-endian words sum to `$1234` **is jumped into**
(`bios/blkdev.c`'s `bootcheck`; `make-tos-disk.py` leaves the checksum invalid for exactly this reason, and
says so in its own docstring).

**The arithmetic, in the model's own clock.** The PSG's clock is 2 MHz (`Sound.cs`, `design/sound-path.md`
§4) and its tone counter divides by 16 — a toggle every `N` counts at 125 kHz — so a tone A of
`N = 125000 / 440 = 284` (`$011C` in `R0`/`R1`) is **440.14 Hz** — the counter steps once per 250 kHz
entry, so a toggle is 284 entries and a full period 568. The ticket as filed said `$8A2`, which is
2210 and would be 56.6 Hz: two octaves and a fifth low. In the machine's committed block — 250 kHz, one
entry a step — that tone's half period is 284 entries and its period 568.

**What it writes**, beside `make-spect512.py`'s shape (a generator that keeps its fixture out of the tree):

    OUT.st          a 720 KB image whose sector 0 is the guest; every other byte zero
    OUT.expected    the headless expectation: the registers, the counts and the frequency a row must read

The image is a **fixture, not a disk**: every byte is a field of the run or a zero, so it can be regenerated
and compared. It is written to wherever it is asked for — `runs/<stamp>/tone.st` in the gate, never the tree.

Usage:  scripts/make-tone-disk.py OUT.st [--hz 440]
"""

import argparse
import json
import struct
import sys

SECTOR = 512

#: The machine's PSG clock and the divisor its tone counters apply — 125 kHz of toggle clock (2 MHz ÷ 16).
TONE_CLOCK = 125_000

#: The block the machine commits: one entry a step, 250 kHz (`Sound.StepTicks`).
BLOCK_RATE = 250_000


#: The LMC1992's Microwire commands, in TOS's own order (bios/dmasound.c's `lmc1992_init`): a command is
#: `(address 2 << 9) | (function << 6) | parameter`, and the six of them are volume 0 dB, both front
#: faders 0 dB, both tone bands flat, and the PSG selected into the mix.
MICROWIRE_MASK = 0x0FFE
LMC_COMMANDS = (
    (3, 40),    # volume: (0 + 80) / 2 = 40 → 0 dB (the part's power-up is −80 dB, silence)
    (5, 20),    # left front fader: (0 + 40) / 2 = 20 → 0 dB
    (4, 20),    # right front fader
    (2, 6),     # treble: (0 + 12) / 2 = 6 → 0 dB (flat)
    (1, 6),     # bass: flat, so the block's filter is the wire
    (0, 1),     # input select: INPUT_1, "mix GI sound chip output" — the PSG reaches the mix
)


def lmc_word(function: int, parameter: int) -> int:
    """One LMC1992 command, as the 16 bits the Microwire shifts out."""
    return (2 << 9) | (function << 6) | parameter


def code(fine: int, coarse: int) -> bytes:
    """The guest: the PSG's four writes, the LMC's six, and a spin.

    The sector is executed at offset 0, so the first word is a branch past the BPB's room to offset `$20` —
    the same entry `make-tos-disk.py --bootable` uses. `$FF8800` selects a PSG register and `$FF8802` writes
    it; the order is the tone's: period, volume, then the mixer, so the square starts once it is whole.

    **The guest opens the LMC1992 itself**, and that is not decoration: the PSG reaches the machine's mix
    only through the LMC, whose power-up volume is −80 dB, and this tree's EmuTOS never programs it — (#291)
    STE probe reads `$FF8941` and gets an answer where a real machine faults, so it takes the machine for a
    Falcon and skips `lmc1992_init` (#291). A tone that depended on a TOS's mixer state would witness that
    state and not the chip, so the guest sets the six registers TOS would, through `$FF8924` (the mask) and
    `$FF8922` (the data).
    """
    def byte(register: int, value: int) -> bytes:
        return bytes((0x13, 0xFC, 0x00, register, 0x00, 0xFF, 0x88, 0x00,   # MOVE.B #register,$FF8800
                      0x13, 0xFC, 0x00, value, 0x00, 0xFF, 0x88, 0x02))     # MOVE.B #value,$FF8802

    def word(value: int, low: int) -> bytes:
        """A 16-bit write to the Microwire's registers at `$FF8922`/`$FF8924`, then a wait: the shift takes
        512 ticks and a second write inside it abandons the first — the part has no queue, and TOS waits the
        same way (it polls the data register for zero), so a guest writing six commands back to back would
        land only the last."""
        return bytes((0x33, 0xFC,                                        # MOVE.W #imm,$FF89xx
                      (value >> 8) & 0xFF, value & 0xFF,
                      0x00, 0xFF, 0x89, low,
                      0x30, 0x3C, 0x00, 0x60,                            # MOVE.W #$60,D0
                      0x51, 0xC8, 0xFF, 0xFE))                           # DBRA D0, *

    program = b"".join((
        byte(0, fine & 0xFF),         # R0: tone A, fine
        byte(1, coarse & 0x0F),       # R1: tone A, coarse (four bits)
        byte(8, 0x0F),                # R8: channel A's volume, 15 of 15 — fixed, no envelope
        word(MICROWIRE_MASK, 0x24),   # the mask, so every bit but the stop bit is shifted out
    ))

    for function, parameter in LMC_COMMANDS:
        program += word(lmc_word(function, parameter), 0x22)

    program += byte(7, 0x3E)          # R7: the mixer — tone A on, tones B/C and all noise off
    program += b"\x60\xFE"            # spin: BRA.S to itself, for ever
    return program


def boot_sector(fine: int, coarse: int) -> bytes:
    """Sector 0: the BRA, the guest at `$20`, and the checksum in its last word."""
    program = code(fine, coarse)
    if 0x20 + len(program) > 510:
        raise SystemExit(f"the guest is {len(program)} bytes, and the sector's last word is the checksum")

    sector = bytearray(SECTOR)
    sector[0:2] = b"\x60\x1E"          # BRA.S +0x1E: over the BPB's room, to offset $20
    sector[0x20:0x20 + len(program)] = program

    # The checksum: the 256 words must sum to $1234, so the last word carries the difference. That word is
    # the door TOS opens — `make-tos-disk.py` leaves it invalid for exactly this reason.
    words = struct.unpack(">255H", bytes(sector[:510]))
    sector[510:512] = struct.pack(">H", (0x1234 - sum(words)) & 0xFFFF)
    return bytes(sector)


def image(fine: int, coarse: int, tracks: int = 80, sides: int = 2, sectors: int = 9) -> bytes:
    """One sector of guest, then zeroes: the Atari boot checksum is the only door this disk needs."""
    total = tracks * sides * sectors
    disk = bytearray(total * SECTOR)
    disk[0:SECTOR] = boot_sector(fine, coarse)
    return bytes(disk)


def expectation(hz: float, fine: int, coarse: int) -> dict:
    """What a headless row must read: the registers, the toggle clock and the period's own sample count."""
    period = (coarse << 8) | fine
    frequency = TONE_CLOCK / period
    return {
        "format": "the-st/tone/1",
        "note": "What the PSG's output must be for a boot sector that programs it: a square wave at "
                "125 000 / N hertz, one toggle every N entries of the machine's 250 kHz block. A row that "
                "reads only `peak > 0` would pass a DC offset; the period is the witness.",
        "guest": {
            "entry": "sector 0 offset $20 (BRA.S +$1E from the boot sector's first word)",
            "registers": {"R0": fine, "R1": coarse, "R7": 0x3E, "R8": 0x0F},
            "writes": "$FF8800 selects, $FF8802 writes; period, volume, then the mixer",
        },
        "tone": {
            "channel": 0,
            "period": period,
            "toggleClockHz": TONE_CLOCK,
            "frequencyHz": round(frequency, 2),
            "blockRateHz": BLOCK_RATE,
            "halfPeriodEntries": period,
            "periodEntries": period * 2,
        },
        "door": {
            "checksumWord": 0x1234,
            "why": "TOS's bootcheck reads sector 0 of drive A and jumps into it only when its 256 big-endian "
                   "words sum to $1234 (roms/emutos-1.4/src/bios/blkdev.c); a sector TOS skips is silent for "
                   "the wrong reason",
        },
    }


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="write a bootable disk whose guest plays a tone (#252)")
    parser.add_argument("out", help="the .st image to write")
    parser.add_argument("--hz", type=float, default=440.0, help="the tone's frequency, in hertz (default 440)")
    parser.add_argument("--tracks", type=int, default=80)
    parser.add_argument("--sides", type=int, default=2)
    parser.add_argument("--sectors", type=int, default=9)
    args = parser.parse_args(argv)

    if not 30.0 <= args.hz <= 15_000.0:
        parser.error("the PSG's tone range is about 30 Hz to 125 kHz; pick a frequency inside it")

    period = round(TONE_CLOCK / args.hz)
    if not 1 <= period <= 0x0FFF:
        parser.error(f"{args.hz} Hz needs a period of {period}, and the register pair holds 12 bits")

    fine, coarse = period & 0xFF, (period >> 8) & 0x0F
    disk = image(fine, coarse, args.tracks, args.sides, args.sectors)

    with open(args.out, "wb") as handle:
        handle.write(disk)

    expected = expectation(args.hz, fine, coarse)
    with open(f"{args.out}.expected", "w", encoding="utf-8") as handle:
        json.dump(expected, handle, indent=1)
        handle.write("\n")

    boot = disk[:SECTOR]
    checksum = sum(struct.unpack(">256H", boot)) & 0xFFFF
    print(f"wrote {args.out} — {len(disk):,} bytes, {args.tracks} tracks x {args.sides} side(s) "
          f"x {args.sectors} sectors, boot checksum ${checksum:04X}")
    print(f"  guest: R0 = ${fine:02X}, R1 = ${coarse:02X} — tone A at {TONE_CLOCK:,} / {period} = "
          f"{expected['tone']['frequencyHz']} Hz: one toggle every {period} entries of the 250 kHz block, "
          f"a full period every {2 * period}")
    print(f"  wrote {args.out}.expected — the registers, the counts and the frequency check-tone reads")
    return 0 if checksum == 0x1234 else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
