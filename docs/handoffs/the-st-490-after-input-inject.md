# #490 after-record — the raw IKBD instrument: `keys --floppy`, `--scancode`, `--stick`

> **Landing.** Branch `490-input-inject` cut from `origin/main` **`ec4ea3c4`** (the #524 merge;
> the brief was written on `31c86a3a`, and `origin/main` moved with #505, #522 and #524 in
> between — the sources were re-read and the §0 readings re-taken on `ec4ea3c4` before the first
> edit). Code commits `c327f5b4` (the schedule type and the verb) and `bd0fe86c`
> (`check-input-inject`, its `Program.cs` case and its `validate.sh` row); the docs commit
> carries this record, the `design/analysis-toolchain.md` §7.1/§9/§11 rows, the two skill
> references and the brief's closing state. **Analysis layer and harness only**:
> `git diff --stat origin/main HEAD -- src/TheST.Machine` empty, no new package, `net11.0`, the
> CLI references `TheST.Emulator` only. **No bless owed** (analysis only).
>
> **Gate:** `scripts/validate.sh` on the clean committed tree `bd0fe86c`, stamp
> `runs/20261223T062119Z`, `TMPDIR=/opt/data/cache/scratch-490` — **3 084 `   ok` rows, 1 FAIL —
> G8 only**; and again on the merged tree `4b6835b1` (below), stamp
> `runs/20261223T073528Z` — **3 085 `   ok` rows, 1 FAIL — G8 only** (`12.28 ms a frame of
> 20.03 (budget 11.50, 11.07 on the desktop) — n 1399, 68221.3 pops a frame`). The row is the
> host reading: `12.91 ms a frame of 20.03 (budget 11.50, 11.47 on the desktop) — n 1399, 68221.3
> pops a frame`, `pops_per_frame` identical to the blessed 68 221.3, the boot reaches the desktop
> at frame 1 121, G1/G2 identical, every other row green (incl. `input-map 26`, `input-inject 23`,
> `rebuild 39`, `probe 42`, `trace-diff 18`, G5/G6, G9, L1). **The parent alone over budget on the
> same host**: a detached worktree at `ec4ea3c4` (`/opt/data/the-st-wt/490-parent`), Release
> `boot --frames 1400`, reads **12.68 / 12.22 / 12.50 / 12.20 ms** of the 11.50 budget over four
> runs (desktop 11.10 / 10.98 / 11.43 / 11.29, max 95–103 ms, 68 221.3 pops a frame, loadavg
> 2.2–3.4) and the branch's own binary, run alone, reads **12.81 ms** (desktop 11.59, max 98.78 ms,
> loadavg 2.2): deltas inside the ±0.3 ms floor, pops unmoved, machine diff empty. The red is the
> host's (sibling gates were running during both runs).

## The asks, as landed

