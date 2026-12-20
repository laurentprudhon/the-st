# #430 — after-record: assets and inputs — screens, sprites, palettes, sounds, PNG, SNDH, RSC and the key map

Written 2026-12-20 on the owner's host (WSL), off `origin/main` at `80c14286` (the #440 merge and its
after-record). Branch `430-assets-and-inputs`; code commit **`a015e887`**; the record, the closing
brief, the #431 successor brief and the two design pointers are the docs commit that follows it;
merged as the `Merge #430` commit (PR in the same sitting). S5 of #425; S1 #426, S2 #427, S3 #428 and
S4 #429 had landed.

## What landed — `a015e887`

- **`TheST.Emulator.Analysis.Assets`** (`src/TheST.Emulator/Analysis/Assets/`):
  - `Palette.cs` — the ST `$0RGB` word (3 bits a channel) beside the STE 12-bit word (4 bits a
    channel), an entry's 8-bit expansions (the machine's painted word: nibble × 17; the ST word: each
    3-bit channel × 255 / 7), and the source constructors `FromLatches` (the Shifter's latches: ST
    word stored, rotated word painted — a `$0777` latch paints `$0EEE`), `FromStWords`,
    `FromSteWords`, `MachineDefault16`.
  - `PlanarScreen.cs` — `PlanarGeometry` (width, height, planes, layout as data), word-interleaved
    and contiguous-plane decode/encode (`PlanarScreen.Decode`/`Encode`), `PlanarImage` (index grid,
    palette, `IndexAt`/`ColourAt`/`ToBytes`), and `FromView(VideoView, MemoryView, base?)` reading
    the screen at `MemoryView.ScreenBase` (`$44E`) and the 16 latches (`VideoView.Palette`).
  - `Sprites.cs` — `MaskedSprite`/`MaskedSpriteSet`/`MaskedSprites` (16-pixel groups, five 16-bit
    fields a group — mask first, plane 0 the LSB, a set mask bit transparent) and `Tile`/`TileSet`/
    `Tiles` (consecutive planar tiles, either layout), each with its round trip.
  - `Png.cs` — `PictureAsset` (binary: first word + palette words + planar bytes) and `Png`, our
    indexed-8-bit writer/reader over `System.IO.Compression` (no package): signature, IHDR, PLTE
    from the palette's painted colours, a `tEXt` chunk (`the-st`) holding the first word, the palette
    and the geometry, IDAT (zlib, filter 0), IEND, CRC-32 on every chunk; the reader validates CRCs,
    inflates and unfilters (filters 0–4).
  - `PsgCapture.cs` — `PsgWrite`/`PsgFrame`/`PsgCapture` and `PsgRecorder`: the recorder observes
    `Wires.Bus` at every batch boundary, decodes the PSG page `$FF8800–$FF88FF` with the chip's own
    lane rule (byte cycle in the low lane, word cycle high byte) and cuts frames at `Ticks.Frame`
    (641 024 ticks; frame `f` opens at `f × Ticks.Frame`); selects and ignored writes are counted.
  - `Sndh.cs` — `Sndh.Wrap`/`Sndh.Read`: three `bra.w` entry branches at offsets 0/4/8, `'SNDH'` at
    12, tags framed `ID + big-endian 32-bit length + data` (padded to even) closed by `'HDNS'` + 0,
    then the unmodified driver; `Read` resolves the entries relative to the code and returns the
    tags and the driver's bytes.
  - `Rsc.cs` — `RscHeader` (36 bytes, 18 big-endian words in EmuTOS 1.4 `include/rsdefs.h`'s
    field order: `vrsn, object, tedinfo, iconblk, bitblk, frstr, string, imdata, frimg, trindex,
    nobs, ntree, nted, nib, nbb, nstring, nimages, rssize`), `RscObject` (24 bytes), `RscBitBlock`
    (14 bytes + `bi_wb × bi_hl` data), `RscFile.Read` (header, trees via `trindex` ending at LASTOB,
    strings via `frstr` and string-type `ob_spec`s, BITBLK descriptors and bytes; old-format
    `rssize == file length` enforced, `NEW_FORMAT_RSC` `0x0004` and its long size read as
    `aes/gemrslib.c`'s `rs_readit` does) and `RscFile.Write` (draft.c's canonical layout for a
    model with no TEDINFO/ICONBLK/free images).
- **`TheST.Emulator.Analysis.Inputs`** (`src/TheST.Emulator/Analysis/Inputs/`):
  - `InputMap.cs` — `InputKeyMap.FromLedger(InputLedger)` → bytes with `ReadAt`/`ReadingPc`, reads,
    vector installs, and handlers grouped by reading PC (count, first/last instant, values);
    `KeyInjection.Resolve/Post/Type/Scancode` through `KeyResolver` and `Controllers.Press/Release`
    — the host's existing path (`boot --type`'s), no second injector.
