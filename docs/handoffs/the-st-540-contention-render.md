# #540 — the dot-sphere render: 302 lines of 313 — is the contention model the silicon's? (brief)

Written 2026-12-25 on branch `541-analysis-kit` off `origin/main` `b1e7f499` (the same branch
carries #541, the instruments this brief measures with). Ticket **#540**; its numbers came from
the #492 ask C sitting (`docs/handoffs/the-st-492-after-the-anchor-drift.md`, PR #539).

**This is a study ticket: the deliverable is an answer and, if the answer says the model is
wrong, the rule and its witness.** No guest is broken by this today — both machines play every
braindamage section; the demo's timeline simply lands a few fields apart because a per-field
loop of the demo waits on a VBL *flag*.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-540; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 540-contention /opt/data/the-st-wt/540-contention origin/main
cd /opt/data/the-st-wt/540-contention
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-counters check-beam check-blitter check-fdc; do
  printf '%-20s %s ok\n' "$c" "$($H $c 2>&1 | grep -cE '^ *ok ')"
done
```

Expected readings, re-taken on `b1e7f499` + #541 (Debug harness): `check-probe` **49**,
`check-trace-diff` **34**, `check-counters` **22**, `check-beam` **46**, `check-blitter` **106**,
`check-fdc` **83**. The env exports must be in the same command string as the run.

## 1. What the tree hands you

**The measurement, as the trace now says** (`analysis-cli probe --trace 10200:10202` on the
braindamage disks — floppy `9079582d5988370c.msa`, insert `e5afa1ae565c150c.msa` at frame 2300 —
then `analysis-cli trace-spans --trace trace.txt --from 7ac --to 7dc`):

| quantity | value |
|---|---|
| loop segment `$7AC` (bsr `$818`) → `$7DC` (bsr `$818`) | **642 760 ticks** |
| the wait's spin at `$818` (`tst.w $864; bpl.s`) | 210 iterations, **23 552 ticks** (104 a pass) |
| the render, `$7B0` → `$7DC` | **618 896 ticks = 154 724 CPU clocks = 302.20 lines of 313 = 0.9655 field** |
| headroom before the boundary | ~10.8 lines |
| instructions a frame | ~16 590 (frames.csv 10049→10099: 829 480 over 50) → ~9.3 clocks each |

(The #540 issue body and the #492 record quote 617 456 ticks / 301.49 lines — a scratch Python
pairing that missed one spin iteration; the trace-spans numbers above are the ones to work from.)

**The demo code** (RAM dump, disassembled; the section at frames ≈9 800–10 238):

- `$828` (vector `$74`): `move.w #−1,$864; movem; rte` — the section's VBL hook, a flag only.
- `$818`: `tst.w $864; bpl.s $818; clr.w $864; rts` — `bsr $818` waits for the next field.
- `$792…$7F4`: renders a buffer, `bsr $818`, renders the other buffer, `bsr $818`,
  `subq.w #2,$922; beq exit`. One field a render **only while a render ends before the boundary**;
  a render that overruns leaves the flag set, the wait returns at once and the demo free-runs,
  losing fields.
- Observed drift (the-st's demo state vs Hatari's at equal hit numbers): 0 at frame 10 000, +23 at
  10 500, +31 at the terrain counter's reset (the-st 10 936, Hatari 10 967), +44 by the cloth
  (12 400). Hatari's render is a few per cent longer than ours and crosses the 313-line boundary.
  Hatari has no trace instrument of ours; its duration is bounded only by the drift (≈4 % longer).

**What is documented.** `research/gstmcu-silicon-implementation.md` §5.1 (one slot, 250 ns),
§5.2 (one line, 512 clocks: the low-res slot budget table — 80 video words a line, 48 slots left
for sound and refresh), §5.4 (the bus and its grants: the 68000's answer is clocked on `ICLK8B`,
a lost slot costs 250 ns, a steal is cycle-granular). `design/system-control-unit.md` §3/§5 (the
answer rule, phases), `design/blitter.md` (busy/HOG gating, a HOG full screen = 512 000 ticks).
The effect runs across display lines (`DE` 56…376), so its clocks are instruction time plus
whatever the video fetch / blitter contention adds to it.

**The instruments** (#541 landed this sitting): `probe --state-csv` and `--lines-at F` (per-frame
/ per-line SCU state), `analysis-cli ram-diff` (dump pairs, word deltas), `analysis-cli
trace-spans` (the span above). Hatari's side: `scripts/hatari-shots.py` (shots and 1 MiB dumps at
chosen hits).

## 2. The questions, in order (each can invalidate the ones after it)

