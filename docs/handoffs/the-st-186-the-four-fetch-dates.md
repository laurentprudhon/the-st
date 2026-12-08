# the-st — #186, in two parts: first the four fetches as four wakes (a spike that decides), then the view

> **Executed 2026-12-08 — Part A confirmed, Part B landed.** The spike measured the honest silicon shape:
> three extra fetch dates a group (and the fourth for free — the engine coalesces a date at the delivery's
> own instant into that resume), **+0.79 ms** median over four alternating 1400-frame Release pairs against
> the parent, `suspensions_per_frame` 42 927.4 → 50 157.7 with `pops_per_frame` unmoved, and the picture
> byte-identical (`ccdf5c1b…`). That is well above the +0.25 ms confirmed threshold, so the spike's
> worktree was removed (its numbers are `runs/186-spike-20261208/`) and the ticket got its planned shape:
> `918b988` (the projection and its eight rows, `check-view` 80 → 88) and `c6283ff` (the design note),
> gate stamp `runs/20261208T215439Z` — 1 290 rows, every one green except **G8**, which is the host (the
> parent reads 8.10 / 8.46 / 8.00 ms against the child's 8.09 / 8.56 / 8.32 over three alternating Release
> boots at `loadavg` 2.0–2.8, every count identical). What landed, what moved and the witnesses are
> `docs/handoffs/the-st-186-after-the-four-fetch-dates.md`; the next session starts on #184,
> `docs/handoffs/the-st-184-the-block-follows-the-raster.md`.

**Repo**: two worktrees off `origin/main` (see §0 — the spike and any landing are different trees), **2026-12-08**,
host `870297b033e658` (12th Gen i7-12700H, 20 cores).
**Ticket**: [#186](https://github.com/laurentprudhon/the-st/issues/186) — whose `Done when` is now
**conditional**: Part A decides which of its two shapes the ticket gets.
**Readings**: `design/video.md` §2's correction of 2026-12-06 (why fold A is in the machine) and §3's
correction of 2026-12-08 (#185's paint); `research/palette-per-scanline.md` §5.1–5.2 (the two retirements,
and the cost estimate this brief exists to test).

## The order, because it is the ticket

1. **Part A — the spike.** In a throwaway worktree, make the four `MD` words real scheduled events: the
   fetch buffer moves to the Video side, and the System Control Unit wakes once per fetch instead of once
   per group. **Measure the penalty** with the tree's own instrument (alternating A/B pairs, Release,
   1400 frames, quiet host). The estimate on the books is **+12 000 wakes a frame ≈ +2 ms**
   (`research/palette-per-scanline.md` §5.2) — large enough that the owner's ruling of 2026-12-06 chose
   the fold. Nobody has measured it. Part A does.
2. **The decision** (§4's rule; the band in between is the owner's).
3. **Part B — the branch taken.**
   - **Confirmed (the penalty is as planned):** abandon the spike's worktree and give the ticket its
     planned shape — the four dates drawn **in the Emulator's view**, `group − 48, − 32, − 16, 0`, the
     fold **marked**, nothing in `TheST.Machine` changed (§6).
   - **Not confirmed (it fits):** keep the silicon shape — the four fetches are real events, the records
     carry their own instants, and the view transform becomes unnecessary (§7).

Do not skip to Part B. The decision has to be **measured**, not inherited from a paragraph written on
2026-12-06 against a tree that has since grown by #178, #180 and #185.

## 0. The two worktrees, and the readings on the tip

```bash
# the spike — scratch, local commits only, never pushed
git worktree add /opt/data/the-st-wt/186-spike -b 186-spike origin/main

# the landing — created only once Part A has decided, and only if the decision needs code
git worktree add /opt/data/the-st-wt/186-view -b 186-view origin/main
```

Both take the same five lines, and the spike's numbers mean nothing without them:

```bash
cd /opt/data/the-st-wt/186-spike
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
ln -sfn /opt/data/the-st/research/vendor research/vendor
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release
```

**The tip's readings, re-taken 2026-12-08 on `main` = `3915cad`** (which carries #185's paint and #180's
mono raster, both folds). Every number below came from that tree on this host:

