# The missing-tooling register (measured in S1, `#477`; extended in S3 and S4)

State on `179ffb67` (the S3 landing; S1's `0d98cd1e` and S2's `dfe5d75a` rows unchanged); update the
state cell when a ticket lands.

| tool | state today | what it blocks | ticket / route |
|---|---|---|---|
| FAT12 **volume writer** | missing — `Volume` (`src/TheST.Emulator/Analysis/Volume.cs`) is read-only: `Open(LoadedImage)` / `Open(byte[], ImageInfo)`, `Report`, `Files`, `Find`, `ReadFile`, `ExtractTo`; `WalkChain` walks only | putting a rebuilt file's bytes back on its cluster chain | **#478** (S5) |
| **`.st` raw encoder** | missing — `MsaWriter.Encode` and `StxWriter.Encode` exist; `StReader` has no writer | writing a rebuilt `.st` container | **#478** (S5) |
| **`rebuild` verb** | missing — `analysis-cli` verbs: `survey files extract prg disasm cfg decompile compile assets keys run session library probe trace-diff`; none takes a project + original image, replaces the files and re-encodes | the S5 round trip: rebuilt PRG bytes equal original files, rebuilt image sha256 equals `05a43357…f580` | **#478** (S5) |
| **`depack` verb + `check-depack`** | format written (`formats.md` §1) and re-implemented outside the repo (`/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`, file-only, proved against RAM); no in-tree decoder, CLI verb or harness check | re-unpacking a packed title from the tree alone; a literal-fixture witness for the format | **#479** (S1 residue) |
| **`check-rebuild` row** in the harness and `validate.sh` | missing | a graded witness for the rebuild | **#478** |
| **8-px row-interleaved tile layout** (`assets tile`/`screen` have `word-interleaved` — width % 16 — and `contiguous-planes` only) | missing; the title's `font_8x8` (256 × 32 B `0xCC0A`) and `tiles_level_a/b` (256 × 32 B `0xEC0A`/`0x10C0A`) are 8 rows × 4 plane bytes; S3's decode is scratch-verified only, raw slices in `work/body-project/assets/raw/` | PNG round trip of the font and both tilesets | **#485** (S3) |
| **unmasked 4-plane longword sprites** (`assets sprite` is five-field masked 16-px groups) | missing; the title's 256 entity frames (`0x1DBDA..0x32BDA`, 336 B each = 32 px × 21 rows × 16 B/row of four big-endian plane longs, no mask field) are a raw slice | PNG round trip + sprite-set decode of the frames | **#486** (S3) |
| **PSG tracker decode + real SNDH player** (`assets sndh` only wraps an unmodified driver into the container) | missing; the sound engine+data `0x367FC..0x38782` (8 070 B) wraps and round-trips (`identical: true`) but the timer vector install is absolute (`0x36C0E` in `$134`), `sound_play` takes a channel-table index + replay flag, and the tempo is MFP Timer A; tables documented in `formats.md` §5.5 | a playable SNDH and a decoded song compared with the PSG capture | **#487** (S3) |
| **raw input injection on a floppy boot** (`keys <rom>` boots a ROM only; `probe --floppy` has no injection option; `boot --type` is gated on the desktop — on the title `frames_to_desktop=never`, `type_frame=never`, `type_bytes=0` because the cracktro's `Crawcin` blocks before the desktop) | missing; S4 measured on a scratch driver outside the-st (`work/s4-injector/`: `Controllers.Press/Release`, `Controllers.Stick`, `MachineDebugger` → the `keys`-shaped ledger) | attributing the title's read sites (`0x3AE17` joystick port 1 record, `0x3AE18` scancode) to injected bytes from the tree alone | **#490** (filed by S4; body carries the witness row) |
| **unpacked-image project kind** | **not needed** — the unpacked image is a standard GEMDOS PRG (`601A`, tlen 227 246, empty relocation stream); `init`/`decompile` take it at base `0x0157D4` as a `prg` | — | none filed |
| the **process** (was one record `analysis/report.md` of #431) | landed in S1: `design/game-revival.md` + this skill | — | #477 |

## Workarounds available today

- Inputs (S4): the scratch driver `/opt/data/the-st-analysis/rick-dangerous/work/s4-injector/`
  (`dotnet bin/Release/net11.0/s4inject.dll scripts/<script>.json results/<out>.json`) — the tree's
  own `Machine`/`Controllers`/`MachineDebugger` with a JSON schedule of scancode and stick
  injections and the `keys`-shaped ledger out; a measurement, not a landed tool (#490).
- Assets (S3): the four screens round-trip with `assets screen` and the sound engine wraps with
  `assets sndh` (`process.md` §4.2). The font/tilesets/entity frames have no decoder yet (#485/#486):
  the raw slices are in `work/body-project/assets/raw/` and their layout is in `formats.md` §5.2/§5.4;
  a scratch decode is for checking the layout, never a PNG witness.
- Unpack: run `python3 /opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py <RICK.DAT> <out.prg>`
  (pure file, no run-time state; or take the RAM dump with `analysis-cli probe --ram-at F` and cut
  the text at the base).
- Decompile the unpacked image: `analysis-cli init … --prg rick-unpacked.prg --base 0x157d4` (it is
  a PRG; no wrapper).
- Byte-identical `RICK.DAT` rebuild material: the packed file's own project
  (`init --prg RICK.DAT --base 0x157d4`) compiles back to the file's bytes with the 99 178-byte
  payload as opaque data — so a rebuild witness for the files does not need a packer. Re-packing
  the unpacked image back to `RICK.DAT` would (the format is documented; a packer is not built).
- Writing files back into the volume / writing a `.st`: nothing in the tree yet — see #478.

## Notes for the tickets

- A decoder added to `TheST.Emulator.Analysis` must keep `src/TheST.Machine` untouched, no new
  packages, net11.0, CLI references `TheST.Emulator` only (`scripts/check-layers.sh` PASS).
- Harness checks use literal fixtures (no image committed); each check gets its `Program.cs` case
  and a `validate.sh` row with the check's own `ok` prefix and a count taken from the run.
- The owner's image and derived game files stay outside `the-st`
  (`/opt/data/the-st-analysis/rick-dangerous/`).
