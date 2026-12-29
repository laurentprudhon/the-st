---
name: the-st-analysis-toolchain
description: Use when building the-st volume/PRG analysis code.
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, analysis, fat12, prg, disassembly, cfg, reverse-c]
    related_skills: [the-st-handoffs, the-st-68000-core]
---

# the-st analysis toolchain

`src/TheST.Emulator/Analysis/` — the FAT12 volume reader (`Volume`), the big-endian PRG reader
(`PrgFile`), the annotated disassembler with its data-driven encoder (`Disassembly/`), the
annotation tables (`Annotations/`), the recursive CFG (`ControlFlow`), the `tools/analysis-cli`
verbs (survey/files/extract/prg/disasm/cfg/decompile/compile/assets/keys/run/session/init/rename/retype/excerpt/check-citations), and the
reversible-C layer that builds on them. This work is analysis-only:
`TheST.Machine` does not move (no host facts, no widened public surface), no new packages, net11.0,
and the CLI project references the Emulator only.

Read the handoff brief and `design/analysis-toolchain.md` first; load `the-st-handoffs` before a
gate, merge or record. Depth tables (PRG, DRI, FAT12, annotation shapes) are in
`references/format-facts.md`; the S5 asset and input formats (palette, planar screen, sprites, PNG,
PSG capture, SNDH, RSC, input ledger) are in `references/assets-and-inputs.md`; the naming passes
(rename/retype at scale on a v2 project: order of work, CLI facts, v2 spelling limits, store
hygiene) are in `references/naming-passes.md` (its step-4 probe loop is `scripts/apply-v2-edits.py`: a
function-scoped edit spec over `src/statements.c`, `compile --verify`, revert on anything but EQUAL); the guide's SVG schemas (facts to draw, helper, embedding, citation traps, preview loop) are in `references/guide-schemas.md`; the generated EmuTOS source-name table and its matcher (signature parsing, width-conflict slots, static-function matching, regeneration pins) are in `references/emutos-source-names.md`; the ROM's data pieces — the `EmutosRomData` source-named objects, the piece census and its predicates, how each name is re-verified from the source tree, and the residue classes — are in `references/emutos-data-pieces.md`.

## When to Use

- Extending or fixing `TheST.Emulator.Analysis`: the FAT12 volume, the PRG parser/relocations, the
  annotated disassembler and encoder, the annotation tables, the recursive CFG, or the
  `analysis-cli` verbs.
- Adding or changing `check-volume`, `check-disasm`, `check-reversec` or their `validate.sh` rows.
- Adding or fixing the S5 layer: `Analysis/Assets` (palette, planar screen, masked sprites, tiles,
  PNG, PSG capture, SNDH, RSC), `Analysis/Inputs` (the input map, key injection), the `assets` and
  `keys` CLI verbs, and the `check-assets` / `check-input-map` witnesses.
- Adding the reversible-C layer (lowering table, decompiler, compiler, round-trip gate).
- Reading an ST disk image, PRG or symbol table for a the-st study when the CLI already exists —
  use the CLI first, then extend it rather than writing a second reader.

## Rules

### Boundaries and CLI

- Name an artefact for the system it models, not for the slice's metaphor: identifiers, seam
  projections, harness checks, doc titles and issue titles use the modelled system's own name (e.g.
  EmuTOS), never a codename from the ticket slug; the historical ticket filename and branch name may
  stay. When the owner corrects a name mid-session, sweep code, projections, checks, design rows, docs
  and the tracker title in one pass.
- `Analysis` lives in `TheST.Emulator`; the CLI is a thin Exe calling `Cli.Run(args, Console.Out)`.
  Keep `Cli.Run` callable in-process (the harness uses it), one JSON object per call on stdout,
  stable key order, no timestamps or absolute host paths, exit 0/1, and errors as
  `{"ok":false,"error":"...","where":"..."}`.
- `--out` is the payload file for each verb, except the verbs that own it in their arguments:
  `extract` (the destination directory), `depack` (the decoded PRG) and `guide build` (the page it
  writes). `Cli.Run` strips `--out <file>` from every other verb's arguments before the verb sees
  them, so a new verb that owns `--out` and is not exempted in that `if` writes its JSON payload to
  the named file and its real output to the default place — exit 0, no complaint; run it once with
  `--out` and look at both files.
- Add the CLI project with `dotnet sln add tools/analysis-cli/analysis-cli.csproj --solution-folder tools`;
  never hand-edit the `.sln`.
- CLI and library paths are relative and deterministic: extraction writes `File.Name` under its
  current directory and records the normalised relative path; never build nested paths twice.
- A failing verb answers an envelope with `"ok":false` (and for `compile` no `equal` field), so the
  exit code must be gated on both `"equal":false` and `"ok":false` — grepping only for the diff
  silently exits 0 on a compile refusal. A project's `verify` script `exec`s the CLI and reads that
  exit; `session --lint` exits 1 while anything is flagged, same contract.
