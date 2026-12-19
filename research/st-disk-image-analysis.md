# Reverse-engineering an Atari ST disk image: the method, the two-layer API, and the toolkit the tree is missing

### How a disk image becomes an understood program — and the machine API and debugger API that make the process ours

*Subject: the reverse-engineering of an Atari ST disk image on the 1040STE — the medium and its volume, the loading path, the code from bytes to routines, the assets, the inputs — and the two-layer API (a faithful machine API and an interpreting emulator debugger API) that makes the process our own, with no external emulator and no new dependency.*
*Basis: the public case studies and tool documentation are the primary source; the tree's own sources and ADRs are the measure of what exists; a disk from the owner's collection is the witness each slice must pass, never committed.*
*Labels: `documented`, `derived`, `inferred`, `unknown`; T1 hardware-captured, T2 hardware-corrected or vendor prose, T3 emulator-derived.*
*Companion pages: `design/disk-loader.md` (the container readers, the BPB, the root directory), `design/disk-path.md` (the image model, the FDC, the drives), `research/floppy-media-and-images.md` (the five containers and the flux deferral), `research/ikbd-implementation.md` and `research/keyboard-layouts.md` (the input chain), `design/virtual-chips.md` (the chips the machine API reads).*
*Ticket #411, a child of map #1; the plan was validated by the owner on 2026-12-18 and the study was written the same day.*

---

## 1. Executive summary

| question | answer | § |
|---|---|---|
| What is a disk image? | One of five containers — `.st` raw sectors, `.msa` RLE, `.dim`, `.stx` Pasti, `.stt` — and the medium is described by the container, the boot sector's BPB only as a claim.[47][157] | 3.1 |
| What is on the disk? | Two layers: the volume (BPB, two FAT12s, a fixed root directory, 32-byte entries, files) and everything outside it (track loaders, copy protections).[156][142][52] | 3.2–3.5 |
| When does the boot sector run? | When its 256 big-endian words sum (low 16 bits) to `$1234`; TOS 1.x then executes it from its own disk buffer `_dskbuf`, not at the PC's `$7C00`.[174][159][160] | 3.2 |
| How is a program laid out? | A 28-byte `$601A` header, then TEXT, DATA, SYMS and a DRI relocation stream whose `1` byte advances 254 bytes without fixing anything up.[143][177] | 3.4 |
| What are the loading phases? | A chain with observable seams: TOS boot → boot sector or `AUTO\*.PRG` → GEMDOS `Pexec` → packer or track loader → overlays, each visible as FDC reads, GEMDOS traps or memory writes.[139][152] | 4 |
| Why run the image? | A runtime dump has no packer left, assets inflated and addresses that match the debugger 1:1; static analysis cannot see code that is decrypted or loaded at run time.[151][146] | 4.5 |
| How are code and data separated? | Recursive disassembly from the entry point, relocation tables, jump-table decode and code-pointer trial, never a linear sweep treated as truth.[144][139] | 5.2 |
| What does a decompiler have to do? | Lift instructions to an IR, build the CFG, structure it into loops and branches, name it; Ghidra's 68000 decompiler is the quality reference and the community verdict is "useful, not perfect C".[173][172][154] | 5.4 |
| What do assets look like? | Planar 4-bit screens, `$0RGB` palettes, masked sprites with pre-shift copies, picture formats with headers and custom containers without magic; YM2149 register streams for sound.[147][166][148] | 6 |
| How are inputs found? | IKBD scancodes through the ACIA at `$FFFC02`, TOS `keytbl`, `joyvec`, and vectors `$118`/`$70`; statically by those addresses and traps, dynamically by instrumentation and deterministic injection.[63][175][141] | 7 |
| What does our machine already give us? | A graded 65 536-word decoder, the five-container loader with BPB and root directory, the FDC/STX and IKBD models, deterministic traces, and a headless harness that boots a disk and injects input. | 8 |
| What is missing? | FAT12 walk and file extraction, PRG parse and relocation, a text disassembler, CFG, the decompiler, asset renderers, YM capture, the input map, and the two API layers themselves. | 8.3 |
| What is the two-layer API? | Layer 1 a faithful machine API (values, history, chip state, control, chip breakpoints); Layer 2 the emulator debugger API that interprets raw state and runs the reverse-engineering process on it. | 9 |
| What are the first witnesses? | Eight falsifiable slices, from a FAT12 listing to an LLM naming pass and a breakpoint that leaves the digest unchanged. | 10 |

---

## 2. The layers, and what each can answer

`derived` A disk image does not answer one question; four layers answer four different ones, and each has something it cannot say. The working method is to alternate layers: static wherever it can answer, and the running machine wherever it cannot — packed code, decrypted code, an unknown load address, a palette that only exists after the code writes it. The field's write-ups converge on the same pairing: a static back end and an emulator debugger with memory dump, breakpoints and trace.[139][151]

| layer | what it answers | what it cannot say |
|---|---|---|
| the container | geometry, usable sectors, the medium's provenance flags and, for `.stx`, per-sector ID/status/timing/fuzzy facts.[46][47] | what the guest does with a sector |
| the volume | the file tree, the boot sector, the executable headers and relocations.[142][143] | which parts of a file are code, and what a packer hides |
| the executable, statically | functions, call graph, trap and hardware sites, string-anchored meaning.[144][149] | anything reached only by computed jumps, decrypted at run time, or relocated by a loader |
| the running machine | the load address actually used, the sectors read and where they land, the palette written, the keys consumed, the state at any instant. | why a routine exists unless the code is read |
| prior-art case studies | worked examples with numbers — the traps that cost their authors days.[152][150] | our machine's own naming and behaviour |

`documented` The two disciplines that make those layers trustworthy recur in every case study. The first is that a **runtime memory dump beats static unpacking**: after the depacker has run, the image in RAM has no header and no relocation table to apply, but it is already inflated, already relocated and already at the address the debugger sees.[151][146]
The second is that **round-trip equality is the stopping criterion**: a reassembled source must compare equal to the original bytes, and an extracted asset must survive binary → image → binary unchanged, or the reading is a hypothesis.[139]

---

## 3. The medium and the volume

### 3.1 The containers and the geometry

`documented` The five containers are already studied in `research/floppy-media-and-images.md` and read by `DiskImageLoader`: `.st` is a headerless sector dump whose only identification is its length, `.msa` carries a five-word header and per-track RLE, `.dim` a 32-byte header then a `.st` body, `.stx` (Pasti) per-track records with sector descriptors, a fuzzy-bit mask and an optional track image, and `.stt` Steem's track container.[46][47][157]
`derived` The one rule our loader states (`design/disk-loader.md` §1) is that the container identifies the format and the medium — never the extension and never the guest's boot sector; the BPB is decoded and reported beside the medium as a claim.[157]

