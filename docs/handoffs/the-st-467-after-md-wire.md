# #467 — the internal slot's answer on the CPU clock's 4-tick grid — the after-record

**Record written 2026-12-20 by the session that executed #467 from
`docs/handoffs/the-st-467-md-wire.md`.** Base `8f2a93fd` (the #470 merge that landed the brief);
rebased onto `dca5b66f` (`#461` + `#472` landed in between — `src/TheST.Machine` byte-identical
between `8f2a93fd` and `dca5b66f`, tree hash `5115bcdf…`; the only source diff is `TheST.Emulator`
analysis code). Code `e4d77ff9` (the reader, the formula, the design reading and the rows); wake
chains `895b8aac`, scripted goldens `60093372`, bless `d3687918`, docs `08e8efde`; PR **#474**;
merge of `origin/main` `1f3be33a` (with `#472` and `#477`), one follow-up `590db371`. The branch
landed on `main` by fast-forward (the PR's head is the landed tip).

## What landed, per ask

| ask | what | where |
|---|---|---|
| A — remove the phase-0 slot loss | shape 1, **reader by sequence**: a cycle's read word is the `MD` record immediately before its `Answer` record's sequence (`ReadAnswerWord`, `md.IndexBefore(answerSeq)`), faulted → 0, dropped → 0; the same in the harness `WorkloadDriver` and `tools/disk-fdc-audit`'s `RawBus`; then `AckStrobe(a) = ((a + CycleTicks + 3) / 4) * 4` — the earliest instant on the CPU clock's 4-tick grid at or after `assertion + CycleTicks` | `src/TheST.Machine/Cpu/M68000.Bus.cs` (`EndCycle`, `ReadAnswerWord`), `Chips/SystemControlUnit.Phases.cs` (`AckStrobe`), `tools/validation-harness/BusDriver.cs`, `tools/disk-fdc-audit/Probe/Program.cs` |
| B — the design reading | `design/system-control-unit.md` §3's answer bullet and §5's CPU row rewritten; `AckStrobe` doc comment; a dated correction blockquote at the head of ADR 0011 (its falsifier 1 already stated the 4-clock reading); a dated note in study §5.4 saying the CPU's own cycle no longer has a slot-lost case | `design/system-control-unit.md`, `docs/adr/0011-memory-owns-the-slot.md`, `research/gstmcu-silicon-implementation.md`, `Chips/SystemControlUnit.Phases.cs` |
| rows and fixtures | `PhaseChecks.TheAcknowledge` recomputes design §3's formula from its words and asserts the 4-tick grid (9 assertions incl. off-grid 1, 7, 23); `CheckBus`'s S5 comment reads eight halves; `check-palette` `BusDelay` 16 895 → 20 274 iterations + one `nop`, `check-assets` `Delay` 13 700 → 16 440 (dbra 48 → 40 ticks; same instants re-measured) | `tools/validation-harness/{PhaseChecks,CheckBus,CheckPalette,CheckAssets}.cs` |
| goldens | `boot-scu-wakes` 7 179 095 → 7 134 899 wakes (`404ac1b1…`), `boot-mfp-wakes` 211 784 → 218 858 (`166b6399…`) (`--boot-only --re-bless`); scripted traces 29 842 → 29 804 lines and 5 223 → 5 225 lines (`--scripted-only --re-bless`, `1a9f8e70…` / `4a096172…`) | `tests/golden/` (`895b8aac`, `60093372`) |
| C — gates, bless, record | bless `d3687918`: folds `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… / fd8dcfd0…` desktop 891, `G8_BUDGET` 11.00 → 11.50 (`BootCommand.cs` `BudgetMs = 11.5`, `design/validation.md`'s G8 row and source row), owner's word 2026-12-20 *"ok, bless the folds, add +0.5 to the G8 budget"* | `scripts/cpu-shape-check.sh`, `tools/validation-harness/BootCommand.cs`, `design/validation.md` |

## The one rule that is new

The flip-flop is clocked on `ICLK8B`; its edges are one CPU clock apart (4 ticks). The answering
instant is one full bus cycle past the assertion on that grid, so **an assertion on the 4-tick
grid is answered 16 ticks (4 clocks) later whichever slot of the window it stood in** (phase 0 or
phase 8). The answer may stand at phase 0, the instant of a video group delivery, and the two
writers of `MD` share one wire — every reader of a cycle's data takes the record by sequence. The
CPU's own cycle has no slot to lose; a slot's worth of waiting (250 ns) is what a contended slot
or a granted master still costs.

## Witnesses

Probe trace, `/opt/data/cache/scratch-467/tr-after` vs `tr-before` (same replay, `--trace 7730:7734`):

| reading | before | after | Hatari |
|---|---|---|---|
| `$21722 lea (d8,pc,xn),a0` | 16 clocks | **12** | — |
| `$2175a dbf` | 12 | **10** | — |
| `$213d0` idle spin | 12 | **10** | — |
| `$21718` loop iteration | 2 272 ticks (568 clk) | **2 248 ticks (562 clk)** | — |
| per-field instructions | 10 508 / 10 508 / 10 513 / 10 530 / 10 526 | 12 409 / 12 449 / 12 238 / 11 858 / 11 869 | 10 347 / 10 366 / 11 270 |
| heavy `$21634` hits, clock → VBL | +147 616 ticks (1 181 instr) | +147 752 ticks (1 189 instr) | handler enters at 1 236 |
| first stream difference vs Hatari's hit 5 | index 1 181 (`$0c3062` vs `$21734`) | **index 1 189** (`$0c3062` vs `$21756`) | — |
| corpus `cpu-tests --corpus mame` | 317 500 / 317 500 exact | **317 500 / 317 500** | — |

Iteration 568 → **562**: the 6 loop wait clocks gone (4 on `$21722`, 2 on `$2175a`). The brief's
§3.A witness "iteration 558" (and the ticket's "~558") is 238 nominal + 320 blit without the
second blit's +4; **§1.6 measured and resolved without a blitter change**: the second stall's
164 vs 160 is the grant law, not a defect. `BR` goes up 4 clocks after the control write
(`design/blitter.md` §5) and the grant is given at the end of the CPU's current bus cycle (§6).
Blit 1's control write (`$21734`, tick 5008) arms `BR` at 5024, inside `$2173a`'s read cycle
(5024–5040) → the grant waits 4 clocks; blit 2's (`$2174c`, 5968) arms `BR` at 5984, exactly the
end of `$21752`'s first read → no wait. Start→release 172 vs 168 clocks = 4 request + wait + 4
take + 160 accesses (20 words × 2). No blitter change; the remaining 4 clocks per iteration are
that wait.

The heavy path to the VBL moves only 1 181 → 1 189 instructions because it is 60 % blit stalls
(89 064 of 147 752 ticks), unchanged by this ticket — the 4-clock grant wait plus the 160-clock
blits are what still separates it from Hatari's 1 236.

## The sharpest proof

Two-sided: (1) the parent's naive failure mode is reproduced by the tree's own row —
`check-io-widths` passes on the child with the sequence read and the phase-0 answer, the same
formula alone reds the boot (brief §4: 480 exceptions, `$FF9203` → `$0000`), so the reader and the
formula are one change; (2) the loop's own clocks read 16 → 12 on `$21722` and 12 → 10 on
`$2175a` while the corpus stays 317 500 / 317 500 exact-clock, i.e. the rule moved only where the
model says a slot stood in front of a read.

## Findings and traps

1. **The brief's §3.A witness `iteration 558` is 562** — it counted the second blit's +4 with the
   wait states; §1.6 is a separate grant-handshake measurement, not a loop wait (above).
2. **§1.6 resolved by the trace, no code change**: both blit stalls are the model's grant law
   (`design/blitter.md` §5–§6); `160/164` differs by where the 4-clock-deferred `BR` lands
   against the CPU's cycle end.
3. **The scripted wake traces move with a timing answer** (`--boot-only --re-bless` left them red;
   `--scripted-only --re-bless` re-cut 29 700 and 4 627 moved lines at first divergent instants
   8192 / 204816) — a trace line carries the answer, and here the answering instant itself moved.
4. **The book's bus chapters still state the old alignment rule** (`book/part-3/3.3` §2/§4,
   `3.4`, `part-4/4.2`, `4.3`) — filed as **#475**; the brief's ask B names design §3/§5 only.
5. **G8 is a host reading when a sibling session boots beside the gate**: the three blessed-tree
   shape stamps read the child 12.54 / 11.84 / 12.59 ms while the *parent* read 11.97 / 11.09 /
   13.34 ms against its own quiet 10.85 — `ps` named `#472-machine-debugging-workbench` running
   boots/checks in each window. The quiet series is stamp `runs/20261220T210109Z/shape`.
6. **The merge with #472 broke one of its own rows by timing (fixed in `590db371`)**: the probe
   fixture's loop counter lived at `$000506`, the plane-3 word of the 16-pixel group at `$0500`
   in the displayed bitmap, so its carries turned 6 pixels of the "static" fixture's picture —
   `check-probe`'s tail-static row passed on `70e0b528` and read red on the merged tree (frames
   51, 55, 58; `digests 3`). `LoopCounter = 0x000E_0000` makes the fixture static at any speed
   (`check-probe PASS`, digests 2); `design/machine-debugging.md`'s lines on the answer rule and
   the shape constants were brought to the post-#467 state in the same commit.
7. **Instrumentation never entered the tree**; the probe lives at
   `/opt/data/cache/scratch-467/probe`, the traces at `tr-before` / `tr-after`.

## The bar as it stands

- `scripts/cpu-shape-check.sh dca5b66f` on `d3687918` — folds PASS, mono fold PASS, corpus PASS,
  interface PASS (stamps `runs/20261220T215644Z`, `20261220T220709Z`, `20261220T221605Z/shape`);
  **G8 red on the host reading in all three** (parent's own absolute above its quiet 10.85 ms);
  the quiet series (stamp `runs/20261220T210109Z/shape`, same machine — the bless commit moved
  only the constants): parent 12.48 / 10.85 / 10.73, child 11.31 / 11.31 / 11.36 ms (median
  11.31 ≤ 11.50), desktop 10.64 / 9.82 / 9.82 vs 9.95 / 10.15 / 10.19 (275 vs 278 frames — the
  delta row waives). **The owner read the red row and the series and ruled the budget; the red
  row is kept, not dropped as fixed.**
- `scripts/validate.sh` on `d3687918` (`runs/20261220T222551Z`): **PASS** — G8 11.11 ms a frame of
  20.03 (budget 11.50, 10.05 on the desktop), n 1399, 68 221.3 pops a frame; boot desktop 1121,
  mono desktop 891; G1/G2 byte-identical; every other row green. (The 2026-12-20 19:38 run,
  `runs/20261220T193848Z`, was the pre-rebase tree: all PASS except G8 11.23 vs the old 11.00 and
  the two trace rows since re-blessed by `60093372`.)
- Folds (Debug, `boot --frames 1400`): colour `90dd15a9… / d9c67e7d…`, desktop 1121 (1119,
  sampled 1122), 68 221.3 pops; mono `f51dbedf… / fd8dcfd0…`, desktop 891, 66 575.3 pops.
- Budget: `G8_BUDGET` / `BudgetMs` / `design/validation.md` all say **11.50 ms**.
- **The merged tree (`590db371` = `d3687918` + `origin/main` `70e0b528` + the probe fixture fix)**:
  `cpu-tests --corpus mame` 317 500 / 317 500 state and exact-clock; `boot --frames 1400` (Debug)
  reads `90dd15a9… / d9c67e7d…`, desktop 1121, 68 221.3 pops, 58 631 007 batches — identical to
  `d3687918`'s folds — so the inbound range does not interact with the 4-clock answer grid;
  `check-probe` and `check-trace-diff` PASS; `check-scu-trace`, `check-mfp-trace`, `check-phases`,
  `check-bus`, `check-io-widths`, `check-palette`, `check-assets` PASS.

## What is left

- **#475** — the book chapters' prose (found beside the ticket, filed).
- **#450 / #451** — the S5 sound residues, open, untouched.
- The next brief on `origin/main` is `docs/handoffs/the-st-472-machine-debugging-workbench.md`
  (#472), filed by a sibling while this ticket ran.
