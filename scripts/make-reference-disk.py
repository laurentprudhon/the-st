#!/usr/bin/env python3
"""make-reference-disk.py — the reference workload (#65): a FAT12 floppy whose guest exercises every chip.

Why a fixture disk. The frame measurement (G8) has always been EmuTOS's own boot to the desktop: CPU,
System Control Unit, the beam and the MFP's clock, and little else. A machine that is finished needs a
second, *mixed* workload — one guest that keeps the disk, the blitter, the sound path, the timers, the
video raster and the CPU busy at the same time, so that a change to any one of them is priced on the
work it will actually be paid on. The owner's game disks are not in the tree (ADR 0010 §4), so this
script writes its own: a 720 KB, 80 x 2 x 9 FAT12 volume with a root program `REFER.PRG` and a data
file `REFER.DAT`.

What the guest does, once `boot --pexec FRAME:A:\\REFER.PRG` starts it from the desktop:

  * sets up the hardware: MFP Timer B in delay mode (TBCR /100, TBDR 49 -> 4 900 MFP clocks, ~500 Hz)
    with its own handler on vector $48 and source 8 enabled — an interrupt, a vector fetch and an RTE
    every 2 ms; YM2149 tone A enabled (R7 keeps port A's drive/side latch on its output, as the ROM's
    floppy driver needs it); STE DMA sound looping a 4 KB square-wave buffer at 12 517 Hz mono
    (SAMPMOD $82, SCNTL = 3);
  * opens A:\\REFER.DAT with GEMDOS Fopen;
  * then runs a frame loop keyed on `_frclock` ($466): every frame it rotates all 16 palette entries
    through a doubled table, runs two blits over the screen (a 16 x 8 word copy through LOP 3 and a
    40 x 4 word fill through LOP 0, both through U101's registers, waiting on `tas` of the control
    byte the way VDI's raster does), rewrites YM2149 tone A's period pair, and every fourth frame
    calls GEMDOS Fread for one 512-byte sector (the disk: TOS's own FDC path, the DMA burst and the
    interrupt); a fixed arithmetic loop over a scratch word follows (the CPU and the bus: reads,
    writes, RMW cycles).

`--skip` leaves blocks out so the same guest measures each path by contrast (`compute`, `palette`,
`blit`, `ym`, `dma`, `timerb`, `disk`): it is a study switch, not a mode of the workload. The guest
writes progress words at $F000 + 4n and the results of its GEMDOS calls at $F080/$F084 so a run can
be shown to have executed the block it claims to — `boot --peek F000:32 --peek F080:8`.

Usage:  scripts/make-reference-disk.py OUT.st [--listing]
"""

import argparse
import struct

SECTOR = 512
TRACKS = 80
SIDES = 2
SECTORS_PER_TRACK = 9
CLUSTER_BYTES = 2 * SECTOR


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
    def move_l_a_an(self, src, an): self.w(0x2088 | (an << 9) | src)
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
    def addq_l_ind(self, n, an): self.w(0x5080 | ((n & 7) << 9) | 0x80 | an)   # addq.l #n,(An)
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
    def ori_b_d(self, imm, dn): self.w(0x0000 | dn); self.w(imm & 0xFF)
    def ori_w_d(self, imm, dn): self.w(0x0040 | dn); self.w(imm)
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

V_CLK, V_TICK, V_FRAME, V_FH = 0, 4, 8, 12
V_END = 16

COMPUTE_ROUNDS = 1200

TB_SAVE_NORMAL = 0x0103           # d0, d1, a0 (bit n = Dn for n < 8, A(n-8) after)