- **CLI** (`Analysis/Assets/AssetsCli.cs`, `Analysis/Inputs/KeysCli.cs`, `Analysis/Cli.cs`):
  `assets screen|sprite|tile|sndh|rsc` and `keys <rom> [--frames N] [--type <text> --type-frame F
  --layouts <file> --layout <id>|--image <name>]`, same envelope (`ok`, `verb`, `asset`), `--out`
  works, byte-stable payloads, no host paths; `assets screen ... --png <file>` writes and verifies
  the PNG round trip, `assets sndh ... --write <file>` writes the SNDH image.
- **`Debugger/MachineDebugger.cs`** — the one edit outside `Analysis/`: a vector install's value is
  read at its write's **release** boundary (the bus cycle's `0x8000` record) rather than its
  assertion boundary. Before, a long write's two word cycles both read the cell before the store
  landed (the fixture's `$118 = $00003000` recorded `0` twice). `check-debugger` stays 36 `ok`.
  No machine code moved.
- **Harness** (`tools/validation-harness/CheckAssets.cs`, `CheckInputMap.cs`, `Program.cs`,
  `scripts/validate.sh`): `check-assets` **54 `ok` rows** and `check-input-map` **26 `ok` rows**,
  dispatched and added to the gate after the #429 reversec row.

## The rules settled (the brief's Q1 and Q2)

- **Palette word rule.** The latch holds the ST `$0RGB` word as the guest wrote it (3 bits a
  channel: R bits 8–10, G 4–6, B 0–2); the machine paints the rotated word (`Rotate(latch) & $0FFF`,
  the STE 12-bit word: 4 bits a channel), and a `$0777` latch paints `$0EEE`. `PaletteEntry` carries
  both words; `Colour` expands the painted 12-bit word (nibble × 17 — the frame wire's own
  arithmetic) and `StColour` the ST 3-bit fields (v × 255 / 7).
- **Source priority.** Video base from `MemoryView.ScreenBase` (`$44E`; an explicit base can be
  passed for a fixture), geometry from the Shifter's mode (`VideoView.Mode`: low 320 × 200 × 4,
  medium 640 × 200 × 2, mono 640 × 400 × 1), palette from the latches `VideoView.Palette(i)`,
  layout word-interleaved — never a scan of the file. The committed frame (`FrameSnapshot`, through
  `FrameSnapshotProjection.Of`) is the reference: the decode matches it pixel for pixel at face
  column `112 + 2x` and row `FaceRow(63 + y)` = `ceil((63 + y) × 758 / 313 − 0.5)` in low res.
- **Sprite/tile grid shape.** A masked sprite is rows of 16-pixel groups, each group five
  big-endian 16-bit fields — mask, plane 0, plane 1, plane 2, plane 3; a set mask bit is
  transparent (index recorded 0); plane 0 is the LSB. A tile set is consecutive planar images of one
  `PlanarGeometry` (either layout).
- **Sound record and frame cut.** The YM2149 register writes are read from the machine's **shared
  bus wire** (`Wires.Bus`) — one record of every write the guest makes — decoded on the PSG page
  with the chip's lane rule (`Sound.Register`'s own). This is the design's own reading (§3.2's
  table: Sound `SelectedRegister`/`Psg(0..15)` are "wire `bus` … channel added `Channels.PsgRegisters`
  (0x4B)"; the paragraph after it says writing anchors is the finding's follow-up and a folded
  record moves the pair). `Channels.PsgRegisters`/`PsgEnvelope` have **no writer today**
  (`grep -rn PsgRegisters src/` hits only `Channels.cs`), and the machine's own comment says the
  writes are "visible only on the shared bus wire today" — the brief's §1/trap "read the Sound
  chip's own records from the view" is corrected here to the record that exists: the bus wire.
  Frames are cut at `Ticks.Frame` = 641 024 ticks (313 × 2 048), frame `f` opening at `f × 641 024`.
- **STE DMA path.** Not taken in this slice: #430's Deliver names the YM2149 capture and the SNDH
  wrap only, while the design's §6 bullet also names the STE DMA path — filed as **#450** and
  pointed to from §6.
- **RSC scope.** `research/st-disk-image-analysis.md` §6.4 carries one sentence and no format facts
  ("GEM applications keep menus, dialogs and strings in a separate `.RSC` resource file"); the
  reader is grounded in EmuTOS 1.4's own `include/rsdefs.h`, `aes/gemrslib.c` and `tools/draft.c`
  instead, scoped in the type's comment (TEDINFO/ICONBLK counted from the header, not decoded;
  `Write` emits the canonical layout for a model without them). Verified against EmuTOS 1.4's own
  `gem.rsc` (3 trees, 66 objects, 15 free strings, 3 bitblks, 4 158 bytes through the CLI `assets
  rsc`) and `desk/icon.rsc` (2 trees, 16 objects, 4 616 bytes).

