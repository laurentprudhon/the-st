# The missing-tooling register (measured in S1, `#477`)

State on `0d98cd1e` (the S1 sitting's tip); update the state cell when a ticket lands.

| tool | state today | what it blocks | ticket / route |
|---|---|---|---|
| FAT12 **volume writer** | missing — `Volume` (`src/TheST.Emulator/Analysis/Volume.cs`) is read-only: `Open(LoadedImage)` / `Open(byte[], ImageInfo)`, `Report`, `Files`, `Find`, `ReadFile`, `ExtractTo`; `WalkChain` walks only | putting a rebuilt file's bytes back on its cluster chain | **#478** (S5) |
| **`.st` raw encoder** | missing — `MsaWriter.Encode` and `StxWriter.Encode` exist; `StReader` has no writer | writing a rebuilt `.st` container | **#478** (S5) |
| **`rebuild` verb** | missing — `analysis-cli` verbs: `survey files extract prg disasm cfg decompile compile assets keys run session library probe trace-diff`; none takes a project + original image, replaces the files and re-encodes | the S5 round trip: rebuilt PRG bytes equal original files, rebuilt image sha256 equals `05a43357…f580` | **#478** (S5) |
| **`depack` verb + `check-depack`** | format written (`formats.md` §1) and re-implemented outside the repo (`/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`, file-only, proved against RAM); no in-tree decoder, CLI verb or harness check | re-unpacking a packed title from the tree alone; a literal-fixture witness for the format | **#479** (S1 residue) |
| **`check-rebuild` row** in the harness and `validate.sh` | missing | a graded witness for the rebuild | **#478** |
| **unpacked-image project kind** | **not needed** — the unpacked image is a standard GEMDOS PRG (`601A`, tlen 227 246, empty relocation stream); `init`/`decompile` take it at base `0x0157D4` as a `prg` | — | none filed |
| the **process** (was one record `analysis/report.md` of #431) | landed in S1: `design/game-revival.md` + this skill | — | #477 |

## Workarounds available today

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
