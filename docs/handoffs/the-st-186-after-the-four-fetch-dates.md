# #186 after the four fetch dates: the spike said no, the view draws them, the machine keeps the fold

Written 2026-12-08 UTC, at the end of the session that measured the silicon shape and landed the drawing.
Every number below was measured on this host (`870297b033e658`, i7-12700H); each names the command or the
file that produced it.

## 0. Where the tree is

```bash
cd /opt/data/the-st-wt/186-fetch-dates
git log --oneline -2                  # the two commits, on top of origin/main's db97504
git status --short                    # clean; runs/ is git-ignored
```

| commit | what |
|---|---|
| `918b988` fetchtimeline(#186) | `FetchTimelineProjection` and its four types in `src/TheST.Emulator/View/`; `check-view`'s eight new rows (80 → 88) |
| `c6283ff` docs(#186) | `design/video.md` §2's dated block, the harness's usage text and `validate.sh`'s step comment |

The machine did not move, so this is a main-line landing and not a blessing: no pair, no picture, no
record, no wake.

## 1. Part A — the spike: the four fetches as real dates, measured

The brief's Part A builds the honest silicon shape in a throwaway worktree and measures it before any
landing: the fetch buffer moves to Video (`AcceptWord` inside the System Control Unit's wake, never a
wire), each word gets its own `MD` record at its own instant, and the group record stays where it was.
Two variants, one flag apart: **N** four scheduled dates a group (`group − 48, − 32, − 16, group`),
**F** three dates and the fourth performed inside the delivery wake. Four alternating `--frames 1400`
Release pairs against the parent, `ab-pair.sh`, every pair's `loadavg` 1.13–1.58 with a sibling session's
harness live (its boots held one core through the series; the parent's own absolute moved 7.36–8.47 ms,
so only the pairs are read).

| reading | parent (`dc3ea1b`) | spike F | spike N |
|---|---|---|---|
| `frame_mean_ms`, four pairs | 7.88 / 7.46 / 7.78 / 7.36 (median 7.67) | 7.99 / 8.46 / 8.35 / 8.36 (median 8.35) | 9.08 / 8.57 / 8.29 / 8.20 (median 8.44) |
| delta (parent − spike), per pair | — | −0.11, −1.00, −0.57, −1.00 — **median −0.79** | −1.94, −1.25, −0.97, +0.27 — **median −1.11** |
| `suspensions_per_frame` | 42 927.4 | 50 157.7 | 50 157.7 |
| `pops_per_frame` | 39 142.8 | 39 142.8 | 39 142.8 |
| `scu_events` (936 frames) | 4 517 135 | 15 749 135 | 19 493 135 |
| `groups` / `bus_cycles` / `instructions` | 3 744 000 / 14 740 074 / 6 207 381 | the same | the same |
| `run.digest` / `run.stream` (Debug 1400) | `6ab0d3ca…` / `7e1efb50…` | `c18ee1bb…` / `a5a16999…` | moved by construction |
| `batches` / `instructions` / desktop | 21 803 865 / 6 207 381 / 786 | 28 179 296 / 6 207 381 / 786 | the same movement |
| `sha256(frame.ppm)` | `ccdf5c1b…` | **`ccdf5c1b…` — the picture did not move** | the same code path |

**The verdict is the brief's rule applied as written**: the folded variant's median delta is **+0.79 ms**,
against a headroom of 0.04 and a confirmed threshold of +0.25 — the honest silicon shape cannot pay for
itself. Part B (the view) is the branch taken; the spike's worktree was removed and its numbers kept in
`/opt/data/the-st/runs/186-spike-20261208/` (`pair-F.log`, `pair-N.log`, both series' `run.state`, and the
Debug boot whose picture is the proof it changed no answer).

**Three findings the plan's arithmetic did not have:**

- **The fourth date is free, and that is a fact of the engine, not of the code shape.** N and F read the
  same `suspensions_per_frame` (50 157.7) and the same `pops_per_frame` while N's `scu_events` carries
  3 744 000 more — a date at the group's own instant is coalesced into the delivery's resume. So the plan's
  "4 000 → 16 000 deliveries" is really **+12 000 dates and +7 230 suspensions a frame**, and N is not a
  faster or slower shape than F: the 0.3 ms between their medians is one pair's noise (N's fourth pair
  read +0.27).
- **`pops_per_frame` does not see a dated wake.** It is unmoved at 39 142.8 on both spikes; the cost lands
  in `suspensions_per_frame` (42 927.4 → 50 157.7, +7 230.3) and in `run.digest`'s batch count
  (21.8 M → 28.2 M words), which is the only place the extra instants show.
- **The measured penalty is ~109 ns a suspended wake** (0.79 ms ÷ 7 230.3), between the dispatch floor's
  37 ns and the dated continuation's 119 ns — and **~2.6× below** §5.2's +2.04–2.37 ms projection, because
  that projection priced 12 000 *suspensions* and the machine only pays 7 230 (the rest are dates that land
  inside a wake that was happening anyway).

## 2. Part B — what landed

`FetchTimelineProjection.Of(engine | payload+groups, from, to, stamps)` projects a span of the bus into
`FetchGroup`s of four `FetchLane`s. Each lane carries **two** instants — the instant it is drawn at and
the instant the machine stamped it at (the group's) — and `Computed` is true exactly when they differ, so
the fold is a field rather than a sentence in a comment. `FetchStamps.Recorded` (the default) draws the
four rows on the group's one stamp; `FetchStamps.Fetched` draws `group − 48, − 32, − 16, 0`, four
16-tick bus cycles of the fetch buffer.

The four words are the four `MD` records immediately before the group record, by `IndexBefore(seq)` —
the same read `Video.PaintGroup` performs, and the rule #178 measured. A group whose four words the
payload's ring no longer holds is counted (`FetchTimeline.Undrawn`), never filled from whatever record
was nearest; before the machine's first group the answer is `null`.

## 3. The witnesses

| witness | before (`dc3ea1b`) | after | the command |
|---|---|---|---|
| boot pair, `--frames 1400` Debug | `6ab0d3ca…` / `7e1efb50…` | the same | `boot --frames 1400 --out runs/186-fetch-dates/boot` |
| the picture the boot hands out | `ccdf5c1b…` | the same | that run's `--frame-out`, `sha256sum` |
| `instructions`, `batches`, desktop | 6 207 381 / 21 803 865 / 786 | the same | that run's `run.state` |
| `check-view` | 80 rows, PASS | **88 rows, PASS** | `check-view` |
| `check-palette` | 13 rows, PASS | the same | `check-palette` |
| `check-video` / `check-picture` | 32 / 14 rows, PASS | the same | the gate's own logs |
| the falsifiers | — | **6 of 6 red**, each its own row | `scripts/mutate-and-run.sh` over `FetchTimeline.cs` |
| `validate.sh` | PASS | **1 290 rows, one FAIL: G8 — the host** | `bash scripts/validate.sh` |

**The sharpest proof is the literal-log row, not the machine rows.** The bench has no CPU, so on a real
run the four words before a group's record are the fetch's whether the view asks by sequence or by
instant — the two rules agree there. The row that separates them is the literal `ValueLog` pair with a
`$DEAD` record appended at the *same instant* before the four and a `$BEEF` after the group: the
projection draws `$1200`–`$1203`, and the sequence→instant mutation draws `$1203, $1202, $1201, $1200`
(its own word-order trap at the same time). Without that row the ticket's central rule is untested.

## 4. What the session found beside the ticket

1. **The group record's payload byte is not a line.** `DeliverGroup` writes
   `(ushort)(_groupIndex | (_line << 8))`; on a 313-line raster line 312 leaves only `(312 & 0xFF) = 56`
   in the high byte. The view therefore names the group's **index** (the low byte) and not a line, and
   says so in `FetchGroup`'s doc comment — a host that wants the line reads `SystemControlUnit.LineNow`.
   A timeline that printed the payload's high byte as "line" would draw line 56 on line 312.
2. **A word cycle cannot write `$FF8201`.** `MasterWordCycle` masks `A0` (`address & 0x00FFFFFE`), so the
   base latches must be written through `SystemControlUnit.WriteRegister` — one byte each, which is what
   the decode does for a `move.b`. The first version of the bench used `MasterWordCycle` and fetched from
   `$000000`; the picture was zeros and the row failed with `base 0`.
3. **The brief's counts are filing-day counts.** One of its paragraphs quotes `check-view` at 76
   assertions; the tip it names reads **80**. Re-derived here before touching the family (the handoff
   skill's own rule), and the eight new rows take it to 88.

## 5. Traps that were real

1. **The payload's ring is 256 records, so a span can outrun it.** The group log holds 256 groups — 64
   groups' worth of `MD` records — and `ValueLog.IndexBefore` is a *cursor*: asking it about a sequence
   the ring dropped throws in a Debug build ("a cursor at seq N is below the window"). The projection
   guards with the payload's own oldest sequence (`payload[0].Seq >= group.Seq`) before it asks, so a
   host asking for a 200-group span gets `Undrawn`, not an assertion.
2. **`FetchStamps.Fetched` must never be fed back to the machine.** The drawn instants are arithmetic on
   the fetch buffer; a `ValueAt(drawnInstant)` would answer from whatever the bus held then — another
   driver's record, or nothing. The projection reads the group's record and draws.
3. **The 21st group is a delivery like the twenty others, at the window's close.** `$FF8265 ≠ 0` gives
   `DeAssert + DisplayTicks` (56 + 20 × 64 = 1 336 ticks into the line); a view that assumed twenty would
   read the next line's first group as this one's last. Its four lanes are still `group − 48 … 0`.
4. **The mono raster's first group straddles its line's start, and the spike is where that surfaces.**
   `MonoDeAssert` is 16 and a group is 64, so the mono line's first fetch date is 32 ticks *before* the
   line begins: a schedule that only fires dates at or after the line start loses three words. That is
   one of the reasons Part B is a view and not a machine change — the drawing asks nothing of the
   schedule; the spike had to fetch the missing words at the delivery (and `check-picture`'s mono rows
   went red until it did).
5. **The eight rows print as eight, and one of them is a refusal.** A timeline that returned an empty span
   before the first group would make "blanking" and "not started" the same answer; the null is a row.

## 6. The bar as it now stands

`bash scripts/validate.sh` on `c6283ff` — stamp `runs/20261208T215439Z` (taken on the pre-rebase tip
`053b45f`; the one inbound commit since is `db97504`, `docs/handoffs/the-st-92-what-counts.md`, which no
row reads and no build consumes, and the cheap rows were re-run on the rebased tree: `check-view` 88,
`check-palette` 13, the boot pair `6ab0d3ca…`/`7e1efb50…` and the picture `ccdf5c1b…`, all the same).
The gate reads **1 290 rows, one FAIL: G8** — and G8 is the host. The row reads 7.76 ms of a 6.68 budget
(8.17 on the desktop), n 935, 39 142.8 pops a frame at 2.49 a bus cycle — the blessed counts — while a
sibling session's harness boot held 100 % of a core (`ps` beside the run). The parent commit was built in
its own worktree (`/opt/data/the-st-wt/186-parent`) and the two were alternated, three Release boots each,
at `loadavg` 2.0–2.8 (`runs/186-fetch-dates/g8-series/`):

| boot | parent `dc3ea1b` | this tip |
|---|---|---|
| 1 | 8.10 ms (8.49 on the desktop) | 8.09 ms (9.51) |
| 2 | 8.46 ms (8.99) | 8.56 ms (9.03) |
| 3 | 8.00 ms (8.53) | 8.32 ms (8.55) |

Both sides red at the same absolute, the spread within a side (0.46 ms) larger than the gap between the
medians (8.10 against 8.32), and every count identical — so the row is a host reading, not a regression,
and it is quoted red rather than re-rolled. `check-view` reads 88 rows, `check-palette` 13,
`check-video` 32, `check-picture` 14; the boot pair and the picture are the blessed ones, unmoved.

## 7. Next

**#184** — the block follows the raster, and the hardware's 50 066-Hz family. Its brief is already
committed (`docs/handoffs/the-st-184-the-block-follows-the-raster.md`, written by #180's session); #186
moved nothing it measures, and this session re-measured its §0 bar on the tip (`6ab0d3ca…` /
`7e1efb50…`, 786, 6 207 381) — unmoved, so its §0 is still executable as written.
