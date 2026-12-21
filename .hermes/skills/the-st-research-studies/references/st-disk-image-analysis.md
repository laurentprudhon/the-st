# Reverse-engineering an Atari ST disk image — the field's method, the sources, the tree's capability map

Topical depth for a study (or toolkit design) about reading an ST disk image: what is stored, how it is loaded, how
the code decompiles, what the assets look like, and how the inputs are found. Load it before planning such a study;
the claims it carries still need the study's own labels and citations (a public write-up is `documented` evidence of
what someone observed, never Tier 1).

## The method: two loops, two disciplines

Every credible ST case study runs the same two loops and lets each feed the other:

- **static**: container → logical sectors → filesystem → files → executable → code/data, disassembled recursively;
- **dynamic**: run the image on an emulator you control — dump memory at the moment that matters, trace what it reads,
  jumps to and draws, capture the frame.

Two disciplines make the result trustworthy:

1. **A runtime dump beats static unpacking for addresses.** In memory there is no packer left, the assets are already
   inflated, and the addresses match the debugger 1:1. Dump all RAM at the title/attract screen, then carve the
   program (base/entry from the loader's own copy stub, from `Mshrink`/`Malloc`/`Pexec` in a trace, or by scanning for
   a known string). A dump has no PRG header, no reloc table and no symbols: import it raw at its capture base.
2. **Round-trip equality is the stopping criterion.** Reassembled source must equal the original bytes (`cmp`); an
   extracted asset must survive binary → image → binary exactly. Without that the reading is plausible, not a result.

## The disk layers — facts a study cites

| Layer | What it is | Facts worth checking before writing |
|---|---|---|
| Container | `.st` raw dump, `.msa` RLE, `.dim` (header + body), `.stx` Pasti, `.stt` Steem | geometry comes from the container; the BPB is a *claim* about the medium, decoded and reported, never used to reshape it (except `.dim`, ruled to be read from the body) |
| Volume | boot sector + BPB, FAT12 ×2, fixed-size root directory | BPB is **little-endian** at `$0B–$1D` on a big-endian machine; the *Atari* BPB (`Getbpb`) has **no FAT-count field** — `fatrec` is the sector of the *second* FAT and data is at `fatrec + fsiz + rdlen`; a DOS byte claiming one FAT can still be a coherent two-FAT TOS volume |
| Boot sector | 512 bytes; 256 **big-endian** words summed, low 16 bits == `$1234` ⇒ TOS executes it; any other sum ⇒ the volume is merely mounted | TOS 1.x runs it from its own disk buffer `_dskbuf` (`tos1x` `bios/startup.S:905-907` — `lea _dskbuf,a0; jsr (a0)` — and the checksum at `bios/blkdev.c:462`; EmuTOS `bios/blkdev.c:271` `regsafe_call(dskbufp)`), **not at `$7C00`** — do not plan a listing at a PC-BIOS load address; serial = bytes `$08–$0A` (media-change detection) |
| Directory | 32-byte entries, 8.3 space-padded, `$E5` first byte = deleted, attribute byte, first cluster, size | root is at `reserved + FATs × sectorsPerFAT`, fixed size; subdirectories are files with `.`/`..`; VFAT long entries have attribute `$0F` just before the 8.3 entry |
| Executable (PRG/TOS/TTP) | 28-byte header then TEXT, DATA, SYMS, RELOC | `$601A` magic, text/data/bss/sym lengths, flags, `absflag` (non-zero = **no** reloc table — legitimate, not truncation); DRI reloc stream: one 32-bit offset first, then bytes `0`=end, `1`=**advance 254 and fix up nothing**, any other `b`=advance `b` and fix up the longword there; symbol table 14 B/entry (type word bitfield carries the section) |
| Outside the filesystem | track loaders, copy protection | a boot sector or tiny loader drives the WD1772 itself with its own table; `.stx` records what a sector dump cannot: per-sector ID, FDC status (CRC/RNF/deleted), read time, bit position, fuzzy mask, raw MFM length |
| Inside the code | assets in custom containers, compressed blocks | files are just "data" until the game's own container/decoder is read; many containers have **no magic** (a 12-byte header shape can be shared by two unrelated formats — detect on the magic and the decoder, not on the shape) |

## The loading path — and how to see it