| reading | value | command |
|---|---|---|
| boot pair (Debug) | `6ab0d3ca…` / `7e1efb50…` | `boot --frames 1400` |
| picture | `ccdf5c1b…` | the same run's `--frame-out` |
| `instructions` / `batches` / desktop | 6 207 381 / 21 803 865 / 786 | that run's `run.state` |
| **G8** (Release, 1400 frames) | **7.71 ms** of a **6.68** budget at `loadavg` 1.39 — and **6.64** at 2.25 an hour earlier, on the same pops | `boot --frames 1400` |
| `pops_per_frame` / ns a pop | 39 142.8 / **197 ns** at 7.71, **169.6 ns** at 6.64 | `frame_mean_ms` ÷ `pops_per_frame` |
| `pops_per_bus_cycle`, subscriptions, stale wakes | 2.49 / 62 472.0 / 35.5 | the same `run.state` |
| `scu_events` / `scu_loops` / `groups` | 4 517 135 / 34 576 133 / 3 744 000 (935 frames) | the same `run.state` |
| row counts | `check-video` **32**, `check-picture` **14**, `check-palette` 13, `check-view` **80** | the checks themselves |
| corpus | 317 500 / 317 500 | `cpu-tests --corpus mame` |

**The headroom is ~zero, and even its absolute is the host's.** The same tree, same pops, read 6.64 ms at
`loadavg` 2.25 and 7.71 at 1.39 within the hour — the per-pop cost moved 169.6 → 197 ns with nothing in the
machine changing. So: take the headroom from **your own Release run of the parent** (`frame_budget_ms −
frame_mean_ms`, both in `run.state`), and judge the spike by the **paired delta**, never by the absolute.
On today's tree there is no room for any extra wake regime, so the spike's job is to say how far outside the
budget the honest silicon shape lands — and to name the cheapest legal shape before it is judged.

At ~170–200 ns a pop the estimate's arithmetic, before measuring anything:

| shape | added dates/frame | predicted +ms | predicted total |
|---|---|---|---|
| four fetches, four wakes a group | +4 000 | +0.68 | 7.32 |
| four fetches, the fourth folded into the delivery wake | +3 000 | +0.51 | 7.15 |
| the plan's own count (§5.2: 4 000 → 16 000 deliveries) | +12 000 | +2.04–2.37 | 8.68–10.1 |

**The plan's +12 000 is probably wrong by construction**, and that is part of what the spike settles: the
fourth fetch is at the group's own instant (`group − 48, − 32, − 16, group`), so the delivery wake can
perform it. The cheapest legal shape is three extra dates a group, not twelve.

## 1. What is on the books, and where it came from

`SystemControlUnit.DeliverGroup` (`src/TheST.Machine/Chips/SystemControlUnit.cs`) reads four words **at one
instant** and appends four `MD` records with the same stamp, then the group record. That is fold A.
`research/palette-per-scanline.md` §5.1 explains why the four dates cannot simply be back-dated into that
stamp: `MD` also carries every CPU read, ~3 of them fall inside the group's 48-tick span, and
`ValueLog.Append` does not refuse an older instant while `SearchBack` assumes non-decreasing order — a
back-dated record would make `ValueAt` answer the CPU a stale word. The four dates exist **only if the
four fetches are four real scheduled events**. §5.2 priced that at "+4 000 → 16 000 deliveries a frame,
≈ +1.8 ms on a budget of 6.66 with a bill of 6.00" and concluded *the budget decides — no*.