| ask | landed |
|---|---|
| A1 — the CLI verb/option | `keys` gained `--floppy <image>` (the `ReplayProbe` mount: `DiskImageLoader.Open` -> `Disk.Drive(0).Insert(media, 0)` before `Start`) and the repeatable `--scancode MAKE:DOWN:UP` / `--stick PORT:LEVELS:DOWN:UP` schedule, kept in argument order. `RawInjection` (`src/TheST.Emulator/Analysis/Inputs/InputSchedule.cs`) parses and validates each row (hex bytes, decimal frames in `[0, frames)`, down < up, make <= `$7F`, port 0–1, levels bits 0–3 and 7 only) and posts through `Controllers.Press`/`Release` (scancode) and `Controllers.Stick` (stick — levels at `downFrame`, all false at `upFrame`): never a resolver. `KeysCli` merges the `--type` pairs and the raw pairs into one instant-ordered schedule on `Ticks.Frame`. `injected[]` gains `{kind:"scancode",make,downFrame,upFrame}` / `{kind:"stick",port,levels,downFrame,upFrame}` rows after the `--type` rows; the rest of the envelope is unchanged, `--out` stays the payload file, the payload is byte-stable and carries no host path |
| A2 — the witness | new `check-input-inject` (`tools/validation-harness/CheckInputInject.cs`, `Program.cs` case after `check-input-map`, `validate.sh` row after the `input-map` row with the check's own `^  ok  ` prefix): **23 `  ok  `** in ~43–50 s (59.1 s inside the gate) of a stated 120 s budget; literal fixtures only |
| A3 — the docs | `design/analysis-toolchain.md` §7.1 (a `keys` row with the options), §9 (the `check-input-inject` row with the count) and §11 (S5 witness cell); `.hermes/skills/the-st-analysis-toolchain/references/assets-and-inputs.md` (the input section's CLI paragraph); `.hermes/skills/the-st-game-revival/references/tooling-gaps.md` (#490 open -> landed, #519's cell, the S4 workaround bullet). The S4 record was not rewritten |

## What the witnesses returned

| witness | reading |
|---|---|
| the parser (check 1) | `0x14:5:6` -> make `$14`, frames 5/6 at `5 x Ticks.Frame` and `6 x Ticks.Frame`; `1:$80:7:8` -> port 1, levels `$80`, frames 7/8; named refusals: `--scancode '0x14:5' is not MAKE:DOWN:UP`, `--scancode make 0x80 is above 0x7F: bit 7 is the break, which the release posts`, `--stick port 2 is outside 0..1: the IKBD carries two ports`, `--stick levels 0x10 sets bits 4-6: the record carries bits 0-3 (up, down, left, right) and bit 7 (trigger)`, `down frame 6 not below its up frame 6`, `outside [0, 12): --frames is 12` |
| the bare machine (check 2) | `RawInjection.Post` with a scancode `0x14` at 5/6 and a port-1 stick `$80` at 8/9: the ledger holds **6 bytes `14 94 FF 80 FF 00`**, all read, all at `0x00003048` inside the handler range `0x00003034–0x00003054`; the state byte at `$400` reads `$94` after the scancode and `$80` at the trigger frame; the uninjected control run stays `$00`; the map has one handler reading all six; `$118 = $00003000` is in the vectors |
| the CLI leg (check 3) | a literal ROM loader (FDC sector 1 -> `$080000`, jump) boots a literal 368 640-byte `.st` whose boot sector (BPB 512/2/1/2/112/720/`$F8`/5/9/1, both FAT copies) is the ACIA polling program. `keys <rom> --floppy <disk> --frames 60 --scancode 0x14:40:41 --stick 1:0x80:44:45` exits 0, payload 1 127 chars, byte-identical across two runs, no host path; `injected[]` = the two raw rows; ledger **6 bytes `14 94 FF 80 FF 00`**, each attributed to reading PC **`0008005C`** (the read at `0x080054` + 8), one handler with 6 bytes; `--out` writes the same 1 127 bytes; the same schedule **without `--floppy` logs 0 bytes**; `--scancode 0x80:5:6` is `ok:false`, exit 1, error names `0x7F` |
| the mutation proof | the fixture's reading PC changed from `+ 8` to `+ 6` (`0x08005C` -> `0x08005A`): the two attribution rows red (`expected 0008005A` against the ledger's `0008005C`, and the handler row), `check-input-inject FAIL — 2 failing`; restored, rebuilt, **23 `  ok  `** taken from the post-restore run |

## The acceptance run on the owner's `.st` (outside the tree)

Instrument: `tools/analysis-cli/bin/Debug/net11.0/analysis-cli keys roms/emutos-1.4/etos256uk.img
--floppy /opt/data/the-st-analysis/rick-dangerous/project/disks/05a43357dff2f9ab.st` with the S4
witness schedule (`work/s4-injector/scripts/10-witness.json`, 2 380 frames) and with the port-0
schedule (`07-port0.json`, 1 800 frames). Payloads kept beside S4's measurements in
`/opt/data/the-st-analysis/rick-dangerous/analysis/s4-instrument-490/` (`witness.json`,
`port0.json`).

