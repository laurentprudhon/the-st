# Disk subsystem CPU-visible audit (`disk-fdc-audit`)

This directory is an **audit/test suite** for the disk subsystem as seen from the
CPU.  It does not change any production code.  It compares our implementation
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

## Findings in one line

See `out/report.md` for evidence and source citations.  The largest gaps found in
this pass (2026-12-16):

- Read Track is an unimplemented stub (zero bytes, no INTRQ).
- Type I Step ignores `u` and direction memory; step rates and the 15 ms settle
  are 32x too short (us constants used as 32 MHz ticks); verify scans only the
  first ID.
- Write Sector is refused when status is polled during the write (side-change
  timestamp refreshed on every disk access).
- Write Track writes zeros and sets LOST: no DRQ/Request to the DMA, transfer
  capped at 512 bytes, and no `$F5/$F6/$F7` track-language translation.
- Multiple-sector Read stops at the DMA sector count instead of the FDC search
  terminator; `$D4` interrupt-on-index never fires.
- DMA pointer bit 0 is not cleared; Read Address does not update the Sector
  Register and hides bad-CRC IDs instead of returning them with CRC Error.
- Sector length uses `min(size,7)` instead of `size&3`; 1024-byte external STX
  payloads are truncated to 512; the STX loader rewrites non-standard marks and
  invalid lengths, losing protected track bytes.
- Ours is primary-right where the oracles are loose (16 us re-access, four
  revolutions for RNF, image CRC on DCE/bad-ID-CRC, `$F8` mark, Steem-compatible
  duplicate RNF retry).

Out of STX scope (flux layer, deferred): No Flux Area (2.2.4), Fuzzy Track
(2.1.20), write splices (4.12); invalid sector number 245-247 is master-only
because `$F5-$F7` are Write Track commands.
