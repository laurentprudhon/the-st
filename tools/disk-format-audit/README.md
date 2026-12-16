# Disk-format oracle audit suite

Tools for auditing `TheST.Emulator`'s five image readers/writers (`.st`, `.msa`,
`.dim`, `.stx`, `.stt`) against Hatari and Steem SSE, and their writers.

- `run_suite.py` — generates fixtures, drives the probe and the oracle
  transcriptions, writes `REPORT.md` and `results.json`.
- `oracles.py` — independent transcriptions of the vendored readers/writers with
  `file:line` references in their docstrings.
- `Probe/` — a small C# console app referencing `TheST.Emulator`; it exposes
  `summary`, `inspect`, `sector-image`, `encode-msa`, `encode-stx`,
  `sector-write`, `raw-write`.

It builds `tools/image-oracle/oracle.c` (Hatari's `.st/.msa/.dim` readers) into
`out/oracle_hatari` at runtime. Real images are read from
`/opt/data/cache/disk-images/images` when present (never vendored).

## Run

```bash
cd tools/disk-format-audit
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build Probe/Probe.csproj -c Debug
python3 run_suite.py
```

Generated files (`fixtures/`, `out/`, `Probe/bin/`, `Probe/obj/`) are ignored.
The findings and recommendations are in `docs/disk-format-oracle-audit.md`.