## The witness can fail

- `check-assets`: mutating the palette expectation (`second.Ste12Bit == 0x0EEE` → `0x0EEF`) printed
  **53 `ok`, 1 `FAIL`**, exit 1; restored, **54 `ok`, PASS** exit 0.
- `check-input-map`: mutating the literal ledger's read instant (`ReadAt == 150` → `151`) printed
  **25 `ok`, 1 `FAIL`**, exit 1; restored, **26 `ok`, PASS** exit 0.

## Witnesses

| witness | on `80c14286` (base) | on `a015e887` (clean tree) |
|---|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors | **0 warnings, 0 errors** |
| `check-assets` | did not exist | **PASS — 54 `  ok  ` rows** |
| `check-input-map` | did not exist | **PASS — 26 `  ok  ` rows** |
| `check-loader` | 120 `   ok ` | **120** |
| `check-debugger` | 36 `  ok  ` | **36** (the vector-value fix keeps it green) |
| `check-machine-api` | 33 `  ok  ` | **33** |
| `check-volume` | 60 `  ok  ` | **60** |
| `check-disasm` | 50 `  ok  ` | **50** |
| `check-reversec` | 40 `  ok  ` | **40** |
| `scripts/check-layers.sh` | 16 `   ok ` | **16** |
| `scripts/validate.sh` | — | **not run — the owner's ruling** (analysis-only: no runtime code of the machine moved, `src/TheST.Machine` tree hash identical to `80c14286`, the non-`Analysis` Emulator diff is one observation-only debugger file) |
| planar screen vs the committed tube face | — | **64 000 pixels, 0 mismatches**; the palette equals the frame's words; `VideoView.DecodePlanar` agrees index for index |
| PNG round trip | — | 162-byte picture → 361-byte PNG (5 chunks, CRCs ok) → **162 identical**; 320 × 200 → 32 034 bytes → PNG 1 000 bytes → **identical**; one flipped IDAT byte refused by CRC |
| PSG capture (literal script) | — | **7 writes** (frames 0:3, 1:2, 2:2), 8 selects, 2 ignored; instants 440–1080, 706 024–706 344, 1 410 808–1 411 128 |
| RSC fixture | — | 284 bytes; canonical offsets 36/44/212/226/251/276/284; `Write(Read(bytes))` identical; bad `rssize` refused |
| SNDH wrap | — | driver 48 bytes → 106-byte image (code at 58; branches to 58/62/66), `Read` identical, `Read → Wrap` identical |
| input map fixture + literal handler | — | frame before the key equal **776 192 words**; injected make `$1E`/break `$9E` read at 3 258 504 by polling PC `0x00003048` (handler range `$00003034–$00003054`), both bytes under one handler; state `$9E` vs control `$00`; 20 of 776 192 face words differ after; vector install `$118 = $00003000` (first entry 0 at the high-word cycle, `$00003000` at the release boundary) |
| EmuTOS boot | — | desktop at frame **938**; typed `a` (`KeyResolver` + `Controllers`): make `$1E` read by `0x00E00DC0` (a boot-time handler PC: boot PCs `0x00E082CA`, `0x00E00DC0`), ring record `$1E → $61` in `_ikbdiorec` (size 256) |
| CLI `assets`/`keys` | — | both exit 0, byte-stable across two runs, `--out` small envelope + identical file, no host path; `keys` payload 317 chars, `reached` 3 846 120; `keys --type` make `$1E`, break `$9E`, both read True |

**The machine did not move relative to the merged base:**
`git diff --stat origin/main HEAD -- src/TheST.Machine` **empty**,
`git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` equals `git ls-tree -r origin/main -- src/TheST.Machine | sha256sum`
(hashes in the bar below). The non-`Analysis` Emulator diff is one file:
`src/TheST.Emulator/Debugger/MachineDebugger.cs` (the vector-value read deferred to the release
boundary) — an observation class the boot never runs; no boot path, no chip, no machine file moved.
The full gate (`scripts/validate.sh`) and the shape check (`scripts/cpu-shape-check.sh`) were
**not run by the owner's ruling**: the diff is analysis-only for the machine — no runtime code of
the machine moved (`src/TheST.Machine` tree hash identical to `80c14286`'s; the non-`Analysis`
Emulator diff is one observation-only debugger file that the boot never executes), so nothing in
the folds, the corpus, the desktop frame or G8 can move. All ten checks were run individually on
the clean `a015e887` tree and are quoted above.

