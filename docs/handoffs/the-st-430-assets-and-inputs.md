# #430 — S5: assets and inputs — screens, sprites, palettes, sounds, and the key map

**Session brief, written 2026-12-20 on the owner's host (WSL) after #429 S4 landed.** Readings taken on
`1f242176` (the S4 code commit off `origin/main` `e3e80ce4`; the docs commit adds this file and the
record only). Ticket **#430** is open, unblocked (by #427, landed), and the next slice of #425 on the
map: S1 #426, S2 #427, S3 #428 and S4 #429 have landed. Parallel alternatives: **#442** (S7, the Atari ST
standard library part 1 — the TOS call and machine-register catalogue, unblocked, added to the map
2026-12-20) or **#431** (S6, the agent's kit — blocked by
S5); **#447** (S9, the metal in reversible C — EmuTOS decompiled, named, verified and shipped for
stepping) waits on S6. **#441** (reversible assembly project) is a candidate **deferred by the owner**:
do not start it.

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 430-assets-and-inputs /opt/data/the-st-wt/430-assets-and-inputs origin/main
cd /opt/data/the-st-wt/430-assets-and-inputs

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-430
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-loader | grep -c '   ok '      # 120
$H check-debugger | grep -c '^  ok  '   # 36
$H check-volume | grep -c '^  ok  '     # 60
$H check-disasm | grep -c '^  ok  '     # 50
$H check-reversec | grep -c '^  ok  '   # 40
bash scripts/check-layers.sh | grep -c '   ok ' # 16
```

`TheST.Emulator.Analysis.Assets` and `TheST.Emulator.Analysis.Inputs` do not exist yet; the CLI carries
the eight verbs of S3/S4 (`survey`, `files`, `extract`, `prg`, `disasm`, `cfg`, `decompile`, `compile`)
and no `assets`/`keys` verb; no `check-assets` / `check-input-map` exists. The numbers above were taken
on `1f242176`; re-take them on the tip you cut the worktree from.

## §1 — what the tree hands you

| the tree today | where |
|---|---|
| **The volume and program readers** (S3): `Volume` (FAT12 walk, extraction, diagnostics), `PrgFile` (header, TEXT/DATA slices, DRI symbols, relocation stream, `ApplyRelocations`), `ControlFlow.Build` (`Cfg` with `Functions` — each with `Annotations` and `Strings` — `Blocks`, `Edges`, `JumpTables`, `Coverage`), `InstructionEncoder`/`InstructionReader`, `Annotator` + `Annotations/{TrapTable,HardwareRegisters,VectorTable,LowMemoryMap,SymbolTable}.cs`. | `src/TheST.Emulator/Analysis/` |
| **The reversible C** (S4, #429): `Analysis/ReverseC/` (`Decompiler.Decompile(prg, base)`, `Compiler.Compile(project)`, `RoundTrip.Verify`, `Manifest`, `ProjectDocument` JSON); CLI `decompile <prg> [--base]` and `compile --verify <project>`; `check-reversec` (40 rows). | `src/TheST.Emulator/Analysis/ReverseC/`, `Cli.cs`, `tools/validation-harness/CheckReverseC.cs` |
| **The live views** (S2, #427): `TheST.Emulator.Debugger.{VideoView, InputView, DiskView, MemoryView, CpuView}`, owned by `MachineDebugger` (`RunTo`, `StopWhen`, the observation loop). `VideoView`: `CommittedFrame` (`FrameSnapshot?`), `Palette(i)` (the latches), `Palettes`, `DecodePlanar(uint? screenBase = null)` -> `DecodedFrame` (`IndexAt(x, y)`), `Raster`/`Mode`. `MemoryView.ScreenBase` = `PeekLong($44E)` (`VideoBaseAddress`), dumps and search. | `src/TheST.Emulator/Debugger/` |
| **The committed frame**: `FrameSnapshot` and `FrameSnapshotProjection` (the reference the palette/decode is compared against). | `src/TheST.Emulator/View/FrameSnapshot.cs` |
| **The input ledger** (S2): `InputView` (ACIA registers + `InputLedger`: `InputByte` with `ReadingPc`, `InputRead(Instant, Pc, Value)`, `VectorInstall(Instant, Address, Value, Pc, Bytes)`), the keyboard ACIA records. | `src/TheST.Emulator/Debugger/InputView.cs` |
| **The sound records**: the Machine's channel `Channels.PsgRegisters = 0x4B` ("PSG registers"), `Channels.PsgEnvelope = 0x4C`; the Sound chip's record channel is read through the machine view (`MachineView`) — find its accessor and record shape first (`grep -rn 'PsgRegisters\|Records(' src/TheST.Machine`); `Audio/` has `PcmRing`, `BlockResampler`, `DriveSoundDetector` for the host's playback, not an analysis writer. | `src/TheST.Machine/Channels.cs`, `MachineView.cs`, `src/TheST.Emulator/Audio/` |
| **The host's input path**: `Input/KeyResolver.cs`, `KeyboardLayouts.cs`, `KeyboardGrid.cs`, `KeyboardPositions.cs`; the harness `boot --type <text> --type-frame <n>` posts characters (`BootCommand.cs`, `ResolveTyped`), the IKBD controller chip answers `ReceiveByte(byte, at)`. Use the host's existing path (the ticket's rule), not a new injector. | `src/TheST.Emulator/Input/`, `src/TheST.Emulator/Host/`, `tools/validation-harness/BootCommand.cs`, `CheckControllers.cs` |
| **The CLI envelope** (`Cli.Run(args, TextWriter)` callable in-process): one JSON object, stable keys, no timestamps/host paths, exit 0/1, `--out <file>` payload except `extract --out <dir>`; the S4 verbs show the pattern (`DecompileVerb`, `CompileVerb`). | `src/TheST.Emulator/Analysis/Cli.cs` |
| **The layer rules**: `TheST.Emulator` references `TheST.Machine` only; the CLI references `TheST.Emulator` only; no package, net11.0; `System.IO.Compression` is in the framework (for the PNG writer). | `scripts/check-layers.sh`, `TheST.Emulator.csproj` |

## §2 — the ticket's two questions (read `design/analysis-toolchain.md` §6 first; settle, then build)

### Q1 — the renderers' rules

The study `research/st-disk-image-analysis.md` §6.1–§6.2 gives the facts the design leans on: ST
bitmaps are four bitplanes, **word-interleaved on screen** (plane word 0, 1, 2, 3 then the next 16
pixels, 32 000 bytes for a 320×200 16-colour screen); assets are often stored as four **contiguous**
planes; plane 0 is the least significant bit of the colour index. A palette word is the ST `$0RGB`
(3 bits per channel, read from the latches as the machine holds it) beside the STE 12-bit word
(4 bits per channel); the design asks the two side by side and the decode to say which one it is
showing. A masked sprite inserts its mask field **ahead** of the four plane fields of every group
(five fields per group, a set mask bit = transparent); sprites and tiles come in several widths and
heights — name the grid and the field layout as data. The station's committed `FrameSnapshot` is the
reference: the palette the decode uses must equal the committed frame's palette at the frozen instant,
and the planar decode must match the committed frame pixel for pixel (the check can compare
`DecodedFrame.IndexAt` against the snapshot).

Decide and write down: the palette word rule (`$0RGB` vs STE 12-bit, and how the 3-bit word is
expanded to 8-bit RGB for the PNG), the source priority (video base from `MemoryView.ScreenBase`, screen
geometry from the mode/raster, palette from `VideoView.Palette(i)` — never by scanning the file), and
the sprite/tile grid shape.

### Q2 — the sound capture

The design (§6) fixes the reference: the **YM2149 register-write capture per frame from the Sound chip's
own records** (`Channels.PsgRegisters`, `Channels.PsgEnvelope`), frames cut at the **video frame
boundaries**; the SNDH wrap of an *unmodified* driver: three `bra.w` entry branches at offsets 0 (init,
subtune in `d0.w`), 4 (exit), 8 (play), `'SNDH'` at 12, then tags and the player's code, big-endian;
the STE DMA path is noted in the design (the DMA sound block) — read the design's wording before
choosing its scope for this slice. The witness is "the first N frames of PSG writes equal a known-good
player's" — build that known-good player as a literal fixture in the check (or capture a short
deterministic driver's registers), never a committed tune.

Decide: the record shape you read from the view, the frame-cut rule (which instant opens a frame), and
whether the STE DMA path lands in this slice or is recorded as a limitation with a ticket.

## §3 — the ticket's asks, in order

Put the library under `src/TheST.Emulator/Analysis/Assets/` (`TheST.Emulator.Analysis.Assets`) and
`Analysis/Inputs/` (`TheST.Emulator.Analysis.Inputs`); no new package, net11.0; Emulator references
Machine only, CLI references Emulator only. Every decoder has its own round-trip row; build literal
fixtures in C# (a tiny planar picture with a small known palette, a masked sprite grid, a short PSG
write script) — no committed game, disk image or tune.

### A1 — planar screen and palette decode (the screen)

Decode a planar screen from the view (`view.Memory` at the screen base, `view.Video.Palette(i)` for the
latches) into a pixel-index grid + RGB colours; ST `$0RGB` and STE 12-bit words side by side; the
committed frame (`FrameSnapshot`) is the reference the decode is compared against. The screen's pixel
coordinates, width/height and planar stride are data, not constants buried in a loop.

### A2 — masked sprites and tiles, and the own PNG writer

Decode a masked sprite set and a tile set from a literal fixture (mask field ahead of the planes; a set
bit = transparent; plane 0 = LSB); a typed data structure the agent names. The PNG writer is ours over
`System.IO.Compression` (the shared framework's DEFLATE — no package): one metadata block holds the first
word and the palette (and the size/shape the reader needs) so **`binary -> PNG -> binary` returns the
identical bytes** for a fixture picture; the PNG is readable by an image viewer too (valid IHDR/IDAT/IEND
and a text chunk or private chunk for the metadata).

### A3 — the YM2149 register-write capture per frame, the SNDH wrap, the RSC reader

Read the Sound chip's own records from the view; cut frames at video frame boundaries; a capture type
(frame index -> register writes) that a check compares against a literal known-good script. The SNDH
wrap writes the header and entry branches over a driver's bytes (a literal fixture driver) and reads
back identically apart from the header. The RSC reader: GEM resource files (the ST's resource
container: object tree, strings, bitmaps) — read `research/st-disk-image-analysis.md` §6.4 for its facts
before you write a single struct; if the study carries no RSC facts, say so in the record and scope the
reader to what the format's own header bytes prove, with a fixture.

### A4 — the input map (the keyboard ACIA ledger with the reading PC)

From the live `InputView` ledger and the machine view: each byte received on the keyboard ACIA with its
instant and the PC that read it (`InputRead.Pc`), the vector installs (`VectorInstall`), and the
deterministic injection: one scancode/make-break pair at a time through the host's existing input path
(the same path `boot --type` uses — `KeyboardLayouts`/`KeyResolver` resolve a character to key
positions; the IKBD chip's `ReceiveByte` is what the fixture check can drive without a host), and each
state change attributed to the handler that read it. The witness: one injected scancode changes the
state and is attributed to its reading PC; the uninjected run's frame equals the injected run's up to
the key.

### A5 — CLI verbs and witnesses

Add `assets` (decoded assets: screen/palette, sprites/tiles, PNG round trip, RSC) and `keys` (the input
map) to `Cli` — same envelope, `--out` works, stable keys, no host paths — and the new
**`check-assets`** and **`check-input-map`** harness checks (`tools/validation-harness/CheckAssets.cs`,
`CheckInputMap.cs`, dispatched from `Program.cs`), each with its own printed `  ok  ` count, plus
`scripts/validate.sh` rows after the #429 reversec row.

## §4 — the bar to reproduce

| witness | reading on `1f242176` |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors |
| `check-loader` | 120 `   ok ` |
| `check-debugger` | 36 `  ok  ` |
| `check-machine-api` | 33 `  ok  ` |
| `check-volume` | 60 `  ok  ` |
| `check-disasm` | 50 `  ok  ` |
| `check-reversec` | 40 `  ok  ` |
| `scripts/check-layers.sh` | 16 `   ok ` |
| `check-assets`, `check-input-map` | new PASS, rows = their own printed `ok` counts |

S5 is analysis-only for the machine: `TheST.Machine` must not move (the owner's ruling of 2026-12-20 on
#429: no runtime code of the machine moved, so the full gate and the shape check are not owed; prove it
the same way — `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` identical to the base's, and
`git diff --stat <base> HEAD -- src/TheST.Emulator ':!src/TheST.Emulator/Analysis'` empty — unless S5
finds it must touch the machine; then say so and run the gate). If the CLI's `assets`/`keys` need a host
input path change, name the file and keep it inside `TheST.Emulator/Input` or `Host`.

## §5 — traps

1. **Bitplanes are word-interleaved on screen** (plane word 0..3 then the next 16 pixels) while many
   assets are stored as four *contiguous* planes; getting the plane order wrong scrambles colours but
   not shapes — verify the palette separately against the committed frame's latches. The decode must
   say which layout it read.
2. **The palette has two machines**: the ST `$0RGB` 3-bit-per-channel word and the STE 12-bit word; the
   latches return what the machine holds (`VideoView.Palette(i)`), and the committed frame is the
   reference, not a list of colours in a header.
3. **The YM2149 capture comes from the Sound chip's own records** (`Channels.PsgRegisters` /
   `PsgEnvelope`), cut at video-frame boundaries; do not re-read the machine's memory to reconstruct
   writes — the register channel is the record of what was written.
4. **The input path is the host's**: `boot --type` resolves characters through `KeyboardLayouts` /
   `KeyResolver` into key positions and the IKBD controller chip's `ReceiveByte`; the check drives the
   same path, never a second injector.
5. **The PNG is ours, no package**: `System.IO.Compression` is the shared framework's DEFLATE; the
   metadata block (first word + palette, plus the shape) is what makes `binary -> PNG -> binary`
   byte-identical — a PNG without it decodes to pixels, not to the original bytes.
6. **No committed assets of the owner's**: every fixture is a literal in C# (as `CheckDisasm` /
   `CheckReverseC` build theirs); the images and the tunes stay the owner's own.
7. **`check-layers.sh`** grades the layering; the CLI project references `TheST.Emulator` only.

## §6 — reading list

- **#430** (this ticket's question/deliver/witness), **#425** (the map; S5's row), **#427** (the views
  and the sector ledger), **#429** and its after-record (`docs/handoffs/the-st-429-after-reversible-c.md`).
- **`design/analysis-toolchain.md` §6** (assets and inputs: screen and palette, sprites and tiles, the
  PNG writer, sound, inputs), **§7** (the kit and the agent's process), **§9** (`check-assets`,
  `check-input-map`), **§10** (what is still open), **§11** (the slices).
- **`research/st-disk-image-analysis.md` §6** (assets: planar screen and palette, masked sprites, tiles,
  the picture formats, sound drivers and SNDH, the resource containers) and **§5.3** (annotation
  families: traps, hardware registers, low-memory vectors).
- **The S2/S3/S4 surface**: `src/TheST.Emulator/Debugger/{VideoView,InputView,MachineDebugger,MemoryView}.cs`,
  `src/TheST.Emulator/View/FrameSnapshot.cs`, `src/TheST.Machine/{Channels,MachineView}.cs` (the PSG
  record channel), `src/TheST.Emulator/Input/*.cs`,
  `src/TheST.Emulator/Analysis/{Cli.cs,Annotations/*,Disassembly/*}`,
  `src/TheST.Emulator/Analysis/ReverseC/` (the S4 pattern for the library, manifest and CLI verbs),
  `tools/validation-harness/{CheckDisasm.cs,CheckReverseC.cs,CheckControllers.cs,BootCommand.cs}`.
- **After landing**: write the after-record per the `the-st-handoffs` skill; the next slice is **S6
  #431** (the agent's kit and the seam's debugger wire) or **#442 (S7)** — check whether a sibling filed
  a brief first (`ls -lt docs/handoffs/*.md | head`, `git log --oneline origin/main -3`).
