#!/usr/bin/env python3
"""make-reference-disk.py — the reference workload (#65): a FAT12 floppy whose guest exercises every chip.

Why a fixture disk. The frame measurement (G8) has always been EmuTOS's own boot to the desktop: CPU,
System Control Unit, the beam and the MFP's clock, and little else. A machine that is finished needs a
second, *mixed* workload — one guest that keeps the disk, the blitter, the sound path, the timers, the
video raster and the CPU busy at the same time, so that a change to any one of them is priced on the
work it will actually be paid on. The owner's game disks are not in the tree (ADR 0010 §4), so this
script writes its own: a 720 KB, 80 x 2 x 9 FAT12 volume with a root program `REFER.PRG` and a data
file `REFER.DAT`.

Two guest variants (the W2 mix ruling, #745):

  * `--variant low` (default) — the low-res 50 Hz mixed guest. Sets up the hardware: MFP Timer B in
    delay mode (TBCR /100) and Timer A in delay mode, each bursty — Timer B ~45 interrupts on every
    16th frame, Timer A ~98 on every 8th frame, off otherwise; YM2149 registers 0-10 written once
    per frame (R7 keeps port A's drive/side latch on its output, as the ROM's floppy driver needs
    it); STE DMA sound looping a 4 KB square-wave buffer at 12 517 Hz mono (SAMPMOD $81, SCNTL = 3)
    with its buffer registers read once a frame; a recurring disk load burst (a 1 500-frame cycle:
    open, one 180 224-byte Fread — 352 sectors, TOS reading at ~1 FDC command a frame — close,
    1 148 quiet frames); a video base flip every 2 frames between two screen pages. The frame
    loop is keyed on `_frclock` ($466): palette
    rotates 91 word writes through the doubled table, 7 blits totalling 2 848 words (5 HOG copies
    over LOP 0/3/6 and HOP 0/1/2, 1 skewed no-HOG copy writing FXSR/NFSR/SKEW, 1 LOP 0 fill), YM
    registers 0-10, the DMA buffer reads, then 1 200 rounds of `add`/`sub`/`dbra` arithmetic.
  * `--variant mono` — the 1st Word Plus shape: run with `--monitor mono`, mono 640 x 400 50 Hz
    ($FF8260 = 2, $FF820A = 2), a light TOS-tick poll (four rounds of `_frclock`/GPIP/`_hz_200`/
    `$4A2/4A4` reads around a small compute chunk, then XBIOS Vsync — no `_frclock` spin), a burst
    of 5 no-HOG skewed blits
    (18 125 words) every 125th frame, ~0.5 YM data writes a frame, no palette, no DMA sound, no
    Timer A/B, no disk, no base writes.

`--skip` leaves blocks out so the same guest measures each path by contrast (`compute`, `palette`,
`blit`, `ym`, `dma`, `timerb`, `timera`, `disk`): it is a study switch, not a mode of the workload.
The guest writes progress words at $F000 + 4n and the results of its GEMDOS calls at $F080/$F084 so
a run can be shown to have executed the block it claims to — `boot --peek F000:32 --peek F080:8`.

Usage:  scripts/make-reference-disk.py OUT.st [--variant low|mono] [--skip BLOCKS] [--listing]
"""

import argparse
import struct

SECTOR = 512
TRACKS = 80
SIDES = 2
SECTORS_PER_TRACK = 9
CLUSTER_BYTES = 2 * SECTOR

COMPUTE_ROUNDS_LOW = 1200        # 1 200 rounds = 10 800 instructions a frame (9 a round)
COMPUTE_CHUNK_MONO = 403         # per frame; ~547 rounds with poll/Vsync overhead = ~4 935 instr/f
DISK_CYCLE_QUIET = 1148          # frames without a Fread after the burst
DISK_FREAD_BYTES = 180224        # one whole-file Fread (352 sectors; TOS reads at ~1 FDC cmd/frame, see block)
DATA_BYTES = 180224              # 352 x 512
DISK_BURST_FRAMES = DATA_BYTES // DISK_FREAD_BYTES
DISK_FIRST_DELAY = 205           # first burst opens at guest frame 206 (emulator frame ~1500)


# ---------------------------------------------------------------------------------------------
# A minimal 68000 assembler: labels, PC-relative and absolute operands, the instruction set this
# guest uses. A fixup is (position, kind, label) resolved after every label is bound. The encodings
# are the manual's (`MOVE`: 00 ss ddd MMM rrr with Dn=0, An=1, (An)=2, (An)+=3, -(An)=4,
# d16(An)=5, d16(An,Xn)=6, xxx.W/l=7|0/1; #imm=7|4).
# ---------------------------------------------------------------------------------------------

