# #490 — analysis-cli: inject raw IKBD traffic on a floppy boot and log the ACIA ledger — closed

> **Executed and landed 2026-12-23.** Branch `490-input-inject`, cut from `origin/main`
> `ec4ea3c4` (the #524 merge — the brief was written on `31c86a3a`; the sources were re-read and
> the readings re-taken on `ec4ea3c4`). Code commits `c327f5b4` (`RawInjection` + `keys --floppy`
> / `--scancode` / `--stick`), `bd0fe86c` (`check-input-inject`, its `Program.cs` case and its
> `validate.sh` row), then the docs commit. The record is
> `docs/handoffs/the-st-490-after-input-inject.md`; the acceptance payloads on the owner's `.st`:
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-instrument-490/` (`witness.json`,
> `port0.json`). Quick readings on the clean tree: `check-input-map 26`, `check-assets 54`,
> `check-rebuild 39`, `check-volume 64`, `check-probe 42`, `check-trace-diff 18` `ok`; the new
> `check-input-inject` **23 `  ok  `** (~43–50 s of a stated 120 s budget); `check-layers.sh`
> PASS — 16 `ok`. `scripts/validate.sh` on `bd0fe86c`, stamp `runs/20261223T062119Z`: **3 084 ok,
> 1 FAIL — G8 only** (and on the merged tree `4b6835b1`, after #516/#517, stamp
> `runs/20261223T073528Z`: **3 085 ok, 1 FAIL — G8 only**, 12.28 ms of 11.50) — the row is the
> host reading (parent alone at `ec4ea3c4` reads 12.20–12.68 ms of the 11.50 ms budget over four
> runs, `68 221.3` pops a frame both, machine diff empty; the merged tree's Debug fold pair is
> byte-identical to the inbound tip `e99e731f`, `90dd15a9…` / `d9c67e7d…`, desktop 1 121) — quoted
> in the record. **No bless owed** (`src/TheST.Machine` untouched).
>
> **Do not re-execute #490.** The sibling briefs on `main` are the next sittings:
> `the-st-485-487-asset-decoders.md` (#485–#487), `the-st-479-depack.md` (#479),
> `the-st-450-451-sound-records.md` (#450/#451), `the-st-516-518-output-instruments.md` and
> `the-st-517-519-verification-instruments.md` (#516–#519); `the-st-492-*` is in flight. The
> residue of this instrument is **#519** (inject run conditions: expect/stop-when, peek-diff,
> reached-play).

## What the tree now hands you

- **`analysis-cli keys <rom> [--floppy <image>] [--frames N] [--type <text> --type-frame F
  --layouts <file> --layout <id>|--image <name>] [--scancode MAKE:DOWN:UP]… [--stick
  PORT:LEVELS:DOWN:UP]…`** (`src/TheST.Emulator/Analysis/Inputs/KeysCli.cs`): `--floppy` mounts
  the image in drive 0 before `Start` (the `ReplayProbe` mount: `DiskImageLoader.Open` →
  `Disk.Drive(0).Insert(media, 0)`); `--scancode`/`--stick` repeat in argument order on the
  machine's `Ticks.Frame` clock (byte fields hex with `0x`/`$`/bare, frames decimal); the payload
  is the `keys` envelope unchanged plus raw `injected[]` rows
  `{kind:"scancode",make,downFrame,upFrame}` / `{kind:"stick",port,levels,downFrame,upFrame}` after
  the `--type` rows; `--out` stays the payload file; byte-stable, no host path.
- **`RawInjection`** (`Analysis/Inputs/InputSchedule.cs`): the schedule row — `ParseScancode`
  (`MAKE:DOWN:UP`), `ParseStick` (`PORT:LEVELS:DOWN:UP`), the named refusals (malformed triple,
  make above `$7F`, port outside 0–1, levels bits 4–6, down not below up, frame outside
  `[0, frames)`); `Post(controllers, instant, down)` drives `Controllers.Press`/`Release` and
  `Controllers.Stick` (levels now, all false at `upFrame`); no resolver.
- **`check-input-inject`** (`tools/validation-harness/CheckInputInject.cs`, 23 `  ok  `): the
  parser and its refusals; a bare machine's polling handler with a scancode and a port-1 stick
  record through the raw path (ledger `14 94 FF 80 FF 00` at `0x00003048`, state `$94` then `$80`,
  control untouched); and `keys --floppy` over a literal ROM loader (FDC sector 1 → `$080000`,
  jump) and a literal 368 640-byte `.st` whose boot sector polls the ACIA — exit 0, the
  `injected[]` rows, reading PC `0008005C`, `--out`, the same schedule without `--floppy` logging
  0 bytes, and the `$7F` refusal (`ok:false`, exit 1).
- **The ticket's witness row reproduces on the owner's `.st`** with the verb itself (2 380
  frames, 48 ledger bytes, 4 reading PCs, 24 vector installs): `0x14/0x94 → 0xE00DC0`;
  `0x39/0xB9 → 0x03AE68`; port-1 stick `FF → 0x03AE68`, `80 → 0x03AEBE`, `08 → 0x03AEBE`;
  port-0 `FE → 0x03AE68`, `08 → 0x03AEA2`; `0x19/0x99 → 0x03AE68`; `0x01/0x81 → 0x03AE68`.
- **Docs**: `design/analysis-toolchain.md` §7.1 (`keys` row), §9 (`check-input-inject` row), §11
  (S5 witness cell); `.hermes/skills/the-st-analysis-toolchain/references/assets-and-inputs.md`
  (the CLI paragraph); `.hermes/skills/the-st-game-revival/references/tooling-gaps.md` (#490
  landed, #519's cell, the S4 workaround bullet).

## What is still not this ticket's

- **#519** (S8): inject run conditions — expect/stop-when, peek-diff, a reached-play report. The
  `keys --floppy` raw schedule runs to the end with no condition; the scratch driver's `sites`
  (read-site counters), `peeks` and per-frame log
  (`/opt/data/the-st-analysis/rick-dangerous/work/s4-injector/`) stay outside the tree until
  then.
- #485–#487, #479, #450/#451, #516–#519 (sibling briefs) and #492 (in flight).