| run | injected (frame) | ledger byte -> reading PC | ticket's witness row |
|---|---|---|---|
| A, 2 380 frames, 6 m 01 s, exit 0 | scancode `0x14` make / `0x94` break (1300/1302) | `14 94` -> `00E00DC0` (EmuTOS `_int_acia`) | `0xE00DC0` ✓ |
| A | scancode `0x39` / `0xB9` (1600/1601) | `39 B9` -> `0003AE68` (the read at `0x3AE60`) | `0x03AE68` ✓ |
| A | stick port 1 `0x80` (1700–1703, 2000–2003, 2100–2103) | `FF` -> `0003AE68`, `80` -> `0003AEBE` (the read at `0x3AEB6`) | `0x03AEBE` ✓ |
| A | stick port 1 `0x08` (2200–2225) | `08` -> `0003AEBE` | `0x03AEBE` ✓ |
| A | scancode `0x19` / `0x99` (2240/2242, 2280/2282) | `19 99 19 99` -> `0003AE68` | `0x03AE68` ✓ |
| A | scancode `0x01` / `0x81` (2320/2322) | `01 81` -> `0003AE68` | (S4's Esc press) ✓ |
| B, 1 800 frames, 4 m 24 s, exit 0 | scancode `0x14`/`0x94`, stick port 1 `0x80`, **stick port 0 `0x08` (1750–1755)** | `FF FF FE FE` -> `0003AE68` (port-1 headers `$FF`, port-0 header `$FE`), `80 00` -> `0003AEBE`, **`08 00` -> `0003AEA2`** (the read at `0x3AE9A`) | `0x03AEA2` ✓ |

Run A's ledger census equals S4's own: **48 bytes, 4 reading PCs, 24 vector installs** —
`00E082CA` x1 (`F1`), `00E00DC0` x23 (`... 14 94`), `0003AE68` x16 (`39 B9 FF FF FF FF FF FF
FF FF 19 99 19 99 01 81`), `0003AEBE` x8 (`80 00 80 00 80 00 08 00`); the installs `$70 <-
0x0003AEE6` at pc `0003AEE6` and `$118 <- 0x0003AE4E` at pc `0003AE36` (the low-word cycle; the
ledger's paired high-word entry is the two-cycle long write every long vector install records).
Run B: **32 bytes**, 5 reading PCs (`0003AEA2` x2 added), 24 vector installs. The ticket's
witness table is reproduced byte for byte by the in-tree verb.

## The bar, as it now stands

| row | reading |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | `0 Warning(s), 0 Error(s)` each |
| `dotnet build tools/validation-harness/validation-harness.csproj -c Debug` | `0 Warning(s), 0 Error(s)` |
| `scripts/check-layers.sh` | PASS — 16 `ok` |
| `check-input-map` | **26 `ok`** (unchanged; the `KeysCli` refactor left its `--type` leg green) |
| `check-input-inject` | **23 `  ok  `**, ~43–50 s (59.1 s in the gate) of the stated 120 s budget |
| `check-assets`, `check-rebuild`, `check-volume`, `check-probe`, `check-trace-diff` | 54, 39, 64, 42, 18 `ok` — unchanged |
| `scripts/validate.sh` | stamp `runs/20261223T062119Z`, `TMPDIR=/opt/data/cache/scratch-490`, clean committed tree `bd0fe86c`: **3 084 ok, 1 FAIL — G8 only** (host reading, parent alone quoted above) |
| folds | unmoved; no bless owed (`src/TheST.Machine` untouched) |

## The merged tree (`4b6835b1`)

`origin/main` moved while the branch was graded, with #516 (`664e40a0`, the batch briefs for
#516–#519) and #517 (`e99e731f`, `check-citations`/`excerpt`: `Analysis/Guide/*`,
`CheckCitations.cs`, a `validate.sh` row, `Cli.cs`). The branch merged it with a merge commit
(`4b6835b1`) — four conflicts resolved keeping both sides (`Program.cs`, `scripts/validate.sh`,
`design/analysis-toolchain.md` §9, `tooling-gaps.md`). On the merged tree:

- builds: Debug, Release and the harness project each `0 Warning(s), 0 Error(s)`;
- readings: `check-input-map 26`, `check-input-inject 23`, `check-citations 15`, `check-assets
  54`, `check-rebuild 39`, `check-volume 64`, `check-probe 42`, `check-trace-diff 18`; layers
  PASS, 16 `ok`;
- `git diff --stat origin/main HEAD -- src/TheST.Machine` empty;
- **fold pair**: Debug `boot --frames 1400` on the merged tree and on the inbound tip `e99e731f`
  alone (`/opt/data/the-st-wt/490-inbound`) — byte-identical `run.digest` and `run.stream`, sha256
  `90dd15a9b7f3…` / `d9c67e7db592…` (the blessed `EXPECT_DIGEST` / `EXPECT_STREAM`), desktop
  1 121, 68 221.3 pops a frame (payloads `/opt/data/cache/scratch-490/fold-merged-debug`,
  `fold-inbound`); Release `boot --frames 1400` reads 12.21 ms — host reading;
- `scripts/validate.sh`, stamp `runs/20261223T073528Z`, `TMPDIR=/opt/data/cache/scratch-490`:
  **3 085 `   ok` rows, 1 FAIL — G8 only** (`12.28 ms a frame of 20.03 (budget 11.50, 11.07 on
  the desktop) — n 1399, 68221.3 pops a frame`); `input-map 26`, `input-inject 23` (39.5 s of
  the 120 s budget), `citations 15`, boot desktop 1 121, G1/G2 identical.

## Findings beside the ticket

- **Fixed in the same branch:** `--stick` levels with bits 4–6 set are refused by name (the chip
  reads only bits 0–3 and 7 and would otherwise drop them silently); the `--type` pairs and the
  raw pairs share one instant-ordered timeline (argument order breaks a tie), so a mixed run is
  deterministic.
- **Nothing filed.** The residue this instrument leaves is already owned: **#519** (inject run
  conditions: expect/stop-when, peek-diff, reached-play) — the `sites`/`peeks`/per-frame log the
  scratch driver still provides; `tooling-gaps.md`'s #519 cell and workaround bullet say so.