1. **What makes up the 154 724 clocks?** Split the render's span into instruction-entry time
   (the MAME-gated core's clocks for the executed instructions, summed from the trace) and the
   remainder — the waits the bus/contention and the blitter add. Is the remainder zero, a few
   hundred clocks, or tens of thousands?
2. **Which contention rule applies during this effect, and is it the documented one?** The
   display is on for lines 63…262 (low-res, 320 px, 4 planes): 80 video fetch words a line, 48
   slots left. Does the model charge the CPU/blitter only for the slots the video owns on the
   lines the effect actually runs across, at the documented 250 ns a lost slot? Read
   `SystemControlUnit.Phases.cs` / `SystemControlUnit.Raster.cs` against §5.2/§5.4 and say which
   clocks came from which rule.
3. **Is there a blitter stall in that span?** The effect is CPU-drawn (unrolled `or.w d6,(a3)`
   loops, `$0A1200…`), but check the loop's own calls (`$1254`, `$2214`, `$11A8`, `$8E2`) for a
   blit and its BUSY/HOG wait; if the blitter is idle here, say so and drop it from the budget.
4. **What would Hatari be doing differently?** Its render is ≈4 % longer (it crosses the
   boundary). It is a peer oracle, not the authority: name the rule our model uses and whether the
   study sources it (`documented`) or not (`derived`/`owns`/`declared reading`). **Do not slow
   the model to match Hatari** — a "fix" that makes the demo's phase match Hatari by timing would
   be the emulator's functional behaviour copied, not silicon.
5. **The decision.** Either the budget is the documented one (state the sum and the sources; the
   brief closes as a declared reading of the contention model, the residue recorded in
   `design/emulator-limitations.md` if an instant/term has no sheet) — or a rule in the budget is
   wrong against the study, in which case fix it with its witness and its fold ask.

## 3. Witnesses and bar

- A witness that grades *a contention term* belongs in `check-bus` / `check-phases` /
  `check-blitter` (a bench row on the documented slot arithmetic), red on the parent, green after.
- The budget itself is recorded in the after-record with the arithmetic (`instructions × clocks`
  + the contention terms = the measured span), each term citing the design sentence it comes from.
- The bar: `src/TheST.Machine` unchanged unless a rule turns out wrong (in which case: folds
  measured, both wake chains re-blessed, the owner's word; `check-probe`'s neutrality rows stay
  green); `scripts/validate.sh` PASS and `scripts/cpu-shape-check.sh` PASS on the clean committed
  tree with their stamps.
- A study that finds the model right lands docs only: the record, the brief rewritten to its
  closing state, and the proof the tree is unchanged (`git ls-tree -r HEAD -- src tools tests
  TheST.sln | sha256sum`).

## 4. Traps (all from the sittings that found them)

1. **The hit number is not the frame.** the-st hit 1 fires at frame 6 216.5 (`--call-lo c3062
   --call-hi c3062`: hit 6 000 at 12 215.5, one a field, 641 000–641 056 ticks apart). The
   demo's own counters (`$1FFE`, `$604F`) are the anchor — `hit + 6 216` is off by 23–44 fields
   there. Never anchor a compare on hit arithmetic.
2. **The probe's frame boundary is the END of its slab** (`Engine.Run(frame * 641 024)`), and
   `FrameCompleted`'s instant is that boundary; `--lines-at F` steps the engine into the slab
   that *starts* at boundary F (line 0 = the boundary itself).
3. **`--trace` lines are instruction entries** (`frame clock pc opcode`, ticks, 4 a CPU clock);
   `trace-spans` pairs a `--from` with the next `--to`. A span from a `bsr` to the next `bsr`
   includes the wait spin in between — subtract it (or measure `$7B0` → `$7DC`).
4. **Hatari's dumps are at the handler entry**, the-st's at the slab boundary — a counter
   stepped later in the field reads one step apart (the `$6036`/`$604A` pair at the cloth, #492
   record §2). Compare instants, not just values, when a mismatch is exactly one step.
5. **A DEMO's VBL-flag loop is a race by design**: its wait clears a flag that a hook sets;
   overrun = free-run. Do not "fix" the demo's phase by changing the machine's timing.
6. `M68000.PC` is the prefetch PC (`_au`); `LineGeometryAt` can differ by ±4 for the same clock.

## 5. Reading list

- `docs/handoffs/the-st-492-after-the-anchor-drift.md` — the drift, the counters, the bank decode.
- #540 (this ticket) and `docs/handoffs/the-st-492-braindamage-after-3d.md` §2.
- `research/gstmcu-silicon-implementation.md` §5.1, §5.2, §5.4; `design/system-control-unit.md`
  §3, §5; `design/blitter.md`; `design/emulator-limitations.md`.
- `design/machine-debugging.md` §4.1 (`--state-csv`, `--lines-at`), §4.2b (`ram-diff`,
  `trace-spans`), §4.3b (`hatari-shots.py`, `decode-bank.py`).
- `the-st-machine-debugging` skill — `SKILL.md`, `references/braindamage-map.md`,
  `references/tools.md`, `references/process.md`.
