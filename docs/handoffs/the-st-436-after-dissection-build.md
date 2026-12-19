# #436 — after-record: the CPU's view contracts live apart from the chips' views

Written 2026-12-19 on the owner's host (WSL), off `origin/main` at `898b2c0c` (Merge #427). Branch
`436-cpu-dissection`, one code commit `b2eb31bd`, PR #437. Found while gating #434: #427 landed with
`scripts/cpu-shape-check.sh`'s interface row red.

## The break, measured

On `898b2c0c` alone: `python3 tools/cpu-dissection/gen.py` exits 0, then
`dotnet build tools/cpu-dissection/CpuDissection.csproj -c Release` fails with **75 `CS0246` errors**
in both the `Gen/Sync` and `Gen/Folded` variants (`ICpuView`, `IBusView`, `IWireLog`, `CpuBusCycle`).

#427 made `M68000 : ICpuView`, `BusGrant : IBusView`, `ValueLog : IWireLog` and put the interfaces in
`ChipView.cs` / `MachineView.cs`. Neither can be linked by the bench: `ChipView.cs`'s video, disk and
controllers views name `Chips.*` types (`VideoMode`, `VideoRaster`, `DriveSnapshot`, `DriveView`,
`TrackMap`, `StickMode`), and `MachineView.cs` names `ChipRuns` and the whole machine surface. #427
had gated on `validate.sh` only, which does not build the bench.

## What moved (`b2eb31bd`)

- `src/TheST.Machine/CoreView.cs` (new): `IBusView`, `CpuBusCycle`, `ICpuView`, `IWireLog` — moved
  verbatim from `ChipView.cs` and `MachineView.cs` (same namespace, same members, no behaviour).
  These are the contracts the CPU's own sources and the logs implement and that name no chip type.
- `ChipView.cs` keeps the chips' views; `MachineView.cs` keeps `MachineView`.
- `tools/cpu-dissection/CpuDissection.csproj`: links `CoreView.cs` (one file, not a stub — the bench
  compiles the machine's own declarations).
- `tools/cpu-dissection/Chip.cs`: a `Machine` static class with `ScuId = 11`, `BlitterId = 17` — the
  two ids `BusGrant.cs`'s explicit `IBusView` members name; the bench never reads them.
- `design/analysis-toolchain.md` §4.1 as-landed block names `CoreView.cs`.

## Witness

| row | before (`898b2c0c`) | after (`b2eb31bd`) |
|---|---|---|
| bench Release build | 75 errors (`CS0246`) | **0 errors, 0 warnings** |
| bench Debug build | failed | **0 errors, 0 warnings** |
| `gen.py` Sync + Folded | generated, both failed to build | generated, **Release build ok** |
| `TheST.sln` Debug + Release | built | built clean |
| `cpu-shape-check` interface row | **FAIL** | **PASS** — `cpu-surface` frozen, comment-states 0 findings, gen.py Sync+Folded Release build ok |
| corpus mame | 317 500 / 317 500 both columns | same |
| colour fold | `6b42ff6e… / 859b4816…`, desktop 939 | same |
| mono fold | `bba91c42… / 1bcfebfc…`, desktop 929 | same |

## Gates

- `scripts/validate.sh` — **PASS**, `runs/20261219T212639Z` on `b2eb31bd` (clean tree): 3,091 `ok`,
  0 `FAIL`; G8 **7.47 ms** of 20.03 (budget 7.50, 6.73 desktop), n 1329, 38 572.2 pops a frame; boot
  desktop 939; G1/G2 6 255 506 digest words identical; all `check-*` rows green.
- `scripts/cpu-shape-check.sh 898b2c0c` — corpus, folds, mono fold and **interface PASS**; the **G8
  row red on the host**: child 7.89 / 7.92 / 7.86 ms whole-run mean against parent 8.52 / 7.81 /
  7.88 on the same host (desktop deltas −0.31 / +0.12 / −0.06, median −0.06 inside the +0.6 slack;
  pops 38 572.2 both sides; desktop window 390 vs 390 frames). Same binary read 7.47 ms in
  `validate.sh` minutes earlier, and the parent `898b2c0c` read 7.30 ms on the quiet host in
  `runs/20261219T194700Z`. Series quoted, not hidden.

## Beside it

- #434's branch carries the SCU `SoundEnabled` stale burst-cursor fix (`c7704eda`, witnessed by
  `check-sound`'s `TheStaleBurstWake`, validate PASS `runs/20261219T192239Z`); its shape check was
  blocked by this ticket's interface row, and now re-runs on the merged tree.
- `tools/cpu-dissection`'s own README / FINDINGS §15 were left as they are: the bench's numbers did
  not move (same pops, same trace); only the build was restored.
