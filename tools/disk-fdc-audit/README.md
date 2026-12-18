# Disk subsystem CPU-visible audit (`disk-fdc-audit`)

This directory is an **audit/test suite** for the disk subsystem as seen from the
CPU.  It compares our implementation
with the two vendored oracle snapshots (Steem SSE v4.2.0 R10 and Hatari) and,
where they disagree, with the primary sources (WD1772 datasheet as transcribed in
`research/standard-parts-implementation.md` / `design/disk-drive-model.md`, and
Jean Louis-Guérin's *Atari Copy Protection* rev 1.4).

## Run it

```sh
cd tools/disk-fdc-audit
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 run_suite.py
```

`run_suite.py` builds the synthetic `.stx` fixtures (`build_fixtures.py`), runs the
C# probe (`Probe/`, binary `Probe/bin/Debug/net11.0/disk-fdc-probe`), and writes:

- `out/observations.json` — raw probe observations (all bus cycles and transfers)
- `out/report.md` — full comparison tables, findings, and the copy-protection matrix
- `out/results.json` — the same rows machine-readable
- stdout (also captured by the caller) — one-line-per-case compact dump before the report

No real copy-protected image or flux file is needed; the fixtures are generated
from the declarations in `build_fixtures.py`.

## How the probe measures

`Probe/Program.cs` creates a real `TheST.Machine.Machine`, loads a tiny `STOP`
program in RAM (vectors through the ROM), and uses a raw bus master for every
access.  A bus cycle is the same assertion/release protocol the 68000 uses, so
all observations pass through the SCU's address decode, U300's register block,
and (for transfers) the DMA's 16-byte bursts into RAM.  Register reads/writes,
PSG port A selection, MFP GPIP5 (`$FFFA01`) and DMA memory are observed exactly as
a guest program would see them.  No disk register is called directly.

The bench pre-warms the drive with a Restore so index pulses exist, then aligns
commands to the index where a test measures a byte-level timing (ReadTime,
revision-2 timing table, long/short track cadence).

## Copy-protection fixtures

`build_fixtures.py` builds Pasti STX v3 files using the same 16-byte headers and
16-byte descriptors as `StxReader`/Hatari's `STX_BuildStruct`:

- extra tracks 80/81, missing track, shifted track, data/ID over index, ID beyond
  index, TLP, 5- and 10-sector NOS, SSZ 128/256/512/1024 (image and external),
  invalid length 0xFF, bad ID CRC, wrong track/side, duplicate IDs (and RNF
  duplicate), sector-within-sector, non-standard IDAM/DAM (`$F9/$FA/$FC`), no-ID
  data, no-data ID, data CRC error, data track, hidden gap/track, invalid gap
  bytes, invalid sync, partially formatted track, fuzzy sector, long/short sector
  ReadTime, revision-2 timing table, and 6283/6000-byte tracks.

The suite deliberately checks the CPU-visible consequences first (status bits,
transferred bytes, status/SR registers, interrupt line), and records the loaded
track SHA so a loader rewrite of preserved track bytes is visible too.

## Oracle model

Per-case expected results are in `make_report.py`; each row states our observation,
the primary expectation, Hatari's behaviour, Steem's behaviour, and a verdict:
`PASS`, `BUG` (ours differs from primary), `ORACLE-DIFF` (ours matches primary;
an oracle differs) or `UNSUPPORTED`.  The READMEs on the vendored trees
(`steemsse-V4.2.0_R10/`, `hatari/`) forbid editing them; this tool only reads
their source as documentation and never compiles or links them.

## Status after #395–#402 (2026-12-17)

The fixes for #395–#402 are in product code (on top of #409's real-chip
multiple-sector termination); the suite now reports
**PASS 87, ORACLE-DIFF 8, BUG 0, UNSUPPORTED 0** (98 probe cases, 95 rows).
See `out/report.md` for evidence and source citations:

- Type I Step honours `u` and the direction latch; step rates are 6/12/2/3 ms;
  the 15 ms settle is used by verify/Type II–III; verify scans ID fields over
  four revolutions.
- Read Track ($E0–$EF) returns one revolution of raw track bytes with DRQ/INTRQ.
- Read Address copies the ID track byte into SR and delivers bad-CRC IDs with
  CRC Error; DMA pointer is word-aligned; Write Sector survives status polling.
- Write Track raises FDRQ, transfers the full 6 250-byte stream and translates
  `$F5/$F6/$F7`; `$D4` interrupts at every index pulse until cancelled.
- STX marks `$F8-$FF` and low-bit ID sizes are preserved; 1024-byte external
  payloads are patched whole with their CRC.
- Multi-sector Read/Write follows #409: SR advances until RNF/Force Interrupt;
  the DMA sector count only drops overflow blocks.
- Ours is primary-right where the oracles are loose (16 us re-access, four
  revolutions for RNF, image CRC on DCE/bad-ID-CRC, `$F8` mark, Steem-compatible
  duplicate RNF retry).

Out of STX scope (flux layer, deferred): No Flux Area (2.2.4), Fuzzy Track
(2.1.20), write splices (4.12); invalid sector number 245-247 is master-only
because `$F5-$F7` are Write Track commands.
