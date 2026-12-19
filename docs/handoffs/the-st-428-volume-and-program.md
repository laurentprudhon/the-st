# #428 — The volume and the program: FAT12, PRG relocations, the annotated disassembly and the CFG

**Session brief, written 2026-12-19 on the owner's host (WSL).** Numbers taken on `898b2c0c`
(`origin/main` at write time, the merge of #427). Ticket **#428** is **open, unblocked, and the
frontier** — S3 of #425; S1 #426 (`5b37081f`) and S2 #427 (`898b2c0c`) have landed. Single ticket;
the parallel alternative is S5 **#430** (assets and inputs, unblocked by #427), and the owner picks.
#434 (the SCU sound wait) is a separate defect sitting with its own brief and worktree — do not
take it from this file.

The ticket's two questions are settled below (§2), then the work is three readable mechanisms and
one kit: a FAT12 volume reader and PRG parser, an annotated disassembler with its encoder, the CFG
and function recovery, and the six-verb console tool. **No machine path moves**: `TheST.Machine`
stays untouched, the folds and the desktop frame must come back identical, and no bless is owed.
S3's own witnesses are `check-volume` and `check-disasm`; both are new rows in the harness and the
gate.

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 428-volume-and-program /opt/data/the-st-wt/428-volume-and-program origin/main
cd /opt/data/the-st-wt/428-volume-and-program

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-428
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-loader | tail -1              # loader PASS
$H check-loader | grep -c '   ok '     # 120
$H check-debugger | grep -c '^  ok  '  # 36
$H check-machine-api | grep -c '^  ok  '  # 33
bash scripts/check-layers.sh | tail -1 # layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host
bash scripts/check-layers.sh | grep -c '   ok '  # 16
```

`check-loader` prints three-space `   ok ` rows; `check-debugger` and `check-machine-api` print
two-space `  ok  ` rows. The counts above were re-taken on `898b2c0c`, in a throwaway worktree
executing this block. `check-volume` and `check-disasm` do not exist yet (that absence is S3's
work, §3); `tools/analysis-cli` and `src/TheST.Emulator/Analysis` do not exist yet either.

## §1 — What the tree hands you

| the tree today | where |
|---|---|
| **Layer 1 and the debugger are landed**: `Engine.BreakWhen/Paused/Resume/RunUntil`, `MachineView`, `ChipRuns`, `Breaks`, RAM history; `TheST.Emulator.Debugger.MachineDebugger` with `Cpu`/`Memory`/`Disk`/`Input`/`Video` views, the sector ledger and phase map. S3 reads the Emulator's Layer 2 surface; it does not add Machine machinery. | `src/TheST.Machine/{Engine.cs,MachineView.cs,ChipView.cs,Breaks.cs}`, `src/TheST.Emulator/Debugger/`; records `docs/handoffs/the-st-426-after-machine-api.md`, `the-st-427-after-debugger.md` |
| **The five image readers, BPB and root directory exist** in `TheST.Emulator.Media`; **no FAT12 chain walk, no subdirectory climb, no extraction**. `DiskImageLoader.Open(path)` returns `LoadedImage(Info, Media, Store)` (`:57`, `:681`); `LogicalImage(loaded)` returns the flat sector dump in `.st` order (`:615`); `TryReadLba` reads one sector (`:580`); `DecodeBpb(sector)` decodes the BPB fields (`:430`); `BpbAgrees` (`:472`) checks the BPB against the container's geometry; the private `ReadRootDirectory` (`:488`) reads the fixed root table without a FAT walk at `ReservedSectors + FatCount * SectorsPerFat` (`:501`). | `src/TheST.Emulator/Media/DiskImageLoader.cs`; `ImageFormat.cs`: `BpbInfo` (`:172`), `DirectoryEntry` (`:196`: `Name`, `Attributes`, `FirstCluster`, `Size`, `LastWriteDate`, `LastWriteTime`, `Deleted`), `ImageInfo` (`:216`: `Format`, `Geometry`, `BootSector`, `Bpb`, `BpbAgrees`, `VolumeLabel`, `RootEntries`, `Flags`) |
| **`ImageInfo.RootEntries` is the root fixed table only**: the loader decodes 32-byte entries through the root, skips nothing for a chain, and has no cluster reader. FAT12 links, subdirectories and extraction are new code. | grep `FAT12`/`FirstCluster` in `src/TheST.Emulator/Media/` finds no chain walk; `research/st-disk-image-analysis.md` §8.3 says the same |
| **The literal FAT12 fixture pattern already exists**: `CheckDebugger.cs` builds a 720 KB disk in code (BPB, two FATs, root, `AUTO/TEST.PRG`, boot sector checksum `$1234` at `$3E`), no committed image. `scripts/make-tos-disk.py` is the BPB-offset reference for an empty 720 KB TOS-formatted image. `research/st-disk-image-analysis.md` §3.3–3.4 holds the volume and PRG rules (study's [142], [143], [177]). | `tools/validation-harness/CheckDebugger.cs`, `scripts/make-tos-disk.py` |
| **The decoder is one-way; there is no instruction encoder in the tree.** `M68000.Decode.TryDecode(ushort, out Decoded)` returns `Decoded(Family, Line, Size, Mode, Register, SourceMode, SourceRegister, Condition)`; `Family` has the manual's families; `tests/680x0/decode-golden.txt` has 65 536 rows and `check-decode-golden` grades it. `InstructionText.cs` is the debugger's one-instruction formatter: 552 lines, 74 `case M68000.Family` labels, `Format(MachineView, uint)` only — one-way, no labels/annotations/relocations, and bound to a live `MachineView`. `git grep -n "Encode("` finds only media/seam encoders (`MsaWriter`, `StxWriter`, `SeamCodec`, `FrameWire`), never an instruction encoder. | `src/TheST.Machine/Cpu/M68000.Decode.cs` (`Decoded` `:65`, `TryDecode` `:111`); `src/TheST.Emulator/Debugger/InstructionText.cs` |
| **No annotation data exists in source**: no trap table, no hardware map, no EmuTOS symbol reader beyond the few sysvar LONGs in `BootCommand.cs`/`CheckDebugger.cs`. The study's §5.3 and the TOS-call/hardware-map references carry the families. | `git grep -n "GEMDOS\|XBIOS" src -- '*.cs'` finds only `MemoryView`'s base page; `research/st-disk-image-analysis.md` §5.3 |
| **EmuTOS symbols are in `roms/emutos-1.4`**: `etos256uk.sym` is 1 695 lines of `0xADDR TYPE NAME` (comments `#`); `etos256uk.src` is 1 705 lines, line N describing line N of the `.sym`, with `<file>:<line>` and the source text after the name. `_v_bas_ad` is `0x0000044e`; duplicate addresses are real (`_memvalid`/`memvalid` at `0x420`). Neither file is parsed by a symbol-table reader today; the `.src` is not read by any code. | `roms/emutos-1.4/etos256uk.sym` (`:1–40`, `_v_bas_ad`), `etos256uk.src` (`:1–40`) |
| **The console tool does not exist**: `tools/` has `cpu-dissection`, `disk-fdc-audit`, `disk-format-audit`, `image-oracle`, `suspension-bench`, `validation-harness`, `wasm-boot`; only `validation-harness` is in `TheST.sln`. There is no `tools/analysis-cli`, no `src/TheST.Emulator/Analysis/` directory. `TheST.Emulator.csproj` is `net11.0`, references only `TheST.Machine`, has `TreatWarningsAsErrors`, no packages, and `InternalsVisibleTo validation-harness`. | `tools/`, `TheST.sln`, `src/TheST.Emulator/TheST.Emulator.csproj` |
| **The harness and gate rows**: `Program.cs` dispatches `check-loader` (`:45`), `check-debugger` (`:105`), `check-machine-api` (`:108`); `scripts/validate.sh` has `loader` (`:322`), `machine-api` (`:447`), `debugger` (`:459`), then the address-select block (`:466`). `scripts/check-layers.sh` permits a tool project to reference the Emulator and forbids a product project to reference a tool; adding `analysis-cli` to `TheST.sln` is what makes the gate's build rows compile it. | `tools/validation-harness/Program.cs`, `scripts/validate.sh`, `scripts/check-layers.sh` |
| **The bar is unmoved and measured**: colour folds `EXPECT_DIGEST=6b42ff6e`, `EXPECT_STREAM=859b4816`, desktop 939; mono `bba91c42` / `1bcfebfc` / 929 (`scripts/cpu-shape-check.sh:443–449`). Last gate before this brief: `runs/20261219T190039Z` on `b848656c` (clean tree), PASS, G8 7.15 ms of 20.03 (budget 7.50, desktop 6.42), n 1329, 38 572.2 pops/frame. | `scripts/cpu-shape-check.sh`; `docs/handoffs/the-st-427-after-debugger.md` |

## §2 — The ticket's two questions, settled

### Q1 — the volume reader's rules

- **Endianness is two islands, not one.** The volume's fields are DOS little-endian: the BPB at
  `$0B`–`$1D` is decoded by `DiskImageLoader.DecodeBpb` (do not re-read or byte-swap it), FAT12's
  12-bit entries pack two links into three bytes with the low byte first, and directory entries'
  first-cluster word at `$1A`, size long at `$1C` and date/time words are little-endian. The
  program and the machine's words are big-endian: the PRG header fields at offsets `2/6/10/14/18`
  and `22/24`, the relocation longwords, the first fixup offset, and every instruction word. Write
  the BPB/FAT/directory reader and the PRG reader separately; a shared `ReadU16` helper is the
  first bug.
- **FAT12 chain rules.** Entries are 12-bit values; end-of-chain is **any value `$FF8`–`$FFF`**,
  not `$FFF` alone; `$FF7` is the bad-cluster mark (report the chain as broken, do not follow);
  `$000`/`$001` or a link outside `2..maxCluster` is a broken link. `maxCluster` is computed from
  the volume's data sectors (`(TotalSectors - (ReservedSectors + FatCount*SectorsPerFat +
  RootEntries*32/BytesPerSector)) / SectorsPerCluster + 1`), clamped to the image. Walk with a
  visited set (a self-loop or two-cluster cycle is a broken chain with a named diagnostic), stop
  at EOC, and when a chain is shorter than the directory entry's `Size`, return the bytes found
  and a `Truncated` finding rather than zero-filling silently. For a file, consume clusters in
  chain order and stop at `Size` (the last cluster's tail beyond `Size` is not file bytes).
- **Directories and subdirectories.** The root is the fixed table at
  `(ReservedSectors + FatCount * SectorsPerFat) * BytesPerSector`, length `RootEntries * 32`
  (the same rule as `DiskImageLoader.cs:501`; the study notes TOS's `Getbpb` hardcodes the second
  FAT — report `FatCount != 2` as a volume flag, do not silently move the root). A subdirectory
  is a file whose attribute has `$10`; its first cluster names a chain of whole clusters whose
  32-byte entries are parsed the same way. `$00` in the first byte ends a directory; `$E5` is a
  deleted entry (skip it and count it); attribute `$08` is a volume label (skip it); attribute
  `$0F` is a VFAT long-name slot (skip it — FAT12 has no long names). Every subdirectory begins
  with `.` and `..`: **skip both as files and do not recurse through them as ordinary children**;
  recurse through real `$10` children with a visited-cluster set and a depth allowance (a cycle
  back to an ancestor is a named finding, never a loop). Strip the 8.3 padding; keep the existing
  `DirectoryEntry.Name` spelling (`NAME.EXT`).
- **The boot sector is reported, never executed.** Sum its 256 big-endian words, keep the low 16
  bits, and report `Bootable = (sum == $1234)` beside the raw 512 bytes and the BPB. The same
  reader works for `.st`, `.msa`, `.dim`, `.stx`, `.stt` by going through `DiskImageLoader.Open`
  and `LogicalImage(loaded)`; the container identifies the medium, the BPB is only a claim.
- **PRG fields are big-endian and the two traps are the `1` byte and the `ABSFLAG`.** The 28-byte
  header is magic `$601A`, `tsize`, `dsize`, `bsize`, `ssize`, `reserved`, `flags`, `absflag`.
  `absflag != 0` means no relocation stream at all. TEXT starts at file offset 28; an address in
  a listing is `loadBase + fileOffset`; a relocation fixup adds `loadBase` to the big-endian
  longword at a **file offset** (the study's `$00007832` → `$00017832` at `$10000`). The relocation
  stream begins with a 4-byte big-endian offset; then bytes: `0` ends, `1` advances the cursor
  **254 bytes and fixes up nothing**, any other even byte advances by that many bytes and fixes
  one longword at the new cursor; an odd byte other than `1` is malformed. Bound every fixup
  inside TEXT+DATA (the file's executable bytes), never inside the header or past EOF. The DRI
  symbol table is `ssize` bytes before the stream, 14 bytes per entry (`Name`, `Type`, `Value`,
  with the type's section bits naming TEXT/DATA/BSS; keep the raw type word too).

### Q2 — the annotation model

- **The tables are data in `TheST.Emulator`, beside `Disassembly`, never in `TheST.Machine`**
  (Layer 1 may not know TOS, a trap table, or the word "FAT"; `scripts/check-layers.sh` and the
  Machine purity rule back that). Put them in `src/TheST.Emulator/Analysis/Annotations/` as
  immutable static tables with no logic beyond lookup:
  - `TrapTable`: one row per selector for GEMDOS (`trap #1`), AES/VDI (`trap #2`), BIOS
    (`trap #13`), XBIOS (`trap #14`): `(Trap, Selector, Name, Notes/Arguments)`. Store XBIOS
    selectors as **decimal** numbers as TOS references write them, and format anchors in hex only
    at output; copying a decimal XBIOS number as a hex selector is the study's named
    mislabelling trap (§5.3). The selector's place differs by trap: GEMDOS's word is pushed on
    the stack before `trap #1`; BIOS/XBIOS carry the selector as the inline word after the trap;
    AES/VDI read their opcode from `d0.w`. The annotator reads each site's own shape, not one
    `next word` rule.
  - `HardwareRegisters`: address/range → name/width for the video base and palette
    (`$FFFF8201`…, `$FFFF8240`–`$FFFF825E`), PSG (`$FFFF8800`/`$FFFF8802`), MFD/DMA (`$FFFF8604`,
    `$FFFF8606`, `$FFFF8609/0B/0D`), MFP (`$FFFFFAxx`), IKBD ACIA (`$FFFFFC00`/`$FFFFFC02`) and
    the STE block (`$FF8900`…). One row per register family; cite the study's [175]/[149].
  - `VectorTable`/`LowMemoryMap`: exception vectors and low-memory sysvars (`$000`–`$3FF` and
    `$400`–`$5FF`), plus a `SymbolTable` built from EmuTOS `.sym`/`.src`. The `.sym` reader
    takes `0xADDR TYPE NAME` lines, skips `#`, keeps every name at a duplicate address
    (`_memvalid` and `memvalid` both at `$420`); the `.src` reader takes the same first three
    columns and keeps the file:line and source text after the name, without splitting on spaces
    inside the source. `SymbolTable.Load` accepts literal text in a test and the files in
    `roms/emutos-1.4`; lookup by address returns all names, lookup by name returns the address.