class Asm:
    def __init__(self):
        self.code = bytearray()
        self.labels = {}
        self.fixups = []

    def w(self, *words):
        for word in words:
            self.code += struct.pack(">H", word & 0xFFFF)

    def l(self, value):
        self.code += struct.pack(">I", value & 0xFFFFFFFF)

    def align(self):
        if len(self.code) & 1:
            self.code.append(0)

    def label(self, name):
        assert name not in self.labels, f"label {name} defined twice"
        self.labels[name] = len(self.code)

    def ref(self, kind, name):
        self.fixups.append((len(self.code), kind, name))
        if kind in ("abs32", "disp16"):
            self.l(0) if kind == "abs32" else self.w(0)
        elif kind == "abs16":
            self.w(0)

    # --- control ---
    def rts(self): self.w(0x4E75)
    def rte(self): self.w(0x4E73)
    def nop(self): self.w(0x4E71)
    def trap(self, n): self.w(0x4E40 | (n & 15))
    def stop(self, imm): self.w(0x4E72, imm)

    def _b(self, opcode, label): self.w(opcode); self.ref("disp16", label)
    def bra(self, label): self._b(0x6000, label)
    def bsr(self, label): self._b(0x6100, label)
    def bne(self, label): self._b(0x6600, label)
    def beq(self, label): self._b(0x6700, label)
    def bcc(self, label): self._b(0x6400, label)
    def bcs(self, label): self._b(0x6500, label)
    def bpl(self, label): self._b(0x6A00, label)
    def bmi(self, label): self._b(0x6B00, label)
    def dbra(self, dn, label): self.w(0x51C8 | dn); self.ref("disp16", label)

    # --- immediates ---
    def moveq(self, imm, dn): self.w(0x7000 | (dn << 9) | (imm & 0xFF))
    def move_l_imm_d(self, imm, dn): self.w(0x203C | (dn << 9)); self.l(imm)
    def move_w_imm_d(self, imm, dn): self.w(0x303C | (dn << 9)); self.w(imm)
    def move_b_imm_d(self, imm, dn): self.w(0x103C | (dn << 9)); self.w(imm & 0xFF)

    def move_l_imm_abs(self, imm, address): self.w(0x23FC); self.l(imm); self.l(address)
    def move_w_imm_abs(self, imm, address): self.w(0x33FC); self.w(imm); self.l(address)
    def move_b_imm_abs(self, imm, address): self.w(0x13FC); self.w(imm & 0xFF); self.l(address)

    def move_l_d_abs(self, dn, address): self.w(0x23C0 | dn); self.l(address)
    def move_w_d_abs(self, dn, address): self.w(0x33C0 | dn); self.l(address)
    def move_b_d_abs(self, dn, address): self.w(0x13C0 | dn); self.l(address)

    def move_l_abs_d(self, address, dn): self.w(0x2039 | (dn << 9)); self.l(address)
    def move_w_abs_d(self, address, dn): self.w(0x3039 | (dn << 9)); self.l(address)
    def move_b_abs_d(self, address, dn): self.w(0x1039 | (dn << 9)); self.l(address)

    def move_l_a_abs(self, an, address): self.w(0x23C8 | an); self.l(address)
    def move_l_abs_a(self, address, an): self.w(0x2079 | (an << 9)); self.l(address)

    # --- register moves ---
    def move_l_d_d(self, src, dst): self.w(0x2000 | (dst << 9) | src)
    def move_w_d_d(self, src, dst): self.w(0x3000 | (dst << 9) | src)
    def move_b_d_d(self, src, dst): self.w(0x1000 | (dst << 9) | src)

    def move_l_an_d(self, an, dn): self.w(0x2010 | (dn << 9) | an)
    def move_w_an_d(self, an, dn): self.w(0x3010 | (dn << 9) | an)
    def move_l_anp_d(self, an, dn): self.w(0x2018 | (dn << 9) | an)
    def move_w_anp_d(self, an, dn): self.w(0x3018 | (dn << 9) | an)
    def move_b_anp_d(self, an, dn): self.w(0x1018 | (dn << 9) | an)

    def move_l_d_an(self, dn, an): self.w(0x2080 | (an << 9) | dn)
    def move_l_a_an(self, dn, an): self.w(0x2088 | (an << 9) | dn)
    def move_l_a_a(self, src, dst): self.w(0x2048 | (dst << 9) | src)
    def move_l_d_anp(self, dn, an): self.w(0x20C0 | (an << 9) | dn)

    def move_w_d_an(self, dn, an): self.w(0x3080 | (an << 9) | dn)
    def move_w_d_anp(self, dn, an): self.w(0x30C0 | (an << 9) | dn)
    def move_b_d_an(self, dn, an): self.w(0x1080 | (an << 9) | dn)

    def move_l_d_predec(self, dn, an): self.w(0x2100 | (an << 9) | dn)
    def move_l_an_predec(self, src, an): self.w(0x2108 | (an << 9) | src)
    def move_w_d_predec(self, dn, an): self.w(0x3100 | (an << 9) | dn)
    def move_l_imm_predec(self, imm, an): self.w(0x213C | (an << 9)); self.l(imm)
    def move_w_imm_predec(self, imm, an): self.w(0x313C | (an << 9)); self.w(imm)

    def move_l_d_disp(self, dn, an, disp): self.w(0x2140 | (an << 9) | dn); self.w(disp)
    def move_w_d_disp(self, dn, an, disp): self.w(0x3140 | (an << 9) | dn); self.w(disp)
    def move_b_d_disp(self, dn, an, disp): self.w(0x1140 | (an << 9) | dn); self.w(disp)
    def move_w_disp_predec(self, an_src, disp, an_dest): self.w(0x3100 | (an_dest << 9) | 0x28 | an_src); self.w(disp)

    def move_l_disp_d(self, an, dn, disp): self.w(0x2028 | (dn << 9) | an); self.w(disp)
    def move_w_disp_d(self, an, dn, disp): self.w(0x3028 | (dn << 9) | an); self.w(disp)
    def move_b_disp_d(self, an, dn, disp): self.w(0x1028 | (dn << 9) | an); self.w(disp)
    def move_w_imm_disp(self, imm, an, disp): self.w(0x317C | (an << 9)); self.w(imm); self.w(disp)

    # --- addresses ---
    def lea_abs(self, an, address): self.w(0x41F9 | (an << 9)); self.l(address)
    def lea_pc(self, an, label): self.w(0x41FA | (an << 9)); self.ref("disp16", label)
    def pea_pc(self, label): self.w(0x487A); self.ref("disp16", label)
    def pea_abs(self, address): self.w(0x4879); self.l(address)

    # --- arithmetic ---
    def addq_l_d(self, n, dn): self.w(0x5080 | ((n & 7) << 9) | dn)
    def addq_w_d(self, n, dn): self.w(0x5040 | ((n & 7) << 9) | dn)
    def addq_l_a(self, n, an): self.w(0x5088 | ((n & 7) << 9) | an)
    def subq_l_d(self, n, dn): self.w(0x5180 | ((n & 7) << 9) | dn)
    def subq_l_a(self, n, an): self.w(0x5188 | ((n & 7) << 9) | an)

    def add_l_d_d(self, src, dst): self.w(0xD080 | (dst << 9) | src)
    def add_w_d_d(self, src, dst): self.w(0xD040 | (dst << 9) | src)
    def add_l_d_an(self, dn, an): self.w(0xD090 | (dn << 9) | an)
    def add_w_d_a(self, dn, an): self.w(0xD0C8 | (dn << 9) | an)
    def sub_l_d_d(self, src, dst): self.w(0x9080 | (dst << 9) | src)
    def or_l_d_d(self, src, dst): self.w(0x8080 | (dst << 9) | src)

    def addi_l_d(self, imm, dn): self.w(0x0680 | dn); self.l(imm)
    def addi_w_d(self, imm, dn): self.w(0x0640 | dn); self.w(imm)
    def subi_l_d(self, imm, dn): self.w(0x0480 | dn); self.l(imm)
    def andi_l_d(self, imm, dn): self.w(0x0280 | dn); self.l(imm)
    def andi_w_d(self, imm, dn): self.w(0x0240 | dn); self.w(imm)
    def andi_b_d(self, imm, dn): self.w(0x0200 | dn); self.w(imm & 0xFF)
    def ori_b_d(self, imm, dn): self.w(0x0000 | dn); self.w(imm & 0xFF)
    def ori_w_d(self, imm, dn): self.w(0x0040 | dn); self.w(imm)
    def eori_b_d(self, imm, dn): self.w(0x0A00 | dn); self.w(imm & 0xFF)
    def cmpi_l_d(self, imm, dn): self.w(0x0C80 | dn); self.l(imm)
    def cmpi_w_d(self, imm, dn): self.w(0x0C40 | dn); self.w(imm)
    def cmp_w_d_d(self, src, dst): self.w(0xB040 | (dst << 9) | src)
    def cmp_l_d_d(self, src, dst): self.w(0xB080 | (dst << 9) | src)

    def tst_l_d(self, dn): self.w(0x4A80 | dn)
    def tst_w_d(self, dn): self.w(0x4A40 | dn)
    def tst_l_an(self, an): self.w(0x4A90 | an)
    def tst_w_disp(self, an, disp): self.w(0x4A68 | an); self.w(disp)
    def tst_b_abs(self, address): self.w(0x4A39); self.l(address)

    def clr_l_d(self, dn): self.w(0x4280 | dn)
    def clr_w_d(self, dn): self.w(0x4240 | dn)
    def clr_w_disp(self, an, disp): self.w(0x4268 | an); self.w(disp)

    def swap(self, dn): self.w(0x4840 | dn)
    def lsl_l_imm(self, n, dn): self.w(0xE188 | ((n & 7) << 9) | dn)
    def lsr_l_imm(self, n, dn): self.w(0xE088 | ((n & 7) << 9) | dn)
    def lsl_w_imm(self, n, dn): self.w(0xE148 | ((n & 7) << 9) | dn)
    def lsr_w_imm(self, n, dn): self.w(0xE048 | ((n & 7) << 9) | dn)

    def movem_l_store_predec(self, an, mask): self.w(0x48E0 | an, mask)
    def movem_l_load_postinc(self, an, mask): self.w(0x4CD8 | an, mask)

    # mask helpers: the register list as bit n = Dn (n<8) / A(n-8); reversed for predecrement
    @staticmethod
    def reversed_mask(normal):
        out = 0
        for bit in range(16):
            if normal & (1 << bit):
                out |= 1 << (15 - bit)
        return out

    def resolve(self):
        for position, kind, name in self.fixups:
            assert name in self.labels, f"undefined label {name}"
            target = self.labels[name]
            if kind == "abs32":
                self.code[position:position + 4] = struct.pack(">I", target)
            elif kind == "abs16":
                self.code[position:position + 2] = struct.pack(">H", target & 0xFFFF)
            elif kind == "disp16":
                disp = target - position            # the extension word's own index is the base
                assert -32768 <= disp <= 32767, f"branch to {name} out of range ({disp})"
                self.code[position:position + 2] = struct.pack(">h", disp)
            else:
                raise AssertionError(kind)
        return bytes(self.code)


