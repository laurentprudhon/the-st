# A tick-accurate emitter (the tube's painting) and its G8 plateau

When the screen model moves from a planned-chunk raster to a per-32 MHz-tick tube, the frame cost rises as per-pixel work and then
plateaus. Plan the probe before the variants; six variants of the inner loop can all land on the same number.

- **Cheap behaviour gate before any check family**: a perf refactor of the video emitter is behaviour-preserving iff a 300-frame
  boot's `digest_sha256` **and** `stream_sha256` match the pre-change build for colour and for mono
  (`boot --frames 300 [--monitor mono]`, ~17 s each; compare `run.state` lines). Use it after every emitter refactor; run
  `check-beam/picture/palette/video/view/counters/video-oracles/reset` before committing and `validate.sh` at the end. An
  experiment that measures neutral is **reverted** (simpler code over unearned complexity) — the owner says "we'll see" and
  expects a measured no to be rolled back.
- **What paid in the emitter**:
  - batching per-pixel `Paint` calls into a run buffer + `PaintGroup` (64 000 calls → 4 000);
  - packing the painted flag into bit 15 of the 0RGB cell (0RGB uses bits 0–11) so one 64-bit store covers a 4-tick pixel and
    the second byte array disappears; `Project` and `CaptureField` mask the flag off so the face and `Signal` stay pure 0RGB;
  - caching the wire-log cursor index beside its sequence (the log's `IndexAfter` scans from the tail and was called per
    emitted stretch); the cached index is valid only while `log[cached].Seq == seq`, so a ring trim falls back to the search;
  - a held-block path in `ProcessGroup`: when a group record finds the pipeline at a reload boundary one group behind it
    (`_nextPixelTick + 64 == g`, counter 15, bit ≥ 16, stages `0xF`) with DE high and no DE edge across the 16 pixels, the
    reload, the 16 colours and the record's own 4 loads are done in one step, and the cells are painted **lazily** when the
    clock next moves (palette/mode writes must be able to split the block at their own instant). A partial release must
    restore `bit = n`, `counter = (15 + n) & 15`, `nextPixelTick = start + 4n` and let the general path finish; DE is
    re-checked at release, counting `PixelsEmitted` the way the general path counts (DE-high pixels only).
- **What measured neutral (do not re-try without a new instrument)**: a `Vector128` gather of palette indices, nibble-table
  gathers (4 px/lookup), wider runs (one call per line window instead of per 16 px), inlining the store loop. An ablation with
  the colour routine stubbed showed the colour computation is only ~0.1 ms of the ~0.6 ms emitter cost; the rest is per-group
  control + cell stores (~100–130 ns per group, ~10 ns a pixel) — the scalar floor. Prove where the cost is with a stub
  before designing another gather; when the residue is a flat per-pixel floor, stop and take the gate ruling.
- **A seam that moves *when* the picture commits** (last active group → field wrap / VSYNC) shifts the harness's desktop
  detection by one frame, so `cpu-shape-check.sh`'s desktop window reads e.g. 390 vs 391 frames a side: the like-for-like
  guard must accept a ±1-frame window, or the row fails on the guard and not on the machine. The script's wall-clock desktop
  delta reads larger than a Release min-CPU probe's delta on the same trees (~+0.9 vs +0.57 ms); quote the probe for
  attribution, the script for the verdict.
- **Gate constants live in four places; a ruling touches all**: `BootCommand.cs`'s `BudgetMs` (source of truth: writes
  `frame_budget_ms`, grades `g8`), `G8_BUDGET`/`G8_SLACK` in `scripts/cpu-shape-check.sh`, the `validate.sh` comment and the
  G8 row of `design/validation.md` — plus any hard-coded `0.3 ms` in the script's printed strings (interpolate the
  variable). A budget or slack re-cut is the owner's dated word quoted verbatim in each place; never inferred from a
  measurement, and the delta allowance (slack) and the budget are separate rulings.
- **Instrumenting `Video` with Stopwatch wrappers distorts hard** (the inlined core stops being inlined; 4.6 → 8.7 ms): use it
  only for ranking, counters only for counts, and remove it before the measuring. A probe project that fails to compile still
  **runs its previous binary** (`dotnet bin/.../probe.dll` after a failed build) — check for 'Build succeeded' before
  believing a probe number that looks like an instrumented one. Scratch probe pattern: keep a tiny console project outside the
  repo referencing `TheST.Machine`, warm 999 frames, then min-CPU over 3×120 frames, interleaved with the same probe built
  against a parent worktree.
- **After a long campaign, rebase onto moved `main` before trusting fold/wake constants**: another session's commits include
  their own re-bless of the folds and wakes, so the overlap (`scripts/cpu-shape-check.sh`, `scripts/validate.sh`,
  `tests/golden/boot-*-wakes.txt`, `IoPollChecks.cs`, `Program.cs`) conflicts and the merged tree's fold digests, wake
  chains and G8 time belong to *neither* side — re-measure the 1 400-frame colour+mono folds and both wake chains on the
  combined tree, write fresh dated bless records, then run `validate.sh` + `cpu-shape-check.sh` before merging and closing.