`documented` The `.st` has no magic at all: the geometry comes from the size (80–84 tracks × 1–2 sides × 9–12 sectors, against the size table) and the BPB cross-checks it; the BPB's fields sit at `$0B`–`$1D` in **little-endian** order on a machine that is otherwise big-endian.[174][143]
`documented` The ST's own `Getbpb` parameter block has **no FAT-count field**: `fatrec` is defined as the sector number of the *second* FAT, and the data area lies at `fatrec + fsiz + rdlen`, so two FATs are baked into the layout TOS computes whatever the DOS byte at `$10` says.[143]
`derived` That is why a disk whose `nfats` byte reads `1` while two FATs are present still boots on real TOS and only misleads a host tool that believes the byte; the root directory is found by *looking* for it, not by trusting the field.[143]

### 3.2 The boot sector, and where it runs

`documented` The boot sector is 512 bytes: a branch at offset 0 to the boot code, a serial, the BPB at `$0B`, then boot code and padding to offset 510.[174]
`documented` The check is arithmetic: sum the sector's 256 **big-endian** words, keep the low 16 bits, and the sector is executable when the sum is `$1234`; any other sum makes the volume merely mountable.[174]
`documented` In TOS 1.x the check is `sectsum(dskbufp, SECTOR_SIZE/2) == BOOTABLE_CHECKSUM` in `bhdv_boot`, and the code is executed in place from `_dskbuf` by `diskboot`: `lea.l _dskbuf,a0; jsr (a0)`.[160][159]
`documented` EmuTOS does the same: the checksum is `compute_cksum(...) == 0x1234` and the call is `regsafe_call(dskbufp)`.[161]
`derived` The executed address is therefore TOS's own disk buffer, not a fixed address like the PC's `$7C00`; a listing of a boot sector must take its base from the machine that ran it, or the absolute operands point elsewhere.[159]
`inferred` A boot sector's first instruction being a branch (`bra.s` to the code) is also why a tool reading the ROM image sees the `$1234`-checked sector as data first and code from the branch target.[174]

### 3.3 The volume: FAT12 and the directory

`documented` The volume is FAT12 (12-bit entries for up to 4 096 clusters; FAT16 above), with two copies, and end-of-chain any value from `$FFF8` to `$FFFF`; a tool that accepts only `$FFFF` truncates a legitimate chain.[142]
`documented` Directory entries are 32 bytes: an 8.3 name padded with spaces, an attribute byte (`$01` read-only, `$02` hidden, `$04` system, `$08` volume, `$10` directory, `$20` archive), first-cluster word at `$1A` and a 32-bit size at `$1C`; `$E5` in the first byte marks a deleted entry.[142]
`documented` The root directory is fixed in size (`rootEntries × 32` bytes) and sits after the FATs, so its position is arithmetic; subdirectories are files with their own chains that begin with `.` and `..`.[142][156]
`derived` Our loader already decodes the BPB and reads the root directory's entries without a FAT walk (`ImageInfo`, `DirectoryEntry`); what no code in the tree yet does is walk a FAT12 chain, follow a subdirectory, or extract a file's clusters.

### 3.4 The executable: the `$601A` header and relocations

`documented` A GEMDOS program is a 28-byte header followed by the TEXT segment, the DATA segment, an optional DRI symbol table and the relocation stream: magic `$601A`, text/data/bss/symbol sizes, a flags word and an `ABSFLAG` word that is non-zero when the program carries no relocation table at all.[143][177]
`documented` The relocation stream encodes file offsets of 32-bit longwords that must receive the load base: the first entry is a 32-bit offset, then bytes where `0` ends the list, `1` advances the cursor by 254 bytes and **fixes up nothing**, and any other even value advances by that many bytes and relocates the longword found there.[143][177]
`documented` A parser that treats the `1` byte as a fixup adds the load base into one longword every 254 bytes and corrupts a program that ran; the corruption deletes a hardware operand, invents another, or shifts an immediate, and no error is raised.[143]
`documented` The DRI symbol table is 14 bytes per entry (8-byte name, 2-byte type bitfield, 4-byte value) and its section bits say whether the address is relative to TEXT, DATA or BSS; assemblers also place inline variables in TEXT, so a TEXT symbol is not necessarily a function.[143]
`documented` A program with almost no relocations is position-dependent: its entry stub copies text down to a fixed base with `lea`/`jmp` constants the relocation table deliberately does not name, and the real base is `dest − src_off` read off those two constants.[143]
`derived` Relocations are the single biggest lever a disassembler has: every relocated longword is an address, and what is not relocated in a normal PRG is not an address of the program; every listing should be taken from the relocated image.[143][144]

### 3.5 What lies outside the filesystem

`documented` A disk that boots a track loader often has a valid volume and an executable boot sector at once: the Dungeon Master disk carries a normal boot sector and file system on track 0 and a boot sector whose code loads `SWOOSH.IMG`, calls `START.PRG`, which unpacks `START.PAK` into the main program.[52]
`documented` Copy protections live in exactly what a flat sector dump cannot carry: the per-sector ID and FDC status, a CRC error, a fuzzy-bit mask, a read time, a bit position, and the track's raw MFM length; Pasti's `.stx` exists to keep those facts.[46][157]
`documented` The protection classes are named and catalogued: fuzzy sectors, fuzzy tracks, invalid sync-mark sequences, partially unformatted tracks, long and overlapping sectors; DrCoolZic's per-title analyses record each game's scheme.[62][158]
`derived` For the analysis tool the protection is a **finding to report**, never a thing to circumvent: a tool that reads `.stx` reports the flagged sector, the fuzzy mask and the CRC status beside the sector's bytes, and a conversion to `.st` is described as a lossy copy, not an equivalent disk.[46]

---

## 4. The loading path

### 4.1 What runs, and in what order

