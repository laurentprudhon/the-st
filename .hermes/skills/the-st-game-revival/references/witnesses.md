# Witnesses — what a sitting reproduces and what its landing must prove

All numbers on `the-st` `0d98cd1e` (the tip the S1 sitting cut from; the brief for S1 named
`c2602eb1`, and `origin/main` moved with #467 in between — re-take on the tip you name).

## The quick readings (fast; re-take on your worktree's fresh build)

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export TMPDIR=/opt/data/cache/scratch-<ticket>; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected: `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`,
`check-assets 54`, `check-probe 42`, `check-trace-diff 18`. (`check-input-map` boots EmuTOS and is
not a quick reading; `check-probe` ~25 s.) If a count differs, the binary is stale or the tree has a
new file — re-build (`dotnet build-server shutdown` first if a concurrent build bit).

## The machine's readings (analysis-only tickets must leave them unmoved; no bless owed)

- corpus: `$H cpu-tests --corpus mame --dir tests/680x0/mame --quiet --out <f> --failures <f>` →
  `317,500 / 317,500 passed, 0 failed`, 127 opcode files, 1 389 374 bus cycles.
- folds (Debug, `boot --frames 1400`): colour `digest 90dd15a9… / stream d9c67e7d…`, desktop 1121,
  68 221.3 pops/frame, 58 631 007 batches; mono (`--monitor mono`): `f51dbedf… / fd8dcfd0…`,
  desktop 891, 66 575.3 pops/frame, 53 357 076 batches. (A Debug mono boot exits 1 with G5/G6 red
  against the colour catalogue and G8 not measured in Debug — inherited, not your change.)
- wake chains (`check-scu-trace`, `check-mfp-trace`): SCU 7 134 899 wakes over 100 frames, sha256
  `404ac1b1…`; MFP 218 858 wakes, sha256 `166b6399…`. The constants live in
  `scripts/cpu-shape-check.sh` (`EXPECT_DIGEST`, `EXPECT_STREAM`, `EXPECT_DESKTOP`,
  `EXPECT_MONO_*`, `G8_BUDGET=11.50`, `G8_SLACK=0.6`); read them on the tip, never quote an older
  brief's numbers.

## The S1 unpack witnesses (the sitting's own — #477 S1)

| witness | reading |
|---|---|
| probe (2 600 frames) | `pc e13ca2`, 12 731 312 instructions, 17 s; screen at `0x0F8000` 1 080 → 7 180 non-zero bytes by frame 1200, stable to 2600 |
| load base | `0x0157D4` (file offset delta in RAM at frame 800; text at `0x0157F0`) |
| depacker re-implementation | `depack-rick.py RICK.DAT` → 227 278 B, sha256 `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7` |
| byte-for-byte proof | decoded text (227 246 B) == RAM at `0x0157F0` at frames 1200 and 1600, **0 diffs** |
| decompile census (unpacked bootstrap) | 1 function, 19 instructions, 16 statements (tier 1/2/3 = 3/11/5), 72 code bytes of 227 246, unknown 227 174 (`0x015838..0x04CF9E`) |
| `compile --verify` | `equal: true` (header 28/28, text 227 246/227 246, data 0/0, reloc 4/4), rebuilt prg sha = `3401459f…` |
| packed `RICK.DAT` round trip | 177 instructions, 4 functions, 552 code bytes, 99 178 payload as data, `equal: true`, rebuilt sha = `f5d3676b…` |
| `.stx` boot (800 frames) | never reaches desktop; pc `$E13CA2`, 30 disk commands, 28 interrupts, 0 dropouts, fdc track 54 |

## What a landing must prove

- **Docs-only (no source change)**: `git diff --stat <base> HEAD -- src/TheST.Machine` empty and
  `git ls-tree -r <base> -- src tools tests '*.sln' | sha256sum` == the same on `HEAD`; the quick
  readings and the machine readings above re-taken on the committed tree (or its unchanged source
  tree); `scripts/validate.sh` not owed/not run — say so plainly in the record. The record quotes
  the base sha and which readings were re-taken on the tip.
- **Code lands (analysis layer)**: both builds 0/0 and the harness project's own build 0/0;
  `scripts/check-layers.sh` PASS (16 `ok`); affected checks green with the run's own counts; new
  check registered in `tools/validation-harness/Program.cs` and `scripts/validate.sh` with its own
  `ok` prefix; `scripts/validate.sh` PASS with a stamp on the clean committed tree (`TMPDIR` own,
  no sibling harness running; G8 is the box's reading — quote the series and the parent alone).
- **No bless is owed** by an analysis-only ticket: the folds, both wake chains and the corpus stay
  where `cpu-shape-check.sh` has them.
- Records and commits: one docs commit for the record; commit messages through `-F <file>` (never
  `-m` with backticks); commit stat verified with `git show --stat HEAD`.