- **The listing never prints `<label>`.** Branches, jumps and absolute operands print their
  concrete address (`$00012345`) and, when a symbol or label is known, the name as an anchor
  beside it; unresolved is an address, never a placeholder. Annotation priority is concrete
  label/symbol, then trap site, then hardware register, then vector/sysvar; every anchor is
  derived from the tables and the `.sym`/`.src`, not from a hand-written switch in the formatter.

## §3 — The ticket's asks, in order

The order is the dependency order; each slice ends in rows that can fail before the next begins.
Put the library under `src/TheST.Emulator/Analysis/` (namespace `TheST.Emulator.Analysis`) and
the CLI in `tools/analysis-cli/`; no new package, `net11.0`, Emulator references Machine only;
the console tool references the Emulator only.

### A1 — `Volume`: FAT12 walk, subdirectories, extraction, boot/BPB report

Deliver `Analysis/Volume.cs` plus a directory/FAT reader beside it, built over
`DiskImageLoader.Open` → `LoadedImage` → `LogicalImage` and `ImageInfo.Bpb`/`Geometry` (never a
second container reader or BPB decoder):

- `Volume.Open(LoadedImage loaded)` (or `Volume.Open(byte[] logical, ImageInfo info)`) returns a
  `Volume` with `Report` (format, geometry, BPB fields, `BpbAgrees`, volume label, boot checksum
  and `Bootable`, FAT count/root details, flags), `Files` (the recursive `VolumeFile` tree:
  `Path`, `Name`, `Attributes`, `FirstCluster`, `Size`, `Chain`, `Deleted` excluded from the
  tree, `IsDirectory`, `IsVolumeLabel`); `ReadFile(string path)` → bytes; `ExtractTo(string
  directory, string? path = null)`; `ExtractAll(string directory)`;