`documented` TOS runs the boot sector when its checksum is `$1234`; otherwise it mounts the volume, and a program that must start by itself lives in `\AUTO\` because TOS runs every `\AUTO\*.PRG` before it puts up the desktop.[143]
`documented` A GEMDOS program is loaded by `Pexec` into the transient program area: the loader allocates the memory, applies the relocation table, zeroes the BSS and starts the process after its base page; the startup code that follows is recognisable in a listing (an `Mshrink` prologue that reads the base page at `4(sp)` and frees RAM above the program).[149]
`documented` Compiled with a small-model C compiler, the code then moves DATA above BSS, zeroes BSS and parks `a4` on the boundary, so every global reads as `n(a4)` with negative offsets for variables and positive offsets for initialised data.[145]
`documented` Many releases wrap the program in a packer: the stored bytes are compressed and a small depacker stub at the entry — or a separate loader program — inflates the real program into RAM and jumps to it.[146]
`documented` Entropy is the cheap detector: about 6.7 bits per byte or more suggests packed data, 6.3 or less suggests plain code and data; a first-pass listing full of impossible instructions or absurd absolute jumps is the other tell.[146]
`documented` Track loaders dispense with the file system: a boot-sector or tiny loader drives the WD1772 directly and reads tracks to a fixed address using its own table; Dungeon Master's chain ends in a third program unpacked from a `.PAK`, and Time Bandit's loader reads tracks 8–79 to `$20000`, decodes them with an XOR chain and jumps in.[139][152]

### 4.2 Observing the phases

`documented` The observation that maps a loader is a **read trace**: keep the FDC type-II "read sector" lines — track, side, sector, DMA address and PC — and compare them with the sectors the loader's own table names.[139]
`documented` Hatari exposes it as `--trace fdc` and `--trace gemdos`, plus breakpoints, `savebin` memory dumps and `--memstate` snapshots that replay a long scenario from the interesting moment.[155][140]
`documented` Memory dumps taken at a breakpoint turn a running program into a static image at its true base: the stack, the BSS and the inflated data are in the dump, and the dump's addresses match the debugger's.[151][146]
`documented` Per-track entropy gives a map of which tracks are code, packed data or never-written patterns before any code is read.[139]
`derived` A **loading-phase map** is the deliverable of this observation: one row per phase naming who is running, which sectors or files are read, where the bytes land and what runs next; it is derived from the machine's own FDC and GEMDOS records, so no second emulator is needed.[139]

### 4.3 A phase map, worked from the public examples

| phase | actor | read / loaded | lands at | then |
|---|---|---|---|---|
| 0 | TOS | boot sector (track 0, side 0, sector 1) | `_dskbuf` | checksum `$1234`? execute : mount[159][174] |
| 1 | boot sector | `SWOOSH.IMG` (DM) or tracks 8–79 (Time Bandit) | memory | checks its own protection, then jumps[52][152] |
| 2 | second stage | `START.PRG` (DM) or the decrypted body (TB) | TPA | decompress `START.PAK` → main PRG (DM); self-decrypt (TB)[52][152] |
| 3 | main program | data files or overlays | its buffers | title screen, then per-level reads[52][152] |
| 4 | protection check | key sector / raw track (Read Track) | compared, not loaded | branch on result[152][62] |

---

## 5. From bytes to routines

### 5.1 Unpack first

`documented` Static tools cannot read compressed code, so the first step is always to depack: run the stub in the emulator to the jump and dump memory, or re-implement the depacker outside it when its loop is simple.[146]
`documented` The playbook reached the same conclusion for Pack-Ice: the stub's depacker is short enough to transcribe faithfully, and the versions differ in detail (a longword bit buffer against a byte, distance tables, a picture pass) so the version is not to be trusted from the header's case.[139]
`documented` A depacker's own output is self-validating: a correct depack of a GEMDOS program starts with `60 1A`, and an archive header or a packed PRG is recognised by its own bytes.[146]

### 5.2 Recursive disassembly, and the traps in the sweep

`documented` A linear sweep decodes forward word by word and desyncs on data; a **recursive** disassembly follows the flow instead — the entry point, the targets of `bra`/`bsr`/`jsr`/`jmp`/`Bcc`/`DBcc`, then each instruction until `rts`/`rte`/`bra`/`jmp` — and adds relocated `jsr`/`jmp`, jump tables and trial decodes of code pointers read from the data.[139]
`documented` Instruction length depends on the effective-address mode and its extension words: `Dn`, `An`, `(An)`, `(An)+`, `-(An)` take none, `d16(An)`, `d8(An,Xn)`, `abs.w`, `d16(PC)` and immediate take one (two for a long immediate), and `abs.l` takes two; miscounting one desyncs everything after it.[144]
`documented` A desynced sweep does not only print nonsense from the point of desync: it **swallows** real instructions into the extension words of a bogus one, so they are absent from the listing; any "does this program ever do X" question must be answered by a byte scan of text plus data, never by grepping a listing.[144]
`documented` A byte scan over-counts the other way — `4e4f` inside the ASCII "NO" or "MONO.ERR" reads as `trap #15` — so a census means scanning for the opcode word *and* reading the selector immediate a compiler pushes in front of each trap, then reading the bytes of every hit.[144]
`documented` An instruction the 68000 cannot encode is the tell that the decoder is wrong rather than the binary: only `MOVEA`, `ADDA`, `SUBA`, `CMPA` and `LEA` may target an address register, so `and.w #imm,a0` in a listing is a decode error.[144]
`documented` Jump tables are control flow to recover by hand: `jmp 2(pc,d0.w)` followed by successive `bra` words, or word/long pointer tables with a bound that may be wider than the table.[144][139]
`documented` Relocations must be applied **before** the listing: a `cmpi.l #$00007832,d0` in the file is really `cmpi.l #$00017832,d0` at a `$10000` base, and the unrelocated listing shows a magic number quietly wrong with nothing to flag it.[143]

### 5.3 Annotation: what makes a listing readable

`documented` Most of the readability comes from three annotation families: the OS traps (`trap #1` GEMDOS, `#2` GEM/AES/VDI, `#13` BIOS, `#14` XBIOS, each with the selector pushed in front of it), the hardware registers (video, PSG, DMA/disk, MFP, IKBD ACIA, STE sound block), and the low-memory system variables (VBL queue at `$454`/`$456`, the IKBD vector at `$118`, timers at `$100+`).[149][175]
`documented` A trap annotation is only an anchor if its table is right: XBIOS opcodes are written in decimal in TOS references, and copying a decimal number as if it were hex mislabelled every trap in one project's sound layer until body reads caught it.[149]
`documented` Wrapper routines that push a constant selector and execute one trap are renamed by that selector, and the common ones are the console and file calls a game's loader is built from.[149]
`documented` A modern ST disassembler shows the annotation bar: rg-dis decodes the full TOS trap set with their arguments, annotates hardware addresses and low-memory vectors, names routine arguments at their call sites, recognises common C-library helpers, and reads containers and boot sectors directly.[153]

### 5.4 Decompilation: what is realistic, and what we write

