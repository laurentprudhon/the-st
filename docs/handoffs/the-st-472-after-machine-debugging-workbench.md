# #472 — the machine-behaviour debugging workbench — the after-record

**Record written 2026-12-20 by the session that executed #472.** Base `dca5b66f` (the brief's
merge on `origin/main`); commits: `38ea4f70` (the oracle driver, Slice C), `28fb05b4` (the probe
and `check-probe`, Slice A), `f7094af9` (`trace-diff` and `check-trace-diff`, Slice B),
`0ee93618` (the design doc and the skill, Slice D), `8a06290a` (the probe's member names renamed so
the ADR 0014 / ADR 0008 rows stay green), `a3635ef9` (the oracle driver's paths and break-PC
formatting, from the manual smoke run). Analysis/instrumentation only:
`src/TheST.Machine` untouched (`git diff --stat dca5b66f HEAD -- src/TheST.Machine` empty). #467's
branch was in flight during the sitting and was not merged or rebased on (the tree did not require
it; `origin/main` was still `dca5b66f` at the record's writing).

**The compiled tree is a content address**: `git ls-tree -r 8a06290a -- src tools tests '*.sln' |
sha256sum` (the commit the gate graded) and the same command at `a3635ef9` both read
`c8cf229281654fcb2ef22e41cbf94eaca7973a9711c930f3c20e1b96eee084a6` — the last two commits after
the graded code changed only `scripts/hatari-oracle.py` (not in that tree) and docs.

## The four slices, as landed

| slice | delta | witness |
|---|---|---|
| A — the replay probe in the tree | `TheST.Emulator.Debugger.ReplayProbe` sits beside `MachineDebugger` (the debugger layer owns the machine and its live views; `Analysis/` stays the CLI/parser/envelope layer, per `Kit.cs`'s partial-`Cli` pattern) with `ReplayProbeOptions` and the observation records (`ReplayFrameObservation`, `ReplayCallHit`, `ReplayRingEntry`, `ReplayPeekRequest`/`Result`, `ReplayFdcRow`); `analysis-cli probe` in `Analysis/ProbeCommand.cs`; `check-probe` + its `validate.sh` row | `check-probe` PASS — **42 `  ok  `** (~25 s, Debug harness) |
| B — the compare verb | `Analysis/TraceDiffCommand.cs`: `commonPrefix`, `firstDivergence`, per-PC / `--loop-pc` / `--spin-pc` counts, `--field-anchor` segmentation, the RAM diff by address class, the frames-CSV lag-4 scan; `check-trace-diff` + its `validate.sh` row | `check-trace-diff` PASS — **18 `  ok  `** |
| C — the oracle driver | `scripts/hatari-oracle.py` (stdlib only): binds the control socket, starts the vendored Hatari realtime, polls the swap word and swaps `--disk-a`, arms the `:N :trace :once :file` ladder with per-hit 1 MiB dumps, captures the `cpu_disasm` window, takes a final `.bmp` screenshot, writes the timeline JSON; `--self-check` (22 rows) | `--self-check` PASS (run by `check-probe`); manual smoke run below |
| D — knowledge | `design/machine-debugging.md`; `design/analysis-toolchain.md` §7.1/§9 rows; `.hermes/skills/the-st-machine-debugging/` (SKILL.md + `references/{process,braindamage-map,tools,evidence-map}.md`), README row, profile copy at `/opt/data/skills/the-st-machine-debugging` | committed with the code |

Both new checks are capability rows with explicit expected outputs — red was not required; the
rows were first run green on the literal fixtures and then re-run after every later edit
(`check-probe` 42, `check-trace-diff` 18 after the final commit).

## API and command deltas

- New public Emulator surface: `TheST.Emulator.Debugger.ReplayProbe` + its options/observation
  records (`ReplayProbeOptions`, `ReplayFrameObservation`, `ReplayCallHit`, `ReplayRingEntry`,
  `ReplayPeekRequest`, `ReplayPeekResult`, `ReplayFdcRow`). No `TheST.Machine` member changed; the
  five `MachineDebugger` views and the seam projections are untouched; no `debug-trace` projection
  was added (not required by the brief).
- New CLI verbs: `analysis-cli probe` and `analysis-cli trace-diff`; `Cli.Run`'s unknown-verb
  message names both. Probe JSON keys in order: `ok, verb, frames, pc, instructions, machineTime,
  callHits, traceLines`. Files under `--dir`: `trace.txt`, `calls.txt`, `frames.csv`,
  `ram-F.bin`/`ram-hit-H.bin`, `picture-F.ppm`, `peek.txt`, `fdc.txt`, Debug-only `cycles.txt` —
  formats in `design/machine-debugging.md` §4.1 (the scratch probe's own; `--peek` LEN is hex).
  `trace-diff` payload: `ok, verb, files, stLines, hatariLines, commonPrefix, firstDivergence,
  counts, fields, ramDiff, framesCsv` (§4.2). Release watch refusal:
  `{"ok":false,"error":"probe: cycle watch is a Debug-build instrument","where":"probe"}`, exit 1.
- New harness commands `check-probe` and `check-trace-diff`, their `validate.sh` rows after
  `check-st-calls`, and the two new `Program.cs` usage lines.
- New script `scripts/hatari-oracle.py`: flags, timeline schema, exit codes 0/1/2/3 in
  `design/machine-debugging.md` §4.3.
- `ReplayProbeOptions.Digest` is named `PictureSha` (the `--no-digest` flag is unchanged) — see
  the first gate run below.

## Deviations from the brief's shapes (named)

- **Where `ReplayProbe` lives**: `TheST.Emulator/Debugger/ReplayProbe.cs`, beside `MachineDebugger`
  (the brief asked to say which).
- **The `check-probe` fixture** is a literal 256 KB fake ROM (reset vector → `$00E00040`, a
  370-byte guest program) and two literal 720 KB `.st` disks, built in the check and written to the
  temp directory — not an EmuTOS boot and not a committed binary. The guest starts the drive motor
  (`0x08` Type I Restore, `h = 1`), waits past the 480 ms spin-to-speed, reads track 0 side 0
  sector 2 to `$080000`, waits, reads it again to `$080800` after the `--insert-at 38` boundary,
  then loops incrementing `$000506`.
- `calls.txt` is written only when `--call-lo`/`--call-hi` is given (the scratch probe wrote an
  empty one unconditionally); `--fdc-log` writes the last 120 rows (the scratch probe's print
  tail), not the whole log.
- The oracle script resolves every path to absolute (Hatari's cwd is `--out`) and formats the
  breakpoint PC from its integer address; both were fixed in `a3635ef9` after the smoke run.

## The witnesses, before and after

| witness | base `dca5b66f` | branch |
|---|---|---|
| Debug / Release / harness builds | 0 warnings, 0 errors | 0 warnings, 0 errors (both configs, harness project explicit) |
| `scripts/check-layers.sh` | PASS | PASS — 16 `   ok` |
| `check-probe` | — (new) | PASS — **42 `  ok  `**, ~25 s, Debug harness |
| `check-trace-diff` | — (new) | PASS — **18 `  ok  `** |
| `check-debugger` | PASS | PASS — 36 assertions |
| `check-scu-trace` (wake chain) | PASS | PASS — golden `8b1fabdb…` (sha256 `8b1fabdbb9063bc9…`), 29 842 lines / 29 457 wakes |
| `check-mfp-trace` (wake chain) | PASS | PASS — golden `7cc4be79…` (sha256 `7cc4be79419626f7…`), 5 223 lines / 4 838 wakes |
| `src/TheST.Machine` | `dca5b66f` | unchanged (diff empty); compiled tree sha256 `c8cf2292…` at the graded commit and the tip |
| `boot --frames 1400` (Debug, gate stamp) | `654642d0… / 7288a4c4…`, desktop 1124 | `654642d0c3755a18… / 7288a4c4b8bfabc4…`, desktop 1124, 66 450.5 pops a frame, 16 623 189 instructions — equals `EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_DESKTOP` |
| mono `boot --frames 1400 --monitor mono` (Debug) | `309aa22f… / 3ce6c8c7…`, desktop 894 | `309aa22fcaf5b048… / 3ce6c8c767b4483d…`, desktop 894, 64 862.5 pops a frame, 13 529 167 instructions — equals `EXPECT_MONO_DIGEST`/`EXPECT_MONO_STREAM`/`EXPECT_MONO_DESKTOP` |
| `cpu-tests --corpus mame` (Debug) | 317 500 / 317 500 | 317 500 / 317 500 passed, 0 failed; exact-clock 317 500 (100.0 %), 14.9 s |
| `scripts/validate.sh` | — | **FAIL — 3 067 `   ok `, 1 FAIL (G8, below)**, stamp `runs/20261220T211109Z` |

### The gate and the G8 question

Two runs, same machine code:

- **gate 1**, stamp `runs/20261220T201857Z`, tree `0ee93618`: 3 066 `   ok `, **2 FAIL** — the
  ADR 0014 boundary falsifier matched the probe's `Ram` member names and the ADR 0008 §6 Release
  grep matched `ReplayProbeOptions.Digest` (`set_Digest`). Both were name collisions, fixed in
  `8a06290a` (`Ram` → `RamDump`, `Digest` → `PictureSha`); no behaviour changed. G8 read **10.85 ms**
  (desktop 9.85) — green.
- **gate 2**, stamp `runs/20261220T211109Z`, tree `8a06290a` (the graded commit): **3 067 `   ok `,
  1 FAIL** — everything green except G8: **11.40 ms** a frame (desktop 10.21, n 1399, 66 450.5
  pops a frame, budget 11.00). The two renamed rows are green here
  (`0 references outside the stores…`, `release assemblies carry no Digest symbol and no ASSERTION
  text`), and `check-probe`/`check-trace-diff` are green inside the gate.

The G8 red is a host reading, quoted with both series:

| series | frame_mean | desktop | loadavg (around the run) | pops/frame |
|---|---|---|---|---|
| gate 1 (same machine code, earlier, `runs/20261220T201857Z`) | 10.85 ms | 9.85 | — (gate running) | 66 450.5 |
| gate 2 (`runs/20261220T211109Z`) | 11.40 ms | 10.21 | — (gate running) | 66 450.5 |
| branch alone, quiet (`harness Release boot --frames 1400`) | 11.20 ms | 10.17 | 0.31 | 66 450.5 |
| **parent `dca5b66f` alone, quiet** (detached worktree, Release built there) | **11.37 ms** | 10.41 | 0.93 | 66 450.5 |

`ps` caught no sibling harness during gate 2's G8 row (the sibling's `cpu-shape-check` on
`467-md-wire` ended 21:11, before the gate started; no other worktree wrote during the boot). The
unchanged parent alone reads over the 11.00 ms budget on a quiet host with the same 66 450.5 pops
a frame — the host is reading ~0.4–0.6 ms above the #452 quiet baseline (10.75 ms median), and the
same code flipped 10.85 → 11.40 between two runs. No bless is owed and the probe does not touch the
machine.

**The owner's ruling (2026-12-20, in the session, on the table above): "ok with G8, you can
merge".** The G8 red is kept in the record as a host reading, not dropped as fixed; PR #476 was
merged at `30a2405d` (Merge #472, parents `dca5b66f` and `1f0342a7`), the compiled-source tree
sha256 on `origin/main` is `c8cf2292…` unchanged, and issue #472 was closed with the graded table
and the ruling.

## The sharpest proof

`check-probe`'s **neutrality section**: the same 58-frame fixture (fake ROM + two literal disks,
disk B inserted at frame 38) run once through `analysis-cli probe` with every observation enabled
(digest, trace window, call ring, RAM dumps, peeks, pictures) and once through a plain
`TheST.Machine.Machine` with no probe at all ends at the same **752 008 instructions**, PC
`e001ae`, machine time `37 179 384`, **byte-identical 1 MiB RAM** (compared in full) and the same
committed-picture digest (`B4A9A1494A783556`). The instrument changes nothing it reads; and since
`src/TheST.Machine` is untouched, the boot folds and both wake chains are back at their constants
(quoted above).

## The manual oracle smoke run

```
python3 scripts/hatari-oracle.py \
  --disk-a /opt/data/the-st/store/9079582d5988370c.msa \
  --disk-b /opt/data/the-st/store/e5afa1ae565c150c.msa \
  --hits 3,5,9 --trace-from-hit 5 --trace-to-hit 9 \
  --out /opt/data/cache/scratch-472/oracle-smoke --timeout 300
```

Exit 0, wall 2 m 32 s: connected to the control socket; ladder armed at `$21634` (`:3`, `:5`, `:9`);
the swap word `$F01FE == $C60A` seen at **43.8 s** and `hatari-option --disk-a e5afa1ae565c150c.msa`
sent; hits 3/5/9 dumped at **151.6 s** (`hatari-h{3,5,9}.bin`, 1 048 576 B each); the `cpu_disasm`
window between hits 5 and 9 captured **44 315 trace lines** (`hatari-trace.txt`, 2 669 599 B); final
`.bmp` screenshot 1 377 846 B; timeline JSON written with `swapped: true`.

Before the fix (`a3635ef9`) the same command failed twice for real defects the self-check could
not see: Hatari's cwd is `--out`, so the default relative `--tos` was not found; and the ladder
armed `$136756` (decimal text of `0x21634` re-parsed as hex). Both fixed in `a3635ef9`; the
regression row is in `--self-check` (22 `ok`).

## Findings and traps beside the ticket

1. **Fixed in `8a06290a`**: `ReplayProbe`'s member names collided with two repo-wide grep rows
   (ADR 0014's `\b(Ram|Rom|MachineBytes)\b` boundary and ADR 0008's `Digest` in the Release
   harness assembly). Watch the words in any new `src/` member name, not only the logic.
2. **Fixed in `a3635ef9`**: the oracle script's path resolution and integer-PC formatting (§ above).
3. **A guest FDC read started with `h = 1` (keep motor) returns Record Not Found until the drive
   has spun to speed.** `Floppy.MotorOn` starts the motor and returns at once, but the drive's
   first index is `MOTOR ON + 480 ms` (`DiskDrive.SpinToSpeedTicks`), so `Search` finds no index
   and the read ends RNF. `h = 0` waits six revolutions; the check-probe fixture instead starts
   the motor with a Type I Restore (`0x08`, `h = 1`) and waits a 6-outer `dbra` delay (≈29 fields)
   before the read.
4. **Polling the FDC status right after the command write can read the pre-command status** (the
   command coroutine has not run yet). A poll loop must first wait for BUSY to rise, then for it
   to fall; a single "not busy" check exits immediately and the read lands later with unexpected
   DMA bytes.
5. **The 3-bit-cube PPM** in `--picture-at` is the scratch probe's own conversion (`R` bits 8–10,
   `G` 4–6, `B` 0–2, ×255/7), not the ST expansion; 1024 × 758 × 3 + 16-byte header = 2 328 592
   bytes on the colour tube.
6. **The fake-ROM fixture's picture digest is not one value across the run**: the first committed
   field has its own digest before the tube's state settles; the check asserts the last two frames
   share a digest, not a single digest for all 58.
7. **`--peek`'s length is hexadecimal** (the scratch probe's contract: `F:ADDR:LEN`, FRAME decimal,
   ADDR and LEN hex); documented in `design/machine-debugging.md` §4.1 and the skill's `tools.md`.

## Traps to preserve (from the brief, unchanged)

The brief's §5 list stands (single-sided decodes; `--insert-at` without `:PATH`; Hatari realtime
and the control-socket prefixes; the probe clock in model ticks; the `MD` collision; hang guards;
demo-relative anchors; Debug vs Release cost; EmuTOS timeout fixtures; G8 on a quiet host; `runs/`
bulk; file-not-directory `--out`; `LineGeometryAt` ±4; `M68000.PC` prefetch; probe neutrality).
They are indexed in `.hermes/skills/the-st-machine-debugging/SKILL.md`.