- **A refusal message a check row asserts is a contract:** extending a verb dispatch (the `assets`
  kinds list, an option's allowed names) changes the `unknown asset kind …` / `unknown asset
  option` text an existing `check-assets` row does `Contains` on — grep `tools/validation-harness`
  for the old message and update the row in the same pass.
- A brief's literal JSON blocks, option names and failure signals are the contract: implement them
  as written — no added fields (`expects`, `expectReached`), no renamed keys; when the tree already
  carries a name the brief's object wants (`reached` = the instant in `keys`), the brief's object
  lands beside it under the name it fixes (`stop`), and the failure signal is the one it names
  (`ok:false`, exit 1).
- When a ticket's clauses extend an earlier ticket's instrument, the brief names which check carries
  the witness: extend that check (its own sections, its count) rather than adding a sibling check
  file the brief did not ask for.
- A landing that edits the repo's skill copies (`.hermes/skills/the-st-*/…`) leaves the agent's loaded
  copy at `/opt/data/skills/the-st-*/…` stale, but **diff the two before copying**: a sibling session
  working in parallel patches the profile copy in place for its own ticket, so the profile copy can be
  *ahead* of the repo file. Copy across only when the repo file is the complete one; when the profile
  copy carries text the repo does not, patch the profile copy with your hunk in place — never clobber a
  sibling's unlanded paragraph, and never commit profile-only text you did not author.
- The kit verbs live in `Analysis/Kit.cs` (`run`, `session`, `init`) and `Analysis/Session/SessionStore.cs`:
  `run <image>` boots the image under `MachineDebugger.RunTo` and answers the phase map from
  `Debugger.DiskView.Phases` (one row per issuing PC and contiguous DMA range), the stop's
  `--dump <addr>:<len>` bytes, the video base/mode/palette and `sectorReads`; its `--break` reuses
  the seam's `CommandSet.TryParseBreakDescriptor` so CLI and seam refuse the same strings. `session`
  reads/writes `<store>/analyses/<id>.json` (schema `the-st/analysis/1`, `id` = sha256[0..16] of the
  image file's bytes — the spool's handle; `format` comes from `Volume.Open`, so the subject must be
  a loadable image, not a PRG). `session --store <dir> --lint` without an image lints the whole store
  (exit 1 while flagged); it reads every file under `<dir>/analyses/` and refuses the directory on the
  first whose schema is not `the-st/analysis/1` (a `session show` payload saved there beside the
  analysis document is the tell), so lint a scratch copy holding only the analysis documents. The v2 name-row fields `location`/`scope`/`offset` and kinds `parameter`,
  `field`, `array`, `table`, `enum` are additive: the place key is `(address, location, scope)`; old
  documents parse and lint clean; `rename`/`retype` record their row with `--store --evidence`.
  **A label row's address is the label's own address** — a global label at its declared address with
  no scope, a local label at the address the compiler's layout binds it to (the next statement that
  emits bytes) with its function as scope — so one function's two labels are two places and the
  place key and lint stay unchanged. A label emits no bytes, so `CompileResult.Statements` cannot
  place it: layout pass 1 records the bindings and the compiler exposes them as
  `CompileResult.LocalLabels` (`LabelBinding` rows). `rename`/`retype --store` record the row
  **before** writing the project C — a refused store or a missing `--evidence` leaves the C
  byte-identical.
  **A document lists the images derived from its image** (`derived` rows `{id, sha256, bytes}`,
  written by `session <image> --store <dir> --derive <file>...`), and `rename`/`retype --store`
  resolve the home document by content — the image's own document or the one whose derived row
  carries the project's bytes; one claim required, two refused by name, none falling back to a
  document keyed by the project's bytes (#606). A revival project (manifest = unpacked body or
  program) therefore lands its rows in the disk image's document — check the derive rows are there
  rather than expecting a `<projectId>.json`.
  `init <dir> --prg <file> --base <addr>` writes the decompiled
  project shape (`disks/ decl/ src/ assets/ analysis/ skills/ project.json verify`) and refuses a
  directory that already holds a `project.json`; `ProjectDocument.Open(dir)` reads the init shape
  (`decl/declarations.c` + `src/statements.c` under `project.json`). **Writers:** `MsaWriter.Encode`
  and `StxWriter.Encode` exist (`StReader` has none); `Volume` is read-only (`Open`/`Report`/`Files`
  + extraction), and `decompile`/`init` accept `prg|rom` only — a rebuilt file cannot yet be written
  back into a volume or a `.st` image, and an unpacked RAM image has no project kind.

### Endianness and the two readers

- `DiskImageLoader.DecodeBpb` is the single little-endian BPB reader; use its fields, never re-read
  the BPB. FAT12 entries, directory entries, sizes and cluster numbers are DOS little-endian.
- `PrgFile` is a separate big-endian reader: header fields, instruction words, DRI symbol values and
  relocation offsets. Never reuse the little-endian `WriteU16`/`WriteU32` fixture helpers to build a
  PRG header or symbol table — write big-endian helpers; a swapped header fails as `wrong magic`.

### Geometry and corruption

- FAT12: EOC is `$FF8..$FFF` (not only `$FFF`), `$FF7` is `BadCluster`, `$000`/`$001` and links
  above the computed maximum cluster are broken. Compute `maxCluster` from the data-sector count and
  sectors-per-cluster and clamp it to the FAT's capacity.
- Walk the first FAT copy for chains and report whether the second copy matches (`FatCopiesAgree`,
  `FatCopyMismatchOffset`) instead of following it. Track visited clusters and depth so a cycle or a
  truncated chain becomes a typed `VolumeDiagnostic`, never an exception.
- Root directory is the BPB's fixed table; subdirectories are chain clusters, including the last
  partial cluster. Skip `.`/`..`; stop on a `$00` first byte; skip `$E5` deleted slots, honour `$08`
  volume label, `$0F` VFAT and `$10` directory attributes; record start cluster, size, first cluster
  and attributes per file.
- Extraction stops at the directory size, reports a truncated file and raises a typed diagnostic on
  a broken chain. Boot checksum is the low 16 bits of the sum of the 256 big-endian boot-sector
  words equal to `$1234`.

### Program image and relocations

- GEMDOS PRG header is 28 bytes: `$601A` at 0, longs `tlen/dlen/blen/slen` at 2/6/10/14, reserved
  long at 18, unsigned long `flags` at 22, word `absflag` at 26; entry is `base + 28`. The absolute
  flag is at 26 — reading 24 reads the high half of `flags` and makes a flags value of 1 look
  absolute.
- Symbol table follows text+data; each DRI entry is 14 bytes (8-byte NUL-padded name, 2-byte
  big-endian type bits, 4-byte value). Relocation stream follows the symbol table; the first 4-byte
  value is the first relocation offset, then the byte stream: `0` ends, `1` advances 254 bytes and
  fixes nothing, other even bytes add that delta and fix the next longword, odd bytes above 1 are
  malformed. `absflag != 0` means no relocation stream. A `1` is never a 254-byte offset fixup —
  assert both the fixup count and the absence of invented offsets.
- A relocation offset is **relative to the start of TEXT** (GEMDOS's rule), not to the file or the
  header: TEXT starts at `base + 28` (`HeaderLength`), so a longword at offset `X` sits at file
  offset `28 + X`, the range check is `X + 4 <= tlen + dlen`, and the relocated address is
  `(base + 28) + stored`. Keep the original slice immutable and `EntryAddress(base) = base + 28`.
- A fixture and a parser written in one sitting agree on a wrong base and stay green over it: assert
  the fixup list, the relocated longword's value and the operand's file offset separately, so one
  wrong offset rule cannot pass on both sides.

### Annotations

- The Atari ST standard library catalogue (S7) lives in the same `Annotations` tables and nowhere else: `TrapRow` carries `Signature/Arguments/Result/Clobbers/Provenance` plus `TrapConvention` rows per trap family; `HardwareRegisterRow` carries `Family/Direction/Fields/Source/Reset/Provenance`, with `PsgRegisters` (16), `MfpSources` (16) and `MfpRegisters` (24) beside it; `LowMemoryRow` carries `Family/Source/Enable/Ack/Handler/Provenance` plus `HandlerConvention`. `HardwareRegisters.Find` returns the narrowest matching row; `DecodeValue(address, value)` decodes a constant write; `MfpSourcesEnabled`/`MfpSourcesCleared` map IER/IMR and IPR/ISR writes to sources. The annotator appends these to an annotation's `detail` (names stay stable so `check-disasm`'s strings do not move) and the `library calls|registers|vectors [--family <F>]` CLI verb prints them; `check-st-calls` is the witness. Sources for a row: EmuTOS 1.4 (`roms/emutos-1.4/emutos-src-1.4.tar.gz`) for TOS contracts, `src/TheST.Machine/Chips` + `design/` for registers — the chip implementation outranks any older table row (`$FF8205` is the STE video counter high, `$FF8260–$FF827F` is mode/scroll/void-zero, the MFP source vectors at the default VR base `$40` sit at `$100+4n`).
- Tables in `Analysis/Annotations/` are pure data (`TrapTable`, `HardwareRegisters`,
  `LowMemoryMap`, `SymbolTable`). Normalise every address with `address & 0xFFFFFF` so `$FF8800`,
  `$FFFF8800` and `$00FF8800` all match; priority is symbol > trap > hardware > vector/sysvar.
- Store XBIOS selectors decimal and GEMDOS ones hex as the tables' documentation does; format hex
  only at output. No `<label>` placeholders: print the concrete address plus the anchor.
- Selector shapes: GEMDOS/BIOS/XBIOS push a word before the trap (EmuTOS's inline bindings push arguments right-to-left then the selector, so the selector is at `sp+0` and arguments follow at `sp+2..`). TOS trap #13/#14 selectors are on the stack — **there is no inline selector**: EmuTOS `bios/vectors.S` `biosxbios` pops it with `move.w (sp)+,d0`, `include/{bdos,bios,xbios}bind.h` push it (`move.w %op,-(sp)`). The reader decodes trap #13/#14 as **one word**; the word after the opcode is the next instruction at a block start as anywhere else (`4E4E 4E5E` = `trap #14; unlk a6`). Trap #2 is NOT an opcode-in-`d0.w` call table: the vendored EmuTOS source (`aes/gemdosif.S` `_aestrap`, `aes/gemsuper.c` `super()`/`crysbind()`, `aes/gsx2.c`, `desk/gembind.c` `gem()`) puts the **entry opcode** in `d0.w` (200/201 AES, 115 `$73` VDI) and the function code in `control[0]` of the AESPB / `contrl[0]` of the VDIPB at `d1.l`. `TrapTable.Find(trap, selector)` is ambiguous for trap #2 (AES 17 and VDI 17 collide) — use `Find(trap, family, selector)`, and treat any trap #2 `d0.w` outside {115, 200, 201} as unknown.
- `etos256uk.sym` lines are `0xADDR TYPE NAME`; `.src` adds `file:line` and source text. Never split
  source text on spaces; duplicate addresses/names are real (e.g. `_memvalid`/`memvalid` at `$420`)
  and must be kept.

### Decoder, encoder, listing, CFG

- `M68000.Decode.TryDecode` is the one decoder. Never add a second decoder or widen Machine's public
  surface. `InstructionReader`/`InstructionEncoder` in Analysis own the offline structured
  `Instruction` and its text; the debugger's formatter is one-way and Machine-bound, so do not reuse
  it offline.
- Make the encoder data-driven by family, size and effective address, and return a named refusal for
  unsupported forms — never silently truncate. `Instruction` carries Address, Words, Family, Size,
  Operands, Text, Condition, TrapVector, InlineSelector, BranchWord, Target, RegisterMask,
  MovemToRegs and Annotations; extend the vocabulary, never add an emitter-only switch.
- The reader's and encoder's switches are not exhaustive over `M68000.Family` (no compile-time check).
  Families the decoder produces without a reader case fall through to the `dc.w $XXXX` default, and
  without an encoder case hit the named refusal at the end. Before any "total coverage" claim, run the
  reversec sweep (below); it found `Adda`, `Suba`, `Cmpa`, `Cmpm` unhandled in both (fixed there).
- Encoding facts the sweep pinned (do not "fix" these back): MOVEM's direction bit is bit 10
  (`0x0400`, D=1 is memory -> registers) and the pre-decrement destination stores its register list
  **reversed** (bit 0 is A7); keep the logical mask (bit = register) on `Instruction.RegisterMask`
  and reverse only at the encoder. Addq/Subq to `An` keeps the decoded size (word `01` and long `10`
  are both answered by the decoder — the reader must not force `.l`). The decoder answers the long
  size field for `Addx`/`Subx` (its predicate tests bit 8 and bits 5-4 only) and byte memory-destination
  forms for `Add/Sub/And/Or`; the lowering follows the decoder's family table, not the manual.
- The PC-relative base is the address of the extension word itself (`reader.NextWordAddress`), not
  `instruction.Address + 2`: with an immediate operand ahead of the EA (`CMPI`, `ANDI`, `BTST #n`, `MOVEM`)
  the extension word is further in.
- `InstructionReader.Read` still takes the previous instruction (the annotator and the decompiler's trial decode pass it) but the trap case does not use it: trap #13/#14 is always one word and `Instruction.InlineSelector` no longer exists. The selector the annotator names comes from `InstructionReader.PushesWordSelector`/`PushedSelector` on the previous instruction (Pea, Clr to sp, any move to -(sp); the packed long push's selector is its high word) — never from a word after the trap. Do not re-add a heuristic that consumes a word after trap #13/#14: `trap(vector)` takes one argument.
- CFG building is two-phase: decode reachable instructions and collect every leader first, then cut
  maximal straight-line blocks. A one-pass builder that cuts blocks while decoding loses a block
  when a later branch target splits a block that already absorbed the target's address.
- Calls seed functions and end a block; fallthrough edges follow non-branching instructions; branch
  targets start functions/blocks; jump-table patterns resolve their targets; strings referenced by
  operands become annotations; coverage bytes are code/data/unknown and must sum to the image size.
  Never linear-sweep the whole image and never decode a `$4E4F` string trap as code.
- The code/data boundary is the oracle's, not the walk's: `InstructionReader.EncodesExactly(instruction,
  image, base)` accepts a decoded instruction only when its canonical encode reproduces the file's
  words byte for byte (a byte immediate's ignored high byte cannot be spelled, so such a word is
  data), and the CFG's straight-line walk ends its run there. Over the CFG's decodes the decompiler
  then keeps a **closure** (`Decompiler.Reachable`): from the entry and the *code seeds*, over
  fall-through, branch, call and jump-table edges, never entering a data target, never starting an
  instruction inside a relocation slot (`prg.Fixups`, 4 bytes — the pointer's low word decodes
  canonically), never overlapping an instruction already placed (`Overlaps`). A decode reachable only
  through a rejected seed is data and must not be emitted: cutting runs at the data target is not
  enough (branch targets inside a data decode still become leaders).
- The **code seeds** are gated by `Decompiler.GateSeeds`: a relocated pointer names code only when a
  bounded (≤1024 steps) trial decode of canonical instructions ends at a terminator
  (`rts`/`rte`/`rtr`/`jmp`/`bra`) **and** no other relocated pointer lies strictly inside one of the
  trial's instructions. That misalignment test is what rejects a string whose bytes trial-decode
  into the routine after it (`nop+asr+add\0` → a `bcc.w` swallowing the routine's first word): the
  swallowed pointer is a seed and it is the one that is right. A seed that falls on an instruction
  *boundary* inside the decode is not a misalignment. The gate is `ControlFlow.RelocatedPointerTargets` / `GatePointerSeeds` — the one authority shared by `ControlFlow.Build(PrgFile…)`, the CLI `cfg` and `Decompiler.Decompile` (#456): only the accepted code pointers reach `BuildCore`, so the CFG's function list equals the decompiler's placed functions and a data pointer's bytes stay unknown (listed with their reason) rather than fake functions. The trial decode sees the executable image alone (TEXT + DATA at its loaded address — never the header, symbols or relocation stream).

### Assets and inputs — the decoder layer

- Palette words: the Shifter's latch holds the ST `$0RGB` word (3 bits a channel: R 8-10, G 4-6,
  B 0-2); the word the machine paints is the rotation `Rotate(latch) & $0FFF` (STE 12-bit, a `$0777`
  latch paints `$0EEE`). Expand the painted word with nibble x 17 for comparing against the tube
  face; the ST expansion is each 3-bit field x 255 / 7 — they disagree, so never mix them.
- Screen decode reads the view, never a scan: base from `MemoryView.ScreenBase` (`$44E`), geometry
  from the Shifter's mode, palette from the latches `VideoView.Palette(i)`, layout word-interleaved.
  A low-res pixel `(x, y)` is face column `112 + 2x` and row `FaceRow(63 + y)` (constants
  `Video.LeftBorderColumns`, `SystemControlUnit.FirstActiveLine`); compare index for index with
  `VideoView.DecodePlanar` and pixel for pixel with the committed frame.
- Masked sprites: rows of 16-pixel groups, five big-endian 16-bit fields per group — mask first,
  plane 0 the LSB; a set mask bit is transparent (index 0). Tile sets are consecutive planar images
  of one `PlanarGeometry`.
- PNG: indexed 8-bit over `System.IO.Compression` (no package), IHDR/PLTE/tEXt/IDAT/IEND with CRC-32
  checked on read; the `tEXt` metadata (`the-st`, schema `the-st-asset/1`) carries the first word,
  palette and geometry so `binary -> PNG -> binary` is byte-identical. The CLI writes the PNG with
  `--png <path>` (`--png-roundtrip` asserts it); `--write <path>` is the `sndh` verb's write-out,
  not the screen's. **Asset options are parsed globally and consumed per verb:**
  `ParseAssetOptions` accepts `--png`/`--png-roundtrip` for every asset kind while only `assets
  screen` writes one (`assets tile`/`assets sprite` silently ignore them — no error, no file); wire a
  new option in the verb's own handler and have the check assert the file appeared and round-trips.
- Animated GIF (`Assets/Gif.cs`, `assets gif`): GIF89a with a global colour table from
  `Palette.Colour(i)`, LZW at the 4-bit minimum code size (clear code again at 4096), transparent
  index 0, disposal 2, one NETSCAPE2.0 loop block, no timestamps (two writes byte-identical).
  `assets gif <frames-file> --width W --height H --frames i,j,… [--delay 4] [--loop 0] [--scale 1]
  [--palette …|--palette-file …] [--write out.gif]` over longword-row sprite frames, title-agnostic
  (no game address, no title constant); proved by the `Gif.Read` round trip, a one-byte corruption
  going red, and an independent decoder (a browser). Facts, LZW rules and payload keys:
  `references/assets-and-inputs.md`.
- PSG capture reads the **shared bus wire** (`Wires.Bus`), not a Sound channel. #451 gave
  `Channels.PsgRegisters` (0x4B) its anchor from `Sound.Register` — one record per accepted
  data-port write, `Mask = 0xFFFF`, `Value = (register << 8) | byte` as written; a select write and
  the ignored writes append nothing; `PsgEnvelope` (0x4C) is the arithmetic exception like `TimerD`
  (no anchor owed). The capture stays on the bus wire, unchanged: its writes equal the anchor's
  register/value but the capture cuts at the assertion record while the anchor is stamped at the
  answer instant (+16 ticks). Decode the PSG page with the chip's lane rule, cut frames at
  `Ticks.Frame` (313 x 2 048 = 641 024 ticks; frame `f` opens at `f x Ticks.Frame`), and count
  selects and ignored writes apart from captured writes.
- The STE DMA sound capture (`Assets/SteDmaCapture.cs`, #450): `SteDmaRecorder(Machine)` in the
  `PsgRecorder` shape; blocks are the chip's committed `FrameBlock`s via
  `FrameSnapshotProjection.Of`, cut at the block's own `FirstTick` stamps (never `Ticks.Frame` —
  the reset 60 Hz field turns over at 534 416 ticks); programmed writes (`$FF8900-$FF8915` SCU
  channel, `$FF8920-$FF8925` page) decode from the shared bus wire with the parts' own rules,
  `SREQ`/`SLOAD` are the wires, and the LMC commands are `Sound.MicrowireLog` records (kept only
  when `Driver == Sound.Id`: `MicrowireLog` has its own slot 0x55 since #528 — 0x44 is
  `BlitterCommand`; the driver filter stays as a defensive filter).
- SNDH: `bra.w` at 0/4/8, `'SNDH'` at 12, tags as 4 ASCII bytes + big-endian 32-bit length + data
  (even-padded), `'HDNS'` + 0, then the unmodified driver; `Read -> Wrap` must reproduce the bytes.
- RSC: the 36-byte header is 18 big-endian words in EmuTOS 1.4 `include/rsdefs.h` order (`vrsn,
  object, tedinfo, iconblk, bitblk, frstr, string, imdata, frimg, trindex, nobs, ntree, nted, nib,
  nbb, nstring, nimages, rssize`); `NEW_FORMAT_RSC` is `0x0004` and its true size long sits at
  `rsh_rssize` (`aes/gemrslib.c`'s `rs_readit`); old format asserts `rssize == file length`. When a
  study carries no format facts, ground the reader in the vendored OS sources and scope the type
  (TEDINFO/ICONBLK counted, not decoded).
- Input map: group the ledger's ACIA reads by reading PC (the handler), keep unread bytes unread,
  resolve characters through the image's own keyboard table (`KeyResolver`), and inject via
  `Controllers.Press`/`Release` — the same path as `boot --type`; refuse a character that resolves to
  more than one position, and keep `NeedsShift` on the resolved key.
- Builder trap: `ImmutableArray.Builder.MoveToImmutable()` requires `Count == Capacity`; builders
  grown by content (RSC trees, strings, object strings) must use `ToImmutable()`.

### Tests and witnesses

- **A new member or option name in `src/` is graded by the gate's static greps before any logic is.**
  `scripts/validate.sh` has whole-tree identifier rows: the ADR 0014 falsifier matches the
  word-boundary identifiers `Ram`, `Rom`, `MachineBytes` in `src/` and `tools/` outside
  `src/TheST.Machine/Stores/`, `Chips/SystemControlUnit.cs`, `Machine.cs` and `tools/validation-harness/`,
  and the ADR 0008 row reads the Release `TheST.Machine.dll` and `validation-harness.dll` for the
  strings `Digest` and `ASSERTION` (including metadata names — a property `Digest` leaves `set_Digest`
  in the harness assembly). Name a probe's byte array `RamDump` and a hash option `PictureSha`, then
  run both greps (`grep -rnE '\b(Ram|Rom|MachineBytes)\b' --include='*.cs' src tools` filtered, and
  `grep -a -c -E 'Digest' tools/validation-harness/bin/Release/net11.0/validation-harness.dll`) before
  the gate — otherwise two rows red on names while every new check is green.
- Build literal fixtures in C# in `tools/validation-harness/Check*.cs` — no committed disk image or
  game binary. Print `  ok  ` rows and verify the exact count in the check output; mutate one
  expected value, observe the FAIL rows, restore, then record the green run. The harness's
  `RunCli` splits its argument string on spaces, so a CLI fixture's `--evidence` text (and any
  other option value) must be a single token. **Inserting a row whose C# string literals carry `\n`
  escapes can trip the patch tool's escape-drift guard** (it reports that halving the anchor's
  backslashes would match): insert it with a Python exact-string replace over the file instead
  (`assert text.count(anchor) == 1`, write back) rather than re-escaping the anchor.
- **A ticket whose ruling ratifies existing behaviour lands docs and rows, not code — its new rows
  are green on the parent by construction.** Do not hunt for a parent-red witness or read green as a
  missing test: the behaviour witness is the reproduction before the change (`compile --verify`
  naming the altered byte, the lowered words) and the new rows pin it. Prove the rows grade the rule
  with a temporary mutation of the shared rule, quote every FAIL it produces, restore the file by
  path, rebuild and re-read the green count; when the rule is one shared path (a typed-literal suffix
  splitter serves every size, so disabling the `b` suffix for hex also reds the existing `0x80b`
  rows and can abort a later runner), the existing rows failing beside the new ones is the proof the
  mutation moved the right rule, not a defect to hunt. Write in the record that the rows are green on
  the parent by construction.
- **`StatementLayout.Text` is the rendered statement, never the source line.** The statement renderer
  normalises literals (`0x6b` renders as `6b`, `0x6B` as `0x6B`) and rewrites spellings, so a harness
  row that searches `Compiled.Statements` for `0x6b` finds nothing; match a statement by its function
  and layout order (or its source `Line`), then assert its `Words`.
- Add the `check-*` row to `tools/validation-harness/Program.cs` and `scripts/validate.sh` after the
  existing row; `validate.sh`'s grep must use that check's own printed prefix (`^  ok  ` for
  check-reversec/disasm/volume/st-calls/check-assets/check-input-map/check-input-inject/check-citations/check-rebuild, `   ok ` for the
  seam/emutos checks, check-sound, check-stx and check-write) — a copied row with the wrong pattern
  prints "0 assertions" beside a green PASS. A heavy witness states its time budget,
  asserts elapsed <= budget and prints the census/timings inside it (e.g. 120 s for a 30–40 s check).
  Build both Debug and Release, run `scripts/check-layers.sh`, and leave the full gate to
  `the-st-handoffs` (clean bulk `runs/`, clean tree, no sibling harness). **Owner's ruling: work that
  only adds tooling (analysis CLI, harness checks, docs) does not re-execute the machine's gates —
  the machine was not touched.** When `src/TheST.Machine` is untouched (and the change adds or moves
  no machine row), skip `scripts/validate.sh` end to end (no boot, G8, typed or mono chains): run the
  affected `check-*` rows, `scripts/check-layers.sh` and the two builds, and say in the record that
  the machine gates were not run because only tooling changed.
- **A witness row that compares a projection with the expression the projection is built from is a
  ta utology — grade it against the machine's own answer.** `check-debugger` compared
  `CpuView.NextInstruction` with `InstructionText.Format(view, Cpu.PC)` (the same call the
  projection makes), and `check-seam-debug` asserted `next.address == pc`; both were true of the
  old line that decoded the word after the opcode and stayed green over it (#588). Grade a
  projection against the machine's own latches (`view.Cpu.InstructionAddress`, `view.Cpu.Ird`) or a
  `trace.txt` line, and grep every consumer (`git grep -n '"next"'`) before moving one. **The
  landed vocabulary (#588):** `ICpuView.InstructionAddress` is the instruction's own address (`_at`,
  the decode's `AT` latch), implemented explicitly on `M68000` (`uint ICpuView.InstructionAddress =>
  _at;`) so a view member does not trip the `cpu-surface` freeze but is still a `src/TheST.Machine`
  change (full gate); `CpuView.NextInstruction` formats at it, not at `Cpu.PC` (the adder);
  `debug-cpu`'s `pc` stays the adder beside `next.address`, and `debug-emutos` with no argument
  stays `Cpu.PC` by `EmutosProject.Containing`. Inside the shift/multiply/divide loops the part
  borrows `AT` for the stream position (`AtEqualsAu`), so a pause taken there is not an instruction
  address — the same family as #531's `PC` sample.
- For reversible-C work, keep the same encoder as the lowering target, compile layouts in two passes,
  and make the round-trip gate compare TEXT, DATA, relocation stream and header fields, not only
  TEXT (see the section below).

### Reversible C — the landed layer

- **Packed / self-extracting PRGs decompile to the loader only.** The reachable closure ends at the
  stub's indirect jump (`jmp (an)`), and the payload is listed as unknown with reason `decodes but
  is not reached from the entry or a seed` — that is the input's shape, not a decompiler defect.
  The loader typically copies a short routine to a RAM buffer and jumps there, so its in-place
  listing is the copy source, not the code that runs. Unpack by snapshotting RAM
  (`probe --ram-at F` → 1 MiB `ram-F.bin`) or re-implementing the stub, then decompile the unpacked
  image at its runtime base. An `absflag $FFFF` image has no relocation stream, so `--base` only
  maps file offsets to addresses; a PC-relative loader decompiles plausibly at a wrong base — settle
  the base from the RAM snapshot before quoting absolute addresses.
- Where it lives: `src/TheST.Emulator/Analysis/ReverseC/` (`Model.cs` types+AST+machine objects, `Parser.cs`,
  `LoweringTable.cs` 78 rows, `EquivalenceTable.cs` the spelling table, `Lowerer.cs` lowering core + sugars,
  `Decompiler.cs` + `Decompiler.V2.cs` (the v2 emitter; the legacy `Notation.Old` emitter and
  `BuildProjectOld` were deleted by #669), `Compiler.cs`,
  `Project.cs` manifest/JSON/relocation-stream encoder, `RoundTrip.cs`, `RenamePass.cs` + `RenameCli.cs`
  (the rename and retype passes), `EmutosProject.cs` the shipped project index). CLI:
  `decompile <prg|rom> [--base <addr>] [--symbols <sym>] [--src <src>] [--no-sugars]`
  (payload is the project document: manifest + declarations + statements + census; **v2 only** since
  the #669 contraction; catalogue
  sugars are on by default and `--no-sugars` keeps statements raw),
  `compile --verify <project>` (the JSON document, or a directory with `project.json` + the two `.c`),
  `rename <project> <old> <new> [--scope <function|struct>] [--store <dir> --evidence <text>]` and
  `retype <project> --address <addr> --name <name> (--type <T> | --struct <Name>) [--count N]
  [--until <typed literal>] [--store <dir> --evidence <text>]` — deterministic, scope-aware, word-bounded,
  refused by name on unknown/ambiguous names and layout/extent mismatches, and proven by `compile --verify`
  `equal: true` before writing.
- **A guide's citations are checked from the tree (#517).** `analysis-cli check-citations <guide-dir>
  [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]…` reads every `*.md` (sorted by
  name) and keeps three classes apart: an **address token** is `0x` plus **five or more** hex digits (a
  shorter token is a 16-bit constant) and resolves when the C texts carry the value, or it sits inside a
  declared array's range, or it is a ledger's measured PC (`readingPc`, `pc`, the vector and handler
  PCs), or it is a project's `LoadBase`/`ImageStart`; a **`name` 0xADDR pair** must agree with the
  vocabulary's place for that name (a name placed at two addresses is unresolved); a **symbol mention**
  is a backticked lowercase identifier containing `_`, counted apart from a pair of the same name. An
  array covering more than nine tenths of its project's image is the whole-image blob (`d_…` over the
  unpacked image) — its range is skipped, or every address would resolve and the check would grade
  nothing. Four counts + `gaps[]` (file, kind, token, reason), `clean`, exit 1 on unresolved; `--out`
  is the payload file. `excerpt <project> <function>` copies the function's block out of `statements.c`
  verbatim (never re-render it) from its `name(...) @ 0xADDR {` line to the closing brace at column 0,
  fenced as ```` ```c ````; an unknown or an ambiguous name is refused by name. `check-citations` is
  the witness (`tools/validation-harness/CheckCitations.cs`).
  `--store` is the session **file** (`store/analyses/<id>.json`), not its directory — a directory is
  refused with an access error; the Rick Dangerous guide needs all four `--project` dirs (`body`,
  `rickdat`, `rickprg`, `unpacked`) plus the store file (a bare guide dir reports 13 unresolved
  disk-chapter addresses; with all four it is 275 / 0 / 477, unresolved 0).

### The guide's page — `guide build` and `guide check` (`Analysis/Guide/`)

- Two verbs of the `check-citations` family: `analysis-cli guide build <guide-dir> [--out <page.html>]`
  (one self-contained HTML page: every asset the markdown names inlined as a data URI, every link an
  in-page anchor, the palette placeholders filled, deterministic, no new dependency) and
  `analysis-cli guide check <guide-dir|page.html>` (the structural rules, exit 1 on any). The files:
  `GuideMarkdown.cs` (the markdown subset), `GuideManifest.cs` (an optional `guide.json` beside the
  markdown: title, output, hero, sidebar lines, footer, chapter list with anchor ids and sidebar
  labels, the palette words of the `sw-grid` fill), `GuideBuilder.cs` + `GuideTemplate.cs` (the
  page's chrome — stylesheet, sidebar, filter and Download script — kept as constants), `GuideCheck.cs`
  (the rules), `GuideBuildCli.cs` (the verbs: in their own partial, not in the `GuideCli.cs` that
  holds `check-citations`/`excerpt`), and `Analysis/Guide/README.md` — the authority for the directive
  set and the manifest fields the book's later tickets write against. `guide` owns its `--out`.
- **The hook set is a directive line, and it is a contract**: `::audio{src=audio/x.mp3}` → a
  `<p><audio controls preload="metadata" src="data:audio/mpeg;…"></audio></p>` (`preload="none"`
  shows `0:00/0:00` on a data URI), `::name{k=v …}` → `<div class="guide-name" data-k="v" …>` with
  `src=`/`href=` inlined, and raw `<audio …>` / `<a class="dl-file" href=… download>` lines inlined
  the same way. An unexpanded `::name{…}` left in the page fails the check.
- **Changing how the builder inlines an asset breaks `CheckGuide.cs`'s fixture rows:** fixtures pin
  the counts and shapes the builder emits (`srcs`, `dataUris`, "assets inlined", "directives", the
  markup of a repeated asset). A dedupe or markup change turns rows red until their expectations
  are re-cut in the same pass — re-run `check-guide` and quote its own printed ok count.
- **The browser's `<img>` count exceeds the build's `images`** when an interactive figure carries a
  second image (the `::map` viewer's pane beside its thumbnail): compare browser counts against the
  report only after allowing for the panes.
- **`guide maps <levels.json> --images <dir> --out <dir>` stitches the level maps (#564)**:
  `Analysis/Guide/LevelMaps.cs` — BFS placement on the scene's `exits[]` (`x(B) = x(A) ± 256`,
  `y(B) = y(A) + (x − entry_x) × 8`); a back or self edge implies another position and becomes a
  `"back"`/`"self"` connector, never a move; markers, 1-px rect outlines (`#FF00FF`) and 7 × 7
  glyphs (`#00FFFF`) on the PNG, `<text>` labels and connector lines (`#FFFF00`) on the SVG, a
  layout JSON whose schema is derived from the scene's own (`the-st/<game>/levels/<v>` →
  `the-st/<game>/level-layout/<v>`) — and `Analysis/Guide/RgbImage.cs`, an 8-bit truecolour PNG
  reader/writer, because the guide's screen maps are colour type 2 and the indexed
  `Assets/Png.cs` codec refuses them. Compose every level before writing any file so a refusal
  leaves no partial set; an SVG's namespace (`http://www.w3.org/2000/svg`) is the one `http` a
  "no external reference" check may allow — subtract it and assert the rest.
- **`guide check` is structural — no browser is on the host — and its `decode` row says so**: every
  href an in-page anchor or a `data:` download, every anchor an `id`, every src a data URI whose
  bytes carry its media type's signature (PNG/GIF/JPEG/WEBP, MP3 `ID3` or frame sync, WAV, gzip or
  `SNDH` magic for `application/octet-stream`), no `http(s)` in an href or src, the optional
  `banned-tokens.txt` (one regex per line, `#` comments) against the page's visible text, no
  `<ul>`/`<ol>` inside a `<p>` (the collapsed nested list), no empty `sw-grid`, no unexpanded
  directive. `banned-tokens.txt` is read from the guide directory **and** from the page's own
  directory when a page path is given: a check that reads it on one path only passes what the other
  fails on.
- **A ported generator is proved by feeding it its input snapshot**: `git log --oneline -- <the
  committed output>` names the commit the artefact was built from, `git archive <sha> <dir> | tar -x
  -C <scratch> --strip-components=N` extracts that input, the new tool runs on it, the data URIs are
  normalised (`data:"[^"]{30}[^"]+` → prefix) and the diff against the committed file should be the
  defects you fixed plus cosmetic choices — every other byte identical. Python-Markdown escaped `"`
  as `&quot;` inside code spans and blocks (not in prose); a fidelity diff that flags the quotes is
  the port, not a bug. Manifest fields, palette-word arithmetic, the subset's edge rules and the
  check's rule names: `references/guide-page.md`.
- A contiguous run of decoded instructions is one placed function (`void sub_XXXXXXXX(void) @ 0x...)`
  for a PRG; a recovered function entry inside a run is a label `sub_XXXXXXXX:`; branch targets are
  `L_XXXXXXXX:`; data pieces are `d_XXXXXXXX` (u8 arrays, split at fixup longs which become `u32` with
  a relocation). A ROM splits the run at every recovered function entry (one placed `void` per
  entry, so the debugger names the TOS function, not the long contiguous run).
- The manifest carries `original` (header, TEXT, DATA, symbols, relocation stream hex) so the CLI gate can
  name the first mismatch without the PRG; the compiler strips the load base from relocated longwords
  (instruction operands and data u32 initializers whose value lands inside `[base+28, base+28+Tsize+Dsize+Bsize)` —
  BSS included).

### Reversible C — the ROM variant (EmuTOS)

- **A ROM is a second manifest shape, not a flag on the PRG one.** `Manifest.Kind = "rom"` carries the
  whole image as TEXT (no 28-byte header, no DATA, no symbols appended, no relocation stream);
  `ImageStart = LoadBase` for a ROM (`LoadBase + 28` for a PRG). The image's first 28 bytes are its own
  start-up code and vector words, decompiled like every other byte; the gate compares one `image`
  segment (the whole image) against `original.image` and reports `rebuilt.romSha256`. Never fake a PRG
  header to reuse the four-segment PRG gate. Take the load base from the image's own first word and
  `.sym` (EmuTOS 1.4 256K is `0x00E00000`), never from a ticket body — ticket bodies have carried
  `0xFC0000`, which is wrong.
- **Seeds on a ROM.** `Decompiler.DecompileRom(image, loadBase, symbols, emitSugars)` seeds the CFG from
  the symbol table's `T` rows **inside the image range only** (RAM sysvars below the base never seed or
  name anything); a `T` row at a recovered entry names the function, a `D` symbol names the data piece at
  its address (split the complement there); skip names that are not C identifiers (object-name markers
  like `startup.o`), suffix collisions numerically. Code seeds are the CFG's recovered function
  entries, with no relocation trial gate (a ROM has no relocation stream, and a real stub can contain
  non-68000 words such as `movec`); the entry walk alone stops at the first such word. The CFG also
  recovers `move.l #handler,vector` installs (vector slot `$000–$3FF`, handler inside the image) as
  function entries with no symbol. `Cfg.UnknownRanges` lists every maximal unknown-byte run with its
  address and reason; the `cfg` verb prints `unknownRanges`, and `cfg --symbols` seeds a raw image from
  the symbol table's `T` addresses. CLI: `decompile <rom> --base 0x00e00000 --symbols <sym> [--src <src>]`,
  `init <dir> --rom <file> --base <addr> [--symbols] [--src]`; a non-`$601A` file needs `--base`.
- **The shipped project and the step view.** The generated artifact is `project.json` (the project
  document whose census prints statements, tiers, functions, code/data bytes, symbols resolved and CFG
  unknown bytes; two decompiles must be byte-identical) plus a deterministic gzip (mtime 0) embedded in
  `TheST.Emulator` for the `debug-emutos [addr]` seam projection, `LICENSE.txt`, a README (how the image
  was decomposed, verified sha256/census, what stays unknown, the licence) and a one-command `verify`;
  a script regenerates `project.json` and its gzip byte-identically. **EmuTOS is GPL-2, so its reversible
  C stays under GPL-2**: the artifact carries EmuTOS's `LICENSE.txt` verbatim and its README says so.
  `EmutosProject` builds the address ↔ line index through the compiler's own layout and refuses a
  duplicate address or line (assert the bijection over every statement); `Containing(address)` resolves
  the prefetch-adder PC that sits a word into an instruction. `EmutosShipped` loads the embedded gzip
  lazily; the Host sets the projection only while the booted image's sha256 equals the project's source
  sha256 and re-picks it on `boot-image`, so another image answers `emutos: null` rather than the wrong
  line.
- **A decompiler change that turns a real EmuTOS site into a sugar moves the shipped artifact.** The
  ROM's census is a function of the catalogue: `CheckEmutosReversible` regenerates the project and
  compares it byte-for-byte with the committed `project.json`, so a new row or sugar that matches
  existing EmuTOS bytes makes it fail with "the tool regeneration … is byte-identical" while every
  build is green. Re-run `scripts/build-emutos-reversec.sh` (it proves `REBUILD-IDENTICAL`), then
  update every pinned figure in the same pass: `CheckEmutosReversible`'s exact census counts
  (instructions, tier 1/2/3, statements) and artifact byte sizes/SHA-256s, `CheckEmutosStep` if it
  pins statements, `roms/emutos-1.4/etos256uk-reversec/README.md`, `design/analysis-toolchain.md`
  §5/§8/§9/§10, and the closing brief. Ship both `project.json` and its deterministic `.gz` (the
  embedded resource), and re-run `check-emutos-reversible` and `check-emutos-step` after the
  regeneration; a pinned statement count that moved with the census is a real reading, not a
  threshold to loosen. **Prove the byte-identical rebuild by hashing, not by `git diff --exit-code`:**
  once the first run has already rewritten the files, `git diff --exit-code` prints the change
  against `HEAD` and reads as a failed rebuild — take `sha256sum` of both files, run the script
  again, compare (`REBUILD-IDENTICAL`). **And sweep the artefact by its name and path, not only by
  the figures the ticket lists:** a comment beside it (the csproj `<!-- -->` naming the shipped
  file) can carry a *still earlier* generation's sizes that match none of the numbers you were
  handed. **A default-notation flip moves only the rows that grade the migrated artefact** — once
  the legacy emitter is retired (#669) `check-emutos-reversible`'s plain/symbol/init rows run v2
  and their census pins are 53 248 / 52 898 / 1 277 / unknown 88 035 (moved again by #654, #690 and #714). The tier split moves
  while the totals do not (same statements, different tier 1 / tier 2 counts): quote both sides,
  never the total alone.

- Intrinsic names: `<family mnemonic>[_<size>]` with pinned extras (`movem_<size>_to/_from(mask, ea)`
  logical mask, `lea(addr, aN)`, `jmp(addr)`, `trap(n)` — one argument, the selector is a pushed word,
  `b<cc>_s/_w`, `db<cc>(dNw, L)`, `move_to_usp/move_from_usp(aN)`). Arguments follow the decoder's
  operand order (listing order: source before destination, immediate before destination, EA before
  register, count/bit before its operand). `Decompiler.RenderIntrinsic(instruction)` is the tier-2
  renderer whether or not an operator form also matches. Sugar conditions are the cc names
  (`if (ne) goto L;` = `bne.w`; sugars always use word-form branches, 4 bytes each). **Read the full
  spelling of a family × size × mode from `design/reverse-c-notation.md`** (generated, graded — the
  equivalence table), never from a prose list here or in a design doc: those lists go stale silently.
- The decompiler tries the operator candidate first and accepts it only when lowering it reproduces the
  exact words (the parser/lowerer is the oracle); otherwise the intrinsic. That is why `d0l = 5` is an
  operator (moveq) while `move.w #5,d0` must be the intrinsic; `d0l = 0x12345678` is an operator
  (move.l immediate), `lea data_addr,a0` on data is an operator only through the data symbol.
- The sweep (`Decompiler.RenderStatement` -> `Lowerer.LowerStatementText` at one address) is the
  check-in-five-seconds oracle for any encoder/reader change: all 45 815 non-illegal first words must
  come back identical; use it before believing a listing fix.
- Parser and lowerer traps: `struct Name {` is a definition, `struct Name var @ ...` a placed
  declaration (look ahead past the name); blocks arrive at the lowerer as sugar bodies and must
  advance the statement address statement by statement; a `for` header statement has no trailing
  semicolon. A data initializer may name a label, and labels are only bound by layout pass 1 —
  serialize the data declarations after pass 1 and before pass 2, or the initializer is an unknown
  symbol. A zero displacement is still the displacement mode: render it `a0 + 0`, never `a0` (which
  parses back as `(An)`), and a postfix `++` on a memory lvalue needs parentheses so the parser
  attaches it to the deref, not to the register inside. The statement renderer must also render the
  sugar statements (the compiler's layout pass names statements through it).

### Reversible C — tier-3 catalogue sugars

- `Analysis/ReverseC/SugarRegistry.cs`: the registry is keyed by the #442 rows and is
  data-derived — 106 pushed-selector trap rows x five stack adjusts (base `addq.l` N 1..8 / `lea
  N(sp),sp`, `_addaw` adda.w, `_addal` adda.l, `_addqw` addq.w, `_noadj`), 42 packed-Pea BIOS/XBIOS
  forms x five (`_selpack`: `pea $((selector << 16) | arg0)` with remaining arguments pushed
  before it, no selector push; `_pack`: `pea $(((arg0 & 0xFFFF) << 16) | (arg1 & 0xFFFF))` then
  `move.w #selector,-(sp)`), 72 AES/VDI refusals, and 11 machine idioms x four address encodings
  (base `abs.w`, `_l` $00FFxxxx, `_l28` $0FFFxxxx, `_l32` $FFFFxxxx) — 856 entries. Packed
  arguments must be word constants; the matcher decodes the PEA high/low words and still requires
  the candidate's lowering to reproduce the exact bytes. The catalogue rows: GEMDOS Cconos 0x10,
  Cprnos 0x11, Cauxos 0x13 (bdos/console.c) and Super 0x20 (bios/super.h, bdos/rwa.S, ptr.l at
  sp+2) are rows now (178 rows total); GEMDOS 0x16 (NI in funcs[]), XBIOS 11 Dbmsg (xbios_unimpl)
  and XBIOS 255 (HatariOption) have no TOS contract in the vendored EmuTOS 1.4 and stay unrowed
  named refusals (#442's no-guess rule).
- One sugar, one fixed lowering: `pea(address)` and `clr()` as argument expressions pin the push
  instruction (`PEA`, `CLR.{w,l}`); anything else is `move.{w,l} expr,-(sp)`. The decompiler emits
  a sugar only when lowering the candidate through the same `Lowerer` reproduces the consumed
  words; a label/entry inside the span refuses. Unmatched sites stay raw with the #442 listing
  annotations appended to the statement comment; `Census.Tier3` / `SugarClasses` report the
  classes. Sugars are the decompiler's default (owner's ruling): `Decompile(bytes, base)` /
  `RoundTrip.Verify(bytes, base)` default `emitSugars: true`; `emitSugars: false` and the CLI's
  `--no-sugars` on `decompile` and `init` keep raw statements (tier 3 = 0). Witness that the default
  equals explicit `true` and that the switch gives tier 3 = 0.
- Real compilers vary the call site, not only the call: pushes (move.*, pea, clr), cleanup
  (addq.l/lea, adda.w, adda.l, addq.w, none), hardware address encodings (abs.w and the three long
  bit patterns), and idiom shapes (clr.b shifter mode, addi.w palette, bset/bclr on IER/ISR).
  Packed-Pea BIOS/XBIOS calls are sugars since #461 (`_selpack`/`_pack`, 42 forms) when the PEA
  operand is an absolute long packing constants; a PEA with a non-constant or a non-contiguous
  push sequence stays raw. Register-materialised-between-pushes sites stay raw. A packed site
  whose pushes are separated by an unrelated instruction stays raw (the span must be contiguous).
- `Lowerer.RelocationSlots` must not advance a word for Moveq/Addq/Subq immediates (they are in the
  opcode word); an Addq/Subq to abs.l memory otherwise throws IndexOutOfRange in RoundTrip.
- The relocation set is **the manifest's original slot set**, not a value range (`LowerEnv.RelocationSlots`
  = `manifest.Relocations`, offsets from TEXT's start): a longword at a listed offset is stored as
  value − `ImageStart` and reported as a fixup; a longword at any other slot is written as-is even
  when its value names an address in the image (CURLY) and a slot's value past
  `execStart+Tsize+Dsize+Bsize` is still relocated (CUBE3D). absflag PRGs have an empty set → stored
  absolute values, no fixup; the relocation stream is always `RelocationStream.Encode(fixups)`, the
  empty list being the 4-byte `00000000` the absflag PRGs carry too (RICK.DAT).
- TOS trap #13/#14 selectors are on the stack and there is no inline selector anywhere in the
  reader: `CheckDisasm`/`CheckStCalls` fixtures use `move.w #sel,-(sp); trap #13`/`#14` and
  `CheckDisasm`'s sample has 19 rows (the `trap #1`/pushed-selector forms). If a convention moves
  again, grep every check for the shape and patch the counts the docs quote in the same pass.
- Hand-encoded 68000 expected words: move with abs.w destination is `11FC`/`31FC`/`21FC` (abs.l
  `13FC`/`33FC`/`23FC`); `clr.b abs.w` is `4238`; `addi.w` to abs.l is `0679`; `adda.w #imm,sp` is
  `DEFC`, `adda.l` `DFFC`, `addq.w #4,sp` `584F`. A single wrong expected word desynchronises the
  fixture PRG and makes the decompiler emit fewer statements (truncated output), not just one wrong
  row — when the statement count drops, diff the compiled fixture words against the expectation first.
- `dotnet build TheST.sln` does not rebuild `tools/validation-harness`; build that project
  explicitly before quoting any `check-*` count or the check runs the previous binary.

### Reversible C — the lowering contract

- **Relocatable vs absolute is decided by the manifest's relocation-slot set, never by a value range**
  (landed #460). The old rule "a long whose value lies in `[base+28, base+28+Tsize+Dsize+Bsize)` is
  relocated" is falsified by real PRGs in both directions (CUBE3D: a relocated pointer past the
  image; CURLY: an in-image absolute constant with an empty stream). The compiler relocates a
  longword iff its TEXT-relative offset is in `manifest.Relocations`; absflag PRGs keep the stored
  absolute form and their empty stream is the 4-byte `00000000`; the absflag refusal stays only for
  a non-empty fixup list. Witness both directions with literal PRGs (CheckReverseC section 9).

- One statement per instruction in both directions: no constant folding, dead-code removal, loop
  normalisation or expression merging. The decompiler emits an operator form only when the compiler's
  deterministic rule reproduces the exact words; any other equivalent encoding is the tier-2 mnemonic
  intrinsic. The compiler's rules for small constants make that non-obvious: `d0w = 5` lowers to
  `moveq`, so `move.w #5,d0` (or the long immediate, or a small address encoded `abs.l`) must
  decompile to the intrinsic, never the operator. Absolute addresses that sign-extend from 16 bits
  encode `abs.w`; anything else `abs.l`.
- The lowering table is keyed on `M68000.Family` and total with the intrinsic tier: every family the
  decoder can produce has a tier-2 spelling; the operator tier is the subset whose lowering is the
  exact bytes. Keep the table as data (a row per family), not as comments or a fixture-only switch.
- Relocations: the compiler relocates the longwords at the manifest's relocation slots (TEXT-relative
  offsets), ordered by position, and adds the fixup for each; the manifest's original base, header
  fields and relocation set are copied so the gate can compare TEXT, DATA, relocation stream and
  header fields and name the first differing statement at its address.
- The witness is a literal C# fixture PRG plus a mutation that must go red: a deliberately wrong
  statement reported at its address with expected/actual words, and the rename/retype passes
  (`RenamePass`, exercised on every v2 declaration kind and through the CLI) that recompile to the same
  bytes. The census prints the count of tier-1 vs tier-2 statements; it is a report, not a hidden
  assertion.
- **The shipped EmuTOS artifact is v2 since #554.** `Decompiler.Decompile`/`DecompileRom` emit the
  v2 notation; the legacy `Notation.Old` emitter and `--notation old` were deleted by the #669
  contraction; `scripts/build-emutos-reversec.sh` and the Shipping row of `CheckEmutosReversible.cs`
  run the v2 emitter (the sizes and sha256 are pinned in `CheckEmutosReversible.cs`, re-cut
  whenever the artifact moves; regenerated byte-identically; `check-emutos-reversible` 18 ok).
  **#602 added the machine vocabulary and the ROM's typed data to the v2 emitter**:
  `MachineVocabulary.cs` generates 14 enums (272 enumerators) from the S7 catalogue into
  `MachineObjects.Header()` — every `HardwareRegisters` row at its 68000 address (`HW_*`), the 16
  palette + 16 blitter halftone words, every vector slot (`VEC_*`), PSG/MFP tables and the value
  sets — declared whether or not any program uses them; the v2 emitter spells an abs.w register
  operand as its enumerator and a `vector_install` slot as its vector (verified through the
  compiler's lowering with `ApplyConstants(env)`), and `EmutosRomData.cs` declares the EmuTOS
  data symbols spelled `T` (the three `FontHead` fonts, the two `u16[258]` offset tables,
  `_version`) as typed views instead of decoding them as bogus functions (v2-only, signature-
  matched on base/length/bytes). `check-machine-vocabulary` grades the catalogue against the
  vocabulary, the header and the shipped project, and the EmuTOS guide's citations. The EmuTOS
  book lives at `roms/emutos-1.4/etos256uk-reversec/guide/` (14 files since #614, opening with
  `00-first-steps.md` for a first-time ST reader: the machine and OS in five minutes, the
  notation, a glossary; Part I the machine, Part II the functions; 22 schemas in `guide/schemas/`
  since #618; `analysis-cli check-citations
  guide --project …` clean). **#604 names
  frameless stack parameters.** `@ sp + k` is entry-relative (the offset from `sp` on the
  function's first instruction): `LowerEnv.StackDelta`/`StackDeltaKnown` (reset in
  `BindFunctionScope`, cloned with the env) is advanced after every lowered statement by
  `Lowerer.AdvanceStackDelta` (decodes the statement's words back through `InstructionReader`),
  and `ResolveBindingLocation`/`ResolveAddress` lower a slot at entry offset k to `(k − delta, sp)`.
  `Lowerer.StackDeltaChange` is the one per-instruction rule: push/`move.l …,-(sp)`/`pea`/`link` −4,
  word/byte push −2 (the stack stays even), pop +4/+2, constant `addq`/`subq`/`addi`/`subi` on sp ±
  value, `lea d(sp),sp` +d, `movem` ± count × 2/4 (a7 in a `movem …,(sp)+` list → unknown),
  calls/traps/branches/`rts` 0, `unlk`/load-into-sp/computed adjuster → unknown (null: any later
  sp-slot use is refused at its line). A slot at `sp + 0..3` is refused (return-address frame).
  `BuildProjectV2` simulates `spDeltaBefore[]`/`spDeltaKnown[]` per frameless run, maps every
  `(d16,sp)` operand to entry offset `d + delta` (≥ 4), emits written slots as `out`/`inout`
  parameters in the head and read-only ones as `@ sp + k` locals at first use; `V2Builder.SpSlots`
  is keyed by entry offset and `TryMemoryName` looks up `Displacement + SpDelta` (set per statement
  on builder and env). Naming stops after an unknown change and the access stays raw. EmuTOS:
  72 frameless heads / 125 `out`/`inout` parameters, 1 638 read-only `@ sp + k` locals, raw
  `(sp + 0x…)` accesses 1 863 → 559; tier 1/2 move to 25 594 / 28 442 while instructions,
  statements and functions do not;  `check-reversec` 143 ok (section 11: the delta rule on literal
  encodings, a compiler fixture lowering to hand words, the `sp + 2` and after-`unlk` refusals, a
  literal-ROM emitter fixture, the unknown-delta raw fallback). **#614 derives the EmuTOS names
  from the source tree.** `scripts/derive-emutos-source.py` reads `roms/emutos-1.4/src` plus the
  `.sym`/`.src` and writes `EmutosSourceNames.cs`: every C function signature as entry-relative
  parameter rows (16-bit `int`/WORD, 32-bit LONG/pointers, `char`/`UBYTE` promoted to a 2-byte
  slot; skip `n/z/v/c/x` and register names), five domain enums (`CookieTag`, `MachineId`,
  `VideoId`, `MemoryValidityMagic`, `Trap2Opcode`), `FunctionRenames` (`sub_00E1ECF8` →
  `_aestrap`), and `Literals`/`AddressLiterals` with `ApplyConstants(LowerEnv)`. The emitter
  accepts a source slot name only when `TryParameter` matches offset and width, the name is not
  a global/flag/register and not repeated in the function; a candidate statement's long/word
  literal is rewritten to a constant name and re-parsed + `LowerMatchesV2`-verified before it is
  kept. Source-named data goes in `EmutosRomData` (`bios_ent`, `bios_vecs[12]`, `xbios_ent`,
  `xbios_vecs[142]`, `struct KeyTbl _keytbl_uk` + six tables; `EmutosRomData.Structs` feeds the
  env). EmuTOS: 1 200 of 1 910 stack slots source-named, 710 `arg_XX` left; 19 enums / 311
  enumerators; 414 `sub_`/`run_` names; `check-machine-vocabulary` 12 ok (grades the table against
  four source signatures read straight from the files); `validate.sh` reruns the generator and
  diffs the generated file. When the source tree, the parameter rule or a name changes, rerun the
  generator and commit the table with the artifact. **#618 compares the reversible C with the
  source and names the residue.** The signature reader blanks `#` lines, walks balanced
  parentheses, follows function-pointer returns (`LONG (*lookup_builtin(...))(...)`), resolves
  typedefs from the source tree (`RECNO`/`CLNO`/`AESPD`/function-pointer typedefs), accepts
  variadic `...` (fixed params only) and implicit `int`; that turned 39 failed C signatures into
  35 more functions. A source parameter owns its slot by offset AND width: when one offset sees
  two widths (a tail call writing the callee's argument frame over its own parameters, as in
  `_disk_rw`), the width matching the parameter is named and the other access stays raw; an
  access strictly inside a named parameter's byte range is not declared as a second parameter
  (so `_disk_rw` has 3 head params + 2 locals, not 6 params). `STATIC_C_FUNCTIONS` in the
  generator lists 25 unnamed static C functions matched by stack signature + the set of named
  functions their body calls (`_flopcmd`, `_vkprintf`, `_gr_stilldn`, `_update_fcb`, `_just_draw`,
  `_menu_select`, `_win_blt`, `_execute`, …); the generator adds them to `Parameters` and
  `FunctionRenames`. `_MCH`/`_VDO` comparisons get `AddressLiterals` (20 refs, not global values:
  `0x20000` is also a memory size and a division constant). **#622 names the continuations.** A run
  whose head is not a function entry is named `<owner>_cont` when exactly one function entry
  reaches it backwards through the branch/jmp edges of the runs (`<owner>_cont_2` for a second
  continuation of one function); a run reached from more than one function is a shared tail and
  keeps `run_`. `scripts/check-emutos-continuations.py` re-reads every `_cont` head's branch
  sites from the owner's body and exits 1 on an unowned continuation. The signature reader also
  follows the closing ')' of a function-pointer declarator (`LONG (*f(params))(params)`), which
  only a `(*name(` form may take — for a plain call inside `if (f(x))` the skip would read the
  call as a definition. EmuTOS after #623/#624: 94 heads / 155 `out`/`inout` head params, 17 heads
  / 19 read-only `in` byte-view params, 1 909 body slot locals = 1 577 named + 332 `arg_XX`
  (196 sub_ / 62 assembly / 53 continuation / 13 beyond / 8 other), 143 continuations named, 165
  `sub_` + 2 `run_` generated names left, 551 raw sp accesses; census unchanged. **#624 closed the
  two notation gaps:** the bare flag letters `x`/`n`/`c`/`v`/`z` are ordinary identifiers (a flag
  is `sr.c`, `sr.v`, `sr.z`, `sr.n`, `sr.x` — in a flag placement `out bool inside @ sr.c`, a flag
  write `sr.c = 1;` and a condition; the machine block declares no `u8 n; … u8 x;`), and a byte
  inside a stack parameter is a view named `<param>_b<k>` at its own offset and width with the
  parameter declared in the head (`void _set_dma_addr(in u32 addr @ sp + 4)` with `u8 addr_b1 @ sp
  + 5;` …; a 1-byte parameter occupies a 2-byte promoted slot, `b_b1 @ sp + 5`). The compiler
  (`Lowerer.ValidateByteView`) accepts that name only inside the parameter's bytes and refuses
  it elsewhere (`does not fit its bytes`); the tail-call reuse and mixed-width rules are kept. Guide: `guide/schemas/` 22 SVG diagrams
  embedded in the chapters (memory map, boot flow, trap frame, dispatch tables, chips, FontHead,
  KeyTbl, cookie jar, PD/MD, AESPB/VDIPB, bitplanes, FAT12, VBL chain, _mfpint, _disk_rw stack,
  file read, VDI/AES call, stack slots, residue census, image partition, names pipeline);
  `check-machine-vocabulary` 18 ok. **#625 names the TOS low-memory sysvars.** `EmutosSourceNames.Sysvars`
  (generated from `roms/emutos-1.4/src/tosvars.ld`: 84 symbols over 83 addresses, the symbol
  stripped of `_` and upper-cased, the ambiguous `0x400` left out so it keeps its raw number) and
  the sixth EmuTOS enum `TosSysvar` (82 enumerators, collision-free with the other enums) are constants,
  not declarations (the compiler refuses a declaration outside TEXT+DATA); the emitter spells an
  absolute low address by its name through `Decompiler.TryRewriteSysvarAddresses` in the address
  positions only — cast `*(u32*)0x042A` → `*(u32*)RESVECTOR`, `abs_l(0x…)`, `pea(0x…)`, `lea(0x…, aN)`,
  `jsr`/`jmp` — never a value equal to the address (a movem mask `0x040C`); the candidate is kept
  only through the same re-parse + `LowerMatchesV2` proof, so a form that flips abs.w/abs.l is
  refused (bare `*(u32*)DSKBUFP` lowers `2838 04C6`, not `abs_l`'s `2839 000004C6`). 267 statements,
  69 names, census unchanged. **#636 names the Line-A block**: `bios/lineavars.S` fixes no address, so
  `parse_lineavars()` accumulates its `.ds` sizes from the base `_v_planes` (0x20C6, the `.sym`'s own B
  row) backwards and forwards, skips the absent `#if EXTENDED_PALETTE` block, and cross-checks the
  source's 69 offset comments and the `.sym`'s 116 B symbols over 112 addresses (fatal on mismatch);
  117 labelled addresses / 122 labels, the 5 two-label ones (`0x1D6E`, `0x1E6C`, `0x1F7C`, `0x20C6`,
  `0x20CA`) ambiguous and raw under the #625 rule; 112 rows in `EmutosSourceNames.LineAVars` and enum
  `LineAVar` (the seventh EmuTOS enum), `SysvarName` consulting `TryLineAVar` beside `TrySysvar` — the
  same rewrite paths and the same `LowerMatchesV2` proof; 642 statements spell 104 names (647 refs),
  73 refs at the 4 used ambiguous addresses stay raw. `check-reversec` section 13 (6 rows, 155 ok),
  `check-machine-vocabulary` +2 rows (20 ok; row 2: 21 enums / 505 enumerators). A statement
  candidate is emitted only when the
  compiler's own lowering reproduces the exact words; otherwise the tier-2 intrinsic stands. The
  generated table's templates follow the emitter's default notation (1 839 rows: 726 operator, 1 113
  intrinsic after #553; `check-lowering-table --write` rewrites the block).
- **A field or element plus a constant displacement is an address term.** `ResolveAddress`'s sum
  loop accepts an `RMember`/`RArrow`/`RIndex` term (it used to be refused as an unsupported term):
  the term resolves through the same `ResolveFieldOperand`/`ResolveIndexedOperand` the bare form
  uses, and the rest of the sum's constant folds into the operand through `AddOffset` — `abs.l` for
  a placed struct array (`*(u8*)(entity_array[1].y + 1)`), `d16(An)` for a pointer in an address
  register (`p->b + 1`), `d8(An,Xn)` for an indexed element. A negative displacement is the same
  arithmetic, and the displacement is a byte offset whatever the literal's own width suffix (the
  `p + 0x50` rule). A field/element term takes only a constant displacement — a second field/element
  term or a base register, index or `pc` beside it is refused by name. The register modes keep their
  `-32768..32767` / `-128..127` range refusals; an absolute base has none (`abs.l` is 32 bits, so
  `field + 40000` is simply another address). No emitter change: the decompiler still emits the flat
  literal and the EmuTOS artifact stays unmoved.
- **A declared object's address as a value, an address comparison's bound and a register argument (#612).**
  `IsAddressObject` is `IsArray` or element bytes not 1/2/4: such a binding at an absolute placement
  is its own address as a long `Immediate` in a value position (a stack-slot object refuses
  `'<name>' has no address value: it lives at <loc>, not at an absolute address`; a scalar binding
  stays a memory read, `WidthOf` reports 4 for the object; the manifest's relocation-slot set still
  decides relocatable vs absolute). `LowerCompare`'s address-register branch calls
  `TryNamedAddress` — a placed non-scalar binding, `ResolveAddress` over a member/element, or a
  declared label/symbol — and emits `cmpa.l #$addr,aN` (`B3FC`); **skip register names and flags
  before `env.Symbols`**: pass 1 answers a placeholder for any unknown name and pass 2 throws, so a
  raw `a1` in a bound becomes a bogus immediate / `unknown label or symbol 'a1'`. A data-register
  compare of a field stays a memory read (`cmp.w abs.l,d0` = `B079`) and an object address there
  routes to `cmpi`. `AddressRegisterArgument` accepts a binding at an address register (the
  `enter_frame` rule): `lea(screen_row + 0x500, screen_row)` = `43E9 0500`. **The decoder's family
  table is the authority on immediate effective addresses**: the sweep refuses 144 first words when
  the lowerer rejects what `M68000.Decode` accepts — `Add`/`Sub`/`And`/`Or`/`Cmp`/`Mulu`/`Muls`/
  `Divu`/`Divs`/`Chk`/`Btst` and `Adda`/`Suba`/`Cmpa` take an immediate EA (`D0BC`, `B0BC`, `C0FC`,
  `41BC`, `013C`, `DFFC`, `B3FC` …); `Neg`/`Negx`/`Not`/`Clr`/`Tst` and `MoveFromSr` do not (refuse
  those by name in the lowerer).
- **`unknownBytes` is CFG reachability, not "no declaration", and the two censuses differ by 5 101 bytes.** `cfg` seeds every `T` row (EmuTOS 1.4 UK: unknown 82 934, 439 ranges) while `DecompileRom` skips the `T`-spelled data symbols of `EmutosRomData.IsDataSymbol` — the named objects in `Objects` and the four data-only sites in `DataOnlyAddresses` (#714: the string literal at `0x00E08C98`, the NatFeat name table at `0x00E0A580`, the icon text word at `0x00E3AC28`, the zero tail at `0x00E3EC38`) (unknown 88 035; `--src` does not move it — the guide's "carries the source map" is wrong); measure the delta by running `cfg` on a `.sym` with those rows deleted. `project.json`'s placed declarations are views that copy the manifest's original bytes, so every non-code byte already sits in one (485 pieces = 89 306 = the complement of code, 0 gaps; 55 named + 430 `d_XXXXXXXX` views after the source-named data pass and #714) — `dataBytes − unknownBytes` (1 271) is arithmetic across two instruments, never "named data". A view over unknown bytes compiles `equal: true` whatever its name: a rename's witness is a second reading (the source array compare, a pinned row carrying the `file:line`). **Adding an object to `EmutosRomData.Objects` puts its address in `IsDataSymbol` and stops a `T` row there seeding code — the CFG census then moves** (a `T`-spelled data record decoded as a two-statement function is the case): under a ticket that forbids a seed change, leave the record, name only the separate pieces around it, measure it, and file it as its own ticket; when the seed change is in scope, its measured footprint (`cfg` verb unmoved, the legacy `--notation old` census frozen then and retired by #669, tier 1 moving with the instructions, the reading statements spelling the raw absolute address, no field access into a typed ROM object), the piece-count arithmetic, and the two copies of the struct-size table (`STRUCT_SIZES` in the census script **and** `dataSizes` in `CheckMachineVocabulary.cs`, both silently skipping a struct they do not know) are in `references/emutos-data-pieces.md`. `scripts/census-emutos-unknown.py` is the one pinned instrument for the residue (piece census, the content classes of the `d_` views with their predicate, the named pieces re-read from the source tree, the object-marker attribution, the printable-run match, the label counts); predicate, mechanism and traps in `references/emutos-data-pieces.md`. And `check-citations`'s 15 ok are the harness fixtures; the EmuTOS guide's citations are `check-machine-vocabulary`'s row (14 guide files, 0 unresolved — its address-token and mention counts move whenever the guide gains quotes or backticked names; quote them from the check's own run).
- **The four Rick Dangerous projects are v2 since #555** (they live in `the-st-software` under
  `revivals/rick-dangerous/project/`): re-decompile each project from its own manifest original
  (`header`+`text`+`data`+`relocations` for a PRG, `image` for the ROM body) and apply the store's
  memory map with `rename`/`retype` — 94 function names and the store's 82 data/variable names on
  the typed declarations (a covering view is renamed to its first region and the later regions are
  split out of the residual with `retype --count`; a block name that spans several typed pieces is
  not forced — it is dropped from the C and listed as residue with its owner, and a store name two
  objects share (a function and a word — the C has one namespace) keeps the function's and the word
  stays `d_`, `rename` refusing `'<name>' is already a symbol`; `retype --struct <Name>
  --until <literal>` / `--count N` retypes a region of a named view into a placed struct array and
  split the residual to a `d_` piece — measured on this tree: `struct Exit exits_0[until 0x00FFw]`,
  extent 22, `equal: true`). `./verify` is `equal: true` on all four; the store is untouched.
  **The sibling `the-st-software` clone lags `origin/main` too:** before committing a notation sweep
  there, `git fetch` and rebase onto `origin/main` — a sibling landing moves the project text under you
  (a line the sweep names shifts), so re-run each project's `./verify` on the rebased tree and quote the
  post-rebase commit sha; if a brief or issue comment already recorded the pre-rebase sha, PATCH it in
  the same turn.
- **The body's shared records are typed and placed since #556** (19 structs, 3 enums: `Entity`
  `entity_array[until 0xFFFFw]`, 47 `exits_N`, `LevelDef`, `SubScreen`, `LevelScriptEntry`,
  `SpawnRecord`, `ObjectTypeDef`, `HighScoreEntry`, `SoundChannel`/`SoundTimer`/`SoundInstrument`/
  `SoundEffect`/`PsgChannel`/`SoundSong`/`VolumeEnvelope`, `Tile`, `MacroTile`, `SpriteRow`/
  `SpriteFrame`; store 381 names). The spellings that rest on them, all graded by `check-reversec`:
  - **a placed struct array's element is a field base** — `entity_array[1].x` folds the constant
    index into the absolute address by `sizeof(struct)` (`ResolveIndexedOperand`); before
    #556 the index path demanded a 1/2/4-byte element and refused `Entity` (76 bytes). **`sizeof` is
    not the placement stride**: a struct smaller than its stride (`PsgChannel` 33 B at a 0x22
    (34-byte) stride, the gap byte `pad_36CA5`) cannot be indexed by element — `channels[1].ended`
    lowers one byte low and `./verify` names the word at the instruction's address (#557's slip,
    reverted `ca16534`); put the gap into the struct (`pad_21`) or keep the cast;
  - **a member or element is an address expression** — `*(u8*)p->page0_flags` (byte view of a word
    field), `lea(entity_array[1].type, a0)` (`ResolveAddress` takes `RMember`/`RArrow`/`RIndex`);
  - **offset 0 has two encodings** — `p->field` lowers to the 2-byte `(An)`, so an original
    `tst.w 0(a0)` is `*(u16*)(p + 0)` (the cast keeps the d16 displacement; the emitter writes
    `+ 0` only where the instruction is `0(An)`). Rewriting `+ 0` to the field name shortens the
    statement by 2 bytes and surfaces as a coverage gap at the END of the function, not at the
    statement;
  - **nested struct fields are refused** (`a.b.c` fails the inner field's width check): declare flat
    fields, or `u16* p @ aN;` indexed `p[0..2]` when a register points at a sub-block;
  - **a closed value set is an enum, not prose** (the owner's rule, #556): a field whose comment
    would list its possible values gets an `enum` (`ExitSide`, `Tileset`, `SoundCommand`) — generate
    the type, never leave the list in a comment;
  - **enum-typed fields** (`ExitSide side;`, `SoundCommand command;`) take enumerators on both sides
    (`booking->command == EFFECT` -> `cmpi.w #$0001,(a0)`); an enum row in the store anchored at the
    field's address collides with the field row (`Tileset`/`tileset` collide case-insensitively), so
    the enumerators go in the field row's evidence;
  - **one name per object** — the store's 181-name row at 0x3C2EE is `entity_array`; the C uses it
    (the design's `entities` is the same array). A placed declaration without a store row, or a row
    whose name the C does not carry, is the drift the next pass pays for.
- **The v2 typed-literal suffix collides with old-notation lowercase hex.** §5.5.1's typed literal is
  `<number><b|w|l>` with a lower-case suffix, so an old project's spelled data byte `0x6b` parses as
  value 0x6 with the `b` suffix and rebuilds as `0x06` (`0x4b` → `0x04`); upper-case `0x6B` is not a
  suffix and parses as 0x6B. Old notation spells every data byte in lower-case hex, so
  `compile --verify` names the altered byte (`expected 636B, actual 6306`, statement = the declaring
  declaration, at its address) and a project that was green stops round-tripping — inherited by any
  old project the v2 default reaches, not by the branch that ran it. Confirm the mechanism before
  filing: copy the project dir to scratch, change that one literal, re-run `compile --verify` and
  watch the mismatch move to the next lower-case-`b` literal. **The ruled spelling: the suffix
  stands** — a hex literal ending in lowercase `b` is a typed byte literal (`0x6b` is value 0x06,
  width 1; `$6b` too), a plain hex byte ending in `b` is written uppercase (`0x6B`), as a decimal,
  or as a view; the before/after table stands (`0x6b`→`0x06`, `0x4b`→`0x04`, `0x6B` ok, `0x6c` ok).
  A cast instead of a suffix and a suffix letter off the hex alphabet were both refused. The
  contraction landed (#669): the old spellings are refused with named errors, `--notation old` and
  the legacy emitter are deleted, and `check-reversec` section 15 pins the refusals (`extern` too)
  beside section 12's spellings and witness initialiser.
- **Re-decompiling an existing project for a notation migration: assemble the input from the project's own `manifest.original`, all of it.** `decompile` takes a file, and a project's `project.json` carries the original only as hex segments: for a PRG concatenate `header` + `text` + `data` + **`relocations`**, for a ROM write out `image`. Leaving the relocation stream off decodes the relocated pointer low-words as instructions and emits a plausible wrong text with no error (`ori.b #$00,d0` / `moveq #$69` for a `pea` abs.l operand; the tells are `manifest.relocations: []` and `original.relocations: ""` in the output, and a `compile --verify` that fails on the `relocations` segment — `expected , actual 00` — rather than on text). Write the assembled file and the decompile JSON to scratch, never over the live project dir (`init` refuses a directory that already holds a `project.json`).
- **The v2 emitter names single-width data registers (#595)**: a function using a data register at one
  width gets one `u8|u16|u32 reg_dN @ dN;` at the first mention and every mention spells the name; the
  width is the mention's suffix or the listing size (`moveq` long, `dbcc`/`swap` word), `push`/`pop`
  count (a `movem` list is a mask), and a register at two widths, an unknown-width mention, or any
  mention whose named lowering the compiler refuses stays raw (3 EmuTOS pairs: the dynamic bit register
  of `btst`/`bset`, `btst needs a constant here`). Named statements are re-lowered per statement
  (sugars over their span); a refused mention drops the whole register. `Lowerer.TryEvalValue` checks
  `env.Bindings` before `env.Symbols`: a register/stack binding is not a symbol and the compiler's
  resolver throws on an unknown name (sugar arguments naming a register local needed it). The EmuTOS
  guide fences are graded in the book form (`excerpt --book`; #576): partial blocks drop their head to
  be fragments, and removing listings pulls the guide's address tokens 228 -> 90.
- **Re-applying a later notation feature to an already hand-named v2 project (a "last pass"):
  re-decompile the project's own manifest original to scratch with the current emitter and use the
  fresh decompile as the oracle for what the emitter now emits** — never re-decompile over the
  hand-named project, which would lose every store name and typed declaration. Compare function by
  function and statement by address: a live function gets the emitter's `u8|u16|u32 reg_dN @ dN;`
  alias only when the fresh function emits it, the live function has no binding for that register,
  and every fresh statement using `reg_dN` matches the live statement's raw register count (strip
  the `// 0xADDR …` comment first — its listing also names the register). The same comparison spots
  a `@ sp + k` argument (#604) and a field-address spelling (#620) the live project still writes
  raw. Procedure, binding regex and edit-order traps: `references/naming-passes.md` → "Re-applying
  the current emitter's features (the last pass)".
- **The v2 emitter is a function of the bytes, so re-decompiling an old project is not a re-spelling of it.** Measure both sides before choosing a conversion route: the statement count can move on its own (the grown sugar catalogue collapses a GEMDOS call sequence into one sugar — a 19-statement PRG project re-decompiled to 5 statements over 19 instructions) while another project keeps its 132 function heads at the same addresses and its 4 563 statements; the declaration text becomes *views* partitioned by accessed width (a 17 452-line spelled-byte file is 200 lines of `u8 d_XXXX[N] @ addr;` plus `u16`/`u32` pieces). Consequences for the names: `rename <project> d_XXXX name` attaches a name to the piece at its address and its extent is that piece's type (a 32-byte block becomes a 4-byte `u32`); `retype` refuses a region that crosses several declarations (`the retyped region 0x… is outside the declaration 'd_…'`) — it needs one covering view; a hand-declared `u8 name[N]` view with casts at its use sites (`*(u32*)(name + 4)`) compiles equal under §5.5.12(a), which is how an old block's extent is kept; and a spelled struct initialiser (`struct X v @ addr = {…}`) becomes a bare view (`struct X v @ addr;`) that compiles equal when no relocation slot lies inside the extent. Budget the names before asking: placeholders match `^(d|sub|fn|run|L)_[0-9A-Fa-f]{6,8}$`, so grep the old text for the rest and check each against the session store — that residue is all a re-decompile can lose.
- **Citations read declarations through the compiler's parser.** `GuideCitations` uses
  `Parser.ParseProject` for placed declarations (typed scalars, structs, enums, arrays and `[until S]`
  views, whose extent is the compiler's own byte scan) and `SessionStore` names; `excerpt` copies the
  v2 head (parameters and `uses(...)`) verbatim. `check-citations` is the witness (15 ok).

### Reversible C — derived tables and their generated documents

- **A table that must not drift from the code is derived from the tree's own pipeline and rendered
  into the doc between markers.** The library exposes the rows and `Markdown()`/`ReplaceBlock`; a
  harness row `check-<name> [--write] [DOC]` rewrites the block (that is the generator) and, with no
  flag, grades the committed block — byte-for-byte against the generator **and** parsed back row by
  row (witness re-decodes, `InstructionEncoder` re-encodes, the spelling re-lowers). A script
  `scripts/derive-<name>.sh` wraps `--write` then the check. Recipe, probe and template traps:
  `references/derived-table-witness.md`.
- **A generated table is the authority for a hand-written doc's claims about spellings, and the
  hand-written lists are what goes stale** (`addi_w(d0w, 4)` against the tree's `addi_w(4, d0w)`,
  `movem_l_to(a6, a0, mask)` against `movem_l_to(mask, ea)`, `scc_eq` against `seq`): correct the
  prose in place in the same commit, keep one home, and have the other docs point at the generated
  file rather than restate its rows.

## Pitfalls

1. A branch target discovered after a block was cut splits that block in the CFG; use the two-phase
   leader decode before cutting.
2. `extract --out <dir>` vs the generic `--out` payload option: strip the payload flag only for
   verbs that use it.
3. The PRG header's flags/absflag live at 22 (ULONG) and 26 (WORD); testing 24 fails on any file
   whose flags have the high byte set.
4. A relocation byte of `1` is a 254-byte skip with no fixup; the first longword of the stream is
   the first fixup offset, so do not validate or apply the skip by itself.
5. Symbol `.src` rows repeat addresses and contain spaces in their trailing source text; split only
   the leading fields and keep duplicates.
6. Bus records appear when the address is asserted (the `0xFF00` record group); the slave's store
   lands at the answer instant, which is the record with mask `0x8000`. Reading memory at the
   assertion boundary sees the old cell — `MachineDebugger`'s vector installs used to record 0 for
   both word cycles of a long write; read at the `0x8000` release boundary instead. A long vector
   write still yields two `VectorInstall` entries (high word cycle, then low word cycle): assert on
   the entry carrying the value, not `FirstOrDefault`.
7. A bare-machine fixture program placed at RAM `$100` overlaps the vector cell `$118` it installs:
   `MOVE.L #imm,$118` patches the next instruction's words and the ledger reads code bytes. Put
   fixture code clear of every watched cell (`$3000`).
8. A bare machine's ACIA drops received bytes until a divisor is programmed (`Acia6850.Receive`'s
   unprogrammed drops): write `$96` to `$FFFC00` before the IKBD's make/break bytes can land.
9. A fixture palette generated from the index alone has period 8 (`(i&7, 3i&7, 5i&7)` repeats index
   2 at 10). If the fixture says sixteen distinct words, build an injective two-bit-per-channel
   pattern and assert the set size.
10. `cpu-tests --file` is a substring matched against the test's `OpcodeName`, not a path, and
    `--clocks <file>` takes an output path. The `exact-clock` row checks `4 × bus cycles + internal
    clocks == corpus length` on the single-step bus only: a 100 % pass does not vouch for the
    machine path's clock accounting (bus arbitration, blitter stalls, wait states exist only in
    the live machine), so measure a live trace's per-field instruction count and per-instruction
    clock gaps against nominal before blaming the core.
11. In an Emulator `Observer` trace the clock is machine ticks: 4 ticks per CPU clock, 2 048 ticks
    a line, `Ticks.Frame` = 641 024 ticks; the harness frame boundary is mid-field, not raster
    line 0, so ask `SystemControlUnit.LineGeometryAt(clock)` for the line/cycle instead of
    dividing the tick. `M68000.PC` is `_au`, the address adder (the prefetch PC): a `bra.s *`
    parked at `$31A` reports `$31E` (opcode at `pc − 4`); a tick-boundary sample is not an
    instruction boundary — inside an instruction it is the instruction stream's read position (a
    loop count in the shifts/MUL/DIV), inside an exception entry the faulting instruction's
    leftover (the #519 counter guest read `000008` inside a vector-4 storm after an unhandled
    level-2 HBL `$68`; the instruction's own address is `_at`, the corpus's `ir_addr`; `#531`);
    resolve a reported PC into a statement by the containing statement, never by exact address
    start only.
13. `Engine.Run(horizon)` drains only events at or before the horizon and leaves `MachineTime` where
    the last event was, so a stepping loop with a fixed four-tick horizon spins on a frozen instant
    whenever the CPU's next scheduled instant (a multi-clock instruction's wait) is farther — widen
    the horizon by one CPU clock per slice and stop when `Instructions` advances.
14. A sugar variant whose cleanup span crosses the end of its run must be refused with a bounds check
    before indexing the run: splitting runs at function entries (ROM path) makes short runs common,
    and an unchecked `index + span` throws instead of leaving the site raw.
12. Scratch helpers: a linear disassembler pass wants bare hex (no `0x` prefix on arguments);
    `analysis-cli` has no `--help` verb (`unknown verb '--help'`), and a raw RAM/boot-sector dump
    that begins `$601A` is taken for a PRG by the `--base`/`--entry` path's `looksPrg` sniff —
    pass `--base 0 --entry <hex>`, or disassemble linearly instead.
15. Replacing a check's expected emitted statements by global string replace can hit the same
    literal in the compiler-input sample of the same check file: scope the edit to the output
    expectations — a sample rewritten to a vocabulary name (`VEC_…`) fails `compile` with "needs
    a constant here", not a diff.
16. After an emitter change, re-take every function quoted in a guide: `check-citations` grades a
    fenced block line-for-line against the project (`the excerpt of '… @ 0x…' has N lines against
    the function's M`, kind `excerpt`, partial fragments included), so a function that gained
    declaration lines turns red until its fence is regenerated with
    `analysis-cli excerpt <project> <fn> --book`; it still does not grade the prose describing the
    old syntax (parameter counts, "no named parameters") — update that by hand.
17. A harness check's literal ROM/PRG words for a new shape must be decoded first (or let the
    round-trip fail): 68000 has no memory-to-memory `move`, and `move.l d3,-(sp)` = `2F03`,
    `move.w d0,12(sp)` = `3F40 000C`, `addq.l #2,sp` = `548F` (`508F` is #8), `unlk a6` = `4E5E`,
    `lea -4(sp),sp` = `4FEF FFFC`, `movem.l d0-d7/a0-a6,-(sp)` = `48E7 7FFF`.
18. **`project.json` is one line of JSON — never read it raw with a line-based tool.** The whole
    4 MB document (manifest + declarations + statements) returns in one match; parse it with
    `json.load` in Python (or the CLI verbs) and inspect `declarations` / `statements` /
    `census` separately.
19. **Do not map unnamed function entries to source functions by address order.** The compiler
    does not keep source order within a translation unit (many files show non-monotonic global
    addresses) and `.sym` object markers can share a function's address; a gap between two
    globals is therefore not filled in source order. Match a candidate static C function only
    by its stack parameter layout (entry offsets and widths) **and** the set of named functions
    its body calls, accept only a unique candidate across the whole tree, and keep the match
    list explicit in the generator so the generator fails loudly if a source signature
    disappears.
20. **Count body slot locals and head parameters separately.** The emitter's stack-slot census
    has two streams: head parameters (`out`/`inout` in the signature, no semicolon) and body
    slot locals (`type name @ sp|a6 + k;`). A regex ending in `;` sees only the body locals; a
    count like "named of total" mixes them if it also scans signatures. Quote the two counts
    with their denominators (`N body slot locals = X named + Y arg_XX; H heads carry P out/inout
    parameters`) so a check assertion and the prose agree.
21. **Scope a name-enforcement rule to the shape it derives, not to every declaration in the range.**
    `Lowerer.ValidateByteView` refused any slot strictly inside a source parameter's bytes that did not
    carry the `<param>_b<k>` name — which broke a tail-call fixture whose callee frame reuses the caller's
    parameter slot under its own name (`popped @ a6 + 14` inside `buffer` at `a6 + 10`). The tail-call /
    mixed-width rule leaves such reuse raw, so the check is one-directional: a slot inside a parameter's
    bytes that the emitter derives gets `<param>_b<k>` at its own offset and width, while another-named
    slot there is legal; only a `<param>_b<k>` name outside the parameter's bytes (or at the wrong
    index) is refused. An "every X in Y must be named Z" rule collides with any existing mechanism that
    stores another value in Y, so enforce it on names of the derived shape.
23. **A `CheckReverseC` refusal row's fragment is the tree's current message, not the ticket's
    filing-day wording** — run the form once and copy the message: a field on a non-struct value
    refuses `a field access needs a struct, found 'u16'`; `struct Empty { }` refuses at *parse*
    (`struct 'Empty' has no fields`, not the placement's `has no size`); an array name in a value
    position refuses `array '<name>' needs an index`, where an older ticket quoted the
    non-register wording. And a `Mini` fixture's data sits right after its text: compute a placed
    declaration's address from the text's word count, and take a field's offset from the struct's
    own field list (a second `u16` field is at +2, not +1 — an off-by-one there shows as one wrong
    expected address word in the fixture report).
22. **A viewed parameter is declared once per function, however many byte views name it.** Keep the
    viewed-parameter names in their own set beside the slot-name set: `sourceSlotNames.Add(param)` returns
    false for the second view of it (`addr_b1` then `addr_b2`), and the head declaration is skipped if
    that is the gate. A 1-byte source parameter occupies a 2-byte promoted slot, so its byte view is at
    the next offset (`in u8 b @ sp + 4` with `b_b1 @ sp + 5`). The notation itself — bare flag letters
    are ordinary identifiers and a flag is spelled `sr.<bit>`; a byte inside a parameter is
    `<param>_b<k>` with the parameter declared in the head — is in `references/emutos-source-names.md`.
