# 9 — GEMDOS and the filesystem

GEMDOS (trap #1) is the layer a compiled program lives in: it reads and writes files, allocates
memory, starts other programs, and prints to the console. This chapter follows the layer from the
process down to the disk sectors.

## The process

GEMDOS keeps a process descriptor for the running program and points the system variable `_run`
(`$649C`) at it **(static)**. The descriptor holds the process's memory, its open files, its
current directory, its exit handler and its base page; the first 256 bytes of a program's memory
are that base page, which is how a program finds its command line and its environment.

Starting a program is `Pexec` (`_xexec`): it loads the file, applies the relocation stream,
allocates a memory block, builds a base page, and hands control to the new program. Ending one is
`Pterm`/`Pterm0`/`Ptermres` (`_xterm`, `_x0term`, `_xtermres`): the process's memory is freed, its
open files closed, and the parent is resumed. `_osif` is the GEMDOS system-call dispatcher behind
the trap **(static)**.

## Memory

The process's memory comes from the `MPB` (the memory parameter block) at `_pmmutree` / `_memvalid`
in the low system variables. GEMDOS allocates from the TPA (the memory between `_membot` at `$432`
and `_memtop` at `$436`) and grows or shrinks the block in place **(static)**. The calls are
`_xmalloc` (`Malloc`), `_xmfree` (`Mfree`), `_xsetblk` (`Mshrink`) and `_xmgetblk` (`Malloc` with
the mode flag, returning the block or the largest free block). `_xmalloc` is a small wrapper that
looks at the current process's flag byte and calls `_xmxalloc` with the mode **(static)**:

```c
void _xmalloc() uses(_xmxalloc) @ 0x00E1325C {
  u32 amount @ sp + 4;
  u32 reg_d0 @ d0;
  reg_d0 = amount;  // 0x00E1325C  move.l 4(sp),d0
  lea(pc + _xmxalloc, a0);  // 0x00E13260  lea $00E13168(pc),a0  ; _xmxalloc (bdos/umem.c:235 void *xmxalloc(long amount, int mode) {)
  a1 = *(u32*)abs_l(0x649C);  // 0x00E13264  movea.l $0000649C,a1  ; _run (~bdos/proc.c:52 PD      *run;           /* ptr to PD for current process */)  ; proc.o (-)
  btst(2, *(u8*)(a1 + 0x2B));  // 0x00E1326A  btst.b #2,43(a1)
  if (sr.eq) goto.s L_00E1327E;  // 0x00E13270  beq.s $00E1327E
  *(u16*)(--sp) = 3w;  // 0x00E13272  move.w #$0003,-(sp)
  push(reg_d0);  // 0x00E13276  move.l d0,-(sp)
  jsr(a0);  // 0x00E13278  jsr (a0)
  sp += 6;  // 0x00E1327A  addq.l #6,sp
  rts();  // 0x00E1327C  rts
L_00E1327E:
  clr_w(*(u16*)(--sp));  // 0x00E1327E  clr.w -(sp)
  push(reg_d0);  // 0x00E13280  move.l d0,-(sp)
  jsr(a0);  // 0x00E13282  jsr (a0)
  sp += 6;  // 0x00E13284  addq.l #6,sp
  rts();  // 0x00E13286  rts
}
```

Bit 2 of the byte at offset `$2B` of the process descriptor selects mode 3 (allocate in the ST's
low RAM) or mode 0 (anywhere); the amount to allocate arrived on the stack at `4(sp)` — the
function is frameless, so the reversible C names that entry-relative argument slot
`amount @ sp + 4` — EmuTOS's own name in `bdos/umem.c`, `void *xmalloc(long amount)` — and reads
it as `reg_d0 = amount` — `d0` is used at one width only in this function, so the emitter names it
`u32 reg_d0 @ d0;` **(static)**.


![GEMDOS memory: PD and MD](schemas/10-pd-md.svg)

*Figure 9.1 — a process descriptor (PD) is 0x80 bytes; memory blocks are memory descriptors (MD); _xmalloc tests bit 2 of p_flags (the byte at 0x2B).*

## The filesystem

Files live on FAT12 volumes: a boot sector describing the geometry (bytes per sector, sectors per
cluster, the two FAT copies, the root directory's size), two copies of the allocation table, a
fixed root directory and a data area of clusters. GEMDOS's filesystem code is split by job
**(static)**:

- `_bufl_init` and `_flush` manage the sector buffers; `_getbcb` finds a buffer control block for
  a sector and `_getrec` loads it.
- `_xsfirst` and `_xsnext` walk a directory (the `Fsfirst`/`Fsnext` calls), matching the wildcard
  pattern `_wildcmp` builds; `_xgetdir` reports the current directory; `_xchdir` changes it.
- `_xopen`, `_xcreat`, `_xclose`, `_xread`, `_xwrite`, `_xlseek` and `_xunlink` are the file calls.
  A handle is an index into the process's file table, whose entries point at the file control
  block (`_getofd`); a read or write computes the cluster chain with `_nextcl`/`_getclnum` and the
  byte offset within the cluster with `_getrec` **(static)**.
- `_xrename`, `_xmkdir`, `_xrmdir`, `_xchmod`, `_xsetdate`, `_xgetdate` do what their names say on
  the directory entries.
- The error paths set `_errbuf`/`_errcode` and return a negative status in `d0`; the `Ferror`
  call reads it.


![A FAT12 volume and its cluster chain](schemas/13-fat12.svg)

*Figure 9.2 — a FAT12 disk: boot sector, two FATs, root directory and data clusters; a 32-byte directory entry and a file's cluster chain.*


![Reading a file through the layers](schemas/17-file-read.svg)

*Figure 9.3 — a GEMDOS read: OFD -> DMD -> FAT cluster chain -> sector cache (BCB) -> _disk_rw -> the block driver.*


![_disk_rw stack overlap](schemas/16-disk-rw-stack.svg)

*Figure 9.4 — _disk_rw's incoming arguments and the tail call that reuses the same bytes for _acsi_rw's argument frame; the mixed-width slots stay raw.*

## Block devices and the disks under them

Under FAT12 is the block device layer **(static)**:

- `_blkdev_init` reads the drives' partition tables and calls `_add_partition` for each; the
  resulting table `_blkdev` is what `Getbpb` and `Rwabs` consult via `_blkdev_getbpb` and
  `_blkdev_drvmap`.
- The floppy driver (`_floprd`, `_flopwr`, `_flopfmt`, `_flopver`, `_floprate`) talks to the WD1772
  through the DMA chip's window (chapter 5): `_floppy_rw` builds the command for a sector, sets
  the DMA address, and waits for the FDINT interrupt.
- The ACSI driver (`_acsi_rw`, `_send_command`, `_acsi_request_sense`) and the IDE driver
  (`_ide_rw`, `_send_ide_command`, `_ide_ioctl`) are the hard-disk paths. `_send_ide_command` is
  the largest function in the ROM: it programs the drive's task file, waits for the status bits
  at `HW_FDC_DMA_MFD_DMA_DATA_SECTOR_COUNT`'s side of the interface, and transfers the data
  through the DMA.
- `_detect_ide` and `_detect_acsi` probe for the controllers at boot, and `_blkdev_boot` reads the
  first sector of the boot drive **(static)**.

The filesystem and the drivers together are why a GEMDOS `Fopen` on `A:\AUTO\RICK.PRG` ends up as
a DMA transfer from the floppy: the path walks the directory clusters, the FAT gives the chain, and
`_floprd` turns each cluster into a sector read.