- **Boot → filesystem game**: TOS → `AUTO\*.PRG` in order → GEMDOS `Pexec` (load base, relocation, 0x100-byte basepage, zeroed BSS). Small-model C then moves DATA above BSS and parks `a4` on the new boundary, so every global is `n(a4)` and the file layout is not the run layout.
- **Boot → stage loader**: the `$1234` boot sector or a tiny loader reads raw tracks to a fixed address, decrypts/decrunches, jumps. Publically documented chains exist (a boot sector → logo program → `START.PRG` → `START.PAK` → the real PRG; or 72 raw tracks read to `$20000`, XOR-chained and then self-decrypting, with decoy bytes after `rts` and a hidden code checksum).
- **Packers**: entropy above ~6.7 bits/byte suggests packed/compressed (plain code+data sits near 6.3); a tiny loader PRG that self-relocates, runs an LZ loop and `jmp`s is a depacker. Ice 2.3x and 2.40 differ (bit buffer unit, distance tables, a picture pass), Atomik and custom LZ crunchers exist; verify a depack by expected size and by the `60 1a` header of the result. Unpack before disassembling, never around it.
- **Observing phases**: trace FDC Type-II read-sector commands as *(track, side, sector, DMA address, PC)* and map them onto the loader's table; trace GEMDOS/BIOS/XBIOS traps and `Pexec`/`Mshrink`/`Malloc`; watch where bytes land; an entropy map per track separates code from packed data from unused (`$6DB6`, `$E5`, zeros); save machine state at each phase and replay from there.
- **Hatari debugger recipes** (vendored manual at `hatari/doc/debugger.html`, web at `hatari-emu.org/doc/debugger.html`): `--trace fdc,gemdos,bios,xbios`; `--parse script.ini`; breakpoints `b pc=$xxxx :trace :quiet :file hit.dbg` (no `:trace` stops); `history on` + `history 40` for what just ran; `b ($ADR).w ! ($ADR).w` for "who writes where"; `savebin`/`dump`, `--memstate` snapshots; `--cmd-fifo` for `hatari-event keydown 0x01` / `hatari-shortcut screenshot` / `hatari-debug …`; keys and commands are real-time so run trials sequentially.

## Code: disassemble → decompile