# ---------------------------------------------------------------------------------------------
# The guest. Register use: a6 = this program's variables (set at entry and reloaded after every
# GEMDOS call); the handlers MOVEM-save what they touch and reload a6 themselves.
# ---------------------------------------------------------------------------------------------

V_CLK, V_TICK, V_FRAME, V_FH = 0, 4, 8, 12        # long, long, long, word
V_BASE, V_FLAG, V_HIGH, V_MID0, V_MID1 = 16, 20, 21, 22, 23   # long, byte, byte, byte, byte
V_DSK, V_DRUN, V_BLITD, V_TACTR = 24, 28, 32, 36  # long, long, long, long
V_END = 40

TB_SAVE_NORMAL = 0x0103           # d0, d1, a0 (bit n = Dn for n < 8, A(n-8) after)
BLITSRC_BYTES = 8192


def emit_wait_blit(a, tag):
    a.label(f"bl_wait_{tag}")
    a.tst_b_abs(0xFF8A3C)
    a.bmi(f"bl_wait_{tag}")


def emit_blit(a, tag, xcount, ycount, src_off, dst_off, sx, sy, dx, dy, hop, lop,
              hog=False, skew=False, ctrl_byte=0x80):
    """One blitter transfer through U101's registers: wait BUSY, addresses, increments, HOP/LOP,
    counts, then the control write (word 0x8000 / 0xC000, or a byte with FXSR/NFSR/SKEW)."""
    emit_wait_blit(a, tag)
    a.lea_pc(0, "blitsrc")
    if src_off:
        a.addi_l_d(src_off, 0)
    a.move_l_d_abs(0, 0xFF8A24)          # source address
    screen_offset(a, dst_off)            # d0 = the guest's base shadow + offset
    a.move_l_d_abs(0, 0xFF8A32)          # destination address
    a.move_w_imm_abs(sx, 0xFF8A20)       # src X inc
    a.move_w_imm_abs(sy, 0xFF8A22)       # src Y inc
    a.move_w_imm_abs(dx, 0xFF8A2E)       # dst X inc
    a.move_w_imm_abs(dy, 0xFF8A30)       # dst Y inc
    a.move_w_imm_abs(0xFFFF, 0xFF8A28)   # end mask 1
    a.move_w_imm_abs(0xFFFF, 0xFF8A2A)   # end mask 2
    a.move_w_imm_abs(0xFFFF, 0xFF8A2C)   # end mask 3
    a.move_w_imm_abs((hop << 8) | lop, 0xFF8A3A)   # HOP high byte, LOP low byte
    a.move_w_imm_abs(xcount, 0xFF8A36)   # X COUNT
    a.move_w_imm_abs(ycount, 0xFF8A38)   # Y COUNT
    if skew:
        for value in (0x88, 0xC0, 0xC8):   # FXSR/NFSR/SKEW, Word Plus's #686 shape
            a.move_b_imm_abs(value, 0xFF8A3D)
        a.move_b_imm_abs(ctrl_byte, 0xFF8A3C)
    elif hog:
        a.move_w_imm_abs(0xC000, 0xFF8A3C)  # BUSY + HOG, skew 0
    else:
        a.move_w_imm_abs(0x8000, 0xFF8A3C)  # BUSY, skew 0


