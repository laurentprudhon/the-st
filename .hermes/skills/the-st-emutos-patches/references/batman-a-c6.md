# Worked example — C6, Batman (2 disk) A under EmuTOS 1.4

The register row is C6 (`design/os-incompatibilities.md` §2 and §3A). Source image
`store/ed91a6e7080774d2.stx` (`Batman (2 disk) A.STX`), 511 046 bytes, sha256
`ed91a6e7080774d2715d92e3580fff8f37126ad0f0f1f12edd57a810c2b34c5`, 82 tracks × 1 side, 10 spt,
bootable sector checksum `$1234`.

## What the guest did

Boot sector at track 0 sector 1 is loaded at `$1004` (EmuTOS `dskbufp`) and entered at `$103E`; it
self-decrypts `$68–$199` (XOR chain `P[i] = C[i] ^ P[i-46]` for `i ≥ 46`) and drives the WD1772
through `$FF8604` (device window) / `$FF8606` (mode), PSG port A for drive/side, `$FFFA01` timing.
Two passes of the same loader body: pass 1 seeks track 1 (`$14`), reads track 1 sector 5 (`$90`), loads
`$1FD66`; the layer at `$20040` re-enters the body at `$1084` with the sector immediate at `$105`
patched `5 → 8`, `$C6–$C9` `lea $FF68`, and the tail `$182–$189` rewritten to `jmp $0001FD66`; pass 2
seeks track 1, reads sector 8, Force Interrupt `$D0`, and leaves the WD1772 Track register and head on
track 1. The stage-2 loader at `$20040` then calls XBIOS Floprd(buf `$21000`, dev 0, sect 2, track 0,
side 0, count 8).

EmuTOS 1.4 `floprd` → `set_track(0)` returns early at `bios/floppy.c:1512` because `finfo[0].cur_track`
is its own BSS still 0 (`:362`); the eight reads take track 1’s `$E5` sectors, the stage-2 decryptor
(`$2007C–$200A4`, keys `76FCD913` / `671039DF`) turns them into `F409`, and `jmp $00021000` executes
LINE-F (vector 11) → `_dopanic` at frame 513. TOS 1.62 issues Restore/Seek/Verify first and runs.

## The patch (P1)

Plaintext boot-sector delta:

- `$17C–$181`: `42 79 00 FF 82 40` (`clr.w $FF8240`) → `61 0C 4E 71 4E 71` (`bsr.s $18A` + two NOPs).
- `$18A–$199`: 16 zero bytes → `42 79 00 FF 82 40 36 BC 00 80 70 28 51 C8 FF FE`
  (`clr.w $FF8240`; `move.w #$0080,(a3)` re-arms mode = command register; `moveq #$28,d0; dbf d0,$`).
- `$19A–$1A9`: 16 zero bytes → `10 3A FF 69 0C 00 00 08 66 04 34 BC 00 03 4E 75`
  (`move.b $FF69(pc),d0` reads the loader’s own sector immediate at `$105`; `cmpi.b #8,d0`; `bne.s`
  past the command; `move.w #$0003,(a2)` = FDC Restore rate 3; `rts` to `$17E` → shared tail `$182`).

Pass 1 (immediate 5) skips the Restore; pass 2 (immediate 8) issues it, so the head and Track register
are on track 0 before the stage-2 Floprd and EmuTOS’s zero cache agrees with the hardware.

Stored sector: re-encrypt the `$68–$199` plaintext with the recurrence above; 35 stored bytes differ in
`$17C–$1FF`; the checksum word `$1FE–$1FF` moves `$7726 → $C82B` (sum kept `$1234`). The `.stx` holds
the boot sector twice — file `$16C` (track 0 image) and `$1930` (`TrackData $C0 + DataOffset $1870`) —
and the patch is 14 contiguous runs, 70 file bytes (`patches/batman-a-emutos-1.4/patch.json`).
Result sha256 `253d7245256b5180bb3739654446e19f60b507f7a7d32422b21c5b13744a2904`, store handle
`253d7245256b5180`.

## Witnesses

- EmuTOS 1.4 UK + P1, `probe --frames 1500`: FDC Restore `$03` at frame 465, Floprd `$80` at frame 496
  with T0 S2–S9, drive track 0; `pc 021180`, 19 049 691 instructions; frame-1500 picture byte-identical
  to TOS 1.62’s unpatched frame-1500 picture.
- TOS 1.62 UK + P1: frame-1200 picture byte-identical to the unpatched TOS run; `pc 021182`,
  20 371 684 instructions.
- Unpatched: EmuTOS 1.4 `pc e13ca2` / 5 899 090 (panic frame 513); TOS 1.62 `pc 021186` / 20 245 667.

## Record and apply

`laurentprudhon/the-st-software`: `patches/README.md`, `patches/batman-a-emutos-1.4/` (`patch.json`,
`apply.py`, `README.md`), root README layout row (`patches/`) and State line.

```sh
python3 patches/batman-a-emutos-1.4/apply.py <path/to/ed91a6e7080774d2.stx> <path/to/out.stx>
# writes 511046 bytes, sha256 253d7245…, store handle 253d7245256b5180
```

The store original stays untouched; the derived copy is identified by that sha256.