## Traps that turned out real

1. **The reading PC is start + 8 on the fixture too.** The boot program's `move.b $00FFFC02,d2`
   at `0x080054` reports `0008005C`, matching the #490 witness's `0x3AE68` for the read at
   `0x3AE60`; mutating the expectation to `+ 6` reds both attribution rows, so the row bites.
2. **A boot program on the disk needs a loader on the ROM.** The machine does not execute a boot
   sector itself; the check's ROM loader (PSG port A `$BD`, FDC Restore `h=1`, `Delay(6)` past the
   480 ms spin-up, sector 1 -> `$080000`, jump) is what makes `--floppy` observable: without it
   the same schedule logs 0 ledger bytes.
3. **A stick release returns the state to `$00`, the control's own value.** Assert the state at
   the trigger frame (`$80`) and after the scancode (`$94`), not the end state.
4. **`injected[]` rows are a list of two shapes.** `--type` rows keep `character`/`position`/
   `make`/`break`/`needsShift`/`source`/`frame`/`upFrame`/`downBytes`/`upBytes`; raw rows carry
   `kind` + `make` or `port`+`levels` + `downFrame`+`upFrame`. A consumer that iterates
   `injected[]` must dispatch on `kind`.
5. **`--floppy` and the schedule are validated before the machine is built** — a missing image
   is `FileNotFoundException` (the `ok:false` envelope, exit 1) and a bad triple exits 1 before
   any boot.

## What is next

The sibling briefs on `main` are the next sittings — `the-st-485-487-asset-decoders.md`
(#485–#487), `the-st-479-depack.md` (#479), `the-st-450-451-sound-records.md` (#450/#451) — with
`the-st-516-518-output-instruments.md`, `the-st-517-519-verification-instruments.md` and
`the-st-492-*` in flight; the instrument's own residue is **#519**.