That paragraph is the ruling Part A tests. The tree has changed under it (#178's sampling, #180's mono
raster, #185's paint), the bill has moved from 6.00 to **6.64 of 6.68**, and nobody has ever run the
16 000-delivery shape.

## 2. The shape to implement in the spike

The instruction made precise. Today:

- **the SCU owns the fetch** — `DeliverGroup` reads `ReadVideoMemory(_videoAddress)` four times, advances the
  video counter (`AdvanceVideo`, `SystemControlUnit.Counters.cs`) and appends the four `MD` records;
- **Video owns only the paint** — it reads the four words back out of the `MD` log by sequence
  (`md.IndexBefore(groupSeq)`) and paints the chunk from its `_pending*` buffer (#185's).

The spike inverts the two:

1. **The four fetches become four events.** The System Control Unit already schedules its own dates
   (`NextEvent`/`HandleEvent`, `GroupInstant(lineStart, index)`): add three per group at `group − 48, − 32,
   − 16` and let the delivery wake at `group` perform the fourth. Each fetch reads the counter's word
   (`ReadVideoMemory`, `AdvanceVideo` — one word a fetch, in address order), appends **one `MD` record at
   its own instant**, and hands the word to Video.
2. **The buffer moves to Video.** `Video.AcceptWord(instant, word)` — a direct call inside the SCU's wake,
   not a wire and not a second wake — fills a four-word buffer on the Video side, keyed by the group. The
   paint reads **its own buffer** instead of `IndexBefore(groupSeq)`; the group record stays exactly as it
   is, at the group's instant, and is still what tells Video the chunk is complete.
3. **Nothing else moves.** No new wire, no new driver, the group record's payload untouched, the picture's
   arithmetic untouched, `CommitPicture` untouched.

Two variants of the same code, one flag apart (a `const bool` is enough):

- **variant N (the plan's shape)**: four scheduled fetch dates a group, four wakes;
- **variant F (the folded shape)**: three dates a group, the fourth performed inside the delivery wake.

The gap between them answers "is the plan's number even the right shape of number?".

## 3. How to measure it (the tree's own instrument, not a stopwatch)

Release only, alternating pairs, each binary built once and never rebuilt during a series:

```bash
mkdir -p /opt/data/cache/scratch/bins
cp -r <unmodified-tip>/tools/validation-harness/bin/Release/net11.0 /opt/data/cache/scratch/bins/186-parent
cp -r <variantN>/tools/validation-harness/bin/Release/net11.0      /opt/data/cache/scratch/bins/186-spikeN
cp -r <variantF>/tools/validation-harness/bin/Release/net11.0      /opt/data/cache/scratch/bins/186-spikeF

# quiet host first: procs=0 and loadavg < 0.5 for four minutes
#   while :; do date -u +%H:%M:%S; cut -d' ' -f1 /proc/loadavg; \
#     ps -eo exe --no-headers | grep -cE '/(validation-harness|cpu-dissection)$'; sleep 15; done

bash ab-pair.sh 186-parent parent 186-spikeN spikeN 4 1400 /opt/data/the-st-wt/186-spike
bash ab-pair.sh 186-parent parent 186-spikeF spikeF 4 1400 /opt/data/the-st-wt/186-spike
```

`ab-pair.sh` is the perf skill's `scripts/ab-pair.sh` (`the-st-perf-measurement`). It alternates the order
and prints `delta = parent − spike`, so a **negative delta means the spike is slower**: quote the median of
four pairs, every one of the four, and the `loadavg` column it prints.

Record, per variant, in a table that goes onto #186:

| field | where | why |
|---|---|---|
| `frame_mean_ms`, `frame_mean_on_desktop_ms`, `frame_budget_ms` | `run.state` | the verdict, and the headroom after |
| `pops_per_frame` | `run.state` | the extra wakes, measured rather than predicted |
| `scu_events`, `scu_loops`, `groups` | `run.state` | where the wakes actually land |
| `subscriptions_per_frame`, `stale_wakes_per_frame`, `pops_per_bus_cycle` | `run.state` | a new date regime can also buy stale wakes — say so if it does |
| `alloc_mb_per_frame`, `gc_ms_per_frame` | `run.state` | a per-fetch allocation would be the real villain, not the wake |
| Δ ms ÷ Δ pops | arithmetic | **ns a wake** — the only number that transfers to the next decision |
| digest / stream / instructions / batches / desktop | the Debug boot | what the change costs in the machine's own terms |
| `sha256(frame.ppm)` | `--frame-out` | **must not move** — the picture is not part of this experiment |

And the correctness reading the spike must keep green: `check-palette` (13) and `check-picture` (10). If the
four words reach the paint in fetch order the raster is identical; if the picture moves, the spike has a bug
and no number from it counts.

## 4. The decision rule — written down before the runs

The verdict is **the paired delta**, never the absolute (G8's absolute is a host reading; today's 6.64 is
already 0.6 above what the same tree read on a quiet host on 2026-12-06). With a headroom of **0.04 ms**:

- **Confirmed** — the folded variant's median Δ is **≥ +0.25 ms** (≥ 6× the headroom, well outside the
  floor's noise): the honest silicon shape cannot pay for itself. Abandon the worktree (§8), put the number
  on the ticket, go to Part B (§6).
- **Not confirmed** — the median Δ is **≤ +0.04 ms** (it fits today's headroom): keep the silicon shape; §7
  is the landing plan, and the owner blesses the pair.
- **In between** — the likeliest outcome (prediction: **+0.5 ms for variant F, +0.68 for variant N**): **stop
  and report**. That band is the owner's decision, and the numbers he needs are the table above plus the
  ns-a-wake figure, so he can price any other shape himself.

Whatever the outcome, the spike's numbers stay: `runs/<stamp>/` copied to `/opt/data/the-st/runs/`, and a
comment on #186 with both tables. **A spike that is abandoned still has to leave its measurement behind** —
that is the only thing it produces.

## 5. Traps that are real (Part A)

1. **The pair moves, by design.** Four `MD` records at four instants instead of one: `digest` and `stream`
   both change; `instructions` and `batches` do not; the picture must not. The Debug boot will also move
   `boot-scu-wakes` (`check-scu-trace`, #132's golden) because the wake list gains three entries a group —
   re-blessing that is the owner's.
2. **Do not back-date.** The temptation is to keep one wake per group and stamp the four records into the
   past. That is exactly the defect §5.1 measured: `ValueLog.Append` accepts it and `SearchBack` then
   answers the CPU a stale word. A record is appended **when the fetch happens**.
3. **The fourth fetch is free, and that is a finding.** Scheduling it separately (variant N) buys nothing
   over doing it inside the delivery wake (variant F): same instant, and the group record is written there
   anyway. If the two measure the same, say so — the plan's "+12 000" then becomes "+3 000 or +4 000", i.e.
   cheaper than priced by 3×.
4. **Video must not gain a wake.** `AcceptWord` is a call inside the SCU's wake, like `RegisterPalette`
   already is (`SystemControlUnit.cs:1164` calls Video during the write's own bus cycle). A wire between the
   chips would add 4 000 subscriptions and a wake a word — a different, worse experiment. If a per-word
   subscription is what the shape needs, that is a fact for the report; do not slip it in.
5. **The counter stays the SCU's.** `AdvanceVideo` and `_videoAddress` are the MAD arithmetic
   (`SystemControlUnit.Counters.cs`), part of the address path; moving those would break
   `check-address-path`/`check-counters`. Only the **buffer** moves.
6. **Never push the spike.** Local commits on `186-spike` only.
7. **Measure on a quiet host, or not at all.** Three measurements this session were taken at `loadavg` 2–4:
   the pairs' deltas stayed inside the floor but the absolute read 7.4–8.3. A verdict this consequential
   deserves `procs=0`.

## 6. Part B — if confirmed: the four dates in the Emulator's view (the ticket's planned shape)

This is #186 as filed, and it needs no machine change at all.

- **A presentation transform in `src/TheST.Emulator/View/`, and nowhere else.** The view sees the four `MD`
  records with one instant and the group record at the same instant; it draws them at the four fetch
  instants **the fetch buffer's own arithmetic gives** — `group − 48, − 32, − 16, group` — in fetch order,
  one word a lane.
- **It marks the fold.** Each drawn row carries both the drawn instant and the recorded one, and says
  *"computed — the machine stamps them at `group`"*, so a reader is never told a machine fact that is false.
  A toggle (*as recorded* / *as fetched*) is the honest shape; **the default is as recorded**.
- **It never writes into the machine**: no record, no instant, no store (ADR 0016 §2 — no `TheST.Machine`
  type on the Emulator's public surface).
- **The rows live in `check-view`** (80 assertions today), not in a new harness command: four lanes per
  group, their instants `−48/−32/−16/0` from the group's, and the flag that says the machine's own stamp is
  the group's.
- **Nothing in `TheST.Machine` changes**: pair `6ab0d3ca…`/`7e1efb50…`, picture `ccdf5c1b…`, `instructions`
  6 207 381, `batches` 21 803 865, desktop 786, `check-video` 32, `check-picture` 14, `check-palette` 13 —
  all unmoved, and `boot --trace` acquires no opinion.

Traps specific to this part, kept from the earlier brief because they are the ones that cost sessions:

1. **`MD` is the data bus.** The four words of a group are *the four `MD` records immediately before the
   group record by sequence* (`IndexBefore(groupSeq)`), never "the records at the instant" — the CPU appends
   ~3 of its own in the group's window (that was #178's defect: 29.8 % of the desktop's window).
2. **A drawn instant is arithmetic, never a query.** Feeding `group − 48` back into `ValueAt`/`IndexAt`
   would invent a machine fact; the projection reads the group record and draws.
3. **The 21st group.** With `$FF8265 ≠ 0` a line delivers 21 groups, the last at the instant the window
   closes; a view that assumes 20 a line mislabels the next line's first group.
4. **The harness is a witness, not a presenter.** `boot --trace`, `--probe-every` and `check-scu-trace`
   report what the machine did; the human-facing surface is the Emulator's `View/`.

## 7. Part B' — if not confirmed: the silicon shape lands

Then the four fetches are real events and the view transform is dead weight; the ticket becomes a machine
change with a blessing:

- re-bless the pair and the `boot-scu-wakes` golden (the owner's ruling — a bless names a tree);
- `check-palette`'s "the four words are the records before the group" rule is rewritten against Video's own
  buffer, and the row keeps its claim (the words are the fetch's, in fetch order);
- a new harness row for the wire itself — four `MD` instants a group, `group − 48, − 32, − 16, group`, in
  `check-video` or `check-scu-trace` as the owner prefers, **not** a new command;
- `design/video.md` §2's correction of 2026-12-06 is superseded by a dated correction saying fold A is gone
  and why the earlier ruling was reversed;
- the G8 line is re-measured as part of the landing, because the landing **is** the penalty.

## 8. Abandoning the spike, so it leaves no debris

```bash
cd /opt/data/the-st-wt/186-spike
mkdir -p /opt/data/the-st/runs && cp -a runs/* /opt/data/the-st/runs/     # the measurement is the product
git worktree remove --force /opt/data/the-st-wt/186-spike                # branch 186-spike goes with it
git branch -D 186-spike 2>/dev/null || true
```

Nothing of the spike reaches `main` unless §7 is the branch taken.

## 9. Reading list

- `research/palette-per-scanline.md` §5.1 (why a log cannot be back-dated) and §5.2 (the +12 000 estimate
  this brief tests); §6's "Decided, and open".
- `design/video.md` §2's correction of 2026-12-06, §3's correction of 2026-12-08, §6 (the group's
  arithmetic: `DeAssertOffset = 56`, `GroupTicks = 64`, four cycles, 20 groups a line, 21 with `$FF8265`).
- `src/TheST.Machine/Chips/SystemControlUnit.cs` — `DeliverGroup`, `NextEvent`, `HandleEvent`,
  `GroupInstant`, `GroupsThisLine`; `SystemControlUnit.Counters.cs` — `_videoAddress`, `AdvanceVideo`.
- `src/TheST.Machine/Chips/Video.cs` — `PaintGroup`/`FlushGroup`/`_pending*` (#185's machinery, where the
  four words would land) and `RegisterPalette` (the precedent for a chip handing another chip a value inside
  its own wake).
- `src/TheST.Emulator/View/DriveViewProjection.cs` (the pure-function shape) and `FrameSnapshot.cs` (the
  snapshot shape), for Part B.
- `docs/handoffs/the-st-185-after-the-palette-per-pixel.md` — the session just before, and the three shape
  decisions it took.
- The perf skill: `the-st-perf-measurement`, `scripts/ab-pair.sh`, and its rule that a red G8 taken on a
  busy host is a host reading, not a machine one.