## Findings beside the ticket

- **Fixed in `a015e887`**: `MachineDebugger` read a vector install's value at the bus cycle's
  assertion boundary, before the slave had performed the store — a long write's two word cycles
  both recorded `0` (fixture `$118 = $00003000` read back `0` twice). The read is now deferred to
  the cycle's release record (`0x8000`); the long write records `0` then `$00003000`, `check-debugger`
  stays 36 `ok`.
- **Filed as #450** — *STE DMA sound: the per-frame capture of the DMA path*: design §6's sound
  bullet names the STE DMA path; #430's Deliver did not. Design §6 now points at #450.
- **Filed as #451** — *Sound: write the PSG register and envelope anchors into
  `Channels.PsgRegisters` (0x4B) / `PsgEnvelope` (0x4C)*: the design §3.2 table's follow-up; #430's
  capture reads the bus wire today. Design §3.2's follow-up sentence now names #451.
- The `--title`/`--composer` CLI options take one token (the test's `RunCli` splits on spaces); no
  defect, a fixture convention.

## Traps that were real

1. **A literal handler program placed at RAM `$100` sits on top of the vector cell `$118` it
   installs** — the `MOVE.L #$3000,$118` overwrote the next instruction's words and the ledger read
   code bytes (`$820113FC`). Put the fixture's code clear of the watched cells (`$3000`).
2. **The vector ledger's value is read at the boundary the bus record appears** — that is the
   assertion, before the slave's store; a long write's high word lands at its answer instant, not at
   the assertion. Read it at the cycle's release boundary (the fix above). A long write still
   produces **two** `VectorInstall` entries (one per word cycle): the high-word cycle records 0 at
   its release (the cell's low word is still 0), the low-word cycle records `$00003000` at its
   release; assert on the entry carrying the value (or the last), not `FirstOrDefault`.
3. **The low-res screen pixel → tube face mapping** is face column `112 + 2x` (2 ticks a column)
   and row `FaceRow(63 + y) = ceil(line × 758 / 313 − 0.5)`; a decode-vs-frame comparison without it
   compares the wrong cells (the constants are `Video.LeftBorderColumns`, `SystemControlUnit.FirstActiveLine`).
4. **The palette's painted word is the rotation, not the latch**: a `$0777` latch paints `$0EEE`;
   expand the painted nibbles (× 17) for the frame comparison — the 3-bit ST expansion (v × 255 / 7)
   does not equal the face's word.
5. **A bare machine's ACIA drops received bytes until a divisor is programmed** (`Acia6850.Receive`:
   `UnprogrammedDrops`); the fixture program writes `$96` to `$FFFC00` before the IKBD's make/break
   bytes can land.
6. **`ImmutableArray.Builder.MoveToImmutable()` throws unless `Count == Capacity`**: builders sized
   by a count (`sprites`, `indices`) are exact; builders grown by content (RSC trees, strings,
   object strings) must use `ToImmutable()`.
7. **A `MOVE.L #imm,(abs).L` writes its two word cycles 32 ticks apart**, and the SCU's store lands
   at the answer instant (the probe: `t504` still `0`, `t536` `$00003000`).
8. **A palette fixture built from `i` alone has period 8**: `((i&7)<<8) | ((3i&7)<<4) | (5i&7)` repeats
   index 2 at 10 and 0 at 8; a fixture that says "sixteen distinct words" needs two bits a channel
   and the high nibble (the formula now in `BuildPaletteWords` is injective) — and a check on a set
   size, not a comment.

## The bar as it now stands

- Debug and Release builds: **0 warnings, 0 errors**.
- `check-assets` PASS **54 `ok`**, `check-input-map` PASS **26 `ok`**; existing rows unchanged:
  loader 120, debugger 36, machine-api 33, volume 60, disasm 50, reversec 40, layers 16.
- `scripts/validate.sh` / `scripts/cpu-shape-check.sh`: **not run — the owner's ruling of
  2026-12-20** (no runtime code of the machine moved; `src/TheST.Machine` tree hash
  `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` identical to `80c14286`'s;
  the non-`Analysis` Emulator diff is `Debugger/MachineDebugger.cs`, +27/−6, observation only).
- The machine is byte-identical to `origin/main` `80c14286`:
  `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` =
  `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` = the base's.

## Next

**S6 #431 — the agent's kit and the seam's debugger wire**: its brief is
`docs/handoffs/the-st-431-agent-kit.md` (written here; no sibling had filed one at landing time).
`#442 (S7)` is unblocked and parallel; `#443 (S8)` waits on #442; `#447 (S9)` waits on S6; `#441`
is deferred by the owner. `#450` (STE DMA sound) and `#451` (PSG channel anchors) are filed residues
of this slice.