def program(skip=(), variant="low"):
    """Assemble REFER.PRG. `skip` names the blocks an ablation leaves out (study only)."""
    assert variant in ("low", "mono")
    a = Asm()
    skip = set(skip)
    low = variant == "low"

    def mark(n):
        # a progress word at $F000 + 4n: the harness peeks it as the guest's own witness
        a.move_l_imm_abs(0xAB000000 | n, 0xF000 + n * 4)

    # ---- entry ----------------------------------------------------------------
    mark(0)
    a.lea_pc(6, "vars")
    a.move_l_abs_d(0x466, 0)                 # _frclock: the VBL long the loop polls
    a.move_l_d_disp(0, 6, V_CLK)

    # keep the guest's own base shadow (V_BASE) and its high/middle bytes for the flips
    a.move_l_abs_d(0x44E, 0)                 # _v_bas_ad: TOS's screen base
    a.move_l_d_disp(0, 6, V_BASE)
    a.move_l_disp_d(6, 1, V_BASE)
    a.lsr_l_imm(8, 1)
    a.move_b_d_disp(1, 6, V_MID0)            # bits 15-8
    a.eori_b_d(0x80, 1)                      # the second page: middle byte ^ 0x80
    a.move_b_d_disp(1, 6, V_MID1)
    a.move_l_disp_d(6, 1, V_BASE)
    a.lsr_l_imm(16, 1)
    a.move_b_d_disp(1, 6, V_HIGH)            # bits 23-16

    # mode registers: low-res 50 Hz, or mono 640 x 400 50 Hz
    a.move_b_imm_abs(0x02, 0xFF820A)         # SYNCSEL: 50 Hz
    a.move_b_imm_abs(0x00 if low else 0x02, 0xFF8260)   # STERMODE: 0 low-res, 2 mono
    if low:
        a.move_b_imm_abs(0x00, 0xFF820D)     # base low byte 0 (aligned pages)
        a.move_b_disp_d(6, 0, V_MID0)
        a.move_b_d_abs(0, 0xFF8203)
        a.move_b_disp_d(6, 0, V_HIGH)
        a.move_b_d_abs(0, 0xFF8201)

    if low and "timerb" not in skip:
        a.lea_pc(0, "timerb_handler")
        a.move_l_a_abs(0, 0x120)             # vector $48 (source 8 = Timer B)
        a.move_b_imm_abs(0x00, 0xFFFA1B)     # TBCR: stopped
        a.move_b_imm_abs(0x00, 0xFFFA21)     # TBDR
        a.move_b_abs_d(0xFFFA07, 1)          # clear IERA bit 0
        a.andi_b_d(0xFE, 1)
        a.move_b_d_abs(1, 0xFFFA07)
        a.move_b_abs_d(0xFFFA13, 1)          # clear IMRA bit 0
        a.andi_b_d(0xFE, 1)
        a.move_b_d_abs(1, 0xFFFA13)
    if low and "timera" not in skip:
        a.move_l_imm_d(0, 0)
        a.move_l_d_disp(0, 6, V_TACTR)
        a.lea_pc(0, "timera_handler")
        a.move_l_a_abs(0, 0x134)             # vector $4D (source 13 = Timer A)
        a.move_b_imm_abs(0x00, 0xFFFA19)     # TACR: stopped
        a.move_b_imm_abs(0x00, 0xFFFA1F)     # TADR
        a.move_b_abs_d(0xFFFA07, 1)          # clear IERA bit 5
        a.andi_b_d(0xDF, 1)
        a.move_b_d_abs(1, 0xFFFA07)
        a.move_b_abs_d(0xFFFA13, 1)          # clear IMRA bit 5
        a.andi_b_d(0xDF, 1)
        a.move_b_d_abs(1, 0xFFFA13)
    mark(1)

    # YM2149 setup: tone A at ~440 Hz for the low guest; silent registers for the mono one
    if low and "ym" not in skip:
        # R7 bit 6 is port A's direction: the ROM drives the floppy's drive/side lines through it
        # (bios/floppy.c set_psg_porta writes register 14, and the latch only reaches the pins while
        # bit 6 is set) — a mixer write that clears it deselects drive A and GEMDOS times out.
        for reg, value in ((0, 0x1C), (1, 0x01), (7, 0x7E), (8, 0x0C), (13, 0x00)):
            a.move_b_imm_abs(reg, 0xFF8800)
            a.move_b_imm_abs(value, 0xFF8802)
    if not low and "ym" not in skip:
        for reg, value in ((7, 0x7E), (13, 0x00)):
            a.move_b_imm_abs(reg, 0xFF8800)
            a.move_b_imm_abs(value, 0xFF8802)
    mark(2)

    # STE DMA sound (low guest only): loop a 4 KB buffer at 12 517 Hz mono
    # SAMPMOD $81 = mono, code 1 = 12 517 Hz ($82 is 25 033 Hz — §35.2 corrects the old label)
    if low and "dma" not in skip:
        a.lea_pc(0, "dma_buf")
        a.move_l_d_d(0, 0)
        a.move_b_d_abs(0, 0xFF8907)          # base low
        a.lsr_l_imm(8, 0)
        a.move_b_d_abs(0, 0xFF8905)          # base mid
        a.lsr_l_imm(8, 0)
        a.move_b_d_abs(0, 0xFF8903)          # base high
        a.lea_pc(0, "dma_end")
        a.subi_l_d(2, 0)
        a.move_b_d_abs(0, 0xFF8913)          # top low
        a.lsr_l_imm(8, 0)
        a.move_b_d_abs(0, 0xFF8911)          # top mid
        a.lsr_l_imm(8, 0)
        a.move_b_d_abs(0, 0xFF890F)          # top high
        a.move_b_imm_abs(0x81, 0xFF8921)     # SAMPMOD: mono | code 1 (12 517 Hz)
        a.move_b_imm_abs(0x03, 0xFF8901)     # SCNTL: enable + repeat
    mark(3)

    # disk state: the first burst opens at guest frame 360 (emulator frame ~1500)
    if low and "disk" not in skip:
        a.move_l_imm_d(DISK_FIRST_DELAY, 0)
        a.move_l_d_disp(0, 6, V_DSK)
        a.move_l_imm_d(0, 0)
        a.move_l_d_disp(0, 6, V_DRUN)
        a.move_w_imm_d(0, 0)
        a.move_w_d_disp(0, 6, V_FH)
    if low:
        a.move_l_imm_d(0, 0)
        a.move_l_d_disp(0, 6, V_BLITD)
    mark(4)
    mark(5)

    # ---- the frame loop -------------------------------------------------------
    a.label("main")

    if low:
        # poll _frclock until the VBL moves it (the spin is part of the low guest)
        a.move_l_abs_d(0x466, 0)
        a.move_l_disp_d(6, 1, V_CLK)
        a.cmp_l_d_d(1, 0)
        a.beq("main")
        a.move_l_d_disp(0, 6, V_CLK)
    else:
        # light TOS-tick-paced wait: four poll rounds of the low-memory / GPIP reads the editor
        # makes, one compute chunk a frame, then XBIOS Vsync (the supervisor STOP inside TOS)
        for _ in range(3):
            a.move_b_abs_d(0xFFFA01, 1)      # GPIP
            a.move_l_abs_d(0x4BA, 1)         # _hz_200
            for _ in range(3):
                a.move_w_abs_d(0x4A2, 1)     # TOS variables the editor reads
                a.move_w_abs_d(0x4A4, 1)
            a.move_l_abs_d(0x466, 1)         # _frclock
        if "compute" not in skip:
            a.move_w_imm_d(COMPUTE_CHUNK_MONO, 2)
            a.lea_pc(0, "scratch")
            a.moveq(0, 3)
            a.label("work_loop")
            a.add_l_d_an(3, 0)
            a.addq_l_d(1, 3)
            a.move_l_d_d(3, 4)
            a.add_l_d_an(4, 0)
            a.move_l_d_d(4, 5)
            a.sub_l_d_d(3, 5)
            a.add_l_d_d(5, 3)
            a.dbra(2, "work_loop")
        a.move_w_imm_predec(37, 7)           # XBIOS Vsync
        a.trap(14)
        a.addq_l_a(2, 7)
        a.lea_pc(6, "vars")

    a.move_l_disp_d(6, 0, V_FRAME)
    a.addq_l_d(1, 0)
    a.move_l_d_disp(0, 6, V_FRAME)
    a.move_l_d_abs(0, 0xF018)                # progress: the guest's frame counter

    if low and "timerb" not in skip:
        # Timer B burst: on every 16th frame at ~2 234 Hz (TBDR 11, TBCR /100), off otherwise
        a.move_l_disp_d(6, 0, V_FRAME)
        a.andi_l_d(15, 0)
        a.bne("tb_off")
        a.move_b_imm_abs(0x0B, 0xFFFA21)     # TBDR = 11 -> 1 100 MFP clocks
        a.move_b_imm_abs(0x06, 0xFFFA1B)     # TBCR: delay, /100
        a.move_b_abs_d(0xFFFA07, 1)
        a.ori_b_d(0x01, 1)
        a.move_b_d_abs(1, 0xFFFA07)
        a.move_b_abs_d(0xFFFA13, 1)
        a.ori_b_d(0x01, 1)
        a.move_b_d_abs(1, 0xFFFA13)
        a.bra("tb_done")
        a.label("tb_off")
        a.move_b_abs_d(0xFFFA07, 1)
        a.andi_b_d(0xFE, 1)
        a.move_b_d_abs(1, 0xFFFA07)
        a.move_b_abs_d(0xFFFA13, 1)
        a.andi_b_d(0xFE, 1)
        a.move_b_d_abs(1, 0xFFFA13)
        a.move_b_imm_abs(0x00, 0xFFFA1B)     # TBCR: stopped
        a.label("tb_done")

    if low and "timera" not in skip:
        # Timer A burst: on every 7th frame at ~4 915 Hz (TADR 5, TACR /100), off otherwise
        # (~98 a burst frame, ~14 a frame mean — the 13.75 target)
        a.move_l_disp_d(6, 0, V_TACTR)
        a.tst_l_d(0)
        a.beq("ta_on")
        a.subq_l_d(1, 0)
        a.move_l_d_disp(0, 6, V_TACTR)
        a.bra("ta_off")
        a.label("ta_on")
        a.move_l_imm_d(6, 0)
        a.move_l_d_disp(0, 6, V_TACTR)
        a.move_b_imm_abs(0x05, 0xFFFA1F)     # TADR = 5 -> 500 MFP clocks
        a.move_b_imm_abs(0x06, 0xFFFA19)     # TACR: delay, /100
        a.move_b_abs_d(0xFFFA07, 1)
        a.ori_b_d(0x20, 1)
        a.move_b_d_abs(1, 0xFFFA07)
        a.move_b_abs_d(0xFFFA13, 1)
        a.ori_b_d(0x20, 1)
        a.move_b_d_abs(1, 0xFFFA13)
        a.bra("ta_done")
        a.label("ta_off")
        a.move_b_abs_d(0xFFFA07, 1)
        a.andi_b_d(0xDF, 1)
        a.move_b_d_abs(1, 0xFFFA07)
        a.move_b_abs_d(0xFFFA13, 1)
        a.andi_b_d(0xDF, 1)
        a.move_b_d_abs(1, 0xFFFA13)
        a.move_b_imm_abs(0x00, 0xFFFA19)     # TACR: stopped
        a.label("ta_done")

    if low and "palette" not in skip:
        # palette: 91 word writes a frame, cycling the 16 entries (5 x 16 + 11)
        a.move_l_disp_d(6, 0, V_FRAME)
        a.andi_l_d(15, 0)
        a.lsl_l_imm(1, 0)
        a.lea_pc(4, "pal")                   # a4 = the rotation start (kept)
        a.add_w_d_a(0, 4)
        a.lea_abs(1, 0xFF8240)
        a.move_w_imm_d(4, 3)                 # 5 full rotations (dbra runs N+1 times)
        a.label("pal_outer")
        a.move_l_a_a(4, 0)                  # a0 = a4
        a.move_w_imm_d(15, 2)
        a.label("pal_loop")
        a.move_w_anp_d(0, 1)                 # (a0)+ -> d1
        a.move_w_d_anp(1, 1)                 # d1 -> (a1)+  (a1 is the palette register address)
        a.dbra(2, "pal_loop")
        a.lea_abs(1, 0xFF8240)               # rewind the palette pointer each rotation
        a.dbra(3, "pal_outer")
        a.move_l_a_a(4, 0)
        a.move_w_imm_d(10, 2)                # the last 11 writes
        a.label("pal_tail")
        a.move_w_anp_d(0, 1)
        a.move_w_d_anp(1, 1)
        a.dbra(2, "pal_tail")

    if low and "blit" not in skip:
        # 7 blits / 2 848 words: 5 HOG copies over LOP 0/3/6 and HOP 0/1/2, a skewed no-HOG copy, a fill
        emit_blit(a, "hog1", 16, 32, 0, 1600, 2, 32, 2, 160, 0, 3, hog=True)
        emit_blit(a, "hog2", 16, 32, 0, 4800, 2, 32, 2, 160, 1, 6, hog=True)
        emit_blit(a, "hog3", 16, 32, 0, 8000, 2, 32, 2, 160, 2, 0, hog=True)
        emit_blit(a, "hog4", 16, 32, 0, 11200, 2, 32, 2, 160, 1, 3, hog=True)
        emit_blit(a, "hog5", 16, 32, 0, 14400, 2, 32, 2, 160, 0, 6, hog=True)
        emit_blit(a, "skew", 16, 8, 0, 17600, 2, 32, 2, 160, 1, 6, skew=True, ctrl_byte=0x80)
        emit_blit(a, "fill", 40, 4, 0, 19200, 2, 32, 2, 160, 0, 0, ctrl_byte=0x80)

    if not low and "blit" not in skip:
        # mono burst: 5 no-HOG skewed blits (29 x 125 = 3 625 words each, 18 125 total) every
        # 179th Vsync (≈125 emulator frames at the mono machine's 1.43 VBL a frame → 0.04 tr/frame)
        a.move_l_disp_d(6, 0, V_BLITD)
        a.tst_l_d(0)
        a.bne("mb_dec")
        for k, (control, lop, hop) in enumerate(((0x82, 6, 1), (0x84, 3, 2), (0x86, 6, 1),
                                                  (0x88, 3, 2), (0x8A, 6, 1))):
            a.label(f"mbl_wait_{k}")
            a.tst_b_abs(0xFF8A3C)
            a.bmi(f"mbl_wait_{k}")
            a.lea_pc(0, "blitsrc")
            a.move_l_d_abs(0, 0xFF8A24)      # source
            screen_offset(a, k * 80)         # mono: 80 bytes a line
            a.move_l_d_abs(0, 0xFF8A32)      # destination
            a.move_w_imm_abs(2, 0xFF8A20)
            a.move_w_imm_abs(32, 0xFF8A22)
            a.move_w_imm_abs(2, 0xFF8A2E)
            a.move_w_imm_abs(80, 0xFF8A30)
            a.move_w_imm_abs(0xFFFF, 0xFF8A28)
            a.move_w_imm_abs(0xFFFF, 0xFF8A2A)
            a.move_w_imm_abs(0xFFFF, 0xFF8A2C)
            a.move_w_imm_abs((hop << 8) | lop, 0xFF8A3A)
            a.move_w_imm_abs(29, 0xFF8A36)   # X COUNT
            a.move_w_imm_abs(125, 0xFF8A38)  # Y COUNT
            for value in (0x88, 0xC0, 0xC8, 0x00):   # FXSR/NFSR/SKEW
                a.move_b_imm_abs(value, 0xFF8A3D)
            a.move_b_imm_abs(control, 0xFF8A3C)
        a.move_l_imm_d(178, 0)
        a.move_l_d_disp(0, 6, V_BLITD)
        a.bra("mblit_done")
        a.label("mb_dec")
        a.subq_l_d(1, 0)
        a.move_l_d_disp(0, 6, V_BLITD)
        a.label("mblit_done")

    if low and "ym" not in skip:
        # YM: registers 0-10 selected and written once a frame (11 data writes; dbra runs N+1)
        a.lea_pc(4, "ymtab")
        a.move_w_imm_d(10, 2)
        a.label("ym_loop")
        a.move_b_anp_d(4, 1)                 # register
        a.move_b_d_abs(1, 0xFF8800)
        a.move_b_anp_d(4, 1)                 # value
        a.move_b_d_abs(1, 0xFF8802)
        a.dbra(2, "ym_loop")

    if not low and "ym" not in skip:
        # mono: the key-click shape, 3 data writes in every 7 Vsyncs = 0.43 a frame (R13, envelope)
        a.move_l_disp_d(6, 0, V_TACTR)
        a.addq_l_d(1, 0)
        a.cmpi_l_d(7, 0)
        a.bne("ymm_keep")
        a.moveq(0, 0)
        a.label("ymm_keep")
        a.move_l_d_disp(0, 6, V_TACTR)
        a.move_w_d_d(0, 1)
        a.andi_w_d(1, 1)
        a.bne("ymm_done")                    # odd counter: no write
        a.cmpi_w_d(6, 0)
        a.bcc("ymm_done")                    # 6: no write (0, 2, 4 write)
        a.move_b_imm_abs(13, 0xFF8800)
        a.move_b_imm_abs(0x00, 0xFF8802)
        a.label("ymm_done")

    if low and "dma" not in skip:
        # Brain Damage's buffer check: the four DMA channel registers read once a frame
        a.move_b_abs_d(0xFF8907, 1)
        a.move_b_abs_d(0xFF8909, 1)
        a.move_b_abs_d(0xFF890B, 1)
        a.move_b_abs_d(0xFF890D, 1)

    if low and "disk" not in skip:
        # disk: a 1 500-frame cycle — a quiet countdown, then a load burst: open, one whole-file
        # Fread (180 224 B = 352 sectors, ≈1 FDC command a frame), close, 1 148 quiet frames.
        # (A 512-byte Fread costs ~10 frames of emulated TOS floppy latency here — one revolution
        # per sector — so 352 single-sector Freads could not fit a 1 500-frame cycle.)
        a.move_l_disp_d(6, 0, V_DSK)
        a.tst_l_d(0)
        a.bne("dsk_tick")
        # open A:\REFER.DAT
        a.move_w_imm_d(0, 0)
        a.move_w_d_predec(0, 7)
        a.pea_pc("name_dat")
        a.move_w_imm_predec(0x3D, 7)
        a.trap(1)
        a.addq_l_a(8, 7)
        a.lea_pc(6, "vars")
        a.move_l_d_abs(0, 0xF080)            # witness: handle or negative error
        a.move_l_imm_abs(0xAD000001, 0xF01C)  # witness: the file opened
        a.move_w_d_disp(0, 6, V_FH)
        a.move_l_imm_d(DISK_BURST_FRAMES, 0)
        a.move_l_d_disp(0, 6, V_DRUN)
        a.bra("dsk_read")
        a.label("dsk_tick")
        a.subq_l_d(1, 0)
        a.move_l_d_disp(0, 6, V_DSK)
        a.bra("dsk_done")
        a.label("dsk_read")
        a.lea_pc(0, "diskbuf")
        a.move_l_an_predec(0, 7)
        a.move_l_imm_predec(DISK_FREAD_BYTES, 7)
        a.move_w_disp_predec(6, V_FH, 7)
        a.move_w_imm_predec(0x3F, 7)         # GEMDOS Fread
        a.trap(1)
        a.addq_l_a(12, 7)
        a.lea_pc(6, "vars")
        a.move_l_d_abs(0, 0xF084)            # witness: bytes read or negative error
        a.move_l_imm_abs(0xAD000002, 0xF01C)  # witness: a sector was read
        a.move_l_disp_d(6, 0, V_DRUN)
        a.subq_l_d(1, 0)
        a.move_l_d_disp(0, 6, V_DRUN)
        a.move_l_d_abs(0, 0xF020)            # witness: remaining Freads in this burst
        a.tst_l_d(0)
        a.bne("dsk_read")
        # burst finished: close the file and start the quiet tail
        a.move_w_disp_predec(6, V_FH, 7)
        a.move_w_imm_predec(0x3E, 7)         # GEMDOS Fclose
        a.trap(1)
        a.addq_l_a(4, 7)
        a.lea_pc(6, "vars")
        a.move_l_imm_abs(0xAD000003, 0xF01C)  # witness: the burst closed the file
        a.move_l_imm_d(DISK_CYCLE_QUIET, 0)
        a.move_l_d_disp(0, 6, V_DSK)
        a.label("dsk_done")

    if low:
        # video base flip every 2nd frame between the TOS page and the page at +0x8000
        a.move_l_disp_d(6, 0, V_FRAME)
        a.andi_l_d(1, 0)
        a.bne("flip_done")
        a.move_b_disp_d(6, 1, V_FLAG)
        a.eori_b_d(1, 1)
        a.andi_l_d(1, 1)
        a.move_b_d_disp(1, 6, V_FLAG)
        a.tst_l_d(1)                         # d1 holds the flag in bit 0, upper bits cleared
        a.bne("flip_one")
        a.move_b_disp_d(6, 2, V_MID0)
        a.bra("flip_write")
        a.label("flip_one")
        a.move_b_disp_d(6, 2, V_MID1)
        a.label("flip_write")
        a.move_b_d_abs(2, 0xFF8203)          # middle byte
        a.move_b_disp_d(6, 2, V_HIGH)
        a.move_b_d_abs(2, 0xFF8201)          # high byte
        a.label("flip_done")

    # CPU work: a fixed number of read-modify-write rounds over a scratch word
    a.label("compute")                       # the disk branch's join point, present in every ablation
    if low and "compute" not in skip:
        a.move_w_imm_d(COMPUTE_ROUNDS_LOW, 2)
        a.lea_pc(0, "scratch")
        a.moveq(0, 3)
        a.label("work_loop")
        a.add_l_d_an(3, 0)                       # add.l d3,(a0)
        a.addq_l_d(1, 3)
        a.move_l_d_d(3, 4)
        a.add_l_d_an(4, 0)                       # add.l d4,(a0)
        a.move_l_d_d(4, 5)
        a.sub_l_d_d(3, 5)                        # sub.l d3,d5
        a.add_l_d_d(5, 3)
        a.dbra(2, "work_loop")
    a.bra("main")

    # ---- Timer B handler -------------------------------------------------------
    if low and "timerb" not in skip:
        a.label("timerb_handler")
        a.movem_l_store_predec(7, Asm.reversed_mask(TB_SAVE_NORMAL))
        a.lea_pc(0, "vars")
        a.addq_l_a(4, 0)
        a.move_l_an_d(0, 1)
        a.addq_l_d(1, 1)
        a.move_l_d_an(1, 0)                  # count the expiries in V_TICK
        a.move_b_imm_abs(0xFE, 0xFFFA0F)     # ISRA: clear bit 0
        a.move_b_imm_abs(0xFE, 0xFFFA0B)     # IPRA: keep every bit but 0
        a.movem_l_load_postinc(7, TB_SAVE_NORMAL)
        a.rte()

    # ---- Timer A handler -------------------------------------------------------
    if low and "timera" not in skip:
        a.label("timera_handler")
        a.movem_l_store_predec(7, Asm.reversed_mask(TB_SAVE_NORMAL))
        a.lea_pc(0, "vars")
        a.addq_l_a(4, 0)
        a.move_l_an_d(0, 1)
        a.addq_l_d(1, 1)
        a.move_l_d_an(1, 0)
        a.move_b_imm_abs(0xDF, 0xFFFA0F)     # ISRA: clear bit 5
        a.move_b_imm_abs(0xDF, 0xFFFA0B)     # IPRA: keep every bit but 5
        a.movem_l_load_postinc(7, TB_SAVE_NORMAL)
        a.rte()

    # ---- data ------------------------------------------------------------------
    a.align()
    a.label("name_dat")
    a.code += b"A:\\REFER.DAT\0"
    a.align()

    a.label("pal")
    rows = [(0x000, 0x700, 0x070, 0x007), (0x770, 0x070, 0x707, 0x077),
            (0x467, 0x745, 0x567, 0x674), (0x333, 0x555, 0x777, 0x111)]
    colours = [c for row in rows for c in row]
    for _ in (0, 1):                         # doubled so a rotation of 0..15 reads past the end
        for c in colours:
            a.w(((c & 0x700) << 4) | ((c & 0x070) << 4) | ((c & 0x007) << 1))

    a.align()
    a.label("ymtab")
    # registers 0-10, one value each (Speedball II's constant shape): tone periods, mixer, volumes
    for reg, value in ((0, 0x1C), (1, 0x00), (2, 0x0E), (3, 0x00), (4, 0x08), (5, 0x00),
                       (6, 0x1F), (7, 0x7E), (8, 0x0C), (9, 0x0C), (10, 0x00)):
        a.w((reg << 8) | value)

    a.align()
    a.label("blitsrc")
    a.code += bytes(((i * 29 + 7) & 0xFF) for i in range(BLITSRC_BYTES))

    a.align()
    a.label("dma_buf")
    a.code += bytes((0xF0 if (i // 100) % 2 == 0 else 0x10) for i in range(4096))
    a.label("dma_end")

    a.align()
    a.label("vars")
    a.code += bytes(V_END)

    a.align()
    a.label("scratch")
    a.code += bytes(16)

    a.align()
    a.label("diskbuf")                       # BSS: DISK_FREAD_BYTES zeroed by Pexec, after TEXT
    return a


def screen_offset(a, offset):
    """d0 = the guest's own screen base shadow (V_BASE) + offset.

    The base is kept in `vars` from entry (read once from `_v_bas_ad`, $44E): once the low guest
    flips the base every two frames TOS no longer mirrors the flips, and reading $FF8201/03 would
    only return the latch — so the guest draws into its own shadow page (W2's ruling).
    """
    a.move_l_disp_d(6, 0, V_BASE)
    a.addi_l_d(offset, 0)


def prg(text: bytes, bss: int = 0) -> bytes:
    header = bytearray(28)
    struct.pack_into(">H", header, 0, 0x601A)     # GEMDOS magic
    struct.pack_into(">I", header, 2, len(text))  # TEXT
    struct.pack_into(">I", header, 10, bss)       # BSS (zeroed by Pexec; never read from the disk)
    return bytes(header) + text


def fat12_disk(files):
    """A 720 KB, 80 x 2 x 9 FAT12 volume with root-level files: [(NAME.EXT, bytes), ...]."""
    total_sectors = TRACKS * SIDES * SECTORS_PER_TRACK
    disk = bytearray(total_sectors * SECTOR)
    struct.pack_into("<H", disk, 0x0B, SECTOR)
    disk[0x0D] = 2                               # sectors per cluster
    struct.pack_into("<H", disk, 0x0E, 1)        # reserved sectors
    disk[0x10] = 2                               # FATs
    struct.pack_into("<H", disk, 0x11, 112)      # root entries
    struct.pack_into("<H", disk, 0x13, total_sectors)
    disk[0x15] = 0xF9
    struct.pack_into("<H", disk, 0x16, 3)        # sectors per FAT
    struct.pack_into("<H", disk, 0x18, SECTORS_PER_TRACK)
    struct.pack_into("<H", disk, 0x1A, SIDES)

    fat = bytearray(3 * SECTOR)
    fat[0:3] = b"\xF9\xFF\xFF"                   # media + entry 1

    def set_fat(entry, value):
        at = entry + entry // 2
        if entry & 1:
            fat[at] = (fat[at] & 0x0F) | ((value & 0x0F) << 4)
            fat[at + 1] = (value >> 4) & 0xFF
        else:
            fat[at] = value & 0xFF
            fat[at + 1] = (fat[at + 1] & 0xF0) | ((value >> 8) & 0x0F)

    root = 7 * SECTOR                            # sectors 1..6 the FATs, 7..13 the root (112 x 32 B)
    data_start = 14 * SECTOR
    next_cluster = 2
    for index, (name, payload) in enumerate(files):
        clusters = max(1, (len(payload) + CLUSTER_BYTES - 1) // CLUSTER_BYTES)
        first = next_cluster
        for k in range(clusters):
            set_fat(first + k, first + k + 1 if k + 1 < clusters else 0xFFF)
        for k in range(clusters):
            chunk = payload[k * CLUSTER_BYTES:(k + 1) * CLUSTER_BYTES]
            at = data_start + (first - 2) * CLUSTER_BYTES + k * CLUSTER_BYTES
            disk[at:at + len(chunk)] = chunk
        next_cluster += clusters
        entry = root + index * 32
        base, _, ext = name.partition(".")
        disk[entry:entry + 8] = base.ljust(8).encode("ascii")[:8]
        disk[entry + 8:entry + 11] = ext.ljust(3).encode("ascii")[:3]
        disk[entry + 0x0B] = 0x20
        struct.pack_into("<H", disk, entry + 0x1A, first)
        struct.pack_into("<I", disk, entry + 0x1C, len(payload))

    disk[SECTOR:4 * SECTOR] = fat
    disk[4 * SECTOR:7 * SECTOR] = fat
    return bytes(disk)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("out")
    parser.add_argument("--variant", choices=("low", "mono"), default="low")
    parser.add_argument("--listing", action="store_true")
    parser.add_argument("--skip", default="",
                        help="ablation only: comma-separated blocks to leave out "
                             "(compute, palette, blit, ym, dma, timerb, timera, disk)")
    args = parser.parse_args()

    skip = [s.strip() for s in args.skip.split(",") if s.strip()]
    assembler = program(skip, args.variant)
    text = assembler.resolve()
    image = prg(text, DISK_FREAD_BYTES + 2)
    data = bytes(((i * 37 + 11) & 0xFF) for i in range(DATA_BYTES))
    disk = fat12_disk([("REFER.PRG", image), ("REFER.DAT", data)])
    with open(args.out, "wb") as handle:
        handle.write(disk)
    print(f"wrote {args.out}: {len(disk)} bytes, variant {args.variant}, program TEXT {len(text)} bytes"
          + (f", skipped {','.join(skip)}" if skip else ""))
    if args.listing:
        for name, offset in sorted(assembler.labels.items()):
            print(f"  {name:16s} {offset:5d}")


if __name__ == "__main__":
    main()
