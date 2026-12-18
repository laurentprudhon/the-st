# #408 — after validate: rebase, re-bless on the combined tree, merge, close

> **State 2026-12-18 (end of the session).** Branch **`beam-raster`** (worktree
> `/opt/data/the-st-wt/video-raster-design`), tip **`e5676a8a`**, **pushed** to
> `origin/beam-raster`. `scripts/validate.sh` on that tip: **PASS** — G8 7.30 ms a frame of 20.03
> (budget 7.50, 6.67 on the desktop), n 1330, i7-12700H × 20, 38 571.1 pops a frame; G1/G2/G3…G7,
> witness #132, host loop green. Issue **#408 OPEN** — merge and close not done: `origin/main`
> moved 9 commits ahead while we worked.

## What is already on the branch (do not redo)

- Commits (oldest → newest): `82cae68c` (seam B) … `a3393661` (remaining checks re-based),
  `11406af5` / `7f147d38` (wake chains / folds blessed on the #395–#402 tree, `origin/main`
  `9d23adf2`), `af4f213b` → `2d79b8fd` → `278927ce` → `cb336c92` (G8 perf: run buffer,
  `PaintGroup`, packed cell flag, DE cursor cache, held-block path; all behaviour byte-identical),
  `f58ec974` (G8 delta ruling: `G8_SLACK` 0.3 → **0.6**), `7f180265` (G8 budget re-cut:
  `G8_BUDGET` 7.00 → **7.50**, `BootCommand.cs` `BudgetMs = 7.5`), `e5676a8a` (desktop windows may
  differ by one frame — the tube commits at the field wrap).
- Owner's words recorded in those commits (2026-12-18): "bless the folds", "bless the wake chains
  too", "ok, take the G8 ruling with these numbers", "increase the G8 budget to 7.5 ms (the cost
  of the accurate per pixel screen rendering). ok with the new desktop frame, result of
  improvement work in other parallel sessions."
- Perf outcome: the tick-accurate tube costs parent + ~0.5–0.6 ms CPU on the desktop window
  (probe: child 4.57–4.70 vs parent 4.00–4.03 ms/frame). Six emitter variants tried, four kept
  (all byte-identical: `digest_sha256=203860cb…` / `stream_sha256=9af30cf6…` colour,
  `68498ba1…` / `bf16dffc…` mono at 300 frames hit at every step).

## The blocker

`origin/main` is now **`e7c1d637`** (9 commits: the #378–#385 controllers tree, ending in its own
re-bless of the boot wakes and folds). Files changed on **both** sides since the merge base:

- `scripts/cpu-shape-check.sh` (fold & wake constants + blessing record comments)
- `scripts/validate.sh`
- `tests/golden/boot-scu-wakes.txt`, `tests/golden/boot-mfp-wakes.txt`
- `tools/validation-harness/IoPollChecks.cs`, `tools/validation-harness/Program.cs`

The **combined** tree (controllers + beam raster) has fold digests, wake chains and a G8 frame
time that *neither* side measured. They must be measured and blessed fresh on the merged code.

## §0 — the block to run first

```bash
cd /opt/data/the-st-wt/video-raster-design      # or a fresh worktree off origin/beam-raster
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-beam-raster
git fetch origin
git rebase origin/main
```

Expected conflicts: the six files above. Resolve `scripts/cpu-shape-check.sh` by taking HEAD's
(`e7c1d637`'s) constants **as placeholders** and keeping every beam-raster comment/record block;
golden files (`tests/golden/*`) are re-blessed next, not hand-merged. `Program.cs` /
`IoPollChecks.cs` / `validate.sh` are expected to be additive — keep both sides.
Build the harness after the rebase:
`dotnet build tools/validation-harness/validation-harness.csproj` (FAIL on any ` error `).

## §1 — re-measure and re-bless on the merged tree

The owner's blessings of 2026-12-18 cover these numbers; quote the word and the dates in the
script comment exactly as the existing records do.

```bash
H="dotnet tools/validation-harness/bin/Debug/net11.0/validation-harness.dll"
# folds (≈2 min each, Debug, 1400 frames)
$H boot --frames 1400 --out "$TMPDIR/m-f-c" 2>&1 | tail -1
$H boot --frames 1400 --monitor mono --out "$TMPDIR/m-f-m" 2>&1 | tail -1
grep -hE 'digest_sha256|stream_sha256|frames_to_desktop|pops_per_frame' \
  "$TMPDIR/m-f-c/run.state" "$TMPDIR/m-f-m/run.state"
# wake chains: boot chain + scripted traces (see check-scu-trace --re-bless)
$H check-scu-trace --re-bless
$H check-mfp-trace --re-bless
```

Write the new 8-hex EXPECT_* prefixes and the desktop-executed counts into
`scripts/cpu-shape-check.sh` (both the colour and the mono block, around the `EXPECT_DIGEST=`
lines) with a dated "Re-measured on the #378–#408 merged tree" record; keep the old values in the
comment chain. Re-run `check-scu-trace` / `check-mfp-trace` **without** `--re-bless` to confirm.

Possible surprise: the controllers commits may change boot frames/timing subtly; if a fold or
wake number fails to reproduce byte-identically across two runs, stop and report (that would be a
real interaction bug, not a blessing question).

## §2 — re-run the gates, then merge and close

```bash
$H boot --frames 300 --out "$TMPDIR/chk"   # sanity before the long runs
scripts/validate.sh                        # ≈18 min; must print PASS and G8 ≤ 7.50
scripts/cpu-shape-check.sh $(git rev-parse origin/main) 2>&1 | tail -20
```

`cpu-shape-check.sh` G8 row: parent = `origin/main` (`e7c1d637`), 3 interleaved Release pairs.
Bars: `G8_SLACK=0.6` (desktop delta), `G8_BUDGET=7.50` (child median frame), desktop windows may
differ by one frame. Last measurements on the pre-controllers parent: desktop delta
+0.56 / +0.74 / +0.93 and child median 7.40 / 7.71 / 8.10 across three runs — the host was noisy
(load 0.3 → 0.95). If it lands red on noise alone, re-run on a quiet host; do **not** re-cut
either bar without a fresh word from the owner.

If both gates pass:

```bash
git push origin beam-raster
tok=$(git remote get-url origin | sed -E 's#https://x-access-token:([^@]+)@.*#\1#')
export GH_TOKEN="$tok" GH_REPO=laurentprudhon/the-st
# fast-forward main (origin/main is now an ancestor after the rebase)
git push origin HEAD:main
gh issue close 408 -c "Beam raster landed: <validate.sh G8 line>; folds/wakes re-blessed on the merged tree (<digests>)."
```

If `origin/main` moved again, rebase once more and re-measure §1 (the numbers are tree-specific).

## Traps learned this session (do not repeat)

- The harness binary in `tools/validation-harness/bin/Debug/net11.0/` is **stale until rebuilt**;
  after editing constants or source always `dotnet build` before believing a check.
- The scratch probe (`/opt/data/cache/scratch-beam-raster/{probe,pm}/`, Release) measures
  min-CPU over 3 × 120 frames after a 999-frame warm boot; it swings ±0.15 ms when another
  session's `validate.sh` is running. Compare interleaved with `pm` (origin/main probe build).
- Do not commit anything from `runs/` or scratch; `git status` must show only `src/`, `scripts/`,
  `tools/`, `design/`, `docs/`, `tests/golden/` changes.
- A stale `validation-harness` Debug binary after a conflict resolution silently runs the old
  expectations — the first thing to rebuild after the rebase.