`documented` Decompilation is a pipeline: lift machine instructions to an intermediate representation, build a control-flow graph, structure it into loops, conditionals and switches, then recover types and names; the literature's hard part is the structuring, and `goto`-free output is an active line of work.[173][172]
`documented` The compiler-aware result is the useful one for compiled code: the structuring algorithm that mirrors the compiler's own idioms emits far fewer gotos than the pattern-independent one.[171]
`documented` Ghidra's 68000 module is the reference quality bar: the Atari-community verdict is that its decompiler helps but needs manual help with the calling convention and "don't expect perfect C", and its scripts for Atari binaries (trap annotation, relocation loader) are public.[154][168]
`documented` The practical workflow around it is a pipeline of scripts: load the PRG with relocations applied, resolve Line-A opcodes so analysis does not stop at them, seed functions for code flow never attributed, annotate traps, decompile every function to text, then iterate names through a rename file.[145]
`documented` A separate niche is compiled BASIC: a tool that recognises a compiled STOS program can lift it back to numbered BASIC source, because the runtime's entry points and token table are fixed while C has no such table.[164]
`documented` Hand-written 68000 assembly is where a C-shaped decompiler is weakest: there are no stack frames in the compiler's convention to recover, registers are used freely, and the output is closer to a structured listing than to C; that is why the readable bar includes CFG plus pseudo-C rather than C alone.[139][145]
`derived` Writing our own decompiler is a reasonable target precisely because the first half already exists in our core: the decoder is graded over all 65 536 first words (`tests/680x0/decode-golden.txt`) and the 317 500-case corpus, so a text disassembler is a formatter over a proven decode, and the lift can build on the decoded family and operand shapes the core already exposes.

### 5.5 The honesty bars: round-trip and the shift test