- the rules of §2 Q1, with failures returned as `VolumeDiagnostic` rows (`BrokenChain`,
  `Truncated`, `Cycle`, `OutOfRange`, `BadCluster`, `BpbMissing`, `FatCountNotTwo`), never a
  hang, and a file-tree order that is deterministic (sort 8.3 names);
- boot report: raw 512-byte boot sector, `BootChecksum` computed over 256 big-endian words
  (low 16 bits), `Bootable` iff `$1234`; report `BootSectorCodeOffset`? No execution belongs
  here — no machine is booted by this slice.

**Witness `check-volume`** (new `tools/validation-harness/CheckVolume.cs`, dispatched from
`Program.cs`; its fixtures are literal C# bytes, never committed images — the #427 fixture
pattern):

1. a literal 720 KB FAT12 image with BPB fields written little-endian (`512`, `2`, `1`, `2`,
   `112`, `1440`, `$F9`, `3`, `9`, `2`, label `THE ST`) decodes exactly; `BpbAgrees` is true;
2. root entries: a volume label (`$08`) and a deleted file (`$E5`) are skipped and counted; a
   multi-cluster file `HELLO.TXT` extracts and its bytes equal the literal payload (including a
   cluster crossing); a hash of the extracted bytes equals the fixture's own hash;