- **Recursive, never linear.** Follow flow from the entry (`bra/bsr/jsr/jmp/Bcc/DBcc`), add relocated targets read from the relocation table, then jump tables (`jmp 2(pc,d0.w)` + successive `bra`, word/long tables, pointer tables "on trial"). A linear sweep desyncs on data and, worse, **swallows real instructions** into bogus extension words — a "never does X" claim must come from a byte scan, and a byte scan over-counts (`4e4f` = "NO", `4e47` = "NG" read as `trap #15`), so read each hit.
- **Relocations before the listing.** A fixup names a longword *wherever it sits* (including an instruction's immediate): a listing of unrelocated bytes shows a wrong constant with no tell. A PRG with almost no relocations is position-dependent: read its real base from the entry stub's unrelocated `lea`/`jmp` destination and the relocated source offset (`load_base = dest − src_off`).
- **Annotation is half the readability**: trap `4e4n` plus the selector pushed right before it (GEMDOS `trap #1`, AES/VDI `trap #2`, BIOS `trap #13`, XBIOS `trap #14`); hardware addresses in both `abs.w` and `abs.l` forms (`$FFFF8240` palette, `$FFFF8800/8802` PSG, `$FFFF8200–8260` video, `$FFFFFA00–FA2F` MFP, `$FFFFFC00/02` IKBD ACIA); Line-A opcodes `$Axxx`; VBL queue `$454/$456`, IKBD vector `$118`.
- **Decompiler landscape**: Ghidra has an m68k module and decompiler — useful for reading algorithms, "not perfect C", needs calling-convention help and a pre-script loader that applies relocations (and the DRI span byte done right); `rg-dis` is a strong annotated disassembler with disk/container access and packer unpacking, and decompiles only BASIC dialects (STOS, GFA, HiSoft, Omikron) — never present it as an asm/C decompiler. A home-made decompiler is: decode → IR → CFG (blocks, calls, jump tables) → structuring (loops, if/else, switch, goto cleanup) → naming/types, with OS-trap and hardware semantics supplying meaning.
- **Honesty bars**: byte-identical reassembly and the shift test (insert `ds.b` padding per function; if the program breaks a constant was an address); equivalence by differential execution on the machine; for compiled C code the realistic bar is a study listing plus a patch script, not a full identical source.

## Assets

- Screen: low-res 320×200, 16 colours, **4 planes word-interleaved** on screen (32 000 bytes); stored assets are often 4 contiguous planes (8 000 bytes each), plane 0 = LSB; palette word `$0RGB` (ST), 4-bit on STE. Palette and plane order are verified against a frame the machine committed, never by eye.
- Masked sprite: one extra **mask** word ahead of the four plane words of each group, a set mask bit = transparent; pre-shifted copies for smooth scroll; tiles.
- Picture formats with fixed headers: DEGAS PI1/PI2/PI3, NEO, TNY, PAC, MSP, IMG; GEM `.RSC` resources (menus, dialogs, strings) and fonts.
- Sound: YM2149 at `$FFFF8800` (register select) / `$FFFF8802` (value), 16 registers; a VBL-driven driver steps a note/command stream; SNDH wraps the unmodified player (init with the tune number in `d0`, play once per VBL); Timer-A digi plays samples on a plain ST; STE DMA sound goes out through the LMC1992 mixer.
- Finding assets in a running image: read the palette written to `$FFFF8240` and the video base at `$FFFF8201/8203` at the frame you want, dump memory, match with the frame; then trace the code that read those bytes.

## Inputs — how a title learns which keys it expects

- Chain: physical key → IKBD **make** scancode `1…$72`, **break** = make `| $80` → ACIA `$FFFC02` (status `$FFFC00`) → TOS IKBD handler / buffer → `keytbl` (scancode → ASCII, shift/caps/alt tables, XBIOS `Keytbl`) → GEMDOS console (`Cconis`/`Crawcin`/`Crawio`/`Cconin`) or AES `evnt_multi`.
- Packets: every byte `>= $F6` is a header — `$FE/$FF` joystick, `$F8–$FB` mouse, `$FD` joystick answer, `$F6` status, `$FC` time; joystick event mode is IKBD command `$14` (restore `$08` on exit). TOS delivers joystick packets to `joyvec` = `Kbdvbase` + 24 (XBIOS 34), with the 3-byte buffer; games often install their own IKBD handler and read the ACIA directly.
- Static detectors: references to `$FFFC00/02`, `$8800/8802`, trap #13 selectors (BIOS keyboard/joy), trap #1 console selectors, AES `evnt_multi`, writes to vectors `$118`, `$70`, `$456`, `Kbdvbase` reads, scancode tables/inline key loops.
- Dynamic detectors: instrument ACIA reads (who, when, PC), watch vector installs, inject each scancode deterministically and diff state/frame → per-screen input map. A key injected while the game waits in a busy loop is the cheapest evidence that the loop is the input read.

## What `the-st` already has — verify by grep, then list the gaps

- **68000 decode**: `src/TheST.Machine/Cpu/M68000.Decode.cs` (65 536-word table graded by `tests/680x0/decode-golden.txt`, full corpus) — a disassembler is a formatter over an already-proven decode. **But** `M68000.Emulator.Format()` is a trace formatter with placeholder operands (`<label>`, `d16(A0)`, `#…`), not a disassembler.
- **Disk images**: `src/TheST.Emulator/Media/DiskImageLoader.cs` — five containers, `DecodeBpb`, `ReadRootDirectory`/`DirectoryEntry`, `TryReadLba`, provenance flags, `ImageInfo`. **No FAT12 walk and no file-content reader**: the root directory is decoded, subdirectories and clusters are not.
- **No PRG parser, no disassembler/decompiler in `src/`** (grep `Disassemble`/`Disassembler`/`601A`). ADR 0016's layer table names "the debugger, the disassembler, the memory explorer" as `TheST.Emulator` host concerns; the `tools/` projects are not product layers (the validation harness is the template for a headless CLI: own namespace, references the machine).
- **Instrument**: harness `boot --floppy … [--type TEXT] [--peek ADDR:LEN] [--watch SYM] [--trace] [--frame-out] [--screen-out]`, `image-report`, `probe-disk`; engine digest/trace (`Engine.Debug.cs`, `ValueLog.Debug.cs`, Debug-only); machine models for FDC/STX (fuzzy bits, CRC status, timing), IKBD, MFP timers, video frame.
- A study of this class has no figures (method study); tables carry the shape; the sources are web write-ups plus the in-tree research (`design/disk-loader.md`, `research/floppy-media-and-images.md`, `research/ikbd-implementation.md`, `research/keyboard-layouts.md`, `tos1x` `bios/startup.S`, `bios/blkdev.c`, `roms/emutos-1.4/src/bios/blkdev.c`). Register new URLs through `sources.py add --json`.

## Sources (public, checked)

- Playbook (method, Hatari testing, hardware/TOS, disk structures): `github.com/stephane-perez/atari-st-claude-playbook` — `docs/03-reverse-engineering.md`, `docs/04-testing-hatari.md`, `docs/05-hardware-and-tos.md`, `docs/15-disk-structures.md`
- `github.com/geogeo28/atari_reverse` — `docs/binary-formats.md`, `m68k-disassembly.md`, `packed-executables.md`, `ghidra-pipeline.md`, `methodology.md`, `graphics.md`, `sound.md`, `tos-os-calls.md`, `hardware-map.md`
- `rg.atari.org/tools/rg-dis/readme.html` and `/stos-disassembly.html`
- `fileformats.org/system/floppy/st/` (and `/boot-sector/`)
- `info-coach.fr/atari/software/FD-Soft.php`, `Images-formats.php`, `GameAnalysis.php`; `info-coach.fr/atari/documents/_mydoc/Pasti-documentation.pdf`, `Atari-Copy-Protection.pdf`; `github.com/DrCoolzic/Aufit`
- `hatari-emu.org/doc/debugger.html` (and vendored `hatari/doc/debugger.html`)
- `dmweb.free.fr/community/documentation/copy-protection/copy-protection-atari-st/` (Dungeon Master boot chain and protection)
- `synacktiv.com/publications/2018-summer-challenge-writeup` (memory dump + IDA + Steem debugger method)
- `marincomics.com/time-bandit-ste.html` (STX read, XOR/self-decrypt, decoys, checksum, differential harness)
- `github.com/mbackschat/atari-st-turbost` (commented 68000 source from a full disassembly)
- `atari-forum.com/viewtopic.php?t=43516` (Ghidra vs IDA for 68k games; Ghidra decompiler verdict)
- `kernel.org/doc/html/latest/input/devices/atarikbd.html` (IKBD protocol)
- `fabiensanglard.net/another_world_polygons_atariST/index.html` (another game RE write-up)
- `netghost.narod.ru/gff2/vendspec/atari/atari.txt`, `fileformat.info/format/atari/egff.htm` (ST picture formats)
- `sndh.atari.org/fileformat.php` (SNDH)
- `haiku-os.org/docs/develop/kernel/arch/m68k/atari.html` (PRG header fields)

## The toolchain design ticket — the record it rests on, and the open decisions

When the study hands over to the design document (`design/analysis-toolchain.md`), the design ticket is a
`wayfinder:grilling` child of the emulator design map. Read these before writing the kickoff; they are the settled
record and the current code, and the kickoff's "what the record settles" list is quoted from them.

Settled (quote, do not re-rule):
- ADR 0004: a wire is an append-only value log and "the history the UI draws" is that log; the logs are rings
  (`ValueLog`, `DefaultCapacity` 256 records a channel).
- ADR 0008 §6: internal register logs exist per chip; the digest and the assertions are compiled out of Release.
- ADR 0009 §8: "a breakpoint is not a suspension in the model: the host stops popping the queue at a batch boundary".
- ADR 0010: EmuTOS ships `.sym` + `.src` (line N of `.src` describes line N of `.sym`) in `roms/emutos-1.4` behind
  the hash accept-list — the symbols a disassembly consumes.
- ADR 0016 + `scripts/check-layers.sh`: Host → Emulator → Machine; the Machine names no host fact (banned:
  `System.IO`, `Threading`, `Stopwatch` outside `Engine.cs`, `Environment.`, `Random`, `File.`); the Emulator names no
  web stack (AspNetCore, WebSockets, HttpListener, Kestrel) and no UI toolkit; the Host names no Machine type.
- ADR 0020: the seam is Commands (verbs) + Projections; the Host owns the socket.
- `design/host-layer.md` §11 "Not V1" names breakpoints, the disassembler and the memory explorer as undesigned —
  the gap this design fills; `design/system-control-unit.md` lets a debugger poke sit between two scheduler steps.
- The spool is content-addressed (`sha256[0..16]` + the loader's extension, names in `spool.json`), and no page names
  a host path (`design/host-layer.md` §9).

The code as it stands: `Engine.Run(long endInstant)` is the only advance; `Engine.Logs` and `ValueLog` (indexer,
`ValueAt`, index at/after/before) are public; `M68000.Decode.TryDecode` + `M68000.Emulator.Format` (a trace formatter
with placeholder operands) exist; `DiskDrive.Snapshot(now)` exists; `MachineHost` owns `Pause`/`Resume`/
`StepInstruction`/`RunTicks` and its `Machine` is `internal`; the seam's twelve verbs are in `Commands.cs`;
`View/FetchTimeline.cs` already reads `ValueLog`s from the Emulator.

The six decisions the design ticket puts to the owner (recommended first): (1) the stop — `Engine.Run(until,
BreakCondition)` evaluated at each batch boundary with a closed serialisable condition, vs host-side slicing or a
per-record callback; (2) history beyond the ring — a public Release `Engine.Tap` filtered by channel feeding the
Emulator's own growable segments, vs a bigger ring or ring-only; (3) the LLM call — file-based request/response packs
the LLM session answers (no network in the product, works in WASM), vs HttpClient in the Emulator or a Host-owned
call; (4) the decompiler IR — a minimal expression/statement IR + basic blocks + structuring, vs SSA with types or no
IR; (5) the session store — `analyses/<image-id>.json` in the store keyed by content hash, vs a sidecar or export
only; (6) scope — Layer 1 + Layer 2 + headless slice witnesses with the page's debugger panel a later ticket, vs
designing the seam's debug verbs now.