`documented` The playbook's stopping criterion is that the emitted source reassembles to the original bytes; if `cmp` reports a difference the cause is almost always an optimisation, an implicit size, a different relocation order or a different header flag.[139]
`documented` The **shift test** is what separates a real source from a dump that reassembles: insert padding before each function, one at a time, and the program must still work; a failure means a numeric constant was actually an address or a computed jump.[139]
`documented` Reassembling needs assembler conventions the original toolchain had (`-no-opt`, the original TOS flags, no symbol optimisation) and the decoder's own rounding; a listing whose reassembling fails on seven instructions keeps those as `dc.w` with a comment rather than lying.[139]
`documented` For a large compiled program an identical source of the whole is not always worth the cost: the realistic bar is a study listing plus a patch script that verifies the original bytes at every change, inserts assembled code into the TEXT segment and shifts the relocations.[139]
`derived` For our own tool the round-trip witness splits into two: a **decode-resolve** check (the listing's instruction lengths and operands re-encode to the same words via the same decoder — self-consistency, cheap to automate) and a **true** reassembly check against a real assembler, which stays a per-title step, not a tool dependency.[139]

### 5.6 The LLM in the loop: naming with evidence

`documented` The public reverse-engineering notes are emphatic that names come from **anchors**, strongest first: OS traps, hardware register accesses, imported symbols, strings, interrupt installs, then the call graph from leaves outward; and that a wrong sticky name is worse than `FUN_` because it propagates.[150]
`documented` A name is verified against the body before it sticks: one function assumed to be an input reader was a screen flip (it wrote the video base), and one assumed to be a message display was a BCD score adder.[150]
`documented` Large language models have been trained for the same jobs — decompiling binaries directly and refining a decompiler's C output — and the open benchmarks for stripped-binary names and types are recent and active.[169][170]
`inferred` An LLM's proposal is best used as a **hypothesis to verify** rather than a verdict: the models are trained on compiler-generated code, while the ST corpus is largely hand-written assembly with its own idioms, and the anchor evidence is cheap to check mechanically.[170][150]
`derived` The loop the tool should implement: one function at a time, the LLM is given the function's annotated listing, its CFG, its callers and callees, the strings and traps it touches, and the names already settled; it proposes `address → name + comment + evidence`, never editing the listing; a proposal lands in the **rename file** only with the evidence recorded (the operand, the trap, the string or the caller that supports it), and the file is applied by script so the listing and the diff are always regenerated.[150][139]
`derived` The rename file is the durable artefact — `old → new`, `var`, `cmt` lines — and a pass is accepted only when the listing re-renders unchanged except for the names it added; a proposal whose evidence line does not name a body fact is rejected before it is written.[145][150]

---

## 6. Assets

### 6.1 The screen and the palette

`documented` ST bitmaps are planar: four bitplanes, 320×200 at 16 colours, word-interleaved on screen (plane word 0, 1, 2, 3 then the next 16 pixels, 32 000 bytes), while assets are often stored as four contiguous planes; plane 0 is the least significant bit of the colour index.[147]
`documented` Getting the plane order wrong scrambles colours but not shapes, so a greyscale-by-index render still looks structurally right; the palette must be verified separately against the machine's own frame.[147]
`documented` A palette word is the ST's `$0RGB` (three bits per channel) and an STE's four-bit-per-channel word on a 4 096-colour machine; the STE's 12-bit format shifts every old palette.[147]

### 6.2 Sprites, tiles, and the compression between

`documented` A masked sprite inserts one mask field **ahead** of the four plane fields of every group, so a group is five fields wide, and a **set** mask bit means transparent (the drawing code ANDs the mask, then ORs the data).[147]
`documented` Games pre-shift graphics: Time Bandit stores extra copies of its tile set shifted by 4 and 12 pixels because the 68000 cannot shift a bitplane cheaply, which is why its view can only move in 4-pixel steps.[152]
`documented` Run-length and other simple compression schemes are common between an asset's stored form and its screen form, and a game's own resource containers frequently have **no magic** — detected by their code, not their shape.[147][143]
`documented` The ST picture formats — DEGAS PI1/PI2/PI3, NEOchrome, Tiny Stuff, Doodle, PAC and MSP — carry a palette and a fixed bit layout, so a standalone picture can be decoded from its header; a game-embedded picture usually cannot.[166][167]

### 6.3 Sound

`documented` ST audio is the YM2149 PSG at `$FFFF8800`/`$FFFF8802`; most games run a small music or effects driver from the vertical blank (50 Hz) that steps a note/command stream each frame, and the register set is the chip's own sixteen registers.[148][39]
`documented` A driver is typically position-independent code plus data with a few entry points — init with the tune number in `d0`, play once per VBL, effect, stop — so it is read from its callers and can be run standalone in an emulator to record the registers per frame.[148]
`documented` The SNDH format is the Atari scene's shared container for such tunes: three `bra.w` entry branches at offsets 0 (init, subtune number in `d0.w`), 4 (exit) and 8 (play), the `'SNDH'` signature at offset 12, then tags and the player's own code, all in Motorola big-endian order; wrapping the game's *unmodified* player in an SNDH makes the tune playable and re-recordable.[165][148]
`documented` Digitised samples on a plain ST run from an MFP Timer A interrupt feeding the PSG through a small waveform table, and on the STE the DMA sound block and its LMC1992 mixer must be routed for the sample voice to be heard at all.[148]
`derived` For the tool, the sound witness is a capture: run the driver on our machine, record every PSG register write with its frame, and compare the first N frames against the same tune played through a known-good player.[148]

### 6.4 Resources

`documented` GEM applications keep menus, dialogs and strings in a separate `.RSC` resource file that the GEM resource calls read at run time, so an application's UI text is an asset with its own format, next to the picture files.[176]

### 6.5 The round-trip rule, and finding assets from the machine

`documented` A resource format is understood only when the round trip is exact: binary → PNG → binary must return the identical bytes, and the first word and palette words are kept in metadata so nothing is normalised away.[139]
`documented` The palette is found in the running machine at the palette register, the screen at the video base: the video base registers (`$FFFF8201`/`$FFFF8203`) and the palette at `$FFFF8240`–`$FFFF825E` are the two facts that turn a screen dump into a decoded picture, and a frame the machine committed is the reference to compare a decode against.[147][175]
`derived` Freeze the machine at the screen you want, read the video base and the palette, and the bytes in between are the picture: that is the shortest path from "a sprite exists in this game" to its address, and it needs no search over the file.[149]

---

## 7. Inputs

### 7.1 The chain from a key to a decision

`documented` The keyboard is the Intelligent Keyboard: it sends **scancodes** on make — starting at 1 — and on break with bit 7 set, and the codes `$F6`–`$FF` are reserved for system records: status, absolute mouse, relative mouse, time, both joysticks, joystick 0, joystick 1.[63]
`documented` The ST's side is a 6850 ACIA at `$FFFC00`/`$FFFC02` whose receive buffer holds one byte, and TOS's packet parser finds packet boundaries by one threshold: every byte `$F6` or above is a header with a fixed length, and scancodes stop at `$72`, so a scancode cannot be mistaken for a header.[66][65]
`documented` TOS translates scans to characters through tables selected by shift state (`keytbl`), which an application may replace; the console devices then expose them through the GEMDOS character calls, and the AES delivers them as keyboard events.[116][121]
`documented` The ACIA delivers one byte per interrupt, so a handler that needs multi-byte packets re-vectors `$118` itself; and packets such as joystick events **exist only because the program asked for them** (BIOS `Bconout(4, $14)`).[175][63]

### 7.2 Joysticks, the mouse, and the GEM side

`documented` In joystick event mode (IKBD command `$14`) a changed stick produces a two-byte record: `$FE` for joystick 0 or `$FF` for joystick 1, then a byte with the trigger in bit 4 and up/down/left/right in bits 0–3.[63]
`documented` TOS's own handler delivers the packet to the `joyvec` vector at offset 24 of the table returned by `Kbdvbase` (XBIOS 34), with a three-byte buffer (header, joystick 0, joystick 1); a game that takes vector `$118` outright leaves that path unreachable.[141][175]
`documented` The mouse reports relative motion in three-byte records `$F8 | buttons`, Δx, Δy (two's complement), and TOS has its own mouse modes driven by XBIOS commands; GEM applications take mouse state from the AES event loop instead of reading the ACIA.[63][67]
`documented` Four-player adapters on the parallel port read joystick lines through the PSG's port B and the MFP's GPIP line, with the PSG's port-direction bit and active-low lines that matter on a real machine.[141]

### 7.3 Static detectors

`derived` A static scan can name the input path from a small set of unambiguous sites: absolute references to `$FFFFFC00`/`$FFFFFC02` (the ACIA), `$FFFF8800`/`$FFFF8802` with the PSG port A/B direction bits, writes to the vector table at `$118` (IKBD), `$70` (VBL) and the VBL queue at `$454`/`$456`, `Kbdvbase` (`XBIOS 34`) and the `keytbl` call, the GEMDOS console selectors and the AES `evnt_multi` block.[175][149][63]
`derived` A scancode table in the binary — a 128-byte run compared against a read byte — is the other tell of a game's own input layer, and the tree already holds the ST layouts as data (`research/keyboard-layouts.json`).[116]

### 7.4 Dynamic detectors and the input map

`derived` The machine-instrumented version of the same question is stronger than any scan: record every read of `$FFFC02` with its PC and instant, record every vector install, and inject scancodes deterministically through the host's own input path to see which branch consumes them.[63][175]
`derived` A per-screen **input map** is then mechanical: reach a screen, inject one scancode at a time, and record the state or frame change each one causes; the result is the screen's expected keys with the address of the handler that read them.[141]
`documented` Injection through the IKBD path must respect the packet stream: a key is a make scancode followed by its break, the IKBD replies to commands by parameter count and not by terminator, and the ACIA's one-byte buffer overruns if the guest is slow.[63][66]
`derived` For mouse and GEM applications the same injection is the host pointer path: a relative mouse record or a GEM event posted through the AES queue, which the emulator's input model already posts to the machine.[67][141]

---

## 8. What our machine gives us, and what the toolkit owes

### 8.1 What exists

`derived` The 68000 core's decoder is graded over every first word of the instruction space against `tests/680x0/decode-golden.txt` and exercised by the 317 500-record corpus (`cpu-tests`), and its decoded result carries the family, size and operand modes a text disassembler needs; what does not exist is the text formatter with literal operands and extension words (the trace formatter `M68000.Emulator.Format` prints placeholders such as `<label>`).
`derived` `TheST.Emulator.Media.DiskImageLoader` already identifies the five containers by structure, decodes the BPB, reads the root directory into `ImageInfo`/`DirectoryEntry` without a FAT walk, proves `TryReadLba` on a single logical sector, and records the provenance flags.[156][143]
`derived` The machine already models what a loading-phase trace needs: the WD1772 and the drive/media with the STX fuzzy mask and status flags, the DMA burst, the ACIA and the IKBD, the MFP timers, and the video shifter's screen latch.[44][175]
`derived` The headless harness (`tools/validation-harness`) already boots an image to the desktop (`boot`), takes `--floppy`, injects typed characters (`--type`), reads guest memory at the end (`--peek`), watches named symbols (`--watch`) and writes a frame (`--frame-out`), with a deterministic digest for G1/G2.
`derived` The engine's record stream already carries internal register anchors on named channels (the general register log, the FDC command, the two ACIA receives, the IKBD command, the blitter control) and a `ValueAt(channel, instant)` is internal to the machine today.

### 8.2 What the record stream is (and is not) for

`documented` ADR 0004 (`docs/adr/0004-wires-are-append-only-value-logs.md`) makes a wire an ordered append-only log of `(instant, driver, lane mask, value)` records that "doubles as the history the user interface draws", and calls the observability requirement the owner's explicit one: the log is a deliverable, not a debug facility.
`derived` The engine's digest and assertions are the other half: they are compiled out of a Release build (ADR 0008 §6), so the **product** observation surface and the **gate**'s digest apparatus must stay two things — the former in Release, the latter Debug-only.

### 8.3 What is missing

`derived` The toolkit's missing pieces are concrete: FAT12 chain walk and file extraction (root directory exists, chain walk and subdirectories do not), a PRG parser with relocation application, a text disassembler, a recursive traversal with jump tables and a CFG, the decompiler, asset renderers, a PSG-write capture, the input-path mapper, and the two API layers themselves; nothing in `src/` today is named debugger or disassembler.

| layer of the job | exists in the tree | missing |
|---|---|---|
| volume | five container readers, BPB, root directory, `TryReadLba`, provenance[156] | FAT12 walk, subdirectories, file extraction, `$601A` parse, relocation |
| code | graded decoder (65 536 words), trap and register vocabulary in docs[149] | text disassembler, recursive traversal, CFG, annotation model, decompiler |
| machine-in-the-loop | FDC/STX, IKBD, MFP, video latch, deterministic record stream, `boot` harness[44][175] | public observation API, chip snapshots, control, breakpoints |
| assets | planar model in the study corpus (`research/`), frame snapshot | renderers, round-trip checks, PSG capture, RSC reader |
| inputs | IKBD model, host input path, keyboard layouts data | ACIA-read instrumentation, input map, vector watch |

---

## 9. The two-layer API

### 9.1 The rule

`derived` The owner fixed the shape (2026-12-18): **Layer 1 is the machine API**, faithful to the silicon implementation — observe signal values and history, internal chip state, start/stop/step the machine, insert breakpoints on the chips; **Layer 2 is the emulator debugger API** — the tools in the emulator that interpret the raw hardware state and implement the reverse-engineering process.
`documented` That split follows the project's layer rule already in force (`docs/adr/0016-three-projects-three-namespaces.md`): `TheST.Machine` has no project reference and is the hardware simulation; `TheST.Emulator` is the only product project that references it and owns "the debugger, the disassembler, the memory explorer, the capture, the snapshot/view model".
`derived` So Layer 1 lives in `TheST.Machine` and Layer 2 in `TheST.Emulator`; Layer 2 may read Layer 1 and the Machine's own injectable inputs, and Layer 1 may not know that Layer 2 exists — no TOS, no file format, no disassembly text, no screen geometry, no notion of "a game".
`derived` The two layers answer different questions about the same instant: Layer 1 says "the FDC's command register channel changed to `$88` at tick T and `FDINT` rose at T+…"; Layer 2 says "track 7, side 0, sector 3 was read into `$24000` by the loader at PC `$1A2C0`, which is the second read of phase 2".

### 9.2 Layer 1 — the machine API (`TheST.Machine`)

`derived` **Values and history.** A public read surface over what the engine already records: the value of a named channel at an instant (`ValueAt` made public for observation, with the instant interpreted as "the last record at or before"), a range or ring of the record stream filtered by channel, and a sample of the current value. A `Record` is already `(Instant, Seq, Channel, Driver, Mask, Value)` and a channel's log is the history ADR 0004 asks the UI to draw.
`derived` **Chip state.** One typed, immutable snapshot per virtual chip — the CPU's registers, prefetch and bus state; the MFP's registers, counters and in-service mask; the FDC's command/status/track/sector/data/side/drive/motor; the shifter's latches; the IKBD's mode and buffers — with members named after the chip's own register names, taken without stopping the machine's semantics and without entering the record stream. A chip's state is private to it, so the contract is the chip's own `Snapshot()` returning its state type.
`derived` **Control.** Start, suspend, resume, run to an instant or a predicate, step one instant, step one CPU instruction. Control is a host-side suspension of the scheduler between instants: the machine's time does not move, no record is appended, and a resumed run appends the same records in the same order — so a run with a suspend has the same digest as one without.
`derived` **Breakpoints on the chips.** A condition is a predicate over machine events, set against Layer 1's own names: a channel's record matching a mask, a memory address range read or written, the CPU's fetch address equal to PC, a chip-internal channel write (FDC command, ACIA receive, IKBD command, blitter control). A breakpoint is **passive**: it is evaluated after the instant's batch is appended, stops before the next instant, and never changes what the machine does or records.
`derived` **What Layer 1 may not do.** It may not know the trap tables, the FAT, the disassembler, the keyboard layout JSON or the word "sprite"; it exposes the machine's own names (`Wires.*`, `Channels.*`, chip register names) and raw numbers, and every interpretation belongs to Layer 2. The digest and assertions stay Debug-only (ADR 0008 §6); this surface is compiled in because the debugger is a product feature, and off by default so a plain run pays no observation cost.

### 9.3 Layer 2 — the emulator debugger API (`TheST.Emulator`)

`derived` **CPU view** — registers and the next instruction decoded to text (opcode plus extension words, from the core's decode table), a stack walk from A7, step-instruction, break-at-PC and watch-address, all built on Layer 1's control and memory reads.
`derived` **Memory view** — dumps, word/long/ASCII views, string and pattern search, and structured views keyed on the machine's own facts: the program's base page and TPA, the stack, the screen at the video base with the palette at the palette register, and the regions the machine's own memory map knows.[149]
`derived` **Disk view** — the FDC and drive state in the drive's terms, the sector-read ledger (track, side, sector, DMA address, PC) that becomes the loading-phase map, and the STX protection facts beside the bytes.
`derived` **Input view** — the bytes the ACIA received and the PC that read them, the vectors installed and when, the scancode-to-character tables and the per-screen input map from deterministic injection through the host's existing input path.[63][141]
`derived` **Video and assets view** — the committed frame and snapshot, the palette latches, the planar decode, masked-sprite and tile decoders, a PSG-write capture per frame and the RSC reader; every decoder paired with its round-trip check.[147][139]
`derived` **The analysis pipeline** — volume (FAT12 walk, PRG parse, relocation, boot-sector analysis), disassembler (linear and recursive), the annotation model (trap tables, hardware registers, low memory), CFG and function recovery, the decompiler (IR, structuring, pseudo-C), and the rename file applied to every listing.[149][143]
`derived` **The LLM naming loop** — a proposal type `(address, kind, name, comment, evidence)`; the engine reads one function's annotated listing, CFG and call-graph neighbours and its strings and traps, and the LLM returns proposals only; a proposal is accepted into the rename file when its evidence names a body fact, and the file is applied by script so the listing is always regenerated from the binary.[150][169]
`derived` **The session store** — names, comments, labels, phase maps and findings for one image, keyed by the image's hash, so a later run reopens an analysis rather than starting over; the store is host-side data, serialisable, and never a ROM or a disk copy.

### 9.4 Names, and what each layer owns

| concern | Layer 1 (`TheST.Machine`) | Layer 2 (`TheST.Emulator`) |
|---|---|---|
| signals and history | `Observe.Value(channel, instant?)`, `Observe.History(channel, from, to)`, `Observe.Records(filter)` | reads them through Layer 1 only |
| chip state | `IObservable.Snapshot()` per chip → typed state record | `Debugger.Disk`, `Debugger.Cpu`, `Debugger.Input`, `Debugger.Video` interpret it |
| control | `Control.Suspend()`, `Resume()`, `RunTo(instant)`, `StepInstant()`, `StepInstruction()`, `Breakpoints.Add(condition, action)` | wraps control in workflow verbs (step over, run to next sector, reach frame N) |
| memory | store reads/writes, address space legality | dump, search, structured views, base page, screen buffer |
| interpretation | none | traps, hardware, disassembly, CFG, decompiler, assets, rename file, session |

`inferred` The names above are the proposal this study hands to the design document; the API's invariant list is the part to carry unchanged: (1) observation appends nothing to the record stream; (2) a breakpoint never changes a record or an instant; (3) a suspended run resumes to a byte-identical digest stream; (4) Layer 1 never references Layer 2 and knows no TOS or file format; (5) Layer 2 reaches the chips only through Layer 1's surface; (6) observation is available in Release and off by default; (7) the digest and assertions remain Debug-only.

---

## 10. The slices, and the witnesses that can fail

`derived` The build order is vertical — each slice ends in something that runs and can be looked at; the witnesses use a disk from the owner's collection and a PRG it contains, never committed, and each witness must be able to report a failure before it is trusted.[139]

| # | slice | delivers | witness that can fail |
|---|---|---|---|
| 1 | volume | FAT12 walk, subdirectories, file extraction, boot-sector and BPB report | extract every file of a known `.st` and re-hash the extracted bytes against a second reader's; a deliberate one-byte break in a FAT chain must be reported |
| 2 | program | PRG parse, relocation applied, DRI symbols, annotated linear listing | the fixup count of a real PRG matches an independent count, and no fixup sits exactly 254 bytes after the previous one (the `1`-byte bug); a relocated `cmpi.l` immediate reads as the true address[143] |
| 3 | disassembly | recursive traversal, jump tables, CFG, trap and hardware annotation | an impossible instruction count of zero on the sample's text; coverage measured as bytes classified; a known function's entry (from a string or a trap site) is found from the entry point alone[144] |
| 4 | machine trace | the loading-phase map from Layer 1's FDC and GEMDOS records | the sectors read during boot of a real `.stx` match the sectors the boot sector's code names, and the DMA addresses match the destination the loader writes[139] |
| 5 | assets | planar screen, masked sprite, palette, PSG capture renderers | binary → PNG → binary identical for a picture; the decoded palette at the frame matches the machine's committed frame; the PSG writes of the first N frames match a known-good player[139][148] |
| 6 | inputs | ACIA-read ledger, vector watch, per-screen input map | the keys the game's manual names all appear in the map; one injected scancode changes the state and is attributed to its reading PC; an uninjected run's frame matches the injected run's until the key[141] |
| 7 | naming | rename file, evidence record, LLM proposal pass over one function | every accepted name carries an evidence fact from the body; re-rendering the listing changes nothing but names; an audit of ten accepted names finds no name contradicted by its body[150] |
| 8 | API proof | breakpoint and suspend on the machine API | the same scenario run with and without a suspend/breakpoint yields the same digest stream (G1/G2), and a breakpoint fires at the expected instant |

---

## 11. What is still unknown, and the experiments that would settle it

`unknown` How much of a hand-written game can a recursive traversal plus relocations recover without running it: the public figure on one 70 KB compiled-like program was 14 % of bytes by flow alone and 34 % with the pointer scan, which is a compiled program's number and not a game's — our first witness measures it on a real disk.[139]
`unknown` What a structurer can honestly emit for hand-written assembly: the literature's structuring results are measured on compiled code, and the ST corpus is assembly with computed jumps — the decompiler's first pass should be judged on how many functions render without a goto, not on how C-like they look.[171]
`unknown` How far an LLM naming pass goes when the evidence is anchored: the benchmarks are compiler-generated; a pilot over one game's first 20 functions, scored by an independent read of the body, is the measurement.[170][150]
`unknown` Whether a single memory dump per phase is enough for every loader: Time Bandit's code decrypts itself a second time, so the dump taken at the title screen shows a different body than the one at the first jump — the phase map needs a dump per phase, not one at the end.[152]
`unknown` What the machine API's observation costs in a running machine: a history read is cheap, a breakpoint condition evaluated per record is not, so the prefilter by channel and the "off by default" rule need a measured budget before the design fixes them.
`unknown` Whether the TOS 1.62 boot sector is always executed from `_dskbuf`: the 1.x source and EmuTOS agree on the buffer, and another TOS version could differ — the machine's own trace settles it on each TOS image in the accept-list.[159][161]

---

## 12. Licence and toleration position

`derived` The disks analysed are more than thirty years old and the owner's own; reverse-engineering them for understanding is tolerated (the owner's ruling, 2026-12-18), and no image, extracted asset or decoded listing from a commercial disk is committed to this repository.[152]
`documented` The public projects this study cites take the same position: the playbook's repository holds no disassembly of commercial programs and the method is documented so a reader can replay it on their own files, and atari_reverse publishes the method and the reconstructed C, not the original binaries.[139][143]
`derived` The tool is a reader: it opens a file the user supplies, keeps its session store keyed by that image's hash on the user's machine, and the witnesses run against the owner's disks outside the tree; the only artefacts committed are the code, the study and synthetic fixtures built in tests from the formats' field tables.[150]

---

## Sources

[39] https://www.bitsavers.org/components/yamaha/YM2149_199209.pdf — Yamaha — YM2149 Software-Controlled Sound Generator (SSG), catalogue LSI-2121492, September 1992
[44] https://hxc2001.com/download/datasheet/floppy/thirdparty/FDC/WesternDigital/WD1772-JLG-V11.pdf — Western Digital — WD1772 Floppy Disk Controller Specification V1.1, J.-L. Guérin edition, November 2008
[46] http://info-coach.fr/atari/documents/_mydoc/Pasti-documentation.pdf
[47] http://info-coach.fr/atari/documents/_mydoc/FD_Image_File_Format.pdf
[52] http://dmweb.free.fr/community/documentation/copy-protection/copy-protection-atari-st
[62] https://info-coach.fr/atari/documents/_mydoc/Atari-Copy-Protection-v12.pdf
[63] https://docs.kernel.org/input/devices/atarikbd.html — Atari Corp — Intelligent Keyboard (IKBD) Protocol (text reproduced in the Linux kernel docs; tree copy: steemsse-V4.2.0_R10/3rdparty/doc/IKBD Atari Corp.txt)
[65] https://github.com/emutos/emutos/blob/master/bios/ikbd.c — EmuTOS — bios/ikbd.c (ACIA set-up, reset ACK, key repeat, mouse set-up)
[66] https://github.com/emutos/emutos/blob/master/bios/aciavecs.S — EmuTOS — bios/aciavecs.S (the ST's IKBD packet parser: the 0xF6 threshold and the ten packet lengths)
[67] https://github.com/emutos/emutos/blob/master/bios/mouse.c — EmuTOS — bios/mouse.c (the mouse-mode commands TOS sends)
[116] https://github.com/th-otto/tos1x/blob/master/bios/keytbl.c
[121] https://github.com/th-otto/tos1x/blob/master/bios/chardev.S
[139] https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/03-reverse-engineering.md — Stephane Perez — atari-st-claude-playbook, 03: Reverse engineering an Atari binary (the method)
[140] https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/04-testing-hatari.md — Stephane Perez — atari-st-claude-playbook, 04: Testing — headless Hatari, measurements, debugger recipes
[141] https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/05-hardware-and-tos.md — Stephane Perez — atari-st-claude-playbook, 05: Hardware and TOS versions (IKBD, joysticks, memory)
[142] https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/15-disk-structures.md — Stephane Perez — atari-st-claude-playbook, 15: Atari disk structures (boot sector, FAT, directories)
[143] https://github.com/geogeo28/atari_reverse/blob/main/docs/binary-formats.md — geogeo28/atari_reverse — Binary formats (GEMDOS .PRG header, relocations, .ST/.STX containers)
[144] https://github.com/geogeo28/atari_reverse/blob/main/docs/m68k-disassembly.md — geogeo28/atari_reverse — 68000 disassembly (linear sweep traps, relocation, jump tables, idioms)
[145] https://github.com/geogeo28/atari_reverse/blob/main/docs/ghidra-pipeline.md — geogeo28/atari_reverse — Ghidra pipeline (PrgLoader, trap annotation, decompile export, small-model C)
[146] https://github.com/geogeo28/atari_reverse/blob/main/docs/packed-executables.md — geogeo28/atari_reverse — Packed / crunched executables (detect, dynamic dump, static depack)
[147] https://github.com/geogeo28/atari_reverse/blob/main/docs/graphics.md — geogeo28/atari_reverse — Graphics (planar format, palettes, masked sprites, compression)
[148] https://github.com/geogeo28/atari_reverse/blob/main/docs/sound.md — geogeo28/atari_reverse — Sound (YM2149 access, drivers, SNDH, STE mixer)
[149] https://github.com/geogeo28/atari_reverse/blob/main/docs/tos-os-calls.md — geogeo28/atari_reverse — TOS / OS calls (traps, Line-A, startup patterns, cookie jar)
[150] https://github.com/geogeo28/atari_reverse/blob/main/docs/methodology.md — geogeo28/atari_reverse — Methodology: naming functions and variables
[151] https://www.synacktiv.com/publications/2018-summer-challenge-writeup — Synacktiv — 2018 Summer Challenge Writeup (Atari ST ROM: Steem debugger, memory dump, IDA, IKBD hook)
[152] https://marincomics.com/time-bandit-ste.html — Marin Comics — Making Time Bandit Smooth on the Atari STE (disk image, decryption, disassembly, test bench)
[153] https://rg.atari.org/tools/rg-dis/readme.html — Reservoir Gods — rg-dis documentation (680x0 disassembler, containers, disk images, unpack, annotations)
[154] https://www.atari-forum.com/viewtopic.php?t=43516 — Atari-Forum — Ghidra or IDA? (68k game reversing, decompiler quality, czietz's scripts)
[155] https://www.hatari-emu.org/doc/debugger.html — Hatari — Debugger User's Manual (breakpoints, tracing, profiling, symbols, dumps)
[156] https://info-coach.fr/atari/software/FD-Soft.php — Info-Coach (J.-L. Guérin) — Atari ST FD Software: low- and high-level formatting, boot sector, directory, FAT
[157] https://info-coach.fr/atari/software/Images-formats.php — Info-Coach (J.-L. Guérin) — Atari ST protection mechanisms and image formats (ST/MSA/DIM/STT/STX/IPF)
[158] https://info-coach.fr/atari/software/GameAnalysis.php — Info-Coach (J.-L. Guérin) — Atari FD protection analysis (per-title)
[159] https://github.com/th-otto/tos1x/blob/master/bios/startup.S — th-otto/tos1x — bios/startup.S (diskboot: lea _dskbuf,a0; jsr (a0))
[160] https://github.com/th-otto/tos1x/blob/master/bios/blkdev.c — th-otto/tos1x — bios/blkdev.c (bhdv_boot checksum, protobt)
[161] https://github.com/emutos/emutos/blob/master/bios/blkdev.c — EmuTOS — bios/blkdev.c (boot sector checksum and regsafe_call(dskbufp))
[164] https://rg.atari.org/tools/rg-dis/stos-disassembly.html — Reservoir Gods — rg-dis: STOS BASIC disassembly and decompilation
[165] https://sndh.atari.org/fileformat.php — SNDH — SNDH file format specification v2.2
[166] https://www.fileformat.info/format/atari/egff.htm — fileformat.info — Atari ST graphics formats (Encyclopedia of Graphics File Formats)
[167] https://old-file-viewer.bobpritchett.com/docs/atari-st-picture-file-formats — Bob Pritchett — Atari ST picture file formats (DEGAS, NEOchrome, Tiny Stuff, Doodle)
[168] https://github.com/czietz/ghidraScripts_for_Atari — czietz — ghidraScripts_for_Atari
[169] https://arxiv.org/abs/2403.05286 — LLM4Decompile: Decompiling Binary Code with Large Language Models (arXiv 2403.05286)
[170] https://arxiv.org/html/2604.27319 — REBench: A Procedural, Fair-by-Construction Benchmark for LLMs on Stripped-Binary Types and Names (arXiv 2604.27319)
[171] https://www.usenix.org/system/files/sec23winter-prepub-301-basque.pdf — Ahoy SAILR! There is No Need to DREAM of C — compiler-aware structuring for binary decompilation (USENIX Security 2023)
[172] https://www.ndss-symposium.org/wp-content/uploads/2017/09/11_4_2.pdf — No More Gotos: Decompilation Using Pattern-Independent Control-Flow Structuring (NDSS 2017)
[173] https://arxiv.org/html/2611.21612 — A Systematic Survey of Decompilation: Mapping Classical and Machine-Learning Approaches
[174] https://fileformats.org/system/floppy/st/boot-sector — fileformats.org — .ST File Format: Boot sector
[175] https://github.com/geogeo28/atari_reverse/blob/main/docs/hardware-map.md — geogeo28/atari_reverse — Hardware map (I/O registers, screen, interrupts, low memory)
[176] https://www.atarimagazines.com/startv3n1/resourcefulgfabasicpartone.php — START Magazine — Resourceful GFA Basic part one (GEM .RSC resource files)
[177] https://www.haiku-os.org/docs/develop/kernel/arch/m68k/atari.html — Haiku — The Atari ST port: Atari ST executables (PRG header, FIXUP table, ABSFLAG)
