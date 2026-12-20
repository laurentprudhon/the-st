# #430 — assets and inputs: screens, sprites, palettes, sounds, and the key map

**Executed and closed 2026-12-20 on the owner's host (WSL)** — S5 of #425. Code commit `a015e887`
(off `origin/main` `80c14286`, the #440 merge); the docs commit carries this closing state, the
record, the #431 successor brief and two design pointers; merged as the `Merge #430` commit (PR in
the same sitting). The record is **`docs/handoffs/the-st-430-after-assets-and-inputs.md`** — its
witnesses, the rules settled, the findings and the traps are the authority; this file is only the
closing state.

## What the tree hands you

- **`TheST.Emulator.Analysis.Assets`** (`src/TheST.Emulator/Analysis/Assets/`): `Palette` (ST
  `$0RGB` word beside the STE 12-bit word; the painted word is the rotation, a `$0777` latch paints
  `$0EEE`), `PlanarScreen` (geometry as data, word-interleaved and contiguous-plane decode/encode,
  `FromView` over `$44E` and the latches), `MaskedSprites`/`Tiles` (five fields a group with the
  mask first, a set bit transparent, plane 0 the LSB), `Png`/`PictureAsset` (our indexed 8-bit PNG
  over `System.IO.Compression`, metadata chunk, binary → PNG → binary identical), `PsgCapture`/
  `PsgRecorder` (the YM2149 register writes decoded from the machine's shared bus wire, frames cut
  at `Ticks.Frame` = 641 024), `Sndh` (wrap/read: bra.w entries at 0/4/8, `'SNDH'` at 12, tags,
  `'HDNS'`, the unmodified driver), `RscFile` (the 36-byte RSHDR, trees, strings, BITBLK bitmaps;
  EmuTOS 1.4 `rsdefs.h`/`draft.c`; verified on `gem.rsc` and `icon.rsc`).
- **`TheST.Emulator.Analysis.Inputs`** (`Analysis/Inputs/InputMap.cs`): `InputKeyMap.FromLedger`
  (bytes with reading PCs, reads, vector installs, handlers by reading PC) and `KeyInjection`
  (through `KeyResolver` and `Controllers.Press/Release` — `boot --type`'s own path).
- **CLI** (`Cli.Run`): the ten verbs — `survey`, `files`, `extract`, `prg`, `disasm`, `cfg`,
  `decompile`, `compile`, **`assets screen|sprite|tile|sndh|rsc`**, **`keys <rom>`** — one JSON
  envelope, `--out`, byte-stable, no host paths. The design §7.1 verbs still absent: **`run`**,
  **`session`**, **`init`**.
- **The debugger's ledger** (`MachineDebugger`): a vector install's value is read at its write
  cycle's release boundary (`0x8000`), not its assertion boundary (the long write's two word cycles
  used to record 0 for both halves). No machine code moved; `check-debugger` 36 `ok`.
- **Witnesses**: `check-assets` **54 `ok`** rows, `check-input-map` **26 `ok`** rows, both in
  `scripts/validate.sh` after the #429 reversec row; existing rows unchanged (loader 120, debugger
  36, machine-api 33, volume 60, disasm 50, reversec 40, layers 16). Full `scripts/validate.sh`
  not run: the owner's ruling (analysis-only — no runtime code of the machine moved; all ten checks
  run individually on clean `a015e887`: 54 / 26 / 120 / 36 / 33 / 60 / 50 / 40 / 16).
- **No machine change**: `src/TheST.Machine` is byte-identical to `origin/main` `80c14286`
  (tree hash `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99`); the only file
  outside `Analysis/` in the code commit is `Debugger/MachineDebugger.cs` (+27/−6, observation
  only, never on the boot path). `validate.sh` and `cpu-shape-check.sh` were not run by the
  owner's ruling; all ten checks were run individually on clean `a015e887`.

## Residue that is not this ticket's

- **#450** — the STE DMA sound capture (design §6's sound bullet; #430's Deliver named only the
  YM2149 capture and the SNDH wrap).
- **#451** — writing the PSG register/envelope anchors into `Channels.PsgRegisters` (0x4B) /
  `PsgEnvelope` (0x4C); design §3.2's follow-up, priced in folds and the owner's bless.
- The RSC reader decodes the header, trees, strings and BITBLK bitmaps and writes the canonical
  layout for models with no TEDINFO/ICONBLK/free images; decoding `TEDINFO`/`ICONBLK` payloads is
  not claimed and not filed.

## Next

**S6 #431 — the agent's kit and the seam's debugger wire**: its brief is
`docs/handoffs/the-st-431-agent-kit.md` (written here; no sibling had filed one at landing time).
**#442 (S7)** is unblocked and parallel; **#443 (S8)** waits on #442; **#447 (S9)** waits on S6;
**#441** is deferred by the owner.
