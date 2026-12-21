# Pitfalls — the traps the study's §5 and the tree's checks paid for

- **A relocation `1` byte is not a fixup.** In the DRI relocation stream `0` ends it, `1` advances
  the offset by 254 and fixes nothing, and any other even byte adds its delta and fixes the 4-byte
  longword there. Treating `1` as a 254-byte fixup invents relocations; `prg` prints the fixups as
  the stream holds them (text-relative offsets) and reports a malformed odd byte by name.
- **The relocation offset counts from the start of TEXT, not from the file.** The longword holds
  `target − textBase`; `--base` is the address of the PRG's first byte (`$601A`), so the entry is
  `base + 28` and the code addresses are `base + file offset`. A wrong base is the first thing to
  check when `compile --verify` fails on a relocated operand.
- **Relocations must be applied before the listing**: `cmpi.l #$7832,d0` in the file is really
  `#$(textBase+7832),d0`; an unrelocated listing shows magic numbers quietly wrong with nothing to
  flag it.
- **A desynced linear sweep swallows real instructions**, so "does this program ever do X" is
  never answered by grepping a listing: scan the bytes of TEXT and DATA. But a raw byte scan
  over-counts the other way (`4E4F` inside the ASCII "NO" or "MONO.ERR" reads as `trap #15`): scan
  for the opcode word and read the selector a compiler pushes in front of each trap, then the bytes
  of every hit.
- **The code/data split is the oracle's, not yours.** Data can decode as valid, encodable
  instructions (zeros are `ori.b #0,d0`); a code run ends where the canonical re-encoding is not the
  file's words, or where a relocated pointer that does not trial-decode to a terminator starts. Do
  not "fix" a surprising tail by hand: it is a finding to report, and `design/analysis-toolchain.md`
  §10 names the code/data split at scale as its own open item. `cfg` still seeds a function from
  every relocation target, so its function list can include data pointers the decompiler rejected —
  take the function list from `decompile`, not `cfg`.
- **A screen dump can be all zeros because the program has not painted yet.** A demo loaded its data,
  drew nothing by the frame its loader had finished, painted its cracktro screen a few hundred
  frames later, then stayed stable. Before reading a blank dump as "no graphics", re-run with a
  later `--frames` and dump the same address again.
- **XBIOS selectors are written in decimal in TOS references** — copying `20` as hex gives `$20`
  instead of `$14`. GEMDOS selectors are hex. The trap annotation resolves both; read the trap's
  own selector, do not trust a mnemonic recalled from memory.
- **`_dskbuf` is where a bootable boot sector runs**, in place: TOS 1.x reads the sector into its
  disk buffer and `jsr (a0)` with `a0 = _dskbuf`; EmuTOS does the same (`regsafe_call(dskbufp)`). It
  is not loaded at a PC BIOS address like `$7C00` — the `run` ledger row names the buffer (TOS
  reading track 0 side 0 sector 1 into `$001004` in our fixture). A boot sector loader that reads
  tracks to a fixed address is the program's own choice, not the OS's.
- **The boot sector runs only when its 256 big-endian words sum (low 16 bits) to `$1234`**;
  otherwise TOS mounts the volume and runs `\AUTO\*.PRG`. A disk whose boot sector is not `$1234`
  is not broken — it is a data disk.
- **A packed program is not code.** Entropy about 6.7 bits per byte or more suggests packed data
  (6.3 or less, plain code and data); a listing full of impossible instructions or absurd absolute
  jumps is the other tell. Unpack first (run the stub in the machine to the jump and dump memory, or
  transcribe the depacker), and check a depacker's output starts with `60 1A` for a GEMDOS program.
- **An instruction the 68000 cannot encode is a decode error, not a program strangeness**: only
  `MOVEA`, `ADDA`, `SUBA`, `CMPA` and `LEA` may target an address register.
- **The jump table is control flow**: `jmp 2(pc,d0.w)` followed by successive `bra` words, or
  word/long pointer tables whose bound may be wider than the table. The CFG resolves the recognised
  shapes; a table it missed is a finding.
- **The owner's images never enter the-st**: `disks/` belongs to the decompiled project, fixtures
  in checks are literals, and the report names an image by hash or file name.
- **A protection scheme is a finding to report** (fuzzy sectors, deleted-data, CRC error, splice,
  synthetic, variable time): `assets`/`sector` facts beside the bytes, never a recipe to bypass.