def program(skip=()):
    """Assemble REFER.PRG. `skip` names the blocks an ablation leaves out (study only)."""
    a = Asm()
    skip = set(skip)

    def mark(n):
        # a progress word at $F000 + 4n: the harness peeks it as the guest's own witness
        a.move_l_imm_abs(0xAB000000 | n, 0xF000 + n * 4)

    # ---- entry ----------------------------------------------------------------
    mark(0)
    a.lea_pc(6, "vars")
    a.move_l_abs_d(0x466, 0)                 # _frclock: the VBL long the loop polls
    a.move_l_d_disp(0, 6, V_CLK)

    # MFP Timer B: delay mode, prescaler /100 (TBCR low nibble 6), data 49 -> 4 900 MFP clocks
    # (1.99 ms, ~500 Hz). Vector $48 (VR = $48 in the ROM: base $40 + source 8) at $120.
    if "timerb" not in skip:
        a.lea_pc(0, "timerb_handler")
        a.move_l_a_abs(0, 0x120)
        a.move_b_imm_abs(0x31, 0xFFFA21)     # TBDR = 49
        a.move_b_imm_abs(0x06, 0xFFFA1B)     # TBCR = delay, /100
        a.move_b_abs_d(0xFFFA07, 0)          # IERA |= 1  (source 8 = Timer B)
        a.ori_b_d(0x01, 0)
        a.move_b_d_abs(0, 0xFFFA07)
        a.move_b_abs_d(0xFFFA13, 0)          # IMRA |= 1
        a.ori_b_d(0x01, 0)
        a.move_b_d_abs(0, 0xFFFA13)
    mark(1)

    # YM2149: tone A at ~440 Hz (period 284), no noise, volume on A, no envelope
    if "ym" not in skip:
        # R7 bit 6 is port A's direction: the ROM drives the floppy's drive/side lines through it
        # (bios/floppy.c set_psg_porta writes register 14, and the latch only reaches the pins while
        # bit 6 is set) — a mixer write that clears it deselects drive A and GEMDOS times out.
        for reg, value in ((0, 0x1C), (1, 0x01), (7, 0x7E), (8, 0x0C), (13, 0x00)):
            a.move_b_imm_abs(reg, 0xFF8800)
            a.move_b_imm_abs(value, 0xFF8802)
    mark(2)

    # STE DMA sound: loop a 4 KB buffer at 12 517 Hz mono (SAMPMOD $82; SCNTL = enable + repeat)
    if "dma" not in skip:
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
        a.move_b_imm_abs(0x82, 0xFF8921)     # SAMPMOD: mono | rate 2 (12 517 Hz)
        a.move_b_imm_abs(0x03, 0xFF8901)     # SCNTL: enable + repeat
    mark(3)

    # open A:\REFER.DAT for reading (Fopen(name, mode))
    if "disk" not in skip:
        a.move_w_imm_d(0, 0)
        a.move_w_d_predec(0, 7)              # mode 0
        a.pea_pc("name_dat")
        a.move_w_imm_predec(0x3D, 7)         # GEMDOS Fopen
        a.trap(1)
        a.move_l_d_abs(0, 0xF080)            # witness: handle or negative error
        a.addq_l_a(8, 7)
        a.lea_pc(6, "vars")
        a.move_w_d_disp(0, 6, V_FH)
    mark(4)
    mark(5)

    # ---- the frame loop: poll _frclock, then do one frame's work -----------------
    a.label("main")
    a.move_l_abs_d(0x466, 0)                 # d0 = _frclock
    a.move_l_disp_d(6, 1, V_CLK)             # d1 = the clock value the last pass woke on
    a.cmp_l_d_d(1, 0)                        # cmp.l d1,d0
    a.beq("main")
    a.move_l_d_disp(0, 6, V_CLK)

    a.move_l_disp_d(6, 0, V_FRAME)
    a.addq_l_d(1, 0)
    a.move_l_d_disp(0, 6, V_FRAME)

    if "palette" not in skip:
        # palette: rotate the 16 entries by (frames & 15) through a doubled table
        a.andi_l_d(15, 0)
        a.lsl_l_imm(1, 0)
        a.lea_pc(0, "pal")
        a.add_w_d_a(0, 0)                    # add.w d0,a0
        a.moveq(15, 1)
        a.lea_abs(1, 0xFF8240)
        a.label("pal_loop")
        a.move_w_anp_d(0, 2)                 # move.w (a0)+,d2
        a.move_w_d_anp(2, 1)                 # move.w d2,(a1)+
        a.dbra(1, "pal_loop")

    if "blit" not in skip:
        # wait until the blitter is idle, then copy the 16 x 8 word tile to the screen
        a.label("bl_wait")
        a.tst_b_abs(0xFF8A3C)
        a.bmi("bl_wait")
        a.lea_pc(0, "tile")
        a.move_l_a_abs(0, 0xFF8A24)          # blitter source address
        screen_offset(a, 80 * 160 + 40)
        a.move_l_d_abs(0, 0xFF8A32)          # blitter destination address
        a.move_w_imm_abs(2, 0xFF8A20)        # src X inc
        a.move_w_imm_abs(32, 0xFF8A22)       # src Y inc
        a.move_w_imm_abs(2, 0xFF8A2E)        # dst X inc
        a.move_w_imm_abs(160, 0xFF8A30)      # dst Y inc
        a.move_w_imm_abs(0xFFFF, 0xFF8A28)   # end mask 1
        a.move_w_imm_abs(0xFFFF, 0xFF8A2A)   # end mask 2
        a.move_w_imm_abs(0xFFFF, 0xFF8A2C)   # end mask 3
        a.move_w_imm_abs(0x0003, 0xFF8A3A)   # HOP 0 (all ones) | LOP 3 (S)
        a.move_w_imm_abs(16, 0xFF8A36)       # X COUNT
        a.move_w_imm_abs(8, 0xFF8A38)        # Y COUNT
        a.move_w_imm_abs(0x8000, 0xFF8A3C)   # control = BUSY, skew 0 (word form)
        # the second blit: fill 40 x 4 words with zeros (LOP 0, no reads)
        a.label("bl_wait2")
        a.tst_b_abs(0xFF8A3C)
        a.bmi("bl_wait2")
        screen_offset(a, 120 * 160 + 80)
        a.move_l_d_abs(0, 0xFF8A32)
        a.move_w_imm_abs(0x0000, 0xFF8A3A)   # HOP 0 | LOP 0
        a.move_w_imm_abs(40, 0xFF8A36)       # X COUNT
        a.move_w_imm_abs(4, 0xFF8A38)        # Y COUNT
        a.move_w_imm_abs(0x8000, 0xFF8A3C)

    if "ym" not in skip:
        # YM: rewrite tone A's period each frame (284 + frames & 63)
        a.move_l_disp_d(6, 0, V_FRAME)
        a.andi_l_d(63, 0)
        a.addi_l_d(284, 0)
        a.move_b_imm_abs(0, 0xFF8800)        # select R0
        a.move_b_d_abs(0, 0xFF8802)          # R0 = period low
        a.lsr_l_imm(8, 0)
        a.move_b_imm_abs(1, 0xFF8800)        # select R1
        a.move_b_d_abs(0, 0xFF8802)          # R1 = period high

    if "disk" not in skip:
        # every fourth frame: GEMDOS Fread(handle, 512, diskbuf)
        a.move_l_disp_d(6, 0, V_FRAME)
        a.andi_l_d(3, 0)
        a.bne("compute")
        a.lea_pc(0, "diskbuf")
        a.move_l_an_predec(0, 7)             # buf
        a.move_l_imm_predec(512, 7)          # count
        a.move_w_disp_predec(6, V_FH, 7)     # handle
        a.move_w_imm_predec(0x3F, 7)         # GEMDOS Fread
        a.trap(1)
        a.move_l_d_abs(0, 0xF084)            # witness: bytes read or negative error
        a.addq_l_a(12, 7)                    # function + handle + count + buf
        a.lea_pc(6, "vars")

    # CPU work: a fixed number of read-modify-write rounds over a scratch word
    a.label("compute")                       # the disk branch's join point, present in every ablation
    if "compute" not in skip:
        a.move_w_imm_d(COMPUTE_ROUNDS, 2)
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
    if "timerb" not in skip:
        a.label("timerb_handler")
        a.movem_l_store_predec(7, Asm.reversed_mask(TB_SAVE_NORMAL))
        a.lea_pc(0, "vars")
        a.addq_l_ind(1, 0)                   # addq.l #1,(a0) — Timer B expiries
        a.move_b_imm_abs(0xFE, 0xFFFA0F)     # ISRA = 0xFE: clear bit 0 (the ROM's VR is software-EOI)
        a.move_b_imm_abs(0xFE, 0xFFFA0B)     # IPRA = 0xFE: keep every bit but 0 (pending)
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
    a.label("tile")
    for line in range(8):
        for word in range(16):
            a.w(((line * 16 + word) * 0x1111) & 0xFFFF)

    a.align()
    a.label("dma_buf")
    a.code += bytes((0xF0 if (i // 100) % 2 == 0 else 0x10) for i in range(4096))
    a.label("dma_end")

    a.align()
    a.label("vars")
    a.code += bytes(V_END)

    a.align()
    a.label("diskbuf")
    a.code += bytes(514)

    a.align()
    a.label("scratch")
    a.code += bytes(16)
    return a


def screen_offset(a, offset):
    """d0 = the screen base + offset — the picture the guest paints into.

    The base is read from the ROM's own variable (`_v_bas_ad`, $44E), not from $FF8201/03/05: the
    base bytes are read/write latches and do answer their store (#741 measured $0F/$80 for base
    $0F8000), but the ROM mirrors its variable, so reading the shadow is the portable route across
    TOS versions and the STE's base-low write order — a guest that does not keep its own shadow
    still finds the picture it is drawing into.
    """
    a.move_l_abs_d(0x44E, 0)
    a.addi_l_d(offset, 0)


def prg(text: bytes) -> bytes:
    header = bytearray(28)
    struct.pack_into(">H", header, 0, 0x601A)     # GEMDOS magic
    struct.pack_into(">I", header, 2, len(text))  # TEXT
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
    parser.add_argument("--listing", action="store_true")
    parser.add_argument("--skip", default="",
                        help="ablation only: comma-separated blocks to leave out (compute, palette, blit, ym, dma, timerb, disk)")
    args = parser.parse_args()

    skip = [s.strip() for s in args.skip.split(",") if s.strip()]
    assembler = program(skip)
    text = assembler.resolve()
    image = prg(text)
    data = bytes(((i * 37 + 11) & 0xFF) for i in range(4096))
    disk = fat12_disk([("REFER.PRG", image), ("REFER.DAT", data)])
    with open(args.out, "wb") as handle:
        handle.write(disk)
    print(f"wrote {args.out}: {len(disk)} bytes, program TEXT {len(text)} bytes"
          + (f", skipped {','.join(skip)}" if skip else ""))
    if args.listing:
        for name, offset in sorted(assembler.labels.items()):
            print(f"  {name:16s} {offset:5d}")


if __name__ == "__main__":
    main()