3. `AUTO` (`$10`, cluster chain) contains `.` and `..` (skipped, not files) and `TEST.PRG`; a
   nested `AUTO/DATA/...` level climbs through the chain; `Files` paths are `AUTO/TEST.PRG` and
   the byte extract matches; a cycle/ancestor link is a named diagnostic, not a hang;
4. FAT12 chain rules: chains ending at `$FF8` and at `$FFF` both end; a `$FF7` link is a bad
   cluster; a free link `$000` or an out-of-range link is a broken chain; a chain shorter than
   `Size` is `Truncated`; extraction stops at `Size`; a one-byte break inserted in a FAT copy
   makes the chain broken and is reported (the chain uses the first FAT; the second copy is
   reported beside it);
5. boot report: the literal valid sector gives low-16 sum `$1234` and `Bootable = true`; flipping
   one word gives a non-`$1234` sum and `Bootable = false`; both leave the volume readable;
6. `survey`, `files` and `extract` through the CLI (§A5) return the same report/tree and write
   the exact extracted bytes; deterministic output on a second run (no timestamps, no absolute
   host path in the payload).

### A2 — the PRG parse, relocations and DRI symbols

Deliver `Analysis/PrgFile.cs` (+ relocation reader) — no machine code, a pure reader over bytes:

- parse the 28-byte header big-endian; verdict `Prg` when magic is `$601A`, `NotPrg` (or
  `PackedOrUnknown` with the observed magic) otherwise; reject files shorter than 28 bytes;
  `Header` carries `Tsize`, `Dsize`, `Bsize`, `Ssize`, `Flags`, `AbsFlag`; `Text`, `Data`,
  `Symbols`, `RelocationStream` slices; `EntryOffset = 28`;
- DRI symbols: `Ssize / 14` entries, each 14 bytes (`Name`, `Type`, `Value`, `Section` from the
  type's section bits); report all entries and the raw type word;
- relocation stream: when `AbsFlag != 0`, report "none" and no fixups; otherwise the first
  4-byte big-endian offset then the byte stream with the `1`-byte rule (§2 Q1); collect
  `Fixup(Offset)` in stream order; malformed/odd byte or out-of-range fixup is a named error;
  `ApplyRelocations(uint loadBase, byte[] image)` adds `loadBase` to each big-endian longword at
  a file offset and returns the relocated bytes plus the same fixup list; `EntryAddress(base)` =
  `base + 28`;
- the packed/protection finding stays a finding: a non-`$601A` header or bytes that look packed
  are reported as such, never "unpacked".

**Witness `check-volume` (second section) or a `CheckVolume` PRG section** — literal PRG fixture
bytes built in C#, never a real game:

1. header parse: `$601A`, `tsize`, `dsize`, `bsize`, `ssize`, `flags`, `absflag` read big-endian
   at their offsets; short/bad-magic verdicts are exact;
2. DRI symbols: literal table with TEXT, DATA and BSS section bits and an absolute/unknown row
   maps to the expected `(Name, Type, Value, Section)` list;
3. relocation stream with a run of `1` bytes between real fixups: the fixup count equals the
   independent literal count; the offset a bug would invent by treating `1` as a fixup
   (`previous + 254` or the `1`'s cursor) is **not** in the list; assert "no fixup sits 254 bytes
   after the previous one" for this fixture and assert the independent count;
4. `0` terminates; an odd byte other than `1`, an out-of-range offset, `absflag != 0` and a
   stream without a terminator are each reported with their own outcome;
5. `ApplyRelocations($080000)` gives the exact relocated longwords; `EntryAddress` and
   `base + fileOffset` addresses match; a relocated `cmpi.l`-style immediate reads the true
   address (the study's §5.2 example), not the unrelocated magic;
6. the CLI `prg` verb returns header, segments, symbols, relocations and the verdict as the
   stable JSON envelope; a packed/non-PRG fixture returns `ok:false` with the observed magic
   (or a `verdict` row — pick one contract and assert it).

### A3 — annotated disassembly, the encoder, and the annotation data

Deliver `Analysis/Disassembly/` (or `Disassembly.cs` + helpers) over `M68000.Decode` only:

- an instruction model and **operand reader over bytes** (the `Decoded` record has family/size/
  mode/register fields but no extension words; `InstructionText`'s pattern is the precedent):
  address, words (opcode + extension words), canonical text, `Family`/size/operands, annotations,
  `IsCode`. Every instruction carries its actual extension words and effective-address
  values; literals and absolute addresses print as numbers, never `<>` placeholders;
- **an encoder** (`InstructionEncoder`): the inverse for the forms the listing emits, returning
  bytes or a named refusal; it is new code in `TheST.Emulator`, not `TheST.Machine` and not S4's
  C compiler. No instruction encoder exists in the tree today (`git grep "Encode("` finds only
  media/seam encoders); S4 depends on the vocabulary this establishes, so keep it data-driven
  by family/size/EA rather than a fixture-only switch. Count `encoded`/`refused` and report the
  refusal reasons;
- **the annotation tables of §2 Q2** in `Analysis/Annotations/` (`TrapTable`,
  `HardwareRegisters`, `VectorTable`/`LowMemoryMap`, `SymbolTable` for `.sym`/`.src`); the
  formatter reads them; the tables have no logic and live in the Emulator project;
- `Disassembly.List(...)` for the annotated listing (text and structured rows); a listing row
  carries address, words, text, annotations and symbol anchors; branches/absolute operands
  print concrete addresses and known names beside them.

**Witness `check-disasm`** (new `tools/validation-harness/CheckDisasm.cs`, dispatched from
`Program.cs`; literal sample bytes built in C#):

1. a literal sample PRG/TEXT containing: `move.l #imm,d0` (long immediate extension words),
   `lea abs.l,a0` / an absolute-long operand, `move.b d0,$FFFF8800`, `trap #1` with a pushed
   GEMDOS selector, `trap #13` with an inline BIOS selector, `trap #14` with an inline XBIOS
   decimal selector, a short and a word branch, `jsr`/`bsr`, `rts`; every row's address, words
   and text are the expected literals;
2. **re-encode**: for every sample row, the encoder takes the listing's parsed instruction /
   structured form and reproduces the exact original words; `refused == 0` on the sample; the
   count of rows encoded and the count refused are printed (a census over the sample, not a
   hidden assertion); a deliberately unknown opcode/operand is refused with its reason;
3. annotation rows: a GEMDOS trap selector names the GEMDOS function, a BIOS `trap #13` inline
   selector and an XBIOS `trap #14` selector name their calls (XBIOS selector numbers are the
   decimal ones in the table, checked against a known row); `$FFFF8800`/`$FFFF8802` name the
   PSG; `$FFFF8240` names the palette; `$44E` or a literal `.sym` lookup names `_v_bas_ad`; a
   `.src` literal carries its file:line and source text; duplicate names at one address are
   both kept; the listing contains no `<label>`;
4. `.sym`/`.src` real-file row: the literal parser rows plus loading `roms/emutos-1.4/etos256uk.sym`
   (1 695 lines) and `.src` (1 705 lines) and finding `_v_bas_ad` at `$44E` with its source line
   text; a fresh worktree without `roms` fails this row by name rather than silently skipping.

### A4 — recursive traversal, relocated pointers, jump tables, function boundaries, CFG

Deliver the traversal and CFG over A3's decoder/encoder on the relocated PRG image (or an
explicit `bin` with `--base`/`--entry`):

- `Function`/`BasicBlock`/`Edge` (edges: fallthrough, branch taken/not-taken, call, return,
  jump-table); recursive worklist seeded at the entry (for a PRG, `base + 28`) and at every
  `bsr`/`jsr` target; `br`/`jmp`/`rts`/`rte` close a path; conditional branches enqueue both
  successors; invalid/illegal bytes are not followed; relocated longwords and code-pointer
  candidates in data are trial seeds, never a linear sweep of the whole file;
- jump tables: `jmp (d16,pc,d0.w)` followed by a table of `bra`/address words (and the
  long-pointer table shape), resolved into target edges; record the table address and width;
  unreadable bounds stay data/unknown and are counted;
- function recovery: entries from entry, `bsr`/`jsr`, relocated pointers and jump-table targets;
  a function known from a string or trap site must be reachable from the entry alone in the
  witness; blocks are maximal straight-line runs; coverage is counted as bytes code/data/unknown
  (sum = image bytes), never estimated from a listing length;
- `cfg` rows are deterministic: functions sorted by address, blocks and edges by address/kind.

**Witness `check-disasm` (CFG section)** — literal fixture with a known small control flow:

1. entry, two `bsr` functions, a conditional branch with both successors, a `bra` with no
   fallthrough, a `rts`, and a data word between functions: the recovered functions, blocks and
   edges are the exact expected counts and addresses; the data word is not a block;
2. a jump table behind `jmp (d16,pc,d0.w)` with three `bra` targets recovers three target edges
   and the table address; the width/bound row is asserted;
3. a function known only from a string/trap reference in its body is found by traversal from the
   entry alone; its entry address, trap/hardware annotation and string reference are in the
   graph;
4. coverage: code + data + unknown bytes equals the sample image length; the traversal does not
   decode a literal `$4E4F` inside a data string as a trap (the study's desync/byte-scan trap);
5. `cfg` through the CLI is byte-stable across two runs and names no absolute host path.

### A5 — `tools/analysis-cli`: six verbs, one JSON envelope

Deliver `tools/analysis-cli/analysis-cli.csproj` (net11.0 console, `ProjectReference` to
`TheST.Emulator` only, no packages) **and add it to `TheST.sln`** so both build rows compile it.
`Program.cs` owns argument parsing; the library owns analysis. Verbs for S3 (stable for an
agent): `survey <image>`, `files <image>`, `extract <image> --file <path|all> --out <dir>`,
`prg <file>`, `disasm <prg|bin> [--entry <addr>] [--base <addr>] [--symbols <sym|src>]
[--json|--text]`, `cfg <prg|bin> [--entry <addr>] [--base <addr>]`.

The envelope (§7.1): exactly **one JSON object on stdout** — `{"ok":true, …}` or
`{"ok":false,"error":"…","where":"…"}` — exit code 0 or 1, `--out <file>` for large payloads,
stable key order and sorting, no timestamps, no absolute host paths, no prose lines on stdout.
Put `Cli.Run(string[] args, TextWriter stdout)` behind `Program.cs` so the harness can call the
verbs in-process on literal temp fixtures in `TMPDIR`; `extract` writes files and returns the
same tree the library reports. A CLI failure is an `ok:false` object on stdout and exit 1, not
a stack trace.

Add `check-volume` and `check-disasm` cases to `Program.cs` beside `check-debugger`; add two
rows to `scripts/validate.sh` after the #427 debugger row (before the address-select block),
using each check's own `grep -c` pattern (`^  ok  ` if they print two spaces like
`check-debugger`, `   ok ` if three like `check-loader`); the gate label quotes the actual
counts after the last edit to each check, never an arithmetic target. Debug and Release builds
must both be green (the CLI project is in the solution and compiled in both).

## §4 — The bar to reproduce

| witness | reading on `898b2c0c` (re-taken in this session) |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 errors (and 0 warnings under `TreatWarningsAsErrors`); the CLI project is in the solution |
| `check-loader` | PASS, **120 `   ok `** rows — the existing five readers/BPB/root are not broken |
| `check-debugger` | PASS, **36 `  ok  `** rows — S2's views and ledger stay green |
| `check-machine-api` | PASS, **33 `  ok  `** rows — S1 stays green |
| `scripts/check-layers.sh` | PASS — **16 `   ok `** rows, Host → Emulator → Machine, no edge up, no web stack below the Host |
| `check-volume` | **PASS, rows = its own printed `ok` count** — literal FAT12 (BPB little-endian, root/deleted/volume skip, subdirectory climb, multi-cluster extraction, `$FF8`/`$FFF`/`$FF7`/broken chain/cycle/truncated, boot `$1234` verdict); PRG parse (header, DRI symbols, relocation `1`-byte rule, independent count, no fixup at `+254`, apply base, `absflag`); CLI `survey/files/extract/prg` envelope |
| `check-disasm` | **PASS, rows = its own printed `ok` count** — literal sample listing re-encodes exactly, **refused 0**, annotation rows (trap selectors, hardware, vectors, `.sym`/`.src`); recursive CFG rows (functions/blocks/edges, jump table, string-known function found from entry, coverage, no `$4E4F`-in-data trap); CLI `disasm/cfg` stable |
| `scripts/validate.sh` (last graded tree: `b848656c` on #427, stamp `runs/20261219T190039Z`) | PASS — G8 **7.15 ms** of 20.03 (budget 7.50, desktop 6.42), n 1329, 38 572.2 pops/frame; boot desktop **939**; G1/G2 on EmuTOS's own trace 6 255 506 words identical; `check-scu-trace`/`check-mfp-trace` PASS. S3's gate must be **PASS** on a clean tree with the two new rows and the same fold/desktop readings; quote its own stamp and counts. |
| fold constants (`scripts/cpu-shape-check.sh:443–449`) | colour `EXPECT_DIGEST=6b42ff6e`, `EXPECT_STREAM=859b4816`, `EXPECT_DESKTOP=939`; mono `bba91c42` / `1bcfebfc` / `929` — **the pair and the desktop must come back unchanged** (S3 is outside the machine path; no bless is owed). Run `scripts/cpu-shape-check.sh <parent>` and quote its five verdicts; if a pair moves, stop and take the bless path, do not cut constants. |

The bar for this ticket: **both new checks green (and able to fail on a broken fixture), the full
`validate.sh` green, both builds and layers green, and the folds/desktop/traces unmoved against
the constants.** A G8 read on a quiet box with `pops_per_frame` identical is the record's line;
the gate must run alone, with its own `TMPDIR`, on a committed clean tree.

## §5 — Traps

1. **The BPB is little-endian and the PRG is big-endian.** `DiskImageLoader.DecodeBpb` already
   decodes the BPB at `$0B`–`$1D`; FAT12's packed entries and directory cluster/size/date fields
   are little-endian as well; the PRG header, the relocation stream and instruction words are
   big-endian. Keep two readers; a single endian helper corrupts one of them silently.
2. **The `1` byte in the relocation stream advances the cursor by 254 bytes and fixes nothing.**
   Treating it as a fixup invents a longword at the cursor or at `previous + 254`; the study's
   [143] names the corruption. The fixture must contain a run of `1` bytes and the check must
   assert the independent count and the absence of the bogus `+254` fixup. `0` ends; odd != 1 is
   malformed; offsets are file offsets (bound fixups inside TEXT+DATA, not header/stream/EOF).
3. **The root directory is fixed; subdirectories are FAT chains.** `ImageInfo.RootEntries` is
   only the root table; a `$10` entry's first cluster is a chain of whole clusters, `.` and `..`
   begin every subdir and are skipped as files (never recursed as children), `$00` ends a
   directory, `$E5` is deleted, `$08` is a volume label, `$0F` is a VFAT slot. Walk with a visited
   set; a cycle is a diagnostic, not a loop; EOC is `$FF8`–`$FFF`, `$FF7` is bad, `$000` and
   out-of-range are broken.
4. **TOS's `Getbpb` ignores `nfats`; the loader uses `FatCount`.** The study §3.1 notes the
   ST's `Getbpb` bakes two FATs in (`fatrec` is the second FAT), while `DiskImageLoader.cs:501`
   places the root at `ReservedSectors + FatCount * SectorsPerFat`. Use the existing loader's
   fields/root rule for a normal 2-FAT volume and report `FatCount != 2` as a volume flag; do
   not silently reshape a disk. The standard literal fixture has `FatCount = 2`.
5. **There is no instruction encoder in the tree; `InstructionText` is one-way and bound to a
   live `MachineView`.** `M68000.Decode` is decode-only (`Decoded` has no extension words);
   `InstructionText.Format` needs `MachineView`, knows no labels/annotations and has 74 family
   cases. Do not try to reuse it offline or to widen `M68000`'s public surface (`check-cpu-surface`
   / `check-decode-golden` pin that). Build the operand reader and encoder in
   `TheST.Emulator.Analysis.Disassembly`; `M68000.Decode` stays the single decoder.
6. **Annotation tables are Emulator data, not Machine knowledge.** `TheST.Machine` may not know
   TOS, traps, FAT, or the word "disassembly" (`scripts/check-layers.sh`'s purity and dependency
   rows). Put `TrapTable`/`HardwareRegisters`/`VectorTable`/`SymbolTable` beside the disassembler
   under `TheST.Emulator/Analysis/Annotations/`, pure data and lookups. XBIOS selectors are
   decimal in TOS docs (format hex only at output); the selector's place differs: GEMDOS pushed
   word before `trap #1`, BIOS/XBIOS inline word after `trap #13/#14`, AES/VDI opcode in `d0.w`.
   A single "next word is the selector" rule mismarks one family.
7. **A linear sweep is not the truth.** Recursive traversal from the entry, `bsr`/`jsr` targets,
   relocated longwords and jump tables (`jmp (d16,pc,d0.w)` + `bra`/address table) only; a
   desynced sweep swallows real instructions and a byte scan over-counts `$4E4F` inside data
   strings (the study §5.2). Count coverage as bytes code/data/unknown (sum == image bytes), and
   keep the witness's data word and a literal `$4E4F` string out of the code graph.
8. **Fixtures are literals in the check, never committed disks or PRGs.** The owner's images
   are the manual acceptance run outside the tree; `check-volume`/`check-disasm` build their
   BPB/FAT/directories/PRG bytes in C# (the #427 `CheckDebugger.cs` precedent), with no binary
   file added to the repo and no new package. `TheST.Emulator` must stay `net11.0` with no
   package (`System.Text.Json` is in the framework; stable key order via explicit writing is the
   safest) and `TreatWarningsAsErrors` is on.
9. **EmuTOS `.sym` and `.src` are line-aligned and carry duplicates.** `.sym` is 1 695 lines
   (`0xADDR TYPE NAME`); `.src` is 1 705 lines, line N describing line N of the `.sym`, columns
   `<file>:<line>` and the source text after the name (spaces and `~`/`-` markers included).
   Skip `#`; keep both `_memvalid` and `memvalid` at `$420`; parse only the first three fields
   for the symbol key and keep the rest of the line intact; a fresh worktree has no `roms/`
   until §0's `cp -a /opt/data/the-st/roms/. roms/` — a missing file must fail by name, not
   silently skip the row.
10. **The console tool is its own project and must be in the solution.** `tools/analysis-cli`
    does not exist; only `validation-harness` is in `TheST.sln`. Create the csproj (net11.0,
    `ProjectReference` to `TheST.Emulator`, no package), add it to `TheST.sln` so Debug/Release
    build rows compile it, and keep stdout to one JSON object (errors `{"ok":false,...}`, exit
    1); no timestamps, no absolute host paths, deterministic sorting. `check-layers.sh` allows
    tools → Emulator; a product project referencing a tool is forbidden.
11. **Two row styles, two greps.** `check-loader` prints `   ok ` (three spaces, 120 rows) and
    `check-debugger`/`check-machine-api` print `  ok  ` (two spaces, 36 and 33 rows). Choose
    one style for the new checks, use matching `grep -c` in the `validate.sh` rows, and quote
    the count from the check's own final run after every edit to the check file; an arithmetic
    target or a stale count in the gate label is the recurring docs defect.
12. **A green gate is a clean committed tree, alone.** Build both configurations first; run
    `scripts/validate.sh` with its own `TMPDIR` on a quiet box (a sibling's harness or a parallel
    build reds G8 and file-locks the builds); keep the stdout in a scratch file; commit code
    first, stash docs (`git stash push -u -- docs/handoffs/` only if the sibling stack is quiet,
    or diff/patch per the gate rule), run the gate, then write the after-record. Fetch again
    before the merge and re-read `origin/main` — a sibling's #434 work may have landed.

## §6 — Reading list

- **#428** (this ticket's question/deliver/witness) and **#425** (the S1–S6 map; S3 is blocked
  by S1 only).
- **`design/analysis-toolchain.md`** §4.2 (the pipeline table), §5.2–5.3 (the reversible C's
  types/tiers; the encoder vocabulary S4 will extend), §7.1 (the console envelope and verbs),
  §9 (`check-volume`, `check-disasm`), §11 (slices).
- **`research/st-disk-image-analysis.md`** §2 (layers), §3.1–3.5 (containers, boot checksum,
  FAT12, subdirectories, PRG header, `1`-byte relocation rule, DRI symbols, unpack-first), §4
  (loading phases), §5.2–5.6 (recursive disassembly, desync and byte-scan traps, relocation
  before listing, annotation anchors, naming evidence), §8.3 (what is missing), §10 (slices),
  and references [142], [143], [144], [149], [150], [153], [175], [177].
- **Existing Emulator surface**: `src/TheST.Emulator/Media/{ImageFormat.cs,DiskImageLoader.cs,
  MediaStore.cs}` (`BpbInfo`, `DirectoryEntry`, `ImageInfo`, `DecodeBpb`, `LogicalImage`,
  `LoadedImage`); `src/TheST.Emulator/Debugger/{InstructionText.cs,MemoryView.cs};`
  `src/TheST.Emulator/Media` five readers (`StReader`, `MsaReader`, `DimReader`, `StxReader`,
  `SttReader`).
- **Decoder**: `src/TheST.Machine/Cpu/M68000.Decode.cs` (`Family`, `Decoded`, `Decode.TryDecode`);
  `tests/680x0/decode-golden.txt`; `scripts/check-decode-golden` row in `scripts/validate.sh`.
- **Fixtures and harness**: `tools/validation-harness/CheckDebugger.cs` (literal 720 KB FAT12
  fixture, BPB, directory, PRG header, boot checksum), `CheckLoader.cs`, `Program.cs`;
  `scripts/make-tos-disk.py`; `scripts/validate.sh` lines 443–466; `scripts/check-layers.sh`.
- **Symbols**: `roms/emutos-1.4/etos256uk.sym` (1 695 lines, `_v_bas_ad` at `0x44e`),
  `etos256uk.src` (1 705 lines, header lines 1–8), `roms/emutos-1.4/emutos-src-1.4.tar.gz`
  (EmuTOS source for any trap selector lookup); `research/keyboard-layouts.md` is not this
  ticket's.
- **After landing**: write the after-record per the `the-st-handoffs` skill; the next slice is
  **S4 #429** (blocked by #428) — check whether a sibling filed its brief before writing one;
  #430/#431 remain on the #425 map, and #434 is the separate defect sitting.
