# What the frame budget is made of

Measured on 2026-11-13 against `720f34d`, with `validation-harness boot --frames 800` in a **Release**
build, on the container's host (Intel Xeon @ 2.30 GHz × 4 cores, `nproc` 4, ~3 GB RAM). The question is
row **G8** of `design/validation.md` §3 — mean frame ≤ 5 ms of the 20 ms frame — and the answer is that
the uniform model spends **65.8 ms** a frame, of which the design's own crossing bill already accounts
for most.

The ruling this measurement exists for is [#38](https://github.com/laurentprudhon/the-st/issues/38)
(the leaf, a restated budget, or fewer crossings). This file is the evidence, so that no later session
re-derives it.

## 1. The build is not the problem

`-c Release` sets `Optimize=true` and leaves `DEBUG` off; `scripts/validate.sh` proves the Release
assembly carries no `Digest` symbol, no `ASSERTION` text and writes no digest (ADR 0008 §6). The JIT was
measured rather than assumed, four runs of the same 800-frame boot:

| configuration | mean frame |
|---|---|
| default — tiered compilation **and** tiered PGO | **65.15 ms** |
| `DOTNET_TieredPGO=0` | 76.08 ms |
| `DOTNET_TieredCompilation=0` | 82.88 ms |
| both off | 83.80 ms |

The default is the fastest, so 65 ms is the honest number for this machine and this host. (The mean
includes frame 1 at ~437 ms of JIT and first touch: about 0.5 ms of the 65.)

## 2. Method, and what it can and cannot resolve

`tests/performance/perf-rig.patch` instruments the engine behind `ST_PROF` in the environment:
per-channel volumes (records appended, subscriptions registered, subscribers fired), per-chip
continuation timers, per-operation timers, allocation attributed by region, and `Engine.Log` call
counts. Apply with `git apply`, build Release, run `ST_PROF=1 validation-harness boot --frames 800`,
read `perf.txt` in the run's directory, then `git checkout` the three files.

Two limits, both stated because they cost a claim:

- **A `Stopwatch` reading costs 26.5 ns here.** Any operation cheaper than ~50 ns cannot be timed this
  way. The rig's own pass therefore measured `append` as "0 ns net": that is the instrument's floor, not
  the operation. Those rates come from the micro-benchmark in §5 instead, and everything the rig reports
  is net of the clock.
- **The rig's presence inflates the run** (100.3 ms a frame against 65.8 uninstrumented). The *shares* in
  §3 are the measurement; the absolute figures are scaled from the uninstrumented runs.

## 3. Where a 65.8 ms frame goes

| where | volume, 724 frames | rate | ms/frame | share |
|---|---|---|---|---|
| chip coroutines' own work — async plumbing, CPU decode, log reads | 45 195 083 resumes | 1.0–2.6 µs | ~33 | 51 % |
| firing a wire's subscribers: scan the list, remove, enqueue a resume | 45 194 618 | 176 ns | ~6.0 | 9 % |
| appending a record: look up its log, store it | 91 770 529 | 14–40 ns | ~3.8 | 6 % |
| queue pops, engine side (dequeue + dispatch) | 77 624 118 | ~40 ns | ~4.0 | 6 % |
| enqueues | 77 624 120 | 16–54 ns | ~2.6 | 4 % |
| retention trims | 1 848 a frame | 3.05 µs | ~2.7 | 4 % |
| GC pause (1 177 gen-2 collections) | 19 481 MB allocated | — | 2.4 | 4 % |
| the rig itself and the harness's probes | — | — | the rest | — |

## 4. Per wire, and per chip

Records appended / subscription fires / subscriptions registered / log searches, a frame:

| wire | records | fires | subs | searches |
|---|---|---|---|---|
| `bus` | 71 135 | 38 002 | 38 002 | 1 848 |
| `MD` | 29 102 | — | — | 18 966 |
| `answer` | 14 227 | 14 227 | 14 227 | 30 303 |
| `timer D` (internal) | 6 013 | — | — | 1 830 |
| `group` | 3 995 | 3 995 | 3 995 | 1 848 |
| `IPL` | 632 | 182 | 182 | 8 413 |
| `HSYNC` | 625 | — | — | 1 848 |
| `DE` | 399 | — | — | 5 842 |
| `line` / `pixel counter` / `refresh` | 313 / 200 / 79 | — | — | 1 848 each |
| `MFPCS` | 7 | 6 019 | 6 020 | 1 843 |

`bus` is five records per bus cycle (four assertion lanes and a release) and two wakes per cycle (the
assertion and the release), which is where ADR 0006's falsifier 4 finds 7.54 pops a cycle against the
catalogue's "~4".

| chip | resumes | µs each | share of coroutine time | records driven |
|---|---|---|---|---|
| CPU | 10 432 005 | 2.60 | 52.7 % | 51 501 939 |
| SystemControlUnit | 27 513 211 | 0.75 | 40.1 % | 35 753 608 |
| Video | 2 892 000 | 0.53 | 3.0 % | 144 620 |
| TimersAndEvents | 4 357 867 | 0.50 | 4.3 % | 4 370 362 |

## 5. The rates the rig cannot time (micro-benchmark, same process shape)

| operation | ns |
|---|---|
| store a record in its log's array | 4.4 |
| …with a `Dictionary<Channel, …>` lookup in front | 13.7 |
| …with an array index in front | 3.1 |
| `Dictionary<Channel,int>` lookup alone | 7.0 |
| array index alone | 1.4 |
| fire: look up the channel, scan a one-element subscriber list, reset it | 9.7 |
| queue: enqueue one entry and dequeue it | 15.8 |
| `ValueLog` search: binary over 10 000 records | **99.7** |
| `ValueLog` search: last-record fast path (the newest record is at or before the instant) | **1.9** |
| one `Stopwatch.GetTimestamp` | 26.5 |

**A correction worth keeping.** An earlier measurement in this session reported 72 ns for the
`Dictionary<Channel,…>` lookup. It was wrong — no warmup, and it contradicted the 78 ns total append
cost it was supposed to explain. At 7.0 ns the channel dictionaries are ~1.6 s of a 47 s run, so
rewriting the log tables as arrays is worth ~1.8 ms a frame, not the ~17 s the wrong number implied.

## 6. What this implies

Cheap, design-neutral, measurable (nothing here moves an instant, a record or an ordering):

| change | recovered |
|---|---|
| retention every 256 batches instead of every 16 (`RetentionEvery`) | ~5 ms a frame |
| a last-record fast path in `ValueLog`'s searches (99.7 → 1.9 ns for the newest-record read, most of 68.6 M searches) | ~3 ms → **0.90 ms measured** |
| array-indexed log and subscriber tables in place of `Dictionary<Channel, …>` (1.8 ms) and a one-subscriber inline slot in place of `Dictionary<Channel, List<Subscriber>>` (≈ half of the 6 ms fire path) | ~4 ms → **1.13 ms measured**, slot **reverted** |
| **together** | **65 → ~50 ms a frame** → **34.3 → ~30.2 ms measured** on the laptop host |

The row above is 256-against-16; what shipped is **128** against 16, measured at **2.09 ms a frame** over
four *alternating* adjacent pairs (1.08–3.52, all four positive). Every figure in this section was taken
with alternating pair order: this host drifts ~2 ms across a session, and pairs run A-then-B credit B
with that drift — the same six pairs read 1.15–2.02 that way and 1.08–3.52 alternating.

**The fast path, measured rather than projected** (2026-11-13, laptop host, ten *alternating* adjacent
pairs): **0.90 ms a frame** — 29.32 ms a frame in `validate.sh` against 31.45 before it. Nine of the ten
pairs favoured it and one was −0.41 ms. The ~3 ms above was extrapolated from the 99.7 ns of a search over
**10 000** records; the boot's logs hold a few hundred, so a search is ~8 probes and not ~20, and the
fast path can only remove what the walk actually cost. The projection was a share, not a measurement.

**The array tables, measured**: **1.13 ms a frame**, six alternating pairs, all six positive (0.13–2.79).
That is the dictionary half of the "~4 ms" row above; the inline slot was supposed to be the other half.

**The one-subscriber inline slot was implemented, measured, and reverted** — it is a pessimization on this
engine, both ways it can be written:

| spelling | allocation | pairs | result |
|---|---|---|---|
| single slot, **reclaimed** when a wire drops back to one waiter | 22.78 → **26.77 MB** a frame | 8, all negative | **3.65 ms slower** |
| single slot, list kept once created (no reclaim) | 22.92 MB a frame | 4, all negative | **0.99 ms slower** |

The first spelling allocates a `List` per burst on a wire that oscillates between one and two waiters —
4 MB a frame of garbage to save one dereference. The second spelling removes the garbage and is still
~1 ms slower: `Count` and the indexer become branches (`_many is null ? _one : _many[index]`) on the hot
fire loop, and the three-field set is a worse cache line than the list pointer it replaced. The row's
"≈ half of the 6 ms fire path" assumed the dictionary was still in front of the list; after the array
tables there is no dictionary left to remove, and what remains does not pay for itself.

## 7. The sequence counter split (#39): measured, not projected

`Engine.Enqueue` and `Engine.AppendRecord` drew from one counter, so every queue entry consumed a number
a record could not have. Consequence: **any change that removes queue entries renumbers every later record
and moves the digest**, which made ADR 0008 §7's condition 6 unwitnessable for #40 and for the leaf.

#39's ruling split them: an **arrival** counter for the queue key (read only by `Key.CompareTo`) and a
**record** counter for `Record.Seq` (the subscription discriminator, the logs' sequence searches, the
digest). The measurement is the proof, on this host, in one adjacent pair of 300-frame Debug boots:

| | before the split | after |
|---|---|---|
| `run.digest` — identity included | `ffd761fc…` | **`eaf7ecf1…`** (moved once, re-blessed) |
| `run.stream` — identity excluded | `688ef97b…` | **`688ef97b…`** (byte-identical, 10 801 972 words) |
| `pops_per_frame` | 140 133.6 | 140 133.6 |
| `stale_wakes_per_frame` | 54 830.4 | 54 830.4 |
| gate assertions | silent | silent |

So the records, their instants and their order are untouched; only their names changed. `run.stream` is now
the witness any queue-contents change must satisfy — and it costs four `Mix` calls per record in a Debug
build that is not the measured one, so the frame budget does not see it.

`run.stream` writes a word per instant **that has records**, not per batch: an empty instant carries no
information about the machine, and #40's first measurement proved the difference matters — with empties
folded in, every one of the 9.4 M remaining words moved by a batch-index shift while the records
themselves were untouched. After that refinement it is `e52ed136…` (10 801 251 words), and it is the file
#40 leaves byte-identical.

## 8. The losing arm (#40): measured, and 4.25 ms, not 2–3

The proposal's own projection was "~2–3 ms a frame". **Six adjacent, alternating Release pairs on this
host** say 4.25: the losing date is not merely a pop, it is a `Resume` object allocated per arm that the
GC also has to collect.

| | before | after | the row |
|---|---|---|---|
| frame mean, 6 pairs (A then B, B then A, …) | 29.69 / 28.89 / 29.04 / 28.84 / 28.68 / 28.46 ms | **24.53 / 24.68 / 24.69 / 24.94 / 24.84 / 24.40 ms** | **−4.25 ms mean, −3.84…−5.16, 6/6** |
| `pops_per_frame` | 107 215.6 | **63 193.2** (−41 %) | −44 022 arms a frame |
| `stale_wakes_per_frame` | 44 021.8 | **23 679.7** | exactly the dated half is gone |
| `alloc_mb_per_frame` | 22.78 | **20.77** | −2.0 MB of `Resume` objects |
| `gc_ms_per_frame` | 0.43 | 0.36 | |
| `alloc_mb_per_frame`, Release, 800 frames | 22.78 | 20.77 | no collection-shape regression |

Debug, 300-frame boot, the same pair of runs: `queue_pops` 42 040 073 → 25 589 670, `stale_wakes`
16 449 116 → 8 234 143, `read_suspensions` and `subscriptions` **identical** (16 450 405 / 23 226 950) —
the machine does the same work, it just stops queueing 8.2 M dates it will throw away.

`run.digest` moved again, legitimately and for the last time here: **10 801 972 → 10 801 967 words**
(`eaf7ecf1…` → `93c4dbd4…`). Five instants existed only because a losing date was queued at them; with
the date held in the chip they are never drained, and an empty instant carries no record. `run.stream` —
the identity-free fold — is **byte-identical at `e52ed136…`, 10 801 251 words**, which is the witness that
no instant, record or ordering moved.

And the wall those do not touch: **17.2 GB is allocated inside continuations, 380 B per resume** —
async state-machine boxes plus a `Resume` object for every wake. At the engine's measured 88 ns
suspend/resume floor, 45.2 M continuations is 4.0 s of the run before any work happens, and 77.6 M pops
is 6.8 s. That is why neither a dictionary rewrite nor an array of logs reaches 5 ms, and why the
remaining choice is [#38](https://github.com/laurentprudhon/the-st/issues/38)'s: the leaf, a restated
budget, or fewer crossings.

## 9. The lane-aware subscription (#44): a measured no, and a wake that is not a no-op

FINDINGS §4 said `bus` is five records a bus cycle and two wakes — the assertion group and the release
— and that the release wake finds nothing to do. #44's premise was that a subscriber woken for a record
it never reads is free money in the catalogue, and its whole acceptance test was that such a wake
"must not be able to move a record": `run.stream` byte-identical.

**The premise does not hold, in either half.** A subscription may name the lane mask a record must
carry (`WaitFor(t, wire, afterSeq, lanes)`, matched exactly, `0` = any), the System Control Unit and
the corpus's single-step bus name `0xFF00` (the address-high word — the only record that begins an
exchange), and all of that was built and measured on 2026-11-14, on this host, against today's
baseline (`42d8358`). It is **not landed**, for two reasons that the ticket now records instead of the
win.

**1. It loses.** Six adjacent, alternating Release pairs, 800 frames, `validation-harness boot`:

| | baseline `42d8358` | lane-aware | the row |
|---|---|---|---|
| frame mean, 6 pairs (A→B, B→A, …) | 26.14 / 25.02 / 24.78 / 25.54 / 25.30 / 25.76 ms | **25.97 / 26.04 / 26.05 / 25.83 / 26.05 / 26.33** | **+0.63 ms mean, 5 of 6 pairs against it** |
| `pops_per_frame` | 63 193.2 | **57 080.3** (−9.7 %) | −6 113 pops, 4.44 → **4.01** a bus cycle |
| `subscriptions_per_frame` | 62 424.2 | **56 315.6** | −6 109 |
| `suspensions_per_frame` (dates) | 44 022.4 | **37 913.9** | −6 109 |
| `stale_wakes_per_frame` | 23 679.7 | 23 679.7 | unchanged: the leftover arm still fires, one instant later |
| `alloc_mb_per_frame` | 20.77 | **20.59** | −0.18 MB |
| `gc_ms_per_frame` | 0.36 | 0.38 | |

**The projection was ~1 ms regained** (6 113 pops at the 96 ns a pop #40's own pair implies); the
measurement is −0.63, and the two candidate causes are both in the hot path, which is the answer to
the ADR 0006 §6 question ("does a lane-aware subscription cost anything?"): yes, and not at
registration. A `Subscriber` grows a field and every fire on **every** wire pays

```
subscriber.Lanes != 0 && subscriber.Lanes != mask
```

in the 176 ns fire loop, and the waiter's own "is the wire already answered" test stops being one
comparison on the newest record and becomes a backward scan over the records past its sequence. On
`bus` alone that is ~93 000 records a frame paying the branch, to save 6 113 no-op resumes. A cheaper
spelling (a per-wire "has a lane filter" flag, or a second subscriber list per lane) was **not** built:
what it could recover is bounded by the same 0.63 ms, and reason 2 rules any spelling out.

**2. The release wake is not a no-op — it re-arms the date.** Removing it keeps every counter the
machine has identical (`bus_cycles` 5 564 479, `bus_answers`, `groups`, `de_records`, `hbl`, `vbl`,
`chunks`, `instructions`, `pc`, every assertion silent) and still moves **`run.stream`**:

| | baseline | lane-aware |
|---|---|---|
| `run.stream`, 300-frame Debug boot | `e52ed136…`, 10 801 251 words | **`18c387ea…`, 10 801 251 words** |
| `run.digest` | `93c4dbd4…`, 10 801 967 words | **`8b213e20…`, 10 801 967 words** |
| words that differ | — | **711 of 10 801 251** |

Same word counts, same records per instant, same values — the *order inside* 711 instants moved. The
cause, read from a temporary record/resume dump (not in the tree) at the first differing batch
(7 810, instant 143 480): the System Control Unit arms its next structural date at the top of its loop,
and the release wake resumes it a few arrivals later, so it **arms that date a second time** (the first
arm is dropped by the resume, #40). Per ADR 0007 a same-instant tie is arrival order, so that second
arm decides whether the CPU's bus assertion or the System Control Unit's video group is appended first
when both land on one instant — CPU first in the machine we have, System Control Unit first without the
wake. Both orders are legal under ADR 0007; neither is more physical; the blessed stream is the one
history the machine already has.

**The ruling.** The wake cannot be removed without moving an ordering, and removing it does not pay
anyway: [#44](https://github.com/laurentprudhon/the-st/issues/44) is **answered, not fixed** — the wire
catalogue's bus row stays as it is, `run.stream` stays `e52ed136…`, and the fifth record's wake is
**not** a candidate for #46–#48. What is left as a real observation is the double arm itself: a chip
that re-arms the same held date inside one instant costs one `Resume`, two arms and one subscription a
cycle, and its arrival number is what the ordering hangs on. That is a scheduler shape, not a
subscription one, and it is filed on
[#48](https://github.com/laurentprudhon/the-st/issues/48) with the census below.

**The census of `bus` subscribers (`Wires.Bus`, both, and no other wire in the machine).**

| subscriber | what it reads | the wake it does not need |
|---|---|---|
| `SystemControlUnit` | the four assertion lanes; starts an exchange on `0xFF00` | the release (`0x8000`), and one leftover arm from the previous instant per cycle |
| `Corpus.SingleStepBus` | the same four lanes (a test fixture, not in the boot) | the same release |

No other wire has this shape: `answer` (CPU), `group` (Video), `MFPCS` (Timers and events) and `IPL`
(CPU) each carry one record per event with one mask (`0xFFFF`, `0x0007`, …), so their subscribers read
every record they are woken by. `bus` is the only wire whose subscriber is woken by a record it does not
read, and it is also the widest: 5 records a cycle, 4.44 pops, 23 679.7 stale wakes a frame at
`42d8358`.

## 10. The per-log depth census (#43 rule 5): readers need five records, and nothing sizes the logs but the cadence

#43 asks how deep a ring would have to be, per log, on a workload that is not the boot — and warns that
§4's append rates predate #39/#40. Taken 2026-11-14 on the laptop host (i7-12700H × 20), against
`5506a59`, from a temporary `#if DEBUG` partial (`Engine.Debug.cs`, a `BeforeTrim` hook plus a
channel-aware sample hook) that is **not in the tree**: it samples at each retention pass, so it costs
~17 µs a trim and its `trim_ms` (2 171 against the clean 708) and `frame_mean_ms` (113.90) are
instrument figures, not measurements. Both folds reproduced exactly with the instrument in place —
`run.digest` `93c4dbd4…` / 10 801 967 words, `run.stream` `e52ed136…` / 10 801 251 — so it is inert.

Columns, per log, over the whole run: `peak` = the largest `Count` the log ever held at a retention
pass; `needR` = records from the oldest **subscriber's** `from` to the newest at that pass (what a
reader still needs); `needF` = the same, with today's machine-wide `_sampleFloor` folded in; `lag` =
`MachineTime − from` in ticks; `noDate` = the same lag for subscribers whose chip holds **no date**.

**300-frame Debug boot** (10 801 967 batches, 47 213 110 records appended):

| log | peak | needR | needF | lag (ticks) | no-date lag | records/tick |
|---|---|---|---|---|---|---|
| `bus` | 1 186 | **5** | 605 | 630 192 | 0 | 0.159 |
| `MD` | 893 | **5** | 452 | 0 | 0 | 0.087 |
| `IPL` | 225 | **1** | 128 | 2 015 | 2 015 | 0.003 |
| `HSYNC` | 225 | **2** | 128 | 0 | 0 | 0.002 |
| `answer` | 238 | **1** | 121 | 34 | 34 | 0.032 |
| `timer D` | 235 | **1** | 117 | 0 | 0 | 0.010 |
| `group` | 224 | **1** | 113 | 232 244 | 232 244 | 0.014 |
| `line` | 113 | 1 | 64 | 0 | 0 | 0.001 |
| `MFPCS` | 20 | 1 | 13 | 2 460 240 | 2 460 240 | 0.005 |
| `DE` | 24 | 1 | 12 | 0 | 0 | 0.001 |
| every other log | ≤ 30 | 0–2 | ≤ 16 | — | — | ≤ 0.005 |

**Synthetic trace, 100 frames:** `synth` 429 / **3** / 215, lag 249 (no date); `register` 172 / **1** / 86.

**The reader need is 1–5 records on every log, on both workloads.** `bus` 5 is the widest and it is
structural, not statistical: one exchange is four records and the System Control Unit finds it again by
`IndexAt(_assertionSeq)`, so one exchange plus the base record is the floor a ring can have on `bus`.
`MD` 5 is Video's four words plus the base. Everything else is 1–2.

**What actually sizes the logs is not a reader and not the wire rate.** Two multipliers sit on top of
that need, and both were measured separately:

1. **`_sampleFloor` is reset per retention pass, not per batch.** `TrimLogs` ends with
   `_sampleFloor = long.MaxValue` under the comment "a sample is answered synchronously … so the window
   it opened has been closed by the time the batch ends" — but the reset runs once per **128 batches**,
   so every sample in the window holds a machine-wide floor that applies to *every* log, including the
   ninety per cent nothing sampled. It is the whole of `needF − needR` above (`bus` 605, `MD` 452,
   `IPL` 128) and it reached 129 056 ticks of lag.
2. **The cadence itself.** With the floor reset moved to the end of each batch (one line, experiment
   only, digests still `93c4dbd4…` / `e52ed136…`), `records_retained` falls **770 → 223** and
   `needF == needR` everywhere — but the peaks only fall to `bus` **611**, `MD` 457, `IPL` 130,
   `answer` 123, `group` 115, because between two retention passes a log keeps everything it appends,
   and 128 batches of `bus` is ~600 records. #45's premise was right; the floor was sitting on top of it.

**Four subscriptions have no held date, not two.** §3.1 of #43's handoff names `answer`
(`M68000.cs:264`) and `group` (`Video.cs:75`); the census adds `IPL` when the level is not takeable
(`M68000.cs:458`) and `MFPCS` when neither counter is running (`TimersAndEvents.cs:99`) — both pass
`long.MaxValue` to `WaitFor`, which arms a subscription and no date. Measured lags: `answer` 34 ticks,
`IPL` 2 015, `group` 232 244 (0.36 frame), `MFPCS` 2 460 240 (3.84 frames — §4's own 3.84-frame waiter,
still there under #41's per-log watermark, and it costs 20 records because `MFPCS` is silent while the
CPU idles). Those four are the only arms a timeout has to bound; every other arm already carries an
exact date, and its lag is `DateInstant − from`.

**The capacity arithmetic this gives** — `capacity ≥ Δ × (that log's peak records/tick)` for the
no-date arms, and the exact date-bound need for the rest:

| Δ (ticks) | `answer` | `group` | `MFPCS` | `IPL` | worst | ring 256 |
|---|---|---|---|---|---|---|
| 2 048 (one line) | 66 | 29 | 10 | 6 | **66** | 3.9× margin |
| 8 192 | 262 | 115 | 41 | 25 | 262 | 1.0× — no |

So the ring is **256 records on every log** if the timeout on the four no-date arms is one line (2 048
ticks), and `bus` is then 51× its measured need. A Δ chosen "to be safe" at a frame would need a
20 500-record `answer` ring and a 9 000-record `group` ring — the trap #43 §3.3 describes, and it only
bites the logs whose reader has no date, never `bus`.

**Two things this does not settle.** Whether the per-batch `_sampleFloor` reset should land on its own
(it is stream-identical and four fifths of today's retained set; the ring deletes the floor instead), and
how often a 2 048-tick timeout actually fires on the `IPL` arm — 2 015 ticks is the measured ceiling, so
it fires rarely and must be counted (`timed_wakes`) rather than assumed zero.

## 11. The ring against the cadence (#43 step 5): 3.5 ms a frame, and a timeout that is not free

**The pair.** Six adjacent, alternating Release pairs at 800 frames on the laptop host (i7-12700H × 20),
`validation-harness boot`, load 0.60–1.18, baseline `5506a59` (the append-only log with retention every
128 batches) against `d70169b` (the ring, assertion 8, no cadence):

| pair | retention | ring | delta |
|---|---|---|---|
| 1 (A→B) | 25.17 ms | 21.17 ms | **4.00** |
| 2 (B→A) | 24.40 | 21.21 | **3.19** |
| 3 (A→B) | 24.59 | 21.25 | **3.34** |
| 4 (B→A) | 24.48 | 21.06 | **3.42** |
| 5 (A→B) | 25.38 | 21.13 | **4.25** |
| 6 (B→A) | 24.72 | 21.55 | **3.17** |

**All six positive, mean 3.56 ms a frame** — and `alloc_mb_per_frame` **20.77 → 11.12** on every one of
them, `gc_ms_per_frame` 0.36 → 0.20. The projection was the cadence's own 2.09 ms (#38's 16-v-128 pair);
the measurement is 1.7× that, because the ring also deletes `Grow`/`Compact` — the append-only log
reallocated whenever the head swallowed the array, and that landed in the allocation column, not in
`trim_ms`. `trim_ms` itself was 2.36 ms a frame on the Debug boot (708 ms over 300 frames) and is now
absent from the code.

**The measurement is not the cadence's, and the two are separable:** the one-line `_sampleFloor` reset
(§10) retained 770 → 223 records but changed no frame time measurably, while the ring changes both. What
the ring buys is the pass itself — 84 390 walks over every log per 300-frame boot — plus the array churn.

**Rule 1 of the ticket is answered *no*: a timeout wake is not clock-neutral here.** Armed engine-wide on
the four undated arms at `MaxSilence = 2 048`, a 300-frame boot takes **36 209 timed wakes** (120.7 a
frame) and **moves both folds**: `run.stream` `e52ed136…` → `276eb45d…`, `run.digest` `93c4dbd4…` →
`c601d745…`, with `subscriptions` and `stale_wakes` each +36 209 and `queue_pops` unchanged (a held date
is never a pop). The count is not a coincidence: 113 blank lines of 2 048 ticks a frame is 231 424 ticks
of silence on `group` — `231 424 / 2 048 = 113` wakes a frame, exactly the observation. **Any Δ short
enough to keep a 256-record window fires during a wire's legitimate silence** (0.36 frame on `group`,
3.84 on `MFPCS`), and any Δ long enough not to fire needs 3 240 `group` records and 12 300 `MFPCS`
records — a 16 384-record ring, 640 KB a log. The narrow variant (bounding only `group` and `MFPCS`,
leaving the two "what does it hold now" arms alone) fires the *same* 36 209 times and moves the same
stream, so the CPU's two arms were never the problem.

**What bounds the window instead**: the ring always holds the newest record, so an arm that only asks
"what does it hold now" cannot be starved; the arms that consume a *backlog* are the ones that need a
window, they carry an exact date (`DateInstant − From`), and assertion 8 is the witness that no reader
was ever answered below it. G7 (`check-window`) plus assertion 8 replace the retention row one for one.

**Found, not fixed: `DE`'s passive reader.** Assertion 8 fired on its first 300-frame boot —
`DE: a cursor at seq 380464 is below the window (oldest held 396478)` — because Timers and events scans
`DE` from a cursor advanced only when *it* is awake, and it is **not** a subscriber on `DE` although
`crossings.md` catalogues it as one (`TBI`, class 1, 200 counts a frame). No watermark ever bounded it;
under retention the 128-batch cadence happened to keep what it needed, which is why nothing noticed.
`DE` therefore runs a 4 096-record window (twice its measured need: more than 1 024, no more than 2 048)
and one silent loss on the boot is now impossible rather than unlikely. Making Timers subscribe — the
catalogue's own row — would return `DE` to 256 and is a machine change, so it is filed, not absorbed.

## 12. An abandoned arm is replaced, not appended (#50): 2.93 ms a frame, and both folds identical

A chip re-arms every wake on every resume, and `WaitForEither` appended each re-arm as a fresh pending
subscriber. A chip woken *n* times between two records of a wire therefore left *n* dead entries in that
wire's list, and the next record tore them out one `RemoveAt` and one stale wake at a time. #50's
instrument, on the 800-frame boot, per frame: Timers and events **6 373 resumes** and CPU / System
Control Unit / Video exactly one arm a resume, `DE` emitting 400 records — so **16 dead arms accumulate
per `DE` record**, 581 a frame on `MFPCS` alone. The whole tree paid it: `stale_wakes` **23 680 a
frame** (17 144 113 over 724 frames).

An arm the chip already holds on that wire at the same cursor is now **replaced** instead of appended
(`Engine.AddSubscriber`), so a wire's pending list holds one entry per (chip, wire, cursor). Nothing is
dropped: the replaced entry's token was already superseded, so the record that would have fired it
fires its replacement and resumes the chip exactly as before.

Six adjacent alternating Release pairs, 800 frames, load 0.55–1.05, `3eb1231` (A) against A + the fix
(B):

| pair | A | B | delta |
|---|---|---|---|
| 1 (A→B) | 21.86 ms | 18.99 ms | **2.87** |
| 2 (B→A) | 21.45 | 18.75 | **2.70** |
| 3 (A→B) | 21.66 | 18.86 | **2.80** |
| 4 (B→A) | 21.71 | 18.61 | **3.10** |
| 5 (A→B) | 21.55 | 18.76 | **2.79** |
| 6 (B→A) | 22.53 | 19.20 | **3.33** |

**All six positive, mean 2.93 ms**, `alloc_mb_per_frame` 11.12 unchanged, `gc_ms_per_frame` 0.18 →
0.17, `stale_wakes` 17 144 113 → 823, `drain_ms` 14 344 → 12 551 over 724 frames. **Both folds are
byte-identical**: `run.digest` `93c4dbd4…` / 10 801 967 words, `run.stream` `e52ed136…` / 10 801 251
on the 300-frame Debug boot, with `queue_pops` (25 589 670) and `subscriptions` (23 226 950) unchanged
too — a change that removes no record and no arrival number, exactly the shape #39's split was made to
express.

## 13. Timers subscribes to `DE` (#50): 0.56 ms for the arm, 2.15 ms for the ticket

#50 asked one question — what does it cost to make Timers and events **subscribe** to `DE` instead of
polling it, as `crossings.md` §2 has always said it does — and the pairs answered a second one first:
**the price was never the 400 `DE` records a frame on the fire path; it was the subscriptions the poll
had been hiding** (§12). With §12's fix in place the subscription is cheap, and the ticket nets out a
win:

| variant | what it is | mean frame |
|---|---|---|
| **B** | `3eb1231` + §12's fix — Timers polls `DE`, `DE` holds 4 096 records | 18.6–19.2 ms |
| **C** | B + Timers arms `DE` + `Engine.DeCapacity` deleted (`DE` at 256) | 19.0–19.7 |

| pair | mean delta | all pairs | alloc_mb_per_frame |
|---|---|---|---|
| B → C: the `DE` arm + the window | **0.56 ms** (against) | 0.20 0.57 0.58 0.89 (load 0.67–0.94) | 11.12 → 11.47 |
| A → C: the ticket as it lands | **2.16 ms faster** | 2.31 1.79 2.32 2.13 2.29 2.11 | 11.12 → 11.47 |

The `B → C` figure was taken twice: **0.56 ms** over four quiet pairs (load 0.67–0.94) and 0.83 ms over
six at load 0.85–1.94 — above the 1.5 floor, so quoted only as agreement. **The subscription is honestly
sub-millisecond and against in ten of ten pairs.** It is what a resume costs: 400 `DE` records a frame
become 400 resumes, and §3 puts a chip resume's own work at 1.0–2.6 µs — 0.4–1.0 ms. #44's projection
for a wake that starts no work (96 ns a pop, so ~0.04 ms for 400) is off by more than an order of
magnitude; that arithmetic has now failed to transfer twice (#40 was the first).

**The stream moves, and only in the chip's own anchors**: `run.stream` `e52ed136…` → `e0ca9570…`,
`run.digest` `93c4dbd4…` → `6e657033…`, same word counts, **628 words of 10 801 251 differ** (0.006 %;
#44 moved 711). All 628 are records of Timers and events' own internal logs:

- **601** (`timer D`, value `0x0002`) carry the *same instant* but a different `seq` (+0..+5) — the
  record lands in a different batch of the same instant, which is what a fresher chip clock does to an
  anchor;
- **27** (19 `register`, 8 `acknowledge`) move *forward* by 16…109 680 ticks, all in the same
  direction, because an internal anchor is stamped with the chip's clock (ADR 0008 §6) and that clock
  is now fresh instead of stale by up to 3.84 frames (§10's `MFPCS` lag). The anchor starts telling the
  truth about when the chip was last awake.

Every counter of the machine is identical: `instructions` 4 484 320, `bus_cycles` 10 300 388, groups
1 198 480, `DE` records 119 848 (400/frame), **Timer B counts 59 924 — 200/frame, G5's row, and the
release edge it does not count now wakes the chip 200 times a frame and is still not counted**, `irq`
1 167, `timer_c` 1 167, `frames_to_desktop` unchanged. Assertion 8 silent at `DE` = 256 on the
300-frame boot and on the gate's 800-frame boot — the assertion that failed at 256 before
(`DE: a cursor at seq 380464 is below the window (oldest held 396478)`). `window=default 256` now
describes every one of the 22 logs and `records_retained` fell 8 722 → 4 882: **no log has a window of
its own any more.**

The gate: **31 ok, 1 FAIL (G8 21.20 ms)**, G5 and G6 green, G3 silent from reset to the desktop.

*(The machine-wide counters above are the 300-frame Debug boot's. On the gate's 800-frame boot — 724
frames timed — the same three read `groups` 2 892 000, `queue_pops` 46 041 098 and `subscriptions`
50 131 313, and §14 quotes them that way.)*

**The rule this establishes, for every chip still a stub.** A wire a chip reads for *events* must be an
arm of its wake; a log may be *sampled* only for "what does it hold now" (a level read), never for a
backlog. This chip has four more event inputs: `SINT` (still a cursor, silent only because Sound is a
stub), `FDINT`/`DINT` (Disk), `BINT` (Blitter), and `GPI4` (Controllers — a `GPIP` level a read
answers, not a cursor at all). `WaitFor` takes one date and **two** wires, so `SINT` joins as the same
six lines when Sound drives a frame end. Until then assertion 8 is what says a cursor fell behind,
which is why it was worth keeping.

## 14. The live-wake ledger (#58): 2.66 ms of rent a frame, and the ticket's field that was not needed

`Engine` kept `Dictionary<Chip,int> _freshWakes`, written at **every** arm (`Engine.cs`, five sites) and
every resume (five more) and read only by assertion 2 — which lives inside `#if DEBUG`, so in Release it
was ~96 M dictionary operations a run that nothing read: 50 131 313 arms + 46 041 098 pops over the gate's
724 timed frames. The ticket projected **2.7–5.5 ms** from a 20–40 ns probe.

**The ticket's step 1 was "move the count onto the chip". It was measured first, and then not done.** Both
numbers it would have moved — `_freshWakes[chip]` and `Chip.Armed` — are bumped at arm and cleared when a
wake fires, so the ledger was a second copy of a counter the chip already holds. A temporary probe in
`AfterBatch` compared the two at every batch boundary of a 300-frame Debug boot and found them equal **at
every one**; a `FreshWakes` field on the chip would therefore have compared a number with itself in the
cheap half of assertion 2, and kept the duplication that was the rent. So the ledger was **deleted** and
assertion 2 rewritten around what the chips can still say on their own:

- every batch: the held dates against `_datedChips`, and the rule that a machine with nothing suspended
  holds no queued `Resume`;
- every 256th batch, unchanged: the full rebuild from the queue, the held dates and the subscription
  store, compared **chip by chip with `Chip.Armed`** — still two independent halves, and the one that can
  actually catch an armed-and-lost wake.

Six adjacent alternating Release pairs, 800 frames, load 0.91–1.64 (pair 6 at 1.64 quoted only as
agreement), `ea42288` (A) against the same tree without the ledger (B):

| pair | A | B | delta |
|---|---|---|---|
| 1 (A→B) | 20.16 ms | 17.62 ms | **2.54** |
| 2 (B→A) | 20.29 | 17.55 | **2.74** |
| 3 (A→B) | 20.48 | 17.90 | **2.58** |
| 4 (B→A) | 20.42 | 17.42 | **3.00** |
| 5 (A→B) | 20.08 | 17.66 | **2.42** |
| 6 (B→A) | 20.90 | 17.38 | **3.52** |

**All six positive, mean 2.80 ms — 2.66 ms over the five pairs under the 1.5 load floor.** The measured
number sits inside the ticket's projection and near its upper half; at 30 ns a probe over ~96 M probes the
arithmetic would predict 2.9 ms, which is the first time since #40 that a projection of this shape survived
contact at full size. `alloc_mb_per_frame` **11.47 in both** (a field write, no object), `gc_ms_per_frame`
0.19 both, `stale_wakes` 828 on the 300-frame Debug boot in both.

**Both folds are byte-identical**, and so is every counter the change could have touched:

| | `ea42288` | with the ledger gone |
|---|---|---|
| `run.digest` (300-frame boot) | `6e657033…` / 10 801 967 words | `6e657033…` / 10 801 967 |
| `run.stream` (300-frame boot) | `e0ca9570…` / 10 801 251 words | `e0ca9570…` / 10 801 251 |
| gate boot row (800 frames) | `0b0bf88f…` / `1a6102ff…` | `0b0bf88f…` / `1a6102ff…` |
| `instructions` / `bus_cycles` / `groups` | 4 484 320 / 10 300 388 / 2 892 000 | same |
| `queue_pops` / `subscriptions` | 46 041 098 / 50 131 313 | same |
| `stale_wakes` (gate) | 4 376 | 4 376 |

The gate: **31 ok, 1 FAIL**, G8 **18.07 ms** (was 21.20 ms on the same gate an hour earlier, same host,
same tree but for this change) — a third witness to the pairs, quoted across runs and therefore only as
agreement. G5 and G6 green, G3 silent from reset to the desktop, and the ADR 0008 §6 rows still show no
digest symbol and no `ASSERTION` text in Release.

**The rule this establishes.** A Debug instrument that keeps a *counting* structure pays for it in Release
at every event it counts. Before moving such a counter somewhere cheaper (which is what the ticket
proposed, and what #40 did for a chip's date), check whether one already lives there: a duplicate ledger
costs the write it was supposed to save, and its cheap-side assertion compares a number with itself. What
is genuinely independent — the queue and the subscription store — is worth a sampled walk, not a per-batch
copy. The same test applies to any future instrument written in `Engine.cs` outside `#if DEBUG`: **if
Release can read it, only Release's own rows can show its cost; if it cannot, it is rent.**

## 15. The CPU's coroutine, dissected (#47): 84 % of a bus cycle is the suspension, and the wrappers are worth 1.1 ms

#58's rule priced the instruments; this ticket prices the thing they were measuring. Three builds over the
**boot's own bus cycles** — not a synthetic loop — plus a fourth that is the design-neutral cut the
comparison turned up. Everything below is measured in `tools/cpu-dissection` on the laptop host
(i7-12700H × 20), `main` = `29a849d`, and **nothing in it lands on the machine**: the CPU sources are
linked from `src/` unchanged, `gen.py` derives the two variants from the same two files, and the whole
deliverable is a tool and this page. The gate is untouched and still reads 31 ok / 1 FAIL, G8 18.07 ms at
`runs/20261115T090825Z`.

### The workload, and why it is the boot's

A temporary capture (deleted before the commit, as #58's rule demands) dumped every bus cycle of a
**300-frame Release boot** — address, size, flags, control, data, the asserted instant, the answering
instant, the answer byte and the `MD` word — and every `IPL` record. The bench replays that trace into the
real `M68000` sources and checks, at **every** cycle, that the replay asserted the same four lanes at the
same instant; the pass ends when the trace does. A replay that drifts is not measured, it throws.

| what the trace is | |
|---|---|
| bus cycles | **5 564 478** (18 548 a frame over 300 frames of 640 000 ticks) |
| instructions | **2 655 080** (2.10 bus cycles an instruction) |
| reads / writes / acknowledges | 5 400 783 / 162 234 / 1 461 |
| `IPL` records | 188 979 (630 a frame) |
| latency, asserted → answered | **never 0**: mean 30.1 ticks, so *every* bus cycle suspends |
| sites | fetch 4 220 203 (75.7 %), data read 1 180 580, write 162 234, acknowledge 1 461, stop-wait 13 662 |

**Same work, proven four ways.** All four variants replay the identical trace to the identical end state —
5 564 478 bus cycles, 2 655 080 instructions, and the same `pc`, `sr`, `d0`, `a7` (`e02fe2`, `2320`,
`000005e2`, `00000e96`). No delta below is a workload difference.

### Experiment 1 — the same instructions, with and without continuations

| variant | what it is | ns / bus cycle | ns / instruction | ms a pass | MB a pass |
|---|---|---|---|---|---|
| **A** | the real CPU, real suspension, one queue entry and a `Resume` a cycle | **501.0** | **1 049.9** | 2 787.6 | 3 080.5 |
| **B** | the same code, every await already answered — no suspension, no `Resume` | **82.6** | **173.1** | 459.5 | 4.0 |
| **C** | the same code with no `async` at all (generated: `await` deleted, the two real waits direct calls) | **40.8** | **85.5** | 226.9 | 4.0 |
| **D** | A with the bus helpers folded into one leaf — one suspended frame a cycle instead of three | **421.6** | **883.5** | 2 345.8 | 2 638.7 |

Six alternating passes each, order mirrored every pass (A B C D, then D C B A), each variant a fresh engine
and a fresh CPU; the deltas are per adjacent pass, never across the run:

| delta | ms a pass | ns a bus cycle | unanimity | share of A |
|---|---|---|---|---|
| **A − B** the price of suspension | **2 343.5** | **421.1** | 6/6 | **84.0 %** |
| **B − C** the price of the state machine | **237.8** | **42.7** | 6/6 | 8.5 % |
| **A − C** the whole coroutine | **2 581.2** | **463.9** | 6/6 | 92.6 % |
| **A − D** the price of the wrapper frames | **446.7** | **80.3** | 6/6 | 16.0 % |

**A resume costs ~420 ns**, and the four deltas say what it is: 84 % of the CPU's time on a bus cycle is
*suspending and being resumed*, 8.5 % is the `async` machinery that never suspends, and about 7 % is the
CPU's actual work — decode, execute, log reads. The ticket's "2.60 µs a resume, the other 2.5 µs
unaccounted for" was measured on the Xeon host at a 65.8 ms frame; on this host, at this tree, the answer is
that **there is nothing else in it**: the 2.5 µs is not hiding in decode, it *is* the continuation machinery,
priced by removing it.

### What a suspension allocates: the box is per frame, not per chip

`GC.GetAllocatedBytesForCurrentThread` around each suspension (bracketed from the previous one, because the
box and the continuation `Action` are allocated before the engine is reached), a whole pass:

| | bytes |
|---|---|
| a `Wake` (the machine's `Resume`, same shape) | **48** |
| an `Action` (measured, one per suspended frame) | **56** |
| the state machine boxes `Unsafe.SizeOf` reports, boxed | 40–128 each (33 of them, 3 992 B if every one were boxed once) |
| **A's allocation a pass** | **3 080.5 MB over 5 578 140 resumes = 579.1 B a resume** |
| **D's allocation a pass** | **2 638.7 MB = 496.4 B a resume** (A − D = 83 B a resume) |

The per-suspension histogram is the answer to #46's first question: the modes are **496 B** (3.39 M
suspensions), **376 B** (0.83 M), **504 B** (0.39 M) and **1 176 B** (0.72 M), with a long tail — i.e. the
380 B of §8 is not "a box and a `Resume`", it is **a stack of frames**: the fetch chain is
`Run → FetchAsync → ReadWordAsync → Cycle`, a data read is that plus `ExecuteAsync → LineXAsync →
ReadEaAsync`, and **every frame in the chain boxes its own state machine and allocates its own
continuation**. `Run`'s box really is once per chip (the handoff's hypothesis is true there); every other
box is per *invocation*, and `Cycle`/`ReadWordAsync` are invoked once per bus cycle.

So the pooled-`Resume` idea (#46 question 3) can only reach the 48 B of 579 — 8 % — and the box is not one
object to pool but 4–6 per resume. That is #46's measured ceiling, and it is the reason the ruling below is
about *frames*, not about objects.

### Experiment 2 — the attribution, per site and per opcode line

Suspensions a bus cycle, by opcode line (the opcode the CPU was executing; a fetch belongs to the
instruction it is fetching), `susp/ins` and the mean bytes a suspension:

| line | instructions | suspensions | susp/ins | bytes/suspension |
|---|---|---|---|---|
| `2` MOVE.L | 374 065 | 1 841 651 | **4.92** | 619.9 |
| `3` MOVE.W | 411 362 | 1 546 468 | 3.76 | 647.9 |
| `6` Bcc/BSR | 1 044 028 | 1 050 006 | 1.01 | 497.1 |
| `5` ADDQ/SUBQ/Scc/DBcc | 365 418 | 424 685 | 1.16 | 530.0 |
| `0` ORI/ANDI/… | 14 247 | 32 724 | 2.30 | 706.8 |
| `1`/`b`/`d` byte, CMP and ADD forms | 400 369 | 448 441 | 1.12 | 620/503/526 |
| `4` | 38 843 | 222 065 | 5.72 | 531.7 |
| `9`, `c`, `e` | 4 290 | 9 506 | 2.2 | 496/619/554 |

**75.7 % of every suspension in the machine is an instruction fetch**, and a fetch is the *shortest* chain
the CPU has — four frames. The instruction mix drives the rest: a `MOVE.L` costs ~5 bus cycles and a
branch ~1, which is the whole difference between the lines.

### The ruling

1. **A design-neutral cut exists, and it is measured: fold the bus wrappers (D).** `ReadWordAsync`,
   `FetchAsync`, `ReadByteAsync` and the two write helpers are one-line wrappers around `Cycle`, so a bus
   cycle suspends **three** frames (the wrapper, the wrapper's wrapper for a fetch, and `Cycle`) where the
   design needs **one**. Variant D moves the assertion, the wait, the answer, the fault bookkeeping, the
   release and the fetch's `pc` advance into a single leaf, and the helpers become forwarders — same
   records, same instants, same order, byte-identical work. Measured: **80.3 ns a bus cycle, 446.7 ms a
   pass, 83 B a resume of allocation gone**, 6/6 unanimous, and at the gate's own density
   (14 227 cycles a frame) that is **1.14 ms a frame**; on this trace's denser frames (18 548) **1.49 ms**.
   Filed as **#62**, in the shape of #44, to be priced there over six pairs of the whole engine — this is a
   bench number and the ticket says so.
2. **The remaining 375 ns a cycle is irreducible inside the coroutine model without giving up the model.**
   The frames left are the *instruction layer's* — `Run → ExecuteAsync → LineXAsync → ReadEaAsync` — one
   per dispatch level, and they are the readability ADR 0009 bought. Nothing in this page prices that away:
   folding them is the flat dispatch switch, which is a design change, not a perf change.
3. **Therefore #42 is a real option, and here is its ceiling.** A CPU with no coroutine at all (C) costs
   40.8 ns a bus cycle against 501.0: **460 ns a cycle, 6.55 ms a frame at the gate's density, ~37 % of an
   18 ms frame**. That is the whole of the leaf's prize, and it is worth having — but no smaller step
   reaches it, and #49's re-evaluation now has the number it was waiting for.

### What this does *not* say

- The bench's machine is **one chip**: the CPU's four bus writes append records and fire nothing, so the
  `System Control Unit`'s answer cost and every subscription fire are absent. A's 501 ns a cycle is the CPU's
  own chain over the machine's own `Resume` shape, and the real engine adds the wake-token check,
  `DropDate` and the debug hooks around it. Treat it as a *share*, in the sense §3's 51 % was.
- The trace's 18 548 cycles a frame is the **300-frame** boot's, not the gate's 724-frame row (14 227): the
  early boot fetches far more per frame. Every per-frame figure above names which density it used.
- Variants B and C are **not emulators**: B answers the bus from the trace, so nothing waits on another
  chip; C is not even `async`. Nothing here is compared to a digest, and nothing here may be landed as a
  CPU. That is the ticket's own rule twice over.

### After `#168` (2026-12-06): the continuation is a struct, so this table is history

`#168` replaced the engine's `Action` continuations with the machine's own `SimTask` — a struct with a
state-machine builder and an `ISimContinuation` interface, so a suspension no longer boxes a state machine
or captures a delegate. The bench drifted behind that rewrite and stopped building (`#172`); it now speaks
the same contract, and `gen.py` knows `SimTask`.

The contrasts above do **not** reproduce on this tree, and this section is kept as `#47`'s record of
`29a849d` — quote it with that commit. On the ported bench, over a fresh capture (`boot --frames 120`,
**2 064 384 cycles, 942 885 instructions**, all four variants replaying it to `pc e03c20`, `sr 2300`),
`bench 2` reads:

| pair | #47's tree | this tree, 2026-12-06 |
|---|---|---|
| A − B, the suspension | 421.1 ns a cycle | **104.5** |
| B − C, the state machine | 42.7 | **19.6** |
| A − C, both | 460.2 | **124.2** |
| A − D, the wrappers (spent since #62) | 80.3 | **4.2, 1 of 2 pairs positive** — noise, as D = A |

So the suspension is still the dominant term and a quarter of what it was: the struct coroutine, the
`WaitFor` shapes the CPU uses since `#162`/`#163`, and the emulator-file split of `#85` all sit between the
two rows. The *shape* of `#47`'s ruling survives — a long-lived await costs; a completed one is nearly
free — but no per-frame figure in this section may be carried over to a later tree.

## 16. The bus wrappers folded (#62): 1.44 ms a frame measured, against 1.14 ms projected — and both folds unmoved

§15's ruling 1 said the design-neutral cut existed and that the bench's number was a *share*; this is the
engine's own pair. One file moved, `src/TheST.Machine/Cpu/M68000.cs` (+35/−35): `Cycle` now does the fault
bookkeeping and, for a fetch, the `_pc` advance, and the five helpers are forwarders —
`ReadWordAsync`/`FetchAsync`/`ReadByteAsync`/`WriteWordAsync`/`WriteByteAsync` each name one leaf
(`ReadCycleAsync`, `ReadByteCycleAsync`, `WriteCycleAsync`) with no `await` in the wrapper. Nothing else in
the tree changed: no record, no instant, no wire, no arm, no clock.

**The landed code is variant D, not a rewrite of it.** `tools/cpu-dissection/gen.py` owns `FOLDED_BUS`, the
string that generated the fastest and stream-identical variant of §15's table; this commit applied that same
string to the source of record (a script that imports `gen.py` and calls its own `replace_block`, so a
transcription cannot creep in) and restored only the comments — the section divider, ADR 0009 §1's cycle
description, §7's address-error note, the release note, `FetchAsync`'s one-line summary. The bench and the
CPU therefore still cannot drift.

### The pair — six adjacent, alternating, Release, 800 frames (724 frames run)

`ab2.sh`, A = `115da43`'s Release tree, B = the fold, order AB BA AB BA AB BA, load 0.87–1.20:

| pair | A, ms a frame | B, ms a frame | A − B | `alloc_mb_per_frame` B |
|---|---|---|---|---|
| 1 (AB) | 16.87 | 15.70 | **1.17** | 10.42 |
| 2 (BA) | 17.21 | 15.76 | **1.45** | 10.42 |
| 3 (AB) | 17.23 | 15.64 | **1.59** | 10.42 |
| 4 (BA) | 17.37 | 15.59 | **1.78** | 10.42 |
| 5 (AB) | 17.18 | 15.80 | **1.38** | 10.42 |
| 6 (BA) | 17.05 | 15.80 | **1.25** | 10.42 |
| **mean** | **17.15** | **15.72** | **1.44** | **11.47 → 10.42** |

**6/6 unanimous, mean 1.44 ms a frame (−8.4 %)**, `alloc_mb_per_frame` **11.47 → 10.42 (−1.05 MB, −9.2 %)**,
`gc_ms_per_frame` 0.19 → 0.16. The counters that must *not* move did not: `bus_cycles` 10 300 388 in every
run, `pops_per_frame` 63 592.7, `stale_wakes_per_frame` 6.0, `pops_per_bus_cycle` 4.47. This is a shape
change and it reads as one — fewer boxes, the same machine.

### The measured pair beside the projection

| | ns / bus cycle | ms a frame at 14 227 cycles |
|---|---|---|
| **§15's bench, A − D (projection)** | 80.3 | **1.14** |
| **this ticket's six pairs (measured)** | **101.0** | **1.44** |

The projection was the *CPU's own chain* in a one-chip machine; the engine's frames also carry a `Resume`,
its queue entry, the wake-token check and the debug hooks, so removing a frame here takes more than removing
it there. #62's text expected the pair to read **less** than 1.14 ms because the bench's frames are denser
(18 548 against the gate's 14 227); it read **26 % more**, and the reason is the other direction of the same
asymmetry. Recorded as-is: the bench is a share, and this is the number that counts.

### What it costs and what it does not buy

- **The instruction layer is untouched.** `Run → ExecuteAsync → LineXAsync → ReadEaAsync` still suspends a
  frame each; §15 measured folding *those* at ~375 ns a cycle and this ticket's out-of-scope clause says so.
  A fetch chain is now `Run → FetchAsync (forwarder) → ReadCycleAsync → Cycle` — three frames to two.
- **#46's ceiling stands, and its tree has moved.** Pooling the `Resume` still reaches the 48 B of ~500; the
  fold took 83 B of that stack away by removing frames, not objects, so #46 prices what is left.
- **#42's ceiling is unchanged in principle, but smaller in share**: 6.55 ms was 37 % of an 18.07 ms frame;
  against 15.72 ms the same 6.55 ms is 42 %. A CPU with no coroutine at all still has to walk the
  instruction layer as a flat switch — D proves folding *two* of the frames is free, not that all of them are.
- **One declared nuance, on a path the boot never takes**: a *faulting write* now records `_faultAddress`
  (the old wrapper set only `_busFaulted`, leaving the address stale from the previous fault). The trace has
  no write fault, so neither the digest nor the stream can see it; it is the group-0 frame's address under
  ADR 0009 §7, and it is named here rather than hidden.

### The bench still works, and it now witnesses the fold

`python3 gen.py` then `check` on the **folded** sources: all four variants replay the boot's 5 564 478 cycles
to the same end state (`pc` `e02fe2`, `sr` `2320`, `d0` `000005e2`, `a7` `00000e96`) — a per-cycle check of
the landed CPU against the recorded wire traffic, independent of any digest. One fix was needed in the tool:
`gen.py`'s `strip_async` rewrote only `async ValueTask<T>`, so variant C stopped building once the wrappers
became non-`async` forwarders; it now rewrites the bare `ValueTask<T>`/`ValueTask` signatures as well. A and
D are now the same code modulo comments, so `bench`'s A − D row prices nothing but noise — the README says so,
and the pre-#62 contrast reproduces from `115da43`.

### The proof, three parts

1. **Folds byte-identical.** `boot --frames 300` (Debug): `run.digest` **`6e657033…` / 10 801 967 words**,
   `run.stream` **`e0ca9570…` / 10 801 251 words** — unmoved from `115da43`; the same run reads
   `instructions` 2 655 080, `bus_cycles` 5 564 479, `pops_per_frame` 85 698.4, `stale_wakes_per_frame` 2.8.
   The synthetic is untouched (`g1-a` 95 999 words).
2. **The pair above**, `alloc_mb_per_frame` beside it.
3. **`scripts/validate.sh` at `runs/20261115T100948Z`: 31 ok / 1 FAIL**, and the FAIL is G8 at its own
   figure — **16.58 ms** a frame of 20.00 (budget 10.00), n 724, 63 592.7 pops a frame. The row below G8 that
   verifies the fold's own witness stayed ok: `G1` on the boot, 10 801 967 digest words, identical.

## 17. A rented `Resume` (#46): 1.80 MB a frame of allocation removed, the frame unchanged — a measured no

The ticket's premise was stale in its own favour: it was filed against **380 B a resume and 20.77 MB a
frame**, and §15 had already split that stack (48 B the `Resume`/`Wake`, 56 B the continuation `Action`,
4–6 boxes of 40–128 B), while #62 then took the boxes of two frames away. On `af1c28b` a suspension
allocates **246 B** and a frame **10.42 MB**, so this ticket's whole prize is the 48 B of the queue node:
**~2.1 MB of the line, 20 %, and a GC total of 0.17 ms a frame.** It was measured anyway — the ticket says
so, and a no has to be a number, not an estimate.

### The three questions, answered

1. **How much of the 380 B is the box and how much the `Resume`?** §15: the box is *per async frame*, not
   per chip, 4–6 of them a resume at 40–128 B; the `Resume` is 48 B — one object per wake, and the only
   part a queue change can reach.
2. **Can a held date resolve without materialising a `Resume`?** It already does (#40): `SuspendForReadAt`
   and `WaitForEither` hold the date in the chip and `ExecuteDate` calls the continuation directly, so a
   dated wake allocates nothing. What is left is five `Enqueue` sites — the subscription fire
   (`FireSubscriptions`), the awaited write's own resume, and three same-instant resolutions — one
   `Resume` per wake, because the object *is* the queue node.
3. **Can it be a struct in a pooled indexed array?** That shape was not built, deliberately: the pooled
   *class* below is its conservative half, and it converts the same bytes. See the ruling.

### What was built (measured, then reverted)

`Resume` became rentable from an intrusive free list in `Engine` — no extra allocations for the pool
itself, `Rent`/`Free` on four fields, the continuation **cleared on release** so a pooled entry cannot keep
a finished state machine alive, `Entry.Instant` promoted to a member so a rented entry can take a new
instant, and an `Enqueue(Resume)` overload so the hot path reads the instant off the concrete type instead
of through a virtual call. Nothing else changed: same entry, same key, same order, same pop semantics.

| | A, `af1c28b` | B, rented `Resume` |
|---|---|---|
| `alloc_mb_per_frame` | **10.42** (all six runs) | **8.62–8.63** |
| `gc_ms_per_frame` | 0.16–0.18 | **0.13–0.14** |
| `run.digest` / `run.stream`, 300-frame Debug | `6e657033…` / `10 801 967`, `e0ca9570…` / `10 801 251` | **identical** |
| `pops_per_frame` / `stale_wakes_per_frame` | 63 592.7 / 6.0 | identical |
| gate | 31 ok / 1 FAIL, G8 16.58 ms | **31 ok / 1 FAIL, G8 16.36 ms** at `runs/20261115T105032Z` |

The 1.80 MB is ~39 300 objects of 48 B a frame — one resume per suspension, which is exactly §15's shape.

### The pair — six adjacent, alternating, Release, 800 frames, and two earlier attempts

| pair | A, ms | B, ms | A − B |
|---|---|---|---|
| 1 AB | 16.52 | 16.00 | +0.52 |
| 2 BA | 16.04 | 16.63 | −0.59 |
| 3 AB | 16.02 | 15.89 | +0.13 |
| 4 BA | 17.65 | 15.83 | +1.82 |
| 5 AB | 15.92 | 16.40 | −0.48 |
| 6 BA | 16.69 | 16.62 | +0.07 |
| **mean** | **16.47** | **16.23** | **+0.25, 3/6 positive** |

**Unresolved, not a win.** The spread (−0.59…+1.82) is the ±1 ms floor with one host blip, and the earlier
shapes agreed in the other direction: the plain pool (no `Enqueue` overload) read −0.26 ms over six pairs,
4/6 *against*, and that shape with the overload read −0.15 over five before the host rebooted. **Seventeen
pairs, three shapes, a mean of −0.05 ms** — the honest reading is "this change does not move the frame",
not "a small win" and not "a regression".

### The arithmetic that predicted it (write this first next time)

39 300 allocations of 48 B at ~10 ns is ~0.4 ms of *allocation* work a frame, and the rent/release path
gives most of it back (two reads, four writes, plus the continuation's null write) — and the collection
line this change can reach is the 0.17 ms of `gc_ms_per_frame`, of which it recovered **0.03**. A ticket
whose entire prize is a fifth of a 0.17 ms line cannot be resolved by six pairs at a ±1 ms floor.

### The ruling

[#46](https://github.com/laurentprudhon/the-st/issues/46) is **answered, not landed** (closed `not_planned`,
as #44 was): the allocation comes off the line — 10.42 → 8.62 MB, −17.3 %, GC pauses −0.03 ms, both folds
and the gate byte-identical — and the frame does not move. The change was reverted, because it buys a
mutable entry and a free list for a number nobody can see; the tree stays `af1c28b`.

- **The struct-union variant is not worth building.** `PriorityQueue<Entry, Key>` with an inline 48 B
  `Entry` struct would remove the same object *plus* the entry-kind allocation, but it copies 48 B per sift
  step in the queue that runs 63 592 times a frame and it loses the type switch that makes `Execute`
  readable. Its bytes are this ticket's bytes, and those bytes bought nothing.
- **The remaining 8.62 MB a frame is the coroutine itself** — state-machine boxes and continuation
  delegates, 4–6 per suspension at 40–128 B. No queue shape reaches it; that is #42's leaf, or a pooled
  *continuation* in the CPU, which is a different ticket and a different design question.
- **What to price next** from this line of enquiry: nothing in the queue. The queue's share of the
  allocation line is now 17 %, its share of the frame is unmeasurable, and `pops_per_frame` is the cost
  control that already exists.

## 18. The census of wakes (#48): what each chip is woken for, and what a wake is worth

#48 asked three things: a **three-bucket census per chip** (resumed with a record to consume / on a date it
computed / with nothing to do), the **SCU's machinery-versus-work split** by #47's method, and **a ruling
per chip**. All of it was measured on a scratch copy of `b289504` (`/opt/data/cache/scratch/st-census`) with
counters that never entered the tree: an origin tag on `Resume`, one work counter per chip, and a bracket
around the resume split by what the wake found.

**The census build is inert, and that is asserted rather than hoped.** With every counter in place and the
bracket off, the 300-frame Debug boot reproduces **`run.digest` `6e657033…` / 10 801 967 words** and
**`run.stream` `e0ca9570…` / 10 801 251 words** byte-for-byte, and every counter of the machine reads exactly
what the landed tree reads (`pops_per_frame` 63 592.7, `subscriptions_per_frame` 69 242.1,
`suspensions_per_frame` 44 417.5, `stale_wakes_per_frame` 6.0, `bus_cycles` 10 300 388, `groups` 2 892 000,
`chunks` 2 892 000). The *timing* build is not inert: its frame mean is 17.5 ms with the counters alone and
19.2–20.5 ms with the bracket on, against 16.2–16.7 ms for the tree — so the **shares** are the finding and
none of those frame means is quoted as a measurement.

### 18.1 Three families of wake, and why `pops_per_frame` is not the count of them

| family | per frame | allocates | counted by |
|---|---|---|---|
| a wire record fires a subscription — a queued `Resume` | **39 143.2** | a 48-B `Resume` | `queue_pops` |
| a held date fires — the chip's own date, `ExecuteDate` (#40) | **23 680.4** | nothing | nothing |
| a future-dated write — a queued `ApplyWrite` | **24 449.5** | a 48-B entry | `queue_pops` |
| **every resume of a chip** | **62 823.6** | | neither: the census |

`pops_per_frame` (63 592.7) is the **queue's** count: 39 143.2 `Resume` entries plus 24 449.5 `ApplyWrite`
entries. The 23 680.4 held-date wakes are not entries at all (#40 took them out of the queue) and appear in no
pop counter — which is the one thing #46's arithmetic could not see from outside. Its 1.80 MB a frame is
39 143 objects of 48 B, **not** 62 824: the pool reached the wire half of the machine's resumes and, as §17
said, nothing else. Its other half of the split — "~24 300 `ApplyWrite`" — is confirmed here to within 1 %.

### 18.2 The three buckets, per chip

Release, 800 frames asked / 724 run, `b289504` + census. Every figure is a count of `Execute`/`ExecuteDate`
invocations, divided by the 724 frames the run timed; the Debug 300-frame cross-check is in §18.6.

| chip | resumes a frame | by a wire | by a date | consumed a record | **found no work** | the work, per frame |
|---|---|---|---|---|---|---|
| CPU | **14 408.8** | 14 407.1 | 1.6 | — | **181.8** (1.3 %) | 14 227.1 bus cycles |
| SystemControlUnit | **38 001.7** | 20 335.5 | 17 666.9 | 20 340.0 | **6 112.9** (16.1 %) | 14 227.0 bus answers, 14 222.7 exchanges begun, 4 814.8 beam events |
| Video | **3 994.5** | 3 994.5 | 0 | 3 994.5 | **0** | 3 994.5 painted chunks |
| TimersAndEvents | **6 418.6** | 406.0 | 6 012.6 | 406.0 | **206.2** (3.2 %) | 6 012.6 timer expiries (6 008.7 of them Timer D), 199.7 `DE` counts |
| **the machine** | **62 823.6** | 39 143.2 | 23 680.4 | | **6 500.9** (10.3 %) | |

The third bucket is **10.3 % of every resume in the machine, and 94 % of it is one chip's one wake**: the
System Control Unit's 6 112.9. The CPU's 181.8 are wakes that complete no bus cycle (a stale `answer` arm, a
stop-wait's own line); Video's is empty; Timers' 206.2 are `MFPCS` register selects that find nothing to do
and re-arm — 3.2 % of that chip, 0.02 ms a frame, not worth a ticket.

### 18.3 What a wake costs, and how much of it is machinery

Three alternating runs of each direction, Release 800 frames, a `Stopwatch` pair per resume around the
dispatch and per resume around the continuation, all four chips in one process. A timestamp pair costs
**15.5–17.6 ns** measured in the same binary (median 15.7), and every figure below has one pair subtracted.
"Machinery" is the engine's own resume path — `Disarm`, the clock write, the two `#if DEBUG` hooks and the
continuation's invocation; "body" is the continuation itself: the state machine's `MoveNext` *plus* the
chip's own code, which this bracket cannot split.

| chip | resumes a frame | ns a wake | **ms a frame** | share of 16.5 ms | of which machinery |
|---|---|---|---|---|---|
| CPU | 14 408.8 | **620.3** | **8.94** | 54.2 % | 15.5 (2.5 %) |
| SystemControlUnit | 38 001.7 | **92.3** | **3.51** | 21.3 % | 8.2 (8.9 %) |
| Video | 3 994.5 | **133.3** | **0.53** | 3.2 % | 17.4 (13.0 %) |
| TimersAndEvents | 6 418.6 | **89.3** | **0.57** | 3.4 % | 15.7 (17.6 %) |
| **four chips** | 62 823.6 | | **13.55** | **82.1 %** | **~1.0** |

**The engine's resume path is 8–18 ns a wake — 1.0 ms a frame for the whole machine.** It is not where the
time is. What is left (92–620 ns) is the continuation: the coroutine stepping from its await to its next
await, which is the state machine's dispatch *and* the chip's own work in one number.

That number is the honest limit of this method, and it is worth saying why the SCU could not be priced the
way #47 priced the CPU. #47's variant B makes every awaiter complete inline; the CPU survives it because its
device answers on the stack and the chip advances its own `pc`. The System Control Unit **cannot**: its loop
progresses only when its clock moves, and its clock moves only when it is resumed — an inline awaiter spins
at the same instant forever, and a generated "no `async`" variant is the same infinite loop. Making the SCU
synchronous means rewriting `Run` as a stepper that returns its next instant, i.e. it *is* the design change
being priced (ADR 0008 §7's last resort), so it cannot also be its own measurement. What is left is two
bounds, and they agree: the CPU's state machine measured 42.7 ns of a 420 ns chain by #47's A − B (10 %), and
the SCU's cheapest real wake — the release wake that finds nothing — costs **60.3 ns** end to end. A
coroutine-free SCU may therefore save a fraction of 92 ns, not a multiple of it.

### 18.4 The System Control Unit: 2.67 wakes a bus cycle, and one of the three is #44's

14 227 bus cycles a frame, 38 001.7 resumes, and the wake's price depends on what it found:

| what the wake found | per frame | per bus cycle | ns a wake |
|---|---|---|---|
| nothing: a released `Z` at an instant that carries nothing else | **6 112.9** | 0.430 | **60.3** |
| an exchange to begin (the assertion lane, `0xFF00`) | **14 222.7** | 1.000 | **69.3** |
| the answer: its own held date fallen due | **14 227.0** | 1.000 | **113.3** |
| a beam event (line end, group, `DE` edge) | **3 434.7** | 0.241 | **131.3** |
| an answer **and** a beam event | **1 380.1** | 0.097 | **190.3** |

(Beam events are **4 814.8** a frame by work class: 3 434.7 wakes that handled one and 1 380.1 that did so with an
answer — plus 4.4 that only began the next exchange in the same wake, which is why the chip's own `scu_events`
reads 4 819.2.)

Two facts fall out of the census that the profile never showed:

- **The answer is the chip's own date, not the release wire.** `ExecuteDate` fires the bus cycle **10 300 387
  times — exactly `bus_cycles`** — and the `Z` release of that cycle is appended by the CPU *behind* it, in
  the same instant, on the CPU's own stack. Of the 10 300 387 wakes the release record causes, 5 874 660 also
  begin the next exchange (the next assertion shares the instant, so the chip is woken by the release and
  never by the assertion it wanted) and **4 425 727 find nothing at all**. Those are #44's 6 113 a frame, and
  the census counts them independently of that ticket: 4 425 727 / 724 = 6 112.9.
- **#44's pair is this bucket priced.** Removing those 6 113 pops cost **+0.63 ms** (5 of 6 pairs against)
  and moved `run.stream` by 711 same-instant orderings. This page says the same thing from the other end: the
  prize was 6 112.9 × 60.3 ns = **0.37 ms a frame**, and the lane filter that removes them costs more than
  that on every record of the widest wire in the machine.

So the SCU's 21.3 % is 1 exchange begun + 1 answer + 0.24 beam + 0.43 wasted wake per bus cycle, and only the
last is removable — at a measured loss. **Ruling: leave the wake.**

### 18.5 Video: one resume, one group, one chunk — the ticket's premise was a line

2 892 000 resumes over 724 frames = **3 994.5 a frame**, and `groups` = 2 892 000, `chunks` = 2 892 000,
`groups` arriving outside the display window = **0**. Video is **1 : 1 : 1**: one `group` record, one resume,
one painted chunk of 16 pixels (32 columns). The ticket's "2 892 000 resumes against 144 620 records — twenty
resumes a record" compared resumes with *lines*: `de_records` 289 200 and the 144 620 were the per-line
anchors (`Video.LineAnchors`), i.e. 20 groups a line, not 20 wakes a record. There is no per-line or per-`DE`
wake here at all, and no event the chip could compute instead of being woken for: the group *is* its work.

**Ruling: leave it, and correct the premise** — 0.53 ms a frame (3.2 %) for 2.9 M chunks.

### 18.6 Timers: Timer D expires 6 013 times a frame for a log nobody reads

| | per frame | what it is |
|---|---|---|
| `MFPCS` selects that only re-arm | 206.2 | the honest "nothing to do" of this chip: 3.2 % of it, 0.02 ms |
| `DE` counts (Timer B's input) | 199.7 | one per active line, exactly the 200 the video spec asks |
| **timer expiries** | **6 012.6** | of which **6 008.7 are Timer D** and 3.95 Timer C |

The emulated OS programmes **TCDCR `0x51`, TDDR `2`** — Timer D on divider ÷4 with a data register of 2, i.e.
**8 MFP clocks = 104 ticks**, and the census reads `_dExpiry − Clock = 104` at the end of the run. So the
machine expires Timer D **6 008.7 times a frame**, and every expiry

- wakes the chip (**87.3 ns**, the cheapest wake it has),
- appends an anchor to the `timer D` log — **4 353 103 records in 724 frames**, 5.9 % of every record the
  machine appends,
- recomputes the same deadline.

Nothing observes any of it. `timer D` has **no subscriber** and no reader in the machine (§10's census has it
at `needR` 1, the machine-wide floor, like every unwatched log), and `_dCounter` is never decremented — a read
of TDDR returns the value `RestartCounters` wrote, so the 4.35 M anchors carry one repeated number. The USART
this timer clocks is a stub (ADR 0013), which the chip's own comment says: *"Timer D is arithmetic only while
the USART is a stub: it counts, nothing observes it."* It counts 6 009 times a frame to nobody.

**Prize: 6 008.7 × 87.3 ns = 0.52 ms a frame, 3.2 % of it** — the anchor append is already inside that 87.3 ns,
so there is no second number to add. It is 91 % of this chip's own 0.57 ms and 3.8 % of the four chips' 13.55.

**It cannot land as a perf change**: 4.35 M records disappear from the stream, so both folds move and that is
the owner's re-bless (working agreement; #48's own out-of-scope clause says so). It is filed as
[#63](https://github.com/laurentprudhon/the-st/issues/63) in #44's shape, with the number above as its
projection and the re-bless as its first step.

Two things this page found on the way and does **not** file as perf tickets:

- **Timer B's interval mode has no expiry check.** `_bExpiry` is computed in `RestartCounters` and read
  nowhere: a Timer B programmed as an interval timer never fires. The boot uses event-count mode (TBCR bit 3)
  and the emulated OS never notices, so this is a machine gap for a timer-behaviour ticket, not a perf one.
- **The `MFPCS` wake is a re-arm, not a no-op.** The register write itself happens on the System Control Unit's
  stack (`Timers.Register`), and the record only exists so a suspended chip learns its deadline moved. It is
  206 a frame — nothing worth restructuring.

**The same census on the 300-frame boot** (Debug, 300 frames, 18 548 bus cycles a frame against the 800-frame
run's 14 227) — the counts are a property of the machine, not of the run, and the shape survives the density:

| chip | resumes a frame | found no work | the work |
|---|---|---|---|
| CPU | 18 593.8 | 45.5 (0.2 %) | 18 548.3 bus cycles |
| SystemControlUnit | 49 001.6 | **8 831.6** (18.0 %) | 18 548.3 answers, 18 545.9 exchanges begun (8 829.2 of them woken on the assertion lane), 4 817.3 beam events |
| Video | 3 994.9 | 0 | 3 994.9 chunks |
| TimersAndEvents | 6 232.3 | 205.6 (3.3 %) | 5 826.8 Timer D + 3.9 Timer C + 199.7 `DE` |

Every ratio holds to within the phase's different bus density: the wasted release wake is 0.48 a bus cycle here
against 0.43 there, Video is 1:1 at both, and Timer D is 5 827 against 6 009 expiries a frame — its period is
104 ticks, so the count follows the frame's own density and not the run's length. Both folds reproduce from this
run (`6e657033…` / 10 801 967, `e0ca9570…` / 10 801 251), which is what makes the counts in this table
quotable at all.

### 18.7 The rulings

| chip | ruling | the number it rests on |
|---|---|---|
| **SystemControlUnit** | **leave the wake** — 2.67 wakes a bus cycle is the exchange's own structure, and the only removable third (6 112.9 a frame) is #44's, measured at +0.63 ms to remove and ordering-moving | 92.3 ns a wake, 3.51 ms a frame (21.3 %) |
| **Video** | **leave it** — one resume per group, one chunk painted, zero wasted; the ticket's 20:1 was a per-line figure | 133.3 ns a wake, 0.53 ms (3.2 %) |
| **TimersAndEvents** | **cut the wake: Timer D** — a timer nothing observes, at 6 008.7 expiries a frame; filed as #63, re-bless first | 87.3 ns a wake, **0.52 ms (3.2 %)** |
| **CPU** | **nothing to cut** — 181.8 of its 14 408.8 wakes (1.3 %) find nothing, and its 54 % share is one instruction stream's cost, which §15's bench already priced | 620.3 ns a wake, 8.94 ms (54.2 %) |

**What #49 inherits.** The frame, by chip, measured: **CPU 8.94 ms (54.2 %)**, System Control Unit 3.51
(21.3 %), Video 0.53 (3.2 %), Timers 0.57 (3.4 %), and ~2.9 ms (17.9 %) of residual — 24 450 `ApplyWrite`
entries, the batch loop (36 007 instants a frame in the 300-frame boot's own count), GC's 0.17 and the debug
hooks. Chips on separate threads could at
the very best address the 27.9 % in the three device chips; the CPU's 54.2 % is a single instruction stream
under a deterministic `(instant, arrival)` contract and no thread count divides it. And the machinery this
page prices — the engine's resume path — is 1.0 ms of the 16.5. Whatever #42's leaf or #49's threads buy, they
buy it out of the 92–620 ns a wake that belongs to the coroutines, not out of the queue.

### 18.8 What this page does not say, and how it was proved

- **The census is counts, not time.** The counts are identical in Release and Debug (§18.6) and identical
  across runs; the ns figures are Release only, three runs each way, and carry a ±5 ns host drift that moves
  the CPU's row by 8 % between the first and last run of a session (615 → 670 before calibration). Every
  per-chip ms figure is that chip's mean wake times its count, not a difference of frames.
- **Two of the three buckets are counted by witnesses, not by intent.** "Consumed a record" is a chip's own
  cursor (the bus log's `Seq` seen, the group's `Seq`, the MFP select's `Seq`), and "found no work" is its own
  work counter — a bus cycle performed, an exchange begun, a beam event handled, a chunk painted, a timer
  expired, a `DE` counted. A wake that consumed a record and still found no work counts as **nothing**: that
  is exactly the `Z` release, and it is why the third bucket is not empty.
- **Nothing landed, so there is no pair to report.** The tree is `b289504` untouched (`git status --short`
  empty), and the proof is the tree's own: the reference pair `6e657033…` / 10 801 967 and `e0ca9570…` /
  10 801 251 reproduces *from the census build* with every counter in it, the gate's `G1` row reads **10 801 967
  digest words, identical**, the synthetic is `g1-a` 95 999 words `58fcdddf…`, and `scripts/validate.sh` at
  `runs/20261115T111934Z` reads **31 ok / 1 FAIL** with G8 red at its own figure — **16.89 ms** a frame of
  10.00, n 724, 63 592.7 pops a frame, `alloc_mb_per_frame` 10.42, `gc_ms_per_frame` 0.17, i.e. the same
  allocation line §17 left.
- **One gate run was thrown away, and why is worth a line for the next session.** A first re-run this session
  (`runs/20261115T111446Z`) read **18.54 ms** while two local `llama-server` processes were loading — load 1.5,
  which is this skill's own discard threshold — and the second, on the same tree, read 16.89. G8 on this host
  can read 16.6–18.5 without the machine changing; never read a single gate figure as a trend.

## 19. Runtime async (#65 L1): 3.72 ms a frame, 23 % of it — the .NET 11 bet, measured

#65's first rung compiles the machine's `async` onto the runtime's frames instead of compiler-generated state
machines: no box, no continuation `Action`, no `MoveNext`. **The source does not change** — same `await`, same
loops, same readability ADR 0008 §7 protects — and the measurement is **3.72 ms off a 16.01 ms frame, 6 of 6
pairs, with every machine counter and both folds identical.** It is the largest single step the ladder has
taken, and it is the return on the .NET 11 decision rather than a new one: ADR 0002 chose this runtime *for*
runtime-async and the project had never run the machine under it.

### 19.1 What landed: two property lines, and the trap that hid the first attempt

```xml
<Features>runtime-async=on</Features>
```

in `src/TheST.Machine/TheST.Machine.csproj` and in `tools/cpu-dissection/CpuDissection.csproj` (which links
the CPU's sources and would otherwise price a different compilation than the machine ships). It is a Roslyn
**feature** flag, not an SDK property: `Features` reaches `csc` as `/features:`.

**The witness is the emitted IL, and it has to be read on the machine's assembly.** `strings TheST.Machine.dll
| grep AsyncHelpers` hits, and the compiler's async state machines go **45 → 1**; the one left is
`<SubscriberSets>d__87`, an *iterator*, present in both trees. Nothing needed
`[RuntimeAsyncMethodGeneration(false)]`: no `ERR_UnsupportedFeatureInRuntimeAsync`, zero warnings with
`TreatWarningsAsErrors` on.

**The trap this page paid for, and it is a correction to the recipe, not a repeat of it.** The documented
shape — `dotnet build -c Release -p:Features=runtime-async=on -o <clean dir>` — is **not enough**: cleaning the
*output* directory does not clean the *intermediate* `obj`, and `CoreCompile`'s up-to-date check does not hash
`Features`, so the build reports success in 0.34 s and **copies the previous IL**. The first attempt here
produced a `TheST.Machine.dll` byte-identical to the baseline (`md5 5b5185bc…`) while `validation-harness.dll`
*did* differ — the harness project had been rebuilt, the machine had not. Two rules follow:

- put the flag **in the project file** (then it is part of every build's inputs, including the gate's own
  `dotnet build TheST.sln`), and `rm -rf obj bin` once after doing so;
- read the witness on `TheST.Machine.dll`. A harness-only check says "the flag took" when it did not.

### 19.2 The three-part proof

1. **Both folds byte-identical.** 300-frame Debug boot on the landed tree: `run.digest`
   **`6e657033…` / 10 801 967** words, `run.stream` **`e0ca9570…` / 10 801 251** words. The gate's own rows:
   `G1: 10801967 digest words, identical`, `G2 … identical to G1's stream`, the synthetic `g1-a` green.
2. **`tools/cpu-dissection` `check`: `same_work yes`.** All four variants replay the boot's **5 564 478**
   cycles to the same end state — `pc e02fe2`, `sr 2320`, `d0 000005e2`, `a7 00000e96` — with `gen.py`
   regenerated and the bench built under the same flag. (Regenerating `Gen/` produced no diff: the generator
   is still deterministic against the landed sources.)
3. **The pair** below, and `scripts/validate.sh` at `runs/20261115T121801Z`: **31 ok / 1 FAIL**, G8 red at its
   own figure — **12.42 ms** of 10.00, n 724, 63 592.7 pops a frame, `alloc_mb_per_frame` 7.93,
   `gc_ms_per_frame` 0.12.

### 19.3 The pair — six adjacent, alternating, Release, 800 frames, load 0.88–1.00

A = `cdcd9e8` built in this session (`rm -rf obj bin` first, §16's trap), B = the same tree with the two
property lines.

| pair | A, ms | B, ms | A − B |
|---|---|---|---|
| 1 AB | 15.80 | 12.30 | +3.50 |
| 2 BA | 15.98 | 12.19 | +3.79 |
| 3 AB | 16.25 | 12.21 | +4.04 |
| 4 BA | 16.06 | 12.21 | +3.85 |
| 5 AB | 16.01 | 12.50 | +3.51 |
| 6 BA | 15.95 | 12.31 | +3.64 |
| **mean** | **16.01** | **12.29** | **+3.72, 6/6 positive** |

**Every counter of the machine is identical**, which is what makes this a lowering and not a machine:
`pops_per_frame` 63 592.7, `subscriptions_per_frame` 69 242.1, `suspensions_per_frame` 44 417.5,
`stale_wakes_per_frame` 6.0, `bus_cycles` 10 300 388, n 724. What moved is time and bytes:

| | A | B |
|---|---|---|
| mean frame | 16.01 ms | **12.29** (−23.2 %) |
| mean on the desktop (150 frames) | 14.60 | **10.93** |
| frame max (pairs 1/2) | 154.03 / 158.04 | **115.81 / 114.61** |
| `alloc_mb_per_frame` | 10.42 | **7.93** (−2.49 MB, −23.9 %) |
| `gc_ms_per_frame` | 0.17 | **0.12** |

### 19.4 The prize, in the counter it lands in — and the ceiling it was written against

The frame, declared before the build. The handoff's ceiling was *at most 8.94 ms* (the CPU's share of §18's
continuation bill) and 13.55 ms across the four chips; #65 itself said **"0 to ~6 ms"**. Measured: **3.72 ms**,
inside both and 62 % of the ticket's upper bound.

- **59.2 ns off the average wake** (§18's 13.55 ms / 62 823.6 wakes = 215.7 ns a wake), i.e. **27.5 % of the
  continuation bill** §18 attributed.
- **Most of it is the CPU, and the bench says so independently.** `cpu-dissection`'s A row fell **400.2 →
  169.9 ns a bus cycle (−230.3, −57.5 %)**; 230.3 × 14 227 bus cycles = **3.28 ms**, which is 88 % of the
  machine's 3.72. The remaining 0.44 ms spread over the three device chips' 48 415 wakes is 9 ns a wake —
  the order those wakes would move by, and no more.
- **Against #8's prior, not against the ceiling.** #8 put ~165 of a suspension's 213 ns in "execution-context
  capture, state machine box, delegate"; a CPU wake here is **620.3 ns → ~392 ns**, a fall of ~228 ns. The
  prior was in the right place and under-stated the machine's case, because the machine's wake carries
  traffic the one-chip bench never modelled.
- **Allocation: 2.49 MB a frame, exactly 56 B a suspension.** That is one object a suspension — the
  continuation `Action` of §15 — and it confirms the shape: what runtime-async removes from the heap is *one
  object a suspension*, not the 4–6 boxes. The bench's own A row agrees in its own world: **496.0 → 299.8 B
  a resume (−196 B, −39.5 %)**.
- **§17's attribution of the allocation line is now falsified.** §17 said the 8.62 MB left after the `Resume`
  pool "is the coroutine itself — state-machine boxes and continuation delegates". Only **2.49 MB** of it was:
  **7.93 MB remains under a lowering that emits neither a box nor a continuation `Action`** (178 B a
  suspension, the harness's own bookkeeping included). What that line *is* has not been measured, so it is
  written here as an open question rather than a ticket — and the first thing to do with it is price the
  harness's own share before believing any of it is the machine's.

### 19.5 The bench under the new lowering — a new row, labelled, never an edit

Both rows are the same tree, same host, same session, `bench 6` (six alternating passes over the boot's
5 564 478-cycle trace); the only difference is the lowering. The left column is a **re-take in this session**
on the post-#62 tree — not §15's table, whose 501 / 81 / 40.8 ns were measured before the bus wrappers were
folded and must not be compared with either column here.

| variant (one chip, the boot's trace) | compiler state machines | **runtime async** |
|---|---|---|
| **A** — the CPU as it ships | 400.2 ns/cycle, 496.0 B/resume | **169.9 ns/cycle, 299.8 B/resume** |
| **B** — every answer on the stack | 75.5 | **53.5** |
| **C** — no `async` at all | 39.4 | **40.1** |
| **D** — the folded control | 377.5 | **169.3** |
| **A − B** (the suspension) | 324.7 | **115.4** |
| **B − C** (the frames, nothing suspends) | 36.1 | **13.6** |
| **A − C** (all of the coroutine) | 360.8 | **128.9** |

Two things in that table matter beyond this page:

- **`B − C` also fell, 36.1 → 13.6 ns a cycle, and `B` allocates nothing either way.** The runtime lowering is
  cheaper even where nothing suspends — ADR 0002's own "a completed await folds away" — which the machine
  never sees, because its fast-path share is **0.00 %**. That is the part of the lever this machine cannot
  use, and it is the whole of what the bench's B row buys.
- **`A − C` is the ceiling for any CPU coroutine elimination, and it is now 128.9 ns a cycle ≈ 1.83 ms a
  frame** — not the 6.55 ms #42 was filed on.

### 19.6 What this does to the ladder (#65 L2/L3/L4, #42, #49)

- **L2 is subsumed, as the ticket said it would be.** `PoolingAsyncValueTaskMethodBuilder` recycles the
  compiler's state-machine boxes; there are none. Close it as subsumed by L1, not as a no.
- **L3's projection is spent on arithmetic, and this is the sharpest consequence.** It projected **~375 ns a
  bus cycle / ~5.3 ms** for folding the instruction layer, from §15's D-variant shape applied one level
  deeper. The whole cycle now costs **169.9 ns** and the part a fold can reach — the frames themselves,
  `B − C` — is **13.6 ns a cycle, 0.19 ms a frame**. A lever whose projection is larger than the total that
  remains is not "re-derive it later": it cannot be worth what it says. It stays a design question for ADR
  0009 and it is no longer a 5 ms one.
- **#42's leaf has shrunk by two thirds.** Its 6.55 ms was "a coroutine-free CPU" against a then-18.07 ms
  frame; `A − C` says the whole coroutine is **1.83 ms** of a 12.29 ms frame now. The leaf also inherits a
  second reason to re-take its own number: its per-cycle projections were taken under the old lowering.
- **#49's threads lose absolute headroom and keep their share.** At §18's per-chip split and this page's 88 %
  CPU attribution: CPU **8.94 → 5.66 ms**, the three device chips **4.61 → 4.17 ms**, residual 2.9, frame
  16.45 → 12.73. The parallelisable share *rises* (27.9 % → 32.8 %) while the absolute prize falls by 0.44 ms.
  The split is an estimate from the bench's A row, not a per-chip measurement: re-running #48's bracket under
  the landed tree is what would make it one.
- **#63 (Timer D) is untouched** — a timer's expiry is not a coroutine frame, and its 0.52 ms projection stands.

### 19.7 The ruling

**L1 lands.** Two property lines, one commit: 3.72 ms a frame (6/6 pairs, load under 1.0), 2.49 MB of
allocation, both folds and every machine counter byte-identical, `check` `same_work yes`, the gate at
**31 ok / 1 FAIL** with G8 at **12.42 ms** — the first time this gate has read under 13 ms.

**ADR 0002's fallback sentence is now a tested claim, and it reads false.** *"If runtime-async proves
unavailable or unhelpful, we stay on .NET 10"* — unavailable: no, the toolchain carries it and the machine
binds it with no method opted out; unhelpful: no, it is **23 % of the frame and 57 % of a bus cycle's cost**.
The ADR's evidence section now carries the number (§"Revision — 2026-11-15, ticket #65"). Whether the
fallback sentence is struck is the owner's call — it is a language/ADR decision and this page only reports
what the machine measured.

**Two things are left for the next session, and neither is a lever.** The 7.93 MB that remains under a
lowering with no boxes (19.4), and the per-chip split of the 3.72 ms, which #48's bracket would give for the
price of one scratch build.

## 20. The ladder re-priced (#65's study): the CPU took 279 ns a wake, the device chips paid 0.55 ms, and the 7.93 MB is two things

The rung after L1 is not a lever: it is the study that turns two arithmetic estimates into measurements, because
every remaining rung (#42's leaf, L3, #49) was argued against a number that L1 had already deleted. Both questions
are answered here, from scratch copies that never entered the tree — and the second one now closes against the
gate's own allocation line to within 0.01 MB, which is the first time this page can say what the whole line *is*.

**No pairs, because nothing in the tree changed.** `main` stays at **`14b87f2`**, `git status --short` empty. The
proof is the tree's own: the 300-frame Debug boot of the census build reproduces `run.digest`
**`6e657033…` / 10 801 967** and `run.stream` **`e0ca9570…` / 10 801 251** byte-for-byte and **every machine
counter** of the landed tree's own 300-frame Debug boot (`pops_per_frame` 85 698.4, `subscriptions_per_frame`
84 054.9, `suspensions_per_frame` 55 223.8, `bus_cycles` 5 564 479, `frames_run` 300, `groups` = `chunks` =
1 198 480 — the two `run.state` files agree line for line except wall time and the counters' own Debug
allocation); the gate reads **31 ok / 1 FAIL** with G8 red at **12.42 ms**.

### 20.1 How it was measured, and the second lowering that makes it drift-free

#48's instrument, ported onto the landed tree in `/opt/data/cache/scratch/st-census-ra` (the port is three
`Origin*` tags plus one `if (TimingMode == …)` per mode — no machine line changed; the tree's `csproj` files came
along, so the copy builds under the same `runtime-async=on` and the witness is `AsyncHelpers` on
**`TheST.Machine.dll`**, §19.1's trap). Three modes, all from one binary: **0** counters only, **1** a `Stopwatch`
pair around the resume's dispatch, **2** around the continuation, **3** the allocation census of §20.4.

**The study's own addition is the second column: a copy with the flag deliberately off.** §18's per-chip figures
were taken under the compiler state machines, and a single-column re-take under runtime async could not tell a
real 8 ns move from this host's own drift — the same six runs in two thermal episodes read 13.2 and 18.4 ms a frame
for identical code. So the same instrument was built twice (`st-census-csm` with
`<Features>runtime-async=on</Features>` removed — 101 `<…>d__N` names against the RA build's 2, `AsyncHelpers` 0
against 1) and the two binaries were **interleaved run by run**, which is the only comparison in this page that a
hot host cannot fake.

Two things follow, and both are checked rather than hoped:

- **The instrument is inert and reproduces the previous session.** The CSM column reads **616.1 / 93.1 / 134.1 /
  91.1 ns** a wake against §18's **620.3 / 92.3 / 133.3 / 89.3** — the same instrument, a different session,
  within 1–3 %. That is what makes the RA column quotable next to it.
- **The counts are the tree's, and the bucket totals still add up.** 62 823.6 chip resumes a frame
  (`pops_per_frame` 63 592.7 − 24 449.5 `ApplyWrite` + 23 680.4 held-date wakes), and the three-bucket census
  reads the same 10.3 % "found no work" §18.2 published: CPU 181.8, SCU 6 112.9, Video 0, Timers 206.2, 6 500.9 a
  frame. Runtime async changed no count in the machine, which is §19.3's claim restated by a different instrument.

The probe cost was re-measured in each binary and each run (**15.6–18.1 ns** a pair, median 15.9 for the dispatch
and 15.6 for the body bracket) and is subtracted from every figure below.

### 20.2 The four chips, under both lowerings — the machine's split of L1

Release, 800 frames asked / 724 run, three runs each way per column, alternating binary and bracketing the frame
mean either side of the pair. `ns a wake` is the **dispatch** bracket with the probe's own pair subtracted;
`machinery` is dispatch minus body, i.e. `Disarm`, the clock write, the two `#if DEBUG` hooks and the
continuation's invocation, and none of it is where the time is.

| chip | resumes a frame | ns a wake, CSM | **ns a wake, runtime async** | Δ | ms, CSM | **ms, runtime async** | share of 12.29 ms |
|---|---|---|---|---|---|---|---|
| CPU | 14 408.8 | 616.1 | **337.1** | **−279.0** | 8.88 | **4.86** | 39.5 % |
| SystemControlUnit | 38 001.7 | 93.1 | **101.1** | **+8.0** | 3.54 | **3.84** | 31.3 % |
| Video | 3 994.5 | 134.1 | **164.1** | **+30.0** | 0.54 | **0.66** | 5.3 % |
| TimersAndEvents | 6 418.6 | 91.1 | **111.1** | **+20.0** | 0.58 | **0.71** | 5.8 % |
| **four chips** | 62 823.6 | | | | **13.54** (84.5 % of 16.01) | **10.07** (81.9 % of 12.29) | 81.9 % |
| residual (`ApplyWrite` dispatch, batch loop, GC, hooks) | | | | | 2.47 (15.5 %) | 2.22 (18.1 %) | 18.1 % |
| machinery, per chip | | 25.2 / 9.7 / 23.2 / 20.5 | 26.8 / 13.4 / 25.2 / 15.5 | | | | |

**Every one of those four moves is unanimous**, which is what a ±3–5 ns spread allows one to say: CPU 335/332/347
against 616/616/630; SCU 99/98/104 against 93/94/92; Video 165/160/165 against 130/134/134; Timers 109/110/122
against 91/92/89. The continuation bracket says the same thing from the other side (CPU 310.3 against 590.9,
SCU 87.7/83.4, Video 138.9/110.9, Timers 95.6/70.6), and **the machinery column is flat across the lowering —
the whole of the device chips' loss is inside the continuation**, not in the engine's resume path.

### 20.3 What that does to L1's 3.72 ms, and where §19.4 was wrong

The census and the pair agree, and they agree on a correction:

| | the census | the pair |
|---|---|---|
| CPU | **−4.02 ms** (−279.0 ns × 14 408.8) | |
| the three device chips | **+0.55 ms** (+8.0, +30.0, +20.0 ns) | |
| **net, four chips** | **−3.47 ms** | **−3.72 ms** (L1's six pairs) · **−3.77 ms** (bracket on, 16.01 → 19.78) · **−3.85 ms** (allocation mode, 13.66 → 17.52) |

**§19.4's attribution was wrong in both halves, and this is the page that says so.** It read 88 % CPU / 9 ns a
wake for the devices off `cpu-dissection`'s A row (230.3 ns a cycle × 14 227 cycles = 3.28 ms), which is a
**one-chip** world with no record appends and no subscription fires — §15 priced the coroutine, not the machine's
wake. Measured in the machine, the CPU's saving is **279 ns a wake, 4.02 ms — 108 % of the pair's net and 116 % of the
census's**, and the
three device chips did not share the win: they **paid 0.55 ms** for it, +8 to +30 ns a wake, unanimous in both
brackets. The bench's direction was right and its magnitude was 20 % low; the "0.44 ms spread over the device
chips" was not a gain at all.

**Why the device chips lose, stated as a hypothesis and nothing more**: their wakes complete their await on the
stack (the record is already there when the chip is resumed), they allocate nothing (§20.4), and runtime async's
inline path evidently costs a few ns more than a compiler state machine's `MoveNext` on a continuation this short.
The bench cannot see it — its B row is the CPU's own inline shape. It is 0.55 ms and it is a *rent* the ladder
should carry in the open, not a lever.

### 20.4 The 7.93 MB, attributed: 44 % the queue, 56 % the CPU's own suspensions, and no harness

§19.4 left this open with a warning — the number is process-wide, so price the harness first. Done, and the
harness is **zero**:

| | MB a frame | what it is |
|---|---|---|
| `alloc_mb_per_frame`, the gate's figure | **7.93** | 10.42 before L1 |
| of which this harness's own per-frame work | **0.000** | `GC.GetAllocatedBytesForCurrentThread()` around and outside `Engine.Run`, 724 frames, identical to the process total |
| queue entries, `Resume` | **1.79** | 39 147.6 a frame × **48 B** (measured in the binary, not quoted) |
| queue entries, `ApplyWrite` | **1.68** | 24 445.0 a frame × **72 B** |
| **the CPU's continuation, everything else** | **4.45** | 14 408.8 resumes × **324.2 B** |
| SystemControlUnit / Video / Timers, directly | 0.001 each | their wakes suspend nothing and allocate nothing |

**It closes, and the closure is the point**: 4.45 + 3.47 = **7.92** against the gate's 7.93, and the same
arithmetic on the CSM build gives 6.95 + 3.47 = **10.42**, which is exactly what `runs/20261115T111934Z` read
before L1. The census build's own total is 0.30 MB higher than the gate's in both columns because the census's
`Resume` carries an `Origin` tag (56 B against the tree's 48 B × 39 147.6) — so the instrument is priced, not
assumed.

**So L1 removed 181 B a CPU suspension, and that is the only allocation it touched**: 505.5 → 324.2 B a resume,
−2.491 MB a frame against the pair's −2.49. §19.4's "exactly 56 B a suspension — one object a suspension, the
continuation `Action`" divided 2.49 MB by `suspensions_per_frame` (44 417.5), which counts **dated reads and
subscriptions across every chip** — 30 000 of those are the device chips' wakes, which allocate nothing. Per CPU
suspension the compiler was allocating **181 B** (its box *and* its `Action`), not 56. The bench's own A row moved
496.0 → 299.8 B a resume, the same shape and a different world.

### 20.5 The rulings, one line per ticket whose premise moved

- **#65 L2 — pooled boxes: subsumed, not defeated.** There is no compiler box to pool under this lowering. Nothing
  to build, and this page is the ledger entry that says so.
- **#65 L3 — folded dispatch: dead on arithmetic, and further away than §19.5 said.** A fold can reach the frames
  only (`B − C` 13.6 ns a cycle ≈ 0.19 ms) while the whole cycle is 169.9 ns; and the mechanism a fold would
  install — answer inline instead of suspending — is the very path runtime async already made marginally **worse**
  for the short wakes (§20.2's +8 to +30 ns). A lever whose prize is 0.19 ms and whose own mechanism is a measured
  loss stays an ADR 0009 design question with no perf case.
- **#42 — the leaf's ceiling is now 1.64 ms, and it should be quoted as `A − B`, not `A − C`.** The leaf inlines
  *the suspension* (§7's one closed exchange), so its bound is the bench's **`A − B` 115.4 ns a cycle = 1.64 ms**
  of a 12.29 ms frame (13 %), not the whole coroutine's 1.83. Its seven conditions and the readability cost are
  unchanged; the prize is a sixth of the frame, not a third. Its case has to be re-made on that.
- **#49 — the chips' split is now a measurement, and the parallelisable share went UP to 42.4 %.** CPU **4.86 ms
  (39.5 %)**, SystemControlUnit 3.84 (31.3 %), Video 0.66 (5.3 %), Timers 0.71 (5.8 %) — **5.21 ms (42.4 %) in the
  three device chips**, residual 2.22 (18.1 %). §18's 27.9 % and §19.6's estimate of 32.8 % are both superseded:
  L1 made the device chips *more* of the frame by making the CPU cheaper. The ordering contract is still the
  binding constraint and no thread count divides it.
- **#63 — Timer D is now 0.67 ms, not 0.52.** A Timers wake costs 111.1 ns under the landed lowering (91.1
  before), so 6 008.7 expiries × 111.1 ns = **0.67 ms a frame, 5.4 %**, 94 % of that chip's 0.71. The one lever
  on the ladder with no design cost got *bigger* while everything else got smaller, and it still waits on the
  owner's re-bless — a moved `run.stream` is the owner's decision and not this page's.

**What this page does not say**: the ms columns are counts × a bracketed ns, and the runs they were taken in read
15.3–16.3 ms (RA) and 19.0–19.9 ms (CSM) because every wake carries two stopwatch pairs and the counters —
**the rent is ~3 ms and none of those frame means is quotable**. The pair is the number for the frame; the census
is the number for the *shape*, and the CSM column is what proves the shape's instrument against §18. The
reproduction is `/opt/data/cache/scratch/ra20/ab.sh` over `st-census-ra` and `st-census-csm`, with the mode in
`ST_CENSUS_TIMING` (`outer`, `body`, `alloc`).

## 21. Timer D (#63): the ADR's own decision, implemented late — 12.29 → 11.02 ms a frame, and the pair doubled the projection

ADR 0013 §4 has said since it was written that **"the chip's `nextDeadline` is the minimum over A, B and C"**,
because Timer D's only job is the USART baud clock and the USART is a stub. The chip did not do that: it armed
Timer D anyway, expired it **6 008.7 times a frame**, and appended an anchor each time — 4 353 103 records in 724
frames into a log with no subscriber and no reader, its counter never decremented, all of them carrying the same
repeated number. #48 filed the cut, the owner **re-blessed it on 2026-11-15** (a moved `run.stream` is his call),
and this section is the landing.

### 21.1 The change: one arming removed, no register semantics touched

`TimersAndEvents.RestartCounters` no longer arms `_dExpiry`; the counter is still loaded from `TDDR`, so a read
answers what the OS programmed and a write to `TCDCR`/`TDDR` still restarts it in the register sense — it just
produces no instant, no anchor and no wake. `ExpireTimerD` and its sub-tick remainder are gone, and the chip's
deadline is Timer C's alone. Reversal is the one line ADR 0013 §5 now names, for the day a serial ticket gives
the USART a producer.

**Exactly what moved, and what did not** (300-frame Debug boot, before/after, same tree otherwise):

| | before (#20's tree) | after |
|---|---|---|
| `run.digest` | `6e657033…` / 10 801 967 | **`2bfb229b…` / 9 136 634** |
| `run.stream` | `e0ca9570…` / 10 801 251 | **`238faddf…` / 9 135 915** |
| `records_overwritten` | 47 208 998 | 45 461 207 (−1 747 791 = every `timer D` anchor) |
| the logs in the window | 22 | **21** — the `timer D` log is no longer touched at all |
| `bus_cycles` · `timer_c` · `timer_b_counts` · `pops` | 5 564 479 · 1 167 · 59 924 · 85 698.4 | **identical** |
| `read_suspensions` (Debug 300) | 16 567 131 | 14 820 227 (−1 746 904) |

The synthetic is untouched (`g1-a` 95 999 words, `58fcdddf…`). This is #63's declared shape exactly: a dated wake
is not a queue entry, so no pop counter moves; the records and the two folds do, which is why it was the owner's
call and not a perf ticket's.

**The new reference pair is `2bfb229b1211215413613c954262673929dba864a363651e0350ff048d380c61` / 9 136 634 and
`238faddf3c4cd19e262284d5b80fc8dfb89ed477203c382cc1dc3f3a6faedf1c` / 9 135 915**, re-blessed by the owner on
2026-11-15; every older section of this page that quotes `6e657033…` / `e0ca9570…` is a record of what the tree
read *then* and is left as written.

### 21.2 The pair — six adjacent, alternating, Release, 800 frames, load 1.05–1.22

A = `dc1fed9` built in this session, B = the same tree with the arming removed (both built here, §16's trap).

| pair | A, ms | B, ms | A − B |
|---|---|---|---|
| 1 AB | 12.37 | 10.99 | +1.38 |
| 2 BA | 12.34 | 10.95 | +1.39 |
| 3 AB | 12.02 | 11.04 | +0.98 |
| 4 BA | 12.27 | 10.94 | +1.33 |
| 5 AB | 12.28 | 11.10 | +1.18 |
| 6 BA | 12.44 | 11.09 | +1.35 |
| **mean** | **12.29** | **11.02** | **+1.27, 6/6 positive** |

Nothing else in the machine moved: `alloc_mb_per_frame` **7.93** on both sides, `gc_ms_per_frame` 0.12,
`pops_per_frame` 63 592.7 (4.47 a bus cycle), `stale_wakes_per_frame` 6.0, n 724. What fell is the crossings:

| | A | B |
|---|---|---|
| `subscriptions_per_frame` | 69 242.1 | **57 224.8** (−12 017.3 = exactly two per expiry) |
| `suspensions_per_frame` | 44 417.5 | **38 408.9** (−6 008.6 = exactly the expiries) |

### 21.3 The measured number beside the projection, and why the pair doubled it

**Projected 0.67 ms** (§20.5, re-priced from §18.6's 0.52: 6 008.7 expiries × the Timers chip's 111.1 ns mean
wake). **Measured 1.27 ms** — 211 ns per expiry, 1.9× the projection, and 10.3 % of the frame.

The census priced *the wake*; the pair also collected what the arm cost everywhere else, and the Debug counters
say where:

- The arm put a **22nd log in every instant's trim**. `drain_ms` fell 21 282 → 20 404 ms over 300 frames
  (**−2.9 ms a Debug frame**, the same work the Release frame carries cheaper) for one log fewer, and
  `records_overwritten` fell by 1.75 M — 4.35 M anchors per 724 frames is ring traffic the per-wake bracket
  never sees.
- Each expiry also carried **two subscriptions** (the `MfpSelect` and `DE` re-arms) and one dated read, i.e. the
  chip's whole loop re-entered per expiry; when the loop runs 410 times a frame instead of 6 419, the work per
  visit is larger and the per-wake mean measured in the dense regime does not transfer.

So this is #62's and #65's rule again, in the same direction: **the pair beats the projection**, and the census is
the shape of the cost, never its size. It is also the reason #63's own arithmetic was right to say the pops would
not move: they did not.

### 21.4 The three-part proof

1. **Both folds, re-blessed by the owner**: `run.digest` **`2bfb229b…` / 9 136 634**, `run.stream`
   **`238faddf…` / 9 135 915** (300-frame Debug boot, §21.1's table for what moved and what did not).
2. **Six adjacent alternating Release pairs**, above: **12.29 → 11.02 ms, −1.27, 6/6**, `alloc_mb_per_frame` 7.93
   beside them.
3. **`scripts/validate.sh` at `runs/20261115T133640Z`: 31 ok / 1 FAIL**, G8 red at its own figure —
   **11.40 ms** of 10.00, n 724, 63 592.7 pops a frame, `alloc_mb_per_frame` 7.93, `gc_ms_per_frame` 0.12;
   `G1: 9136634 digest words, identical`, `G2` identical to G1's stream, the synthetic green.

**G8 is now 1.02 ms from green** (11.02 in pairs, 11.40 in the gate), where it was 2.29 ms short after L1. The
frame has fallen 65.8 → 12.29 → **11.02 ms** across this page's three landings.

### 21.5 What it does to the ladder

- **#49 — the device chips' share falls with the frame.** §20's table loses the Timers chip: 0.71 ms becomes
  ~0.04, so the three device chips are **~4.5 ms of 11.02 (≈41 %)** rather than 5.21 of 12.29 (42.4 %). The CPU's
  4.86 is unchanged and is now 44 % of the frame. #49's best case is the same order and its case is unchanged.
- **#42 — unchanged in absolute terms** (the CPU is not what moved), and its 1.64 ms is now 15 % of an 11.02 ms
  frame instead of 13 % of 12.29. Nothing in §20.5's ruling is disturbed.
- **#63 — closed.** This section is its Done: policy in ADR 0013, the pair re-blessed and recorded here, six
  pairs, the measured number beside the projection, the gate at 31/1.
- **No new lever is filed.** What is left unmeasured is still §20's residual (~2.2 ms before this cut, and the
  next session's step), and the two design-cost levers the owner has not asked for.


## 22. The residual, bracketed — and the instrument Release was paying for: 11.02 → 9.73 ms a frame, G8 green

§20 left exactly one line of the frame unmeasured: the engine's own per-instant work, ~1.6 ms of 11.02, sitting
between the four chips (measured to the wake) and a queue priced twice. This section brackets it. The bracket's
first result is that **the residual was not dispatch at all**: 1.40 ms of it was the harness-facing clock the
engine was reading four times an instant — in Release — to fill two lines of `run.state`. Removing that clock
from Release is **−1.40 ms a frame over six alternating pairs (6/6)**, and G8 is **green at 9.60 ms** of its
10.00 budget — 10.02 in the gate pass seven minutes before it — where #63 left it 1.02 ms short.

### 22.1 The instrument: one mode per site, and what makes it quotable

#48's shape, one mode per site, chosen by `ST_RESIDUAL_TIMING` and echoed into `run.state` (a mode switch whose
default arm is "off" turns a typo into nine successful-looking runs in the wrong mode — §20.4's rule):

| mode | the one pair it adds | per |
|---|---|---|
| `count` | none — the tallies only | — |
| `next` | around `NextInstant()` | instant |
| `execute` | around the whole `Execute` | queue pop |
| `resume` | around the Resume case's engine half (token test → `Disarm` → `Clock`) | resume |
| `cont` | around the continuation call | resume and dated wake |
| `apply` | around the ApplyWrite case | apply |
| `date` | around `ExecuteDate`'s engine half | dated wake |
| `branch` | all of the inner sites at once | — |
| `null` | every site's pair **with nothing between its two reads** — the rent | — |

**Proved inert before a ratio was quoted**: with every counter in and no pair, the 300-frame **Debug** boot
reproduces `2bfb229b…` / 9 136 634 and `238faddf…` / 9 135 915, `bus_cycles` 5 564 479, `timer_c` 1 167,
`timer_b_counts` 59 924, `queue_pops` 25 709 518, `alloc_mb_per_frame` 22.27 — every machine counter §21 landed.

**The counts reconcile against numbers that existed before the instrument** (Release, 800 frames / 724 run):

| | a frame |
|---|---|
| instants drained | **23 777.3** (Debug 300: 30 455.4, and there `batches` = 9 136 634 = the instant count, exactly) |
| `Resume` entries | 39 147.6 |
| `ApplyWrite` entries | 24 445.0 |
| the two together | **63 592.6** = the gate's `pops_per_frame` 63 592.7 ✓ |
| dated wakes | 17 671.4 — **not** pops and **not** suspensions: §18's 23 680.4 is the pre-#63 figure |

### 22.2 The split, net of the pair's own 16 ns

The rent is measured, not assumed: `null` mode runs the same code shape with the interval emptied, and it agrees
with a tight loop of empty pairs in the same binary (15.4 ns) to 0.6 ns — **16.2 ns a pair, uniform to 0.3 ns
across the six sites**, which is what says it measured the pair and not the work.

| line | ms a frame | an entry | share of 11.13 |
|---|---|---|---|
| chip continuations — 39 147.6 resumes | 6.44 | **164.5 ns** | 57.9 % |
| chip continuations — 17 671.4 dated wakes | 2.11 | **119.2 ns** | 18.9 % |
| `ApplyWrite` dispatch (append + fire + enqueue) — 24 445.0 | 0.45 | **18.4 ns** | 4.0 % |
| `NextInstant` — the head peek and the four-chip date scan, 23 777.3 | 0.17 | **7.2 ns** | 1.5 % |
| `Resume` dispatch, engine half — 39 147.6 | 0.14 | **3.7 ns** | 1.3 % |
| `ExecuteDate` dispatch, engine half — 17 671.4 | 0.02 | **1.2 ns** | 0.2 % |
| **the per-instant clock: 4 reads an instant** | **1.40** | 14.7 ns a read | 12.6 % |
| switch, dequeue, drain prologue, GC 0.12, the harness's own frame | 0.40 | | 3.6 % |
| **the frame** | **11.13** | | |

The column closes: 8.55 (continuations) + 0.79 (the engine's own sites) + 1.40 (the clock) + 0.40 (the rest) =
**11.14 against a pair mean of 11.13**, which is the whole reason this split is believed and a bracket with a
subtracted guess would not have been.

### 22.3 The arithmetic this settles

The handoff's estimate was "~1.6 ms ÷ 63 592.7 pops = **25 ns an entry** if the whole residual were queue
dispatch", to be checked against §18's 8–18 ns a wake. The bracket lands **below** both on the dispatch:
**18.4 ns an `ApplyWrite`, 3.7 ns a `Resume`**, and it says the 25 ns arithmetic had the right queue and the wrong
residual — 1.40 of the residual's 2.58 ms was the clock and 0.40 the loop's own bookkeeping, so queue dispatch was
never more than ~0.6 ms of it.

### 22.4 The lever: a Debug instrument that Release could read is rent

§14 and §58 already have this rule for *counters* (`_freshWakes`: 2.66 ms a frame by its own removal). This is the
same rule in its purest form, because the thing Release was paying for was not even a counter — it was the clock:

```csharp
long phaseStart = System.Diagnostics.Stopwatch.GetTimestamp();   // ×2, every instant, in Release
```

Four reads an instant over 23 777 instants, and the pair of values pinned `phaseStart` live across `DrainInstant`
and wrote two `Engine` fields — so a read in situ costs **14.7 ns**, not the 7.7 ns a bare read costs, and the
whole thing is 1.40 ms of an 11 ms frame.

Six adjacent, alternating Release pairs, A = `9e9dfa2` built here, B = the same tree with the four reads and the
two `run.state` lines behind `#if DEBUG` (load 1.01–1.16):

| pair | A, ms | B, ms | A − B |
|---|---|---|---|
| 1 AB | 11.07 | 10.04 | +1.03 |
| 2 BA | 10.85 | 9.79 | +1.06 |
| 3 AB | 11.11 | 9.50 | +1.61 |
| 4 BA | 11.18 | 9.75 | +1.43 |
| 5 AB | 11.21 | 9.70 | +1.51 |
| 6 BA | 11.37 | 9.60 | +1.77 |
| **mean** | **11.13** | **9.73** | **+1.40, 6/6 positive** |

`alloc_mb_per_frame` **7.93 on both sides**, `gc_ms_per_frame` 0.12, `pops_per_frame` 63 592.7, n 724, and B's
`run.state` carries no `drain_ms` (the guard worked; A's does).

**Why this is not a design question.** `drain_ms` was only ever quoted from a Debug boot (§21.3 reads "−2.9 ms a
Debug frame"), no gate row reads it, and ADR 0008 §6 had already decided that Release carries no digest — a
Release clock whose only output is a Debug report is that same decision applied to a second instrument. Debug is
untouched, so the folds are byte-identical **by construction**, and measured: the Debug 300 boot after the change
still reads `2bfb229b…` / 9 136 634 and `238faddf…` / 9 135 915, with `drain_ms` and `instrument_ms` still in its
`run.state`. **No re-bless is implied and none was asked for.**

### 22.5 The proof — the three parts, and the bench as a fourth witness

1. **Both folds**: unchanged — `run.digest` `2bfb229b1211215413613c954262673929dba864a363651e0350ff048d380c61` /
   9 136 634, `run.stream` `238faddf3c4cd19e262284d5b80fc8dfb89ed477203c382cc1dc3f3a6faedf1c` / 9 135 915. The
   synthetic `g1-a` is untouched (95 999 words, `58fcdddf…`), because the change cannot be reached from Debug.
2. **Six adjacent alternating Release pairs**, §22.4: **11.13 → 9.73, −1.40, 6/6**, allocation beside the mean.
3. **`tools/cpu-dissection check` — `same_work yes`**: all four variants replay the boot's 5 564 478 cycles to
   `pc e02fe2` / `sr 2320`, an independent witness of the CPU against recorded wire traffic (the CPU is not what
   moved, and this says so without the digest).
4. **`scripts/validate.sh` — PASS, every row ok, G8 green at 9.60 ms** of 10.00 (`runs/20261115T141652Z`), n 724,
   `alloc_mb_per_frame` 7.93, `gc_ms_per_frame` 0.12, `G1: 9136634 digest words, identical`, `G2` identical, the
   synthetic green. **Two passes are quoted, because the first one is the honest one to quote**: the pass 7
   minutes earlier (`runs/20261115T141246Z`) read **10.02 ms** — 31 ok / 1 FAIL, G8 red by 0.02 — with the same
   build and the same counters. The pair mean 9.73 sits between them, so what the budget is now decided by is the
   host's own ±0.3 ms and nothing in the machine.

**This is the first green gate on this page, and it is green by 0.4 ms — not by 1.4.** The reading that survives
both passes: G8 went **11.40 → 10.02 → 9.60** as the clock came out (the gate's own figures), the pairs say
**11.13 → 9.73** (6/6), and the two routes agree on the size of the change to within 0.02 ms.

### 22.6 The ruling

**The residual is closed, and nothing in it is a lever.** After the clock is gone the frame is 9.73 ms, made of
8.55 ms of chip continuations (88 %), 0.79 ms of the engine's own dispatch and 0.40 ms of the loop's bookkeeping,
GC and the harness. The kill-early rule's total test is met (the residual is 1.18 ms ≤ 1.3) and its share test is
met for everything except `ApplyWrite`, which is **4 % of the frame** — and that 4 % is ADR 0008 §1's one record
per write: an append into a 256-record ring plus a subscription scan. There is no shape change there that the
ADRs have not already priced (§20 closed the bytes; #46 and #44 closed the queue).

**The measurement lesson, for the next session.** `ApplyWrite` at 18.4 ns an entry is **1.1× the cost of the
stopwatch pair used to time it**. Per-entry work in this engine is now at the resolution limit of every bracket
this page owns: any further lever here has to be priced by *removal over six pairs*, never by a bracket — and, as
this section found, a bracket's own rent is 1.40 ms of the frame's 11, which is why the removal that found it cost
nothing to run and everything to believe.

**What each open ticket inherits:**

- **#42 — unchanged in absolute terms** (the CPU is not what moved) and now **17 % of a 9.73 ms frame** against
  15 % of 11.02. Its 1.64 ms ceiling and ADR 0008 §7's seven conditions are untouched; its case is still the owner's.
- **#49 — the same ~4.5 ms of device chips, now 47 % of the frame** (CPU 4.86 is 50 % of 9.73 — the two are of the
  same order, which was already #49's premise). Its ordering contract is untouched.
- **#38 — G8 is green, and by 0.4 ms**: 9.60 in the gate's second pass, 10.02 in the pass before it, 9.73 in six
  pairs. That is a *marginal* pass, and what the budget should *be* — and whether frame 1's ~110 ms of JIT belongs
  in a 724-frame mean (it is 0.15 ms of the mean) — is that ticket's decision, not a session's.
- **#65 — the ledger gains one row**: "the per-instant clock in `Engine.Run`" — no design cost, no machine
  counter, **1.40 ms**, and it has been in the tree since #34's retention work.

## 23. G8's row excludes the warm-up frame — the owner's decision of 2026-11-15

The row's mean was over every frame the boot timed, and **frame 1 is not a frame of this machine's steady state**: it
carries the JIT of the engine and all four chips and the first touch of every log ring. Measured here at
**frame_max_ms ~110**, i.e. **0.15 ms of a 724-frame mean** — more than a third of the 0.4 ms of headroom §22's green
was standing on, and the reason two adjacent passes could read 10.02 (red) and 9.60 (green) on the same build.

**The decision (owner, 2026-11-15):** the mean excludes the first frame, the budget stays **10 ms**, and the work
continues — *"we still need a real margin under 10 ms, so we must continue optimizing."* Recorded in
`design/validation.md` §3's row and its ruling block; it is a **definition**, not a code change in the machine.

**What changed, and it is the harness only:**

- `BootCommand.cs`: `const int WarmupFrames = 1`; the frame loop accounts the mean and the max only from frame 2,
  `run.state` gains **`frame_warmup_excluded=1`** and `frame_n` now reports **the frames the mean actually used**
  (723), and `run.report` says "over {framesTimed} frames after the warm-up".
- Nothing in `src/` moved: both folds are byte-identical — `2bfb229b…` / 9 136 634 and `238faddf…` / 9 135 915
  (Debug 300 after the change), and `frame_n` 299 with the same 300-frame boot.

**The numbers, two passes on the landed tree:**

| | old mean (n 724) | new mean (n 723, warm-up excluded) |
|---|---|---|
| pass A `runs/20261115T141246Z` → `runs/20261115T145300Z` | 10.02 (G8 **red**, 31 ok / 1 FAIL) | **9.53 (green, every row ok)** |
| pass B `runs/20261115T141652Z` → `runs/20261115T145510Z` | 9.60 (green) | **9.62 (green)** |

`pops_per_frame` 63 592.7, `alloc_mb_per_frame` 7.93–7.94, `gc_ms_per_frame` 0.12, M1 still the owner's. **The two
denominators are deliberately different and both are printed**: the mean divides by the 723 frames it measured, the
per-frame counters still divide by the 724 frames the boot ran — do not "fix" one to match the other, and quote
`frame_n` beside any G8 figure.

**The rule this creates:** a mean taken before 2026-11-15 is **not comparable** with one taken after — 11.40, 10.02
and 9.60 are 724-frame means, 9.53 and 9.62 are 723-frame means, and the difference is ~0.15 ms of JIT that the old
row was charging the machine. Every earlier section of this page that quotes a frame mean is a record of the row as
it read *then* and is left as written.

**What it settles, and what it hands on.** #38's budget question is answered — 10 ms, with the row's measurement
defined — and G8 is green by ~0.4–0.5 ms. **ADR 0005's leaf was that ruling's chosen response to the falsifier, and
the falsifier is now met without it**, so the leaf stops being the budget's answer and becomes a question of
*margin for features not yet designed*: the owner's direction of 2026-11-15 is to prototype it (#42) and weigh its
milliseconds against the coroutine model's readability, on the diff, before deciding.

## 24. The memory leaf (#42), prototyped: 76.5 % of exchanges are closed, and the leaf is worth **0.16 ms** — a measured no

The owner's mandate of 2026-11-15, verbatim: *"i want to balance readability with perf gains on a real prototype,
and we will decide if it is worth it."* This section is that evidence. The prototype lives in
`/opt/data/cache/scratch/st-leaf/` and **never touched `main`**; the tree at `62255f2` (then `abf3b9b`) is unchanged
by anything below except this page. The step order was #42's own: **the denominator first**, because a count could
end the question for a few hours instead of a week. **§24a** answers the owner's follow-up of the same day — a
synchronous exchange with no subscriptions at all — and says why it is a scheduler change, not a leaf.

### Step 1 — the denominator: a counter, not a prototype

Every bus cycle the CPU opens is one CPU suspension (`Cycle` awaits `WaitFor(long.MaxValue, Wires.Answer, …)`), so
the machine already tells us the population: **14 227.1 exchanges a frame** (`bus_cycles` 10 300 388 over 724). What
was unknown is how many of them §7 permits inlining — one closed class-2 exchange whose answering instant comes from
the System Control Unit's own slot counters, **with nothing else due first**. The counter (a scratch copy, proven
inert: both folds byte-identical and every machine counter unmoved) asks exactly that at the moment the System
Control Unit begins an exchange — the queue's head, the other chips' held dates, and its own beam, all O(1):

| bucket | exchanges / frame | share |
|---|---|---|
| exchanges (all) | 14 227.1 | 100 % |
| **closed** — nothing due at or before the answer | **10 880.5** | **76.5 %** |
| the chip's own beam event inside the window | 3 339.7 | 23.5 % |
| an entry in the engine's queue inside the window | 5.1 | 0.03 % |
| another chip's held date inside the window | 2.6 | 0.02 % |
| backdated assertion (answered in the wake that saw it) | 0 | — |

Two shapes of that 76.5 % worth naming: on an **active line** only **64.7 %** are closed (a group boundary every 64
ticks against a 30.2-tick answer window), during **blanking 96.9 %** are. The exchange is 30.2 ticks wide — 0.94 µs
of a CPU that is suspended for it either way.

**Step 1's projection, and why it was wrong.** The handoff's arithmetic — denominator × 1.64 ms = **1.25 ms** —
assumed the leaf reaches the CPU's suspension, which is what the 1.64 ms prices (§47's bench `A − B`: 115.4 ns a bus
cycle × 14 227.1). It does not, and the reason is §7 itself:

- the exchange is answered by the **System Control Unit**, and it learns of the assertion only through its
  `Wires.Bus` subscription — which **condition 5 forbids touching** (*"touches no subscription but the CPU's own"*);
- so the System Control Unit **must be woken**, so the CPU **must be suspended** for the round trip. The bench's
  variant B (`IsCompleted => true`, the device answers on the CPU's own stack) is outside §7 by construction. What
  the leaf may substitute inside §7 is the System Control Unit's **own second wait** — its *slot wait*, the
  `WaitFor(min(due, _answerInstant), …)` that sleeps to the external slot and is woken for it.

One more measured obstruction, for the record: **43.0 %** of assertions are made by a CPU whose clock has run past
the instant the machine has drained (19 318 620 ticks over 724 frames, 30.0 ticks an assertion), and in **every one
of those** the exchange's own four records are already in the queue at that instant — so a CPU-side fast path could
not even decide at the assertion without reading the queue. It is not built: it needs the subscription condition
relaxed, and the handoff's rule applies — *"if the prototype needs a second condition relaxed to be worth anything,
that is the finding: say so and stop."*

### Step 2–3 — the prototype, and the two shapes that are not the same shape

`ST_LEAF=1|2`, off for every other value (unset included), T=1 only — T>1 does not exist (#8). **No coroutine changes
anywhere**: the CPU's `Cycle` is untouched, no `await` disappears, and the whole change is the System Control Unit's
loop plus two engine primitives.

| | shape 1 — `ST_LEAF=1` | shape 2 — `ST_LEAF=2` |
|---|---|---|
| what it does | answers the exchange on the stack that saw the assertion, appending `MD` and `answer` at the slot | the same, but the two records are **queued** at the slot through `Engine.Write` |
| new machine code | `Engine.AppendNow` (a record at an instant not yet drained) + `Horizon` | the same minus `AppendNow`'s use: two `ApplyWrite` pops per exchange |
| both folds (Debug 300) | **moved** — `77b3a6ed…` / `96e8a100…` | **byte-identical** — `2bfb229b…` / `238faddf…` / 9 136 634 and 9 135 915 |
| every machine counter | identical (`instructions`, `bus_cycles` 10 300 388, `bus_answers`, `groups`, `timer_b_counts` 144 600, `timer_c` 2 863, `queue_pops` 46 041 098, `stale_wakes` 4 376) | identical |
| every log's record total | identical (`records_retained` 4 628; `overwritten` per log: `bus` 51 501 683, `MD` 21 069 516, `answer` 10 300 131, `group` 2 891 744, `line` 225 995) | identical |
| the only counter that moves | `scu_loops` 27 513 212 → 19 373 004 (the wakes removed) | the same, `scu_loops`, plus `queue_pops` |

**Why shape 1 moves the folds while its records are identical — and why that is not a machine change.** A record
appended at a future instant *during the batch that saw the assertion* lands in that batch's word: batch 0's fold is
the empty-batch constant in one run and a hash in the other, and `MD`/`answer` move from the slot's batch to the
assertion's. The record stream itself — order, instant, `seq`, channel, driver, mask, value — does not move, and the
per-log totals above are the proof (a moved, added or dropped record would move them). The fold is **per drain
batch**, so a leaf that answers early cannot be fold-neutral by construction; §7 condition 6 (*"leaves the digest
stream identical"*) is therefore not a property of the exchange but of *when the record is appended*, which is a
definition question the owner owns — shape 2 answers it the other way, at a price, below.

### Step 4 — the pairs (Release, 800 frames, `frame_n` 723, alternating)

`leaf-pairs.sh` on one binary, the flag as an environment variable, six adjacent alternating pairs, `alloc_mb_per_frame`
beside the mean:

| pair | off | `ST_LEAF=1` | Δ | `ST_LEAF=2` | Δ |
|---|---|---|---|---|---|
| 1 | 9.33 | 9.17 | **+0.16** | 9.87 | +0.28 |
| 2 | 9.69 | 9.52 | **+0.17** | 9.69 | +0.09 |
| 3 | 9.52 | 9.31 | **+0.21** | 9.63 | −0.05 |
| 4 | 9.57 | 9.54 | **+0.03** | 9.67 | −0.11 |
| 5 | 9.51 | 9.36 | **+0.15** | 9.68 | −0.10 |
| 6 | 9.72 | 9.48 | **+0.24** | 9.67 | −0.10 |
| mean | | | **+0.16** (6/6) | | +0.00 (3/6 against) |

- **Shape 1: 0.16 ms a frame, 6/6 pairs unanimous, `alloc_mb_per_frame` 7.94 unchanged, `pops_per_frame` 63 592.7
  unchanged.** That is **1.6 %** of a 9.73 ms frame, or **14.2 ns an inlined exchange** — its own gate included, and
  the gate is paid on all 14 227 exchanges a frame while only 11 243 are taken.
- **Shape 2: no win, and it pays for its neutrality elsewhere** — `alloc_mb_per_frame` **7.94 → 9.42** (+1.48 MB,
  +19 %) and `pops_per_frame` **63 592.7 → 85 204.4** (+21 611.7, +34 %): two queued records at 48 B each against a
  wake that was a *held date* and therefore no pop at all (#40). Its last four pairs read −0.05 … −0.11.

**Why the 119.2 ns a dated wake did not materialise.** §22's 119.2 ns is a *continuation's* cost — the chip's own
work plus the machinery — and the leaf moves the work, it does not delete it. §48 put the engine's own resume path
at 8–18 ns, and 0.16 ms over 11 243 exchanges is **14.2 ns**: the measurement agrees with the attribution, and it is
the third time a wake has been priced by its continuation instead of its rent (§50's rule).

### Step 5 — the readability, in the only currency that decides it: the diff

| | lines |
|---|---|
| `src/TheST.Machine/Chips/SystemControlUnit.cs` (shape 2's landable part; shape 1 adds `AppendNow`) | **+105**, one new branch in `Run`, `Emit`/`_writeNow`, `LeafCanAnswer`, `PerformBusCycle` split into a record read + `AnswerCycle` |
| `src/TheST.Machine/Engine.cs` | **+17** (`AppendNow`; `Horizon`) |
| `src/TheST.Machine/Cpu/M68000.cs` | **0** |
| `await`s removed | **0** |
| new invariants a reader must hold | the exchange may be answered *before* the batch reaches its instant; a record may be appended at an instant not yet drained; a chip must not answer past the run's horizon; the two folds are per-batch, so an early answer is not a neutral answer |

The owner's fear — *"it would really cripple the cpu and memory coroutines logic and readability"* — lands
**half-true, and the half that lands is the worse half**: the coroutines are untouched (no `await` disappears, the
CPU's file is not edited at all), and what the leaf costs instead is **an instant the machine has not reached yet**,
which is every invariant above at once. It buys 0.16 ms.

### The decision, as numbered shapes

| shape | cost | what it buys | what it does to the folds |
|---|---|---|---|
| **1 — land the leaf behind the flag** (`ST_LEAF`, off by default) | +122 lines, 2 files, no `await` removed; four invariants above | **9.73 → 9.57 ms** (6/6 pairs) | **moves both** by batch membership — needs a re-bless, or a fold defined per record instant instead of per batch |
| **2 — land the fold-neutral shape** | the same lines plus two queued records per exchange | **nothing** (3/6 against) and **+1.48 MB** allocation | identical — which is what it pays for |
| **3 — refuse it; land this page** | this page | the fact: §7's conditions bound the leaf to the System Control Unit's slot wake, worth 0.16 ms | — |

**The recommendation is 3.** 0.16 ms is 1.6 % of the frame against a green row with ~0.4 ms of its own headroom,
and the fold question — re-bless, or redefine the fold — is a design decision worth more than 0.16 ms. It is the
**fourth** measured no of the ladder (#44, #46, §22's remaining sites, this) and the first that could have been
mistaken for a win: **the denominator was healthy (76.5 %) and the prize was not**, because the ceiling the ticket
quoted (§47's 1.64 ms) belongs to a shape §7 does not permit.

### What is worth keeping

- **The counter, not the leaf.** `leaf_exchanges` / `leaf_closed` / `leaf_by_*` in the scratch build price any future
  fast path in an afternoon; the exchange population, its width (30.2 ticks) and the blanking/active split (96.9 % /
  64.7 %) are facts about this machine, not about this leaf.
- **The rule.** A fast path's prize is bounded by *which* suspension it removes: `/opt/data/the-st`'s own ticket text
  priced the CPU's (`A − B`, 115.4 ns a cycle) while the permission bound it to the System Control Unit's
  (`scu_loops`' wake, ~14 ns). Read the seven conditions before deriving the denominator from the ceiling.
- **`Horizon` is a real finding**: the reference path never needs to know where the run stops, because the scheduler
  simply never reaches the instant. A chip that answers early does, and answers one exchange **past the end of the
  run** without it — measured (one extra `bus_answers` and two extra records, at the run's edge).
- Artifacts: `/opt/data/cache/scratch/st-leaf/` (tree, `ST_LEAF=1|2`), `/opt/data/cache/scratch/st-leaf/leaf-pairs.sh`,
  `leaf-pairs/{off,leaf1,leaf2}-o{1..6}/`, and the Debug pair runs `/tmp/h300-{0,1,2}` for the folds.

### 24a. The synchronous exchange (the owner's design, 2026-11-15): the premises hold, the machine's *now* does not

The owner's reading of the model, after §24 landed:

> the external slots for memory access in the SCU are fully reserved for CPU accesses, there can be no contention ·
> the CPU and SCU in this model run on the same clock cadence · so the CPU can predict exactly what the timing of
> its memory accesses will be · and nobody else can be affected by CPU memory accesses in its own time slots · so
> there are no subscriptions / async work left · the SCU exposes a synchronous function to read / write a value at
> an address · the CPU calls it and passes the time of the external slot it is using, and computes with arithmetic
> the logs of signals on its side as if it ran a full exchange · the SCU executes its continuation synchronously and
> does the same for the signals on its side

**Four of those are facts of this machine, and they were verified**: there is one bus master, so a slot is the
CPU's and nothing else's; `NextExternalSlot` is pure arithmetic on the assertion instant (`next 16-tick boundary + 8`),
so the answer is dated without consulting any clock — **30.2 ticks** after the assertion; a store exchange touches no
other chip (only the `MD` and `answer` records); and **76.5 %** of exchanges have nothing else due before the answer
(§24). What is *not* a fact — and it is the premise the whole shape rests on — is that the CPU and the SCU share a
clock: **each chip has its own clock, and neither is the machine's instant.** `Engine.MachineTime` is the **queue's
head** (plus a chip's held date, #40) and only `Run` moves it. While the CPU executes, the thing that moves it is the
bus cycle itself — *because a cycle leaves an entry behind*: four `ApplyWrite`s at the assertion when the core's clock
is ahead of the drain (43 % of the time, §24), then the `Resume` that the answer fires. Remove the entries and the
core outruns the machine.

**Shape 3, built** (≈60 lines: `Engine.AppendQuiet`, `SystemControlUnit.TryExchange`, one branch in `Cycle`; the SCU
appends the exchange's records in the reference order — the CPU's four, its own `MD`/`answer`, the CPU's `Z` release —
moves its own clock, and returns the value; nothing subscribes, nothing queues, nothing suspends). Measured, Debug 300
frames: **11 exchanges executed while `machine_time` stayed at 0**, the core's clock reaching tick **344**, so records
landed in the logs at instants the machine had never reached; the SCU's beam then ran *past* the core (its wakes at
8 224 … 36 864 while the core was parked at 376); the exchange the core was waiting for was answered by nobody, and
the boot sat at **instruction 3** with 13 bus cycles and 300 frames of SCU beam — the silent stall
(`the-st-perf-measurement`: a lost obligation fires no assertion), with a cause this time: **nothing tells the
scheduler where the CPU is.**

**Shape 4, built — the same idea stated the way this engine could carry it**: the core does its four writes, then
instead of suspending it *drives the drain to its own slot* (`Engine.Run(answerInstant)`) and reads the answer where
it lands. A **6-line diff in `Cycle`**, the most readable of every shape tried. Two failures, both the drain's:

1. **The drain is resumable but not re-entrant.** Its per-instant due list was a field (`_dueChips`), so a nested
   call rebuilt it under the outer loop's feet: a chip was resumed at the wrong instant and the core re-entered its
   own drain — `Run` at depth 6 on one end instant, 6 exchanges driven and then the boot at instruction 7.
2. **With the due list made per-depth** (5 lines, `_dueChipsByDepth`) it runs and diverges: **2 097 180 exchanges,
   235 525 answers (11 %), 1 048 584 instructions inside a single frame**. `MachineTime`, `_previousInstant`,
   `_datedChips` and the per-batch digest are all per-drain state written for *one batch at a time*; a nested drain
   moves them while the outer batch is still open.

**So this is not a leaf, it is a scheduler change**, and it needs three things the machine does not have: a **now the
chips may advance**; a **drain that nests** (a stack of drain frames, `MachineTime` per frame); and a **fold keyed on a
record's instant rather than on the batch that appended it** (the same definition question §24's shape 1 raises, one
level deeper). That is `design/scheduler.md` §2–§3 and ADR 0006/0007 — the paper's loop — not a flag. Its prize is
the **1.64 ms** ceiling #42 was filed against (§47's `A − B`); its price is exactly the risk the owner named in ADR
0008 §7: *"it would really cripple the cpu and memory coroutines logic and readability"* — the coroutine model **is**
the scheduler, so a chip that owns its own time is where the model ends.

**What stands**: §24's three legal shapes, and the counter. **What does not**: any claim that a synchronous exchange
is a local change. A session that wants the 1.64 ms should file a paper ticket ("the machine has a global now the
chips may advance"), not a perf ticket — and should expect to re-derive the digest contract with it.


### 24b. The prototype the owner asked for: a single machine sync — **1.41 ms a frame (9.5 → 8.0)**, and allocation halved

Asked for on 2026-11-15, after §24a: *"just try to build a temporary prototype here (which will be discarded) of the
changes required to the scheduler to transform the cpu memory / write cycles in a synchronous call + a single machine
sync (taking into account that a memory write is not always RAM, but also memory mapped devices). i really would like
to know how much time it saves per frame, during boot and during a CPU-bound workload."* Built in
`/opt/data/cache/scratch/st-leaf/` under `ST_SYNC=1`; **nothing of it landed**. It is a throwaway: the machine it runs
is not byte-identical (below), so the numbers price the **shape**, not a change.

**The change, in full — four pieces, none of them in a chip's decode:**

1. **`Engine.RunTo(instant)`** — the machine catches up to an instant on demand (`Run`, made re-entrant: a per-depth
   due list, and `Horizon` saved and restored per call). The CPU calls it; the drain is no longer only the harness's.
2. **`M68000.Cycle`, one branch**: instead of `await WaitFor(Answer)` the core does `RunTo(asserted)`, appends its
   four records, `RunTo(slot)`, reads the answer **where it landed** in the log, appends the `Z` release at the slot
   and sets its clock there. RAM, ROM, **a device register or the acknowledge** — the decode is unchanged, because the
   System Control Unit's own `PerformBusCycle` still runs inside `RunTo(slot)`. Nothing is special-cased.
3. **The core's own sampling**: the pin is read at its instruction boundaries (`RunTo(Clock)` before
   `CheckInterruptAsync`), and the `STOP` loop polls the machine's next contact instead of subscribing — the two wakes
   the core used to need are gone.
4. **One suspension a frame** (`ResumeFrame`): the core runs the frame and yields, so the harness can time it — and
   that is the only `await` it has left.

**The numbers. Release, `boot --frames 800` (`frame_n` 723), alternating pairs, the same binary with `ST_SYNC` off
and on:**

| | ref | sync | Δ |
|---|---|---|---|
| pair 1, all 723 | 9.53 | **8.19** | **+1.34** |
| pair 2, all 723 | 9.54 | **7.99** | **+1.55** |
| pair 3, all 723 | 9.32 | **7.98** | **+1.34** |
| **means** | 9.46 | **8.05** | **+1.41** |
| boot window (573 frames) | 9.76 | 8.37 | **+1.39** |
| desktop window (150 frames) | 8.34 | 6.85 | **+1.49** |
| early boot, `--frames 60` (reset + the ROM's RAM pattern test) | 22.01 | 20.17 | **+1.85** |
| `--frames 200`, boot-heavy | 13.67 | 12.18 | **+1.49** |

- `alloc_mb_per_frame` **7.94 → 3.58** (**−55 %**, −4.36 MB): the core's suspension *is* its allocation (56 % of the
  line, §22), and 99 % of it is gone.
- `pops_per_frame` **63 592.7 → 57 279.0** (−6 313.7): the four `ApplyWrite`s an ahead-clocked assertion used to queue,
  and the core's own `Resume`.
- Per bus cycle: 1.41 ms / 14 227.1 = **99 ns**, against §47's bench **115.4 ns** for the same removal — the ceiling and
  the measurement agree for the first time.
- **The gain tracks the bus cycles, not the workload**: 1.39 ms in the boot window, 1.49 in the desktop's, 1.85 in the
  heaviest early frames. A CPU-bound program (more fetches and data cycles a frame) gains proportionally more; the
  desktop is the *least* favourable case and still gains 18 %.

**Why it is not the 0.16 ms of §24.** §24's leaf removed the System Control Unit's slot wake and left the core
suspended; this removes **the core's suspension, its `Resume`, and the four queued assertion records** — the whole of
what §47's `A − B` priced. That is what ADR 0008 §7's condition 5 forbids, and it is worth 1.4 ms: the condition is
worth a seventh of the frame, not a rounding error.

**What is not neutral, and what a landed version has to fix** (all of it measured, none of it guessed):

- **−29 instructions and −65 bus cycles over 724 frames** (4 484 320 → 4 484 291, 10 300 388 → 10 300 323); `groups`,
  `timer_b_counts`, `timer_c` identical. The cause is piece 3: the pin is sampled at the core's own boundaries
  (a real 68000 does exactly that), where the reference wakes it at the record's instant — so an interrupt is taken a
  few clocks differently, once in ~150 000 instructions. **A behaviour change, so it is the owner's re-bless**, not a
  session's.
- **The folds move**: `Run` is re-entered per contact, so `run.digest` and `run.stream` fold more batches than the
  machine has instants. A landed version needs the fold keyed on a record's instant instead of on the batch that
  appended it (the definition question §24 already raised, one level down), or a batch stack in the instrument.
- **`MachineTime` is per drain frame**: a nested `Run` moves it past the outer batch. The prototype survives it because
  nothing else is in flight when the core drives (its four records are the only entries), but a landed version must
  make the drain's instant a stack, not a field.
- `RunTo` re-entry counts: **36 000–45 000 `Run` calls a frame** against the reference's one. Each is a `NextInstant()`
  and usually an immediate return — cheap, and the numbers above include that rent.

**The ruling this supports** (the owner's): with §7's condition 5 relaxed and the drain made a stack, the machine
gains **1.4 ms a frame (15 %) and loses 55 % of its allocation** — but it stops being a scheduler of independent
timelines and becomes a machine with one clock that the CPU owns. That is a paper decision (ADR 0003/0006/0007), not a
perf ticket, and it is now priced: 1.4 ms against the coroutine model. §24's three legal shapes are unchanged; the
0.16 ms leaf is the best available *without* the paper.


**The ruling (owner, 2026-11-15): refused, and #42 closed with it.** *"not worth it, register all this experiment and
the analysis result, give up this change, and move on to the next ticket"* — after reading the minimal diff: **209
changed lines in five files** (`Cpu/M68000.cs` 126, `Engine.cs` 49, `Machine.cs` 16, `Chips/SystemControlUnit.cs` 6,
`BootCommand.cs` 1), of which **124 are code**, 34 comment and 40 blank, 9 code lines removed. The line count is not
the ground: the *model* moves — the CPU owns the machine's clock, `Cycle` has two ways to complete, the drain becomes
re-entrant (`Horizon`/`RunDepth` exist to say "one batch at a time" holds per depth only), and "every contact with the
machine is an `await`" (ADR 0008 §3) stops being true. **1.41 ms is not worth that sentence.**

What stands from the three experiments, in one place:

| shape | ms | what it costs | verdict |
|---|---|---|---|
| §24 shape 1 — the leaf behind a flag (the System Control Unit answers in its own wake) | **0.16** (6/6) | +122 lines, 2 files, no `await` removed; moves both folds by batch membership | refused — 1.6 % of the frame |
| §24 shape 2 — the same, records queued (fold-identical) | ~0 | +1.48 MB and +21 611.7 pops a frame | refused — a loss with no gain |
| §24b — the single machine sync (CPU-driven, re-entrant drain) | **1.41** (3/3) | +209 lines, one clock the CPU owns, a re-entrant drain, the pin sampled at the core's boundaries, the folds redefined | **refused, 2026-11-15 — the model, not the lines** |

The artifacts are kept, not shipped: `/opt/data/cache/scratch/st-leaf/` (`ST_LEAF=1|2`, `ST_SYNC=1` on the same-tree
variants, with the counter), `/opt/data/cache/scratch/st-sync-min/` (**only** the sync change, the diff-of-record),
`/opt/data/cache/scratch/sync-min.diff` (the 209-line diff), `/opt/data/cache/scratch/st-leaf/leaf-pairs/` and
`leaf-pairs.sh` / `sync-pairs.sh` (the runners). The counter (`leaf_exchanges`, `leaf_closed`, `leaf_by_*`) prices any
future fast path in an afternoon; the rule from §24a stands: **a fast path's prize is bounded by the suspension it is
*allowed* to remove, and inside ADR 0008 §7 that is the System Control Unit's slot wake, worth 0.16 ms.**

## 25. #49, the chips on separate threads: the premise is gone, and the residue is machinery — a ruling of **no-go**

#49 was filed 2026-11-14 *deliberately last*, blocked by #44, #43, #46, #47, #48 and #42, on one observation:
*"FINDINGS §3: **51 % of a frame is the chips' coroutines' own work**, spread over four chips paying 1.0–2.6 µs a
resolve … The machine has 20 cores and uses one of them."* Every blocker is now landed or ruled out with numbers
(#42 was refused by the owner on 2026-11-15, §24b), so the ticket's own entry condition is met. This section is its
ruling; **no implementation, by the ticket's own Done.**

### 1. The premise is stale by a factor of three, and by an order of magnitude in the per-resume figure

The observation was taken on a **30.2 ms** frame with resumes at **1.0–2.6 µs**. Today (§22, `9.73 ms`, 724 frames):

| | then (§3, 2026-11-14) | now (§22, 2026-11-15) |
|---|---|---|
| frame | 30.2 ms | **9.73 ms** |
| a resume | 1.0–2.6 µs | **164.5 ns** (39 147.6 a frame) |
| a dated wake | — (not a kind yet) | **119.2 ns** (17 671.4 a frame) |
| the continuations' total | ~51 % of the frame | **8.55 ms = 88 %** of the frame |

So the *share* went **up** (51 % → 88 %) while the frame fell by 3× — the rest of the machine is now cheap and the
continuations are almost all of what is left. That sounds like a stronger case for the ticket, and it is the opposite:
what those 88 % are made of changed as well.

### 2. The discriminator the ticket named is answered: it is machinery, not chip work

#49 asked precisely the right question — *"whether the per-resume cost is machinery (parallelism does not touch it) or
chip work (parallelism might)"* — and #47/#48 answered it before the ticket could start:

- **§47's bench**: of a bus cycle's cost, the **suspension is 84 %**, the state machine **42.7 ns (8.5 %)** and the
  **CPU's own work ~7 %**. That is the split by *cause*, measured by removing each in turn.
- **§48's census**: the engine's own resume path is **8–18 ns a wake**; everything else in a resume is the
  continuation — the state machine's `MoveNext` **plus** the chip's own code, which no bracket can split further.
- **§20's per-chip re-pricing** (runtime async): the CPU pays 337.1 ns a wake, the SCU 101.1, Video 164.1, Timers
  111.1 — and the SCU is **38 001.7 of the 39 147.6 queue resumes** a frame (§48), because its wake *is* the beam and
  the bus.

Two consequences, both fatal to the threads idea as filed:

1. **The residue a thread could touch is the chip's own code, ~7 % of a resume** — 8.55 ms × 0.07 ≈ **0.6 ms a frame**
   as an upper bound, before any concurrency cost. It is an estimate with its derivation, not a measurement; a
   measurement would need the split §47 could not make.
2. **The three chips whose work is largest are causally serial with each other by construction**: the SCU's beam
   produces the group deliveries that wake Video, the `DE` edges and `MFPCS` records that wake Timers, and the `IPL`
   lanes that wake the CPU. Concurrency would have to run the *cause* beside the *effect*.

### 3. What the ordering contract would cost, and what the recent measurements say about it

The determinism #49 asks to preserve is `(instant, seq)` with the arrival number drawn at insertion (ADR 0006/0007)
and subscribers fired in registration order (ADR 0008 §1). A deterministic concurrency would need exactly what §24b
found out of reach: chips advancing the machine's instant themselves. **§24b measured that shape at +1.41 ms a frame
when only the CPU drove it, and it cost the model** (one clock the CPU owns, a re-entrant drain, the pin sampled at the
core's boundaries) — the owner refused it on 2026-11-15 for 1.4 ms. #49 would have to buy a *four-way* version of the
same change for a **0.6 ms** ceiling, and pay it in the same currency plus a reconciliation rule between speculative
chips. The ticket's own words are the ruling: *"a scheduler nobody can follow is a worse outcome than a frame that
misses a restated budget."*

### 4. And the budget question it was filed against is answered

The ticket asks whether the answer changes #38's budget, #43's ring or makes #42's leaf unnecessary. All three are
settled without it: the budget is **10 ms with the warm-up excluded** and the row is green at ~9.5 (§23); the ring is
#43's derived capacity, untouched by who runs the chips; and #42's leaf was measured twice (§24, §24b) and **refused**
by the owner. Nothing #49 can say reopens them, because its ceiling (0.6 ms) is below the margin the row already has.

### 5. The ruling

**No-go, and the ticket closes `not_planned`.** What it would take to reopen it, stated so nobody re-derives this:
a measurement that splits a continuation's 164.5 ns into **chip code** against **machinery** (the split §47 could not
make), showing the chip code to be a large share *and* a machine whose chips are not causally chained through the
beam — i.e. a different machine, not a different scheduler. If that measurement ever appears, the first experiment is
not threads but **a serial-fraction bracket**: run one chip's work twice per wake and read the frame's slope.

**Recorded in:** this section. The ADR revision (`design/scheduler.md`, ADR 0005/0008 §3) is the owner's to make —
the numbers above are what he asked #49 to produce, and this page is their evidence. #42's refusal (§24b) and this
ruling are the same decision seen twice: **the model's one-clock-per-chip loop is the product; 1.4 ms and 0.6 ms are
not worth it.**

## 26. The re-bless of 2026-11-18 (#36): the folds move by three batches, and the frame does not

#36's twenty decode and effective-address fixes (FINDINGS 39–53 of `tests/680x0/FINDINGS.md`) change what
EmuTOS itself executes, so both folds move. **The owner blessed the new pair on 2026-11-18.**

| Fold | Before (`74f7c14`, re-blessed 2026-11-15) | After (`36-corpus-decode-ea`) |
|---|---|---|
| `run.digest` | `2bfb229b…` / 9 136 634 | **`d7768cb1301694d344b3c74996e06c1f4d4aecc405daa3f0ffff3768561838c1` / 9 136 637** |
| `run.stream` | `238faddf…` / 9 135 915 | **`96348b1269e737ed3dc629fd030243f510319e055b6b257bf9706b4ebc537628` / 9 135 918** |

Debug, `boot --frames 300`, `frame_n` 299. **Three words more in each fold, not one word moved:** the
shift rule ("C and X are zero when the count exceeds the operand's width") drains three instants that
used to append no record, and an instant with no record folds to nothing (§24's own rule).

Attribution, by reverting one group of fixes at a time and re-booting (each reversion rebuilt and taken
back to back):

| fix reverted from the tree | `run.digest` | moves it? |
|---|---|---|
| CMPI's flags (a comparison no longer clears X) | `8f690ab7…` | **yes** |
| the frame's saved SR (masked to `0xA71F`) | `faa6c1e1…` | **yes** — the frame's bytes are records |
| `NEGX`'s zero rule | `d7768cb1…` | no |
| `MOVE`'s flags set before the store | `d7768cb1…` | no |
| `DIV`'s overflow clearing C | `d7768cb1…` | no |

and applied alone to `74f7c14` in a worktree: **the shift rules alone** give `81427bab…` — so the three
things that move this boot are CMPI's X, the shifts' C/X/N/Z and the frame's SR bytes.

**What did not move:** the desktop is still reached at **frame 574**; `scripts/validate.sh` is PASS three
times after the change, G8 at **9.93, 9.67 and 9.85 ms** of its 10.00 budget (n 723, 63 592.9 pops a frame, 4.47 a bus
cycle, `alloc_mb_per_frame` 7.94). One pass of the same build read **10.23 ms and FAILed** — discarded as host
drift, and named here because a discard that is not written down becomes a trend: the six alternating pairs
below put the tree's own mean at 9.51 against `74f7c14`'s 9.61, and a 0.4 ms-wide green cannot be read off
single rows. Three green of four, no pair against it; six alternating Release pairs of `74f7c14` against the
new tree read
9.47/9.82/9.37/9.91/9.58/9.53 against 9.50/9.50/9.60/9.44/9.52/9.51 ms — deltas −0.03 +0.32 −0.23 +0.47
+0.06 +0.02, three each way, mean +0.10, i.e. **no frame effect**. A fidelity landing is priced by the
gate, not by the mean: the corpus is the thing that changed, 974 788 → 998 921 of 1 000 060.

The instrument repair that made the corpus measurable at all (`Engine.Run` draining an empty batch at
`long.MaxValue` for ever since #40, and `cpu-tests --dir` choking on `68000.official.json`) is **`56a3ac0`
on `main`**, and it is fold-neutral: a finite `Run(frameEnd)` never took the broken branch.

## 27. The re-bless of 2026-11-18 (#70): the prefetch queue moves both folds, and the frame pays 0.16 ms

`#70` implements ADR 0009 §4's queue, so the instruction stream runs a word ahead of the decoder and a
jump, a branch, an `RTE`/`RTR` or an exception entry now pays **the two fetches the manual's rows charge**
(the fetch-on-demand core fetched the target's opcode on demand, one read). Records and instants move, so
both folds move. **The owner re-blessed the pair on 2026-11-18** — the sentence this page records.

| Fold | Before (`36-corpus-decode-ea`, re-blessed 2026-11-18) | After (`37-prefetch-queue`) |
|---|---|---|
| `run.digest` | `d7768cb1…` / 9 136 637 | **`2615b600653778f6c79f46b03f21172cd4566f5144fd9ae37786c63f6d21286e` / 8 558 021** |
| `run.stream` | `96348b12…` / 9 135 918 | **`876c79fbd30bc2bd7ed240350a0ecc7cd9f723c71d18af758c7a2fa4165d5323` / 8 557 232** |

Debug, `boot --frames 300`, `frame_n` 299. **578 616 words fewer in each fold (−6.3 %), and not one word
moved:** the count is one word per drain batch, and the queue's fetch instants coalesce into fewer, denser
batches. What did *not* change is the work — 300 frames of both trees carry the **same records**: 1 198 480
group deliveries, 119 848 `DE`, 93 750 `HBL`, 299 `VBL`, 1 198 480 chunk writes, 4 626 retained across 21
logs — which is the proof that this is placement, not behaviour.

The frame, measured the way this project measures it:

| | `main` before | `37-prefetch-queue` |
|---|---|---|
| G8 (Release, gate) | 9.65 ms of 10.00, n 723 | **9.84 ms of 10.00, n 747** — green |
| `pops_per_frame` | 63 592.9 (4.47 a bus cycle) | **59 397.0 (4.08)** |
| `alloc_mb_per_frame` / `gc_ms_per_frame` | 7.94 / 0.13 | **8.15 / 0.13** |
| the desktop | frame 568 (`_frclock_at_desktop`) | **591** |
| corpus | 998 921 / 1 000 060 | **1 000 008 / 1 000 060**, sample 2 976 / 2 976 |

**Why the frame rose, and what it cost to stop it rising more.** Bus cycles per frame are **+2.3 %** and
instructions **−4.7 %** over the same 800-frame window: the emulated CPU is more expensive per instruction
because a control transfer pays its two fetches, so the boot needs ~4 % more frames to reach the desktop.
On top of that the queue first read as three `async` hops on the hottest path (`FetchAsync → FillAsync →
ReadProgramAsync → Cycle`) and G8 came out **11.05 ms**; folding the two forwarders gave **10.10**; inlining
the read into `FetchAsync` and the trailing fetch gave **9.84**. Three gate passes, one build, the same
counters — #62's rule ("a forwarder is a frame") re-paid for twice, and the shape to look for first when a
bus-level change lands.

**Attribution, for the next session that quotes a number off this page:** `pops_per_frame` fell 6.6 % and
`subscriptions_per_frame` fell 7.2 % while the frame rose 2 % — so the queue did not remove records, it moved
them; `pops_per_bus_cycle` 4.47 → 4.08 says the same thing from the other side. `alloc_mb_per_frame` rose
0.21 MB (the extra fetch suspensions). **Every per-chip and per-population figure this page quotes from §20,
§22 and §24 was taken before this change** — the CPU's share of the frame is now measured with two fetches per
control transfer in it, and those sections' absolute ns-per-wake numbers are a different tree's.


## 28. The re-bless of 2026-11-18 (#74): the read's placement moves both folds in bytes — and the frame pays nothing

`#74` gives a plain `MOVE`'s absolute-long destination the micro-op script the reference keeps for it: the
address pair costs **one** read instead of two, and a source that took no bus cycle of its own (`Dn`, `An`,
`#`) fetches the word after the address *before* its store. That moves **no record** and no instant count —
it moves the instant a bus cycle lands on. **The owner re-blessed the pair on 2026-11-18** — the sentence
this page records.

| Fold | Before (`#70`, re-blessed 2026-11-18) | After (`#74`) |
|---|---|---|
| `run.digest` | `2615b600…` / 8 558 021 | **`d02f38b5045cd00e70c2f2f7fd5b5c58f5dc188fce9c53b873b14c7e5c8ccec9` / 8 558 021** |
| `run.stream` | `876c79fb…` / 8 557 232 | **`5674792b247ea6325ca84a394b0891aec5ef7b54a63e6b89f585515bb5fa928e` / 8 557 232** |

Debug, `boot --frames 300`, `frame_n` 299. **Both word counts are identical to the blessed pair and every
word's *count* is untouched** — this is the shape a CPU placement change must have: it never adds or removes
a record, it moves one. Which is also why the workload proof is the same one as §27's: 300 frames carry
**1 198 480 group deliveries, 119 848 `DE`, 93 750 `HBL`, 299 `VBL`, 1 198 480 chunk writes, 4 626 retained**.

The frame, measured the way this project measures it:

| | `#70` | `#74` |
|---|---|---|
| G8 (Release, gate) | 9.84 ms of 10.00, n 747 | **9.75 ms of 10.00, n 747** — green |
| `pops_per_frame` | 59 397.0 (4.08 a bus cycle) | **59 397.0 (4.08)** — identical |
| `alloc_mb_per_frame` / `gc_ms_per_frame` | 8.15 / 0.13 | **8.15 / 0.15** |
| the desktop | frame 591 | **591** |
| corpus | 1 000 008 / 1 000 060 | **1 000 057 / 1 000 060**, sample 2 976 / 2 976 |

**It is a zero, and it was measured as one twice.** Two interleaved A/B brackets of the two binaries,
alternating order, three runs each: `9.82 / 9.55 / 10.02` against `9.94 / 9.91 / 9.61` on the warmer
bracket, and `9.19 / 9.12 / 9.23` against `8.79 / 8.98 / 8.97` once the box had cooled — means 9.18 vs 8.91
and 9.79 vs 9.82. Same direction as noise, ~±0.3 ms of host drift between brackets. **A single gate row read
11.57 ms** on the first pass and would have been filed as a 1.7 ms regression: it was taken straight after a
26 s corpus run and four 800-frame boots. Re-read §4's noise floor and the "discard a run taken on a busy
box" rule before believing one row.

**Attribution, for the next session:** unlike §27, **nothing in the per-cycle or per-chip accounting moves
here**. The pops, the bus cycles, the suspension counts and the denominators are the same line; a MOVE into an
absolute long simply changes *which* read delivers which word and where the store falls between them. §20's,
§22's and §24's figures keep the standing they had after §27 — still pre-queue, still needing a re-take — and
this page adds nothing to that debt.

## 29. #168: the coroutine is the project's own builder — 10.86 → 6.46 ms a frame, 0.00 MB allocated

The owner's `#167` rulings (1A, 2A) replaced `.NET 11`'s runtime-async with `SimTask`: a
`[AsyncMethodBuilder]` pair in `src/TheST.Machine/SimTask.cs` (`ISimContinuation` instead of `Action`,
`ISimAwaiter` instead of the runtime's awaiter interface, a pooled `Box<TStateMachine>` per state-machine
type), together with the engine's scheduling fast paths — the 16-slot same-instant FIFO `_imm`, the dense
`_datedList` behind a cached `_minDateInstant`, `SubscriberSet` embedded on `ValueLog`, a pooled `Resume`
with its `Reason` behind `#if DEBUG`, and the 32/24-byte one-channel awaiters.

Six alternating Release pairs, `boot --frames 1400`, `frame_n = 936`, two prebuilt trees, no build between
runs, `loadavg` 0.68–1.11. A is `9838541` (`main` with the `#166` `--ring` guard), B is the `#168` tree.

| Pair | Order | parent overall / desktop | SimTask overall / desktop | Δ overall | alloc B | load |
|---|---|---:|---:|---:|---:|---:|
| 1 | AB | 10.88 / 12.08 ms | 6.37 / 6.67 ms | 4.51 | 0.00 MB | 0.68 |
| 2 | BA | 11.08 / 12.67 ms | 6.39 / 6.70 ms | 4.69 | 0.00 MB | 0.75 |
| 3 | AB | 10.74 / 11.56 ms | 6.45 / 6.71 ms | 4.29 | 0.00 MB | 0.89 |
| 4 | BA | 10.98 / 12.34 ms | 6.39 / 6.95 ms | 4.59 | 0.00 MB | 0.92 |
| 5 | AB | 10.69 / 11.64 ms | 6.50 / 6.99 ms | 4.19 | 0.00 MB | 0.94 |
| 6 | BA | 10.77 / 11.90 ms | 6.67 / 7.25 ms | 4.10 | 0.00 MB | 1.11 |
| **mean** | **6/6** | **10.86 / 12.03 ms** | **6.46 / 6.88 ms** | **4.40 / 5.15** | **10.56 → 0.00 MB** | — |

**An earlier series of the same two binaries was discarded, and it is quoted here because it was paid
for**: run at 22:25 the same protocol read parent 11.72 / 13.98 / 16.17 / 25.94 / 28.20 / 11.77 and child
7.43 / 8.65 / 9.50 / 7.50 / 9.24 / 18.34 — a host episode, not the change, since the *parent* moved by
2.5× with identical bytes. `dotnet build-server shutdown`, 45 s of quiet, and a two-run probe (6.30 / 6.67)
confirmed the box before the series above was taken.

| | parent (`9838541`) | `#168` |
|---|---|---|
| G8 (Release, gate) | 10.64 ms of 20.00 (`runs/20261204T215233Z`) | **6.65 ms of 20.00 (desktop 6.97)**, n 936 (`runs/20261204T223049Z`) |
| `alloc_mb_per_frame` / `gc_ms_per_frame` | 10.56 / 0.16 | **0.00 / 0.00** |
| `pops_per_frame` | 39 077.2 (2.49 a bus cycle) | **39 077.2 (2.49)** — identical |
| Debug folds (1400 frames) | `78e5823b…` / `040b1316…` | **identical**, desktop 787, 6 203 510 instructions, 14 730 748 bus cycles |
| corpus | 317,500 / 317,500 | **317,500 / 317,500**, 0 failed |

**The preview flag was already dead weight, and the proof is a byte comparison, not a timing.**
`<Features>runtime-async=on</Features>` came out of `TheST.Machine.csproj` in this landing: with no
`ValueTask` coroutine left in the assembly, the two builds produce **the same `TheST.Machine.dll`**
(`md5 c2b808d7cfe4659b9ae5a462f58e45c1`) and `strings | grep -c AsyncHelpers` reads 0 on both. Removing a
flag that changes nothing is a dependency removed at zero risk — and it is why no A/B pair is claimed for
it, since there is nothing to measure.

**What this leaves to `#169`:** the CPU's own depth — `Cycle` as a nested async frame on each of the
15,721 bus cycles a frame, `ClocksAsync`'s 4,271 redundant `Answer` arms, and the `async` line dispatchers
— plus the device chips' cached logs. The study priced them at ~1.5 ms together with the device cleanup,
which is the difference between this 6.46 ms and the prototype's 5.45 ms.

## 30. #169: the CPU's depth and the devices' logs — 6.46 → 5.60 ms a frame, and the bar at 6 ms

`#169` finishes the campaign `#168` started. Three changes on the CPU and one on each remaining device:

- **`Cycle` becomes three functions.** `BeginCycle` is synchronous (the address-error test returning
  `false`, the `AOB`/`DOB` latch, the four `Bus` records, `BusCycles++`); the caller writes its own
  `await WaitFor(long.MaxValue, Wires.Answer, _answerSeq)`; `EndCycle` is synchronous (the answer sample,
  `_answerSeq`, `_dt`, the release record, the fault latch, the post-increment settle). One coroutine frame
  per bus cycle disappears — 15,721 of them a frame, on a stack that is 5–9 frames deep.
- **`ClocksAsync` waits on its date alone** (`WaitUntil`, no `Answer` arm): 4,271 redundant subscriptions
  and their queue entries a frame, gone.
- **The line dispatchers are non-async tail calls** (`ExecuteAsync`, `MoveAsync`, `Line0/4/5/6/9/B/D/E`,
  and `LineEAsync`'s switch expression), keeping the exact predicate order — `SUBX`/`ADDX` before
  `AluLongAsync`, `IsScriptedMoveToStatus` and the `0x4200` size-3 check before `SingleOperand`.
- **The devices cache their logs** (`_busLog` on the System Control Unit with a one-pass `NextEvent` and a
  one-channel `WaitFor(next, Wires.Bus, _busSeq)`; `_groupLog`/`_deLog`/`_mdLog` on Video;
  `_selectLog`/`_deLog`/`_sintLog`/`_fdintLog` on Timers and events).

Six alternating Release pairs, `boot --frames 1400`, `frame_n = 936`, A = `#168`'s tree, B = this one,
`loadavg` 0.79–0.96:

| Pair | Order | `#168` overall / desktop | `#169` overall / desktop | Δ overall | load |
|---|---|---:|---:|---:|---:|
| 1 | AB | 6.75 / 7.10 ms | 5.64 / 5.93 ms | 1.11 | 0.79 |
| 2 | BA | 6.37 / 6.55 ms | 5.56 / 5.78 ms | 0.81 | 0.83 |
| 3 | AB | 6.35 / 6.69 ms | 5.55 / 5.99 ms | 0.80 | 0.93 |
| 4 | BA | 6.22 / 6.39 ms | 5.69 / 5.85 ms | 0.53 | 0.94 |
| 5 | AB | 6.47 / 6.64 ms | 5.54 / 5.67 ms | 0.93 | 0.95 |
| 6 | BA | 6.62 / 7.11 ms | 5.62 / 6.00 ms | 1.00 | 0.96 |
| **mean** | **6/6** | **6.46 / 6.75 ms** | **5.60 / 5.87 ms** | **0.86 / 0.88** | — |

**The whole campaign, end to end**, on the same protocol (`boot --frames 1400`, `frame_n = 936`, six
alternating pairs each, `main`'s machine code at `9838541` as the parent):

| | overall | desktop | alloc / frame | GC / frame |
|---|---:|---:|---:|---:|
| `main` (`9838541`, `--ring` guarded) | 10.86 ms | 12.03 ms | 10.56 MB | 0.16 ms |
| `#168` (SimTask + engine fast paths) | 6.46 ms | 6.88 ms | 0.00 MB | 0.00 ms |
| `#169` (CPU depth + device logs) | **5.60 ms** | **5.87 ms** | **0.00 MB** | **0.00 ms** |

That is **1.94× a whole run and 2.05× on the desktop**, with the steady state at 5.6 ms of the 20 ms frame
and ~14.4 ms of headroom for the Blitter, the DMA sound and the host's rendering.

### Inertness and the witnesses

- Debug 1400-frame folds byte-identical to `main`: `78e5823b…` / `040b1316…`, desktop 787, 6 203 510
  instructions, 14 730 748 bus cycles, `pops_per_frame` 39 077.2.
- MAME corpus, Debug: **317,500 / 317,500 passed, 0 failed**.
- `check-scu-trace` and `check-mfp-trace`: PASS (both are gate rows).
- Gate: **998 ok, 0 FAIL**, `PASS`.

### The bar moves to 6 ms

`BudgetMs` (harness), `G8_BUDGET` (`cpu-shape-check.sh`) and the G8 row's text (`validate.sh`, which now
reads `frame_budget_ms` from the run rather than spelling the number again) go 12 → 6 on the owner's
instruction of 2026-12-04 (`#167` Decision 4c). The gate's own G8 reads **5.73 ms**, so the row is green
with ~0.4–0.5 ms of margin: it is a steady-state measure and a loaded host still reds it for byte-identical
code, exactly as it did at 12.

## 31. The measures from zero (#65, 2026-12-28): 111 422 wakes a frame, 12.48 ms of chips, and a boot that is mostly one polling loop

#65's 2026-12-28 orientation made this the ticket's work: *every measure from zero, now that the machine
is fully implemented — and a workload that boots and plays a disk, not only a boot to the TOS desktop.*
§15–§30 were taken before the beam-raster tube, the blitter, the sound path and the IKDC instrument
existed, on a machine whose workload stopped at the desktop and under a 6 ms bar; the bar is 11.50 ms
(#467), the tree is `main` at `faadfc2f` (`src/TheST.Machine` ls-tree `1cfd9ee2f836…`, unchanged by this
ticket) and the workload now has a second clock (§31.5). Every number below is taken on that tree on
2026-12-28, on this WSL host (12th Gen Intel Core i7-12700H, 20 cores, shared: sibling sessions were
booting harnesses through the session, `loadavg` 2.0–8.0 unless a line says otherwise).

### 31.1 The instrument, and why its counts are quotable

A scratch copy of the tree (`/opt/data/cache/scratch-65/st-census`, outside the checkout, as §18's was):
`WakeCensus.cs` plus one call at each of the engine's three resume sites (`ExecuteDate`,
`ExecuteImmediate`, `Execute(QueuedResume)`). Per chip it counts:

- **origin** by call site: a held date (#40, no pop) or a wire/own-write pop (`awaited_writes` is 0.0 on
  both workloads, so every non-date wake is a wire wake);
- **work**: a delta of the chip's own work counters across its continuation — CPU bus cycles +
  instructions; SCU bus answers + group deliveries + events + line ends + bus faults + register writes +
  the bus-assertion acknowledgements `ConsumeBusRecords` takes; Video groups processed + pixels emitted +
  word loads + reloads + palette replays; Timers A/B/C expiries + DE counts + IRQ assertions + register
  writes + TAI edges + executed acknowledges; Sound reads/writes + block completions + samples drained +
  request edges + words latched + envelope steps + tone toggles; Controllers columns scanned + bytes +
  stick/pointer events; ACIA reads/writes; Blitter accesses/grants/transfers; Disk reads/writes/bursts.
  A delta of zero is a wake that **found no work** by the chip's own counters.

**It is inert, and the folds say so.** Debug, 1400 frames, with the counters in (`ST_CENSUS_MODE=count`):
`run.digest` **`82335cea…`** (58 633 305 words), `run.stream` **`8c4f675e…`**, the desktop executed at
**1121**, `pops_per_frame` **68 251.5**, and every machine counter identical to the clean Release boot
(`instructions` 17 103 054, `bus_cycles` 40 487 532, `groups` 5 601 863, `queue_pops` 95 552 168,
`read_suspensions` 115 085 355, `subscriptions` 158 186 079, `stale_wakes` 126 844). The counter build
is not timing-inert — its frame reads 12.85 ms against the clean 12.42 ms — so no frame mean is quoted
from it; the **shares and counts** are the finding, exactly as §18 said.

### 31.2 The three buckets per chip (Release, 1400 frames / 1 399 timed, per frame)

| chip | resumes a frame | by a wire | by a date | did work | **found no work** | of which — the work unit |
|---|---:|---:|---:|---:|---:|---|
| CPU | **36 980.3** | 29 015.5 | 7 964.9 | 32 881.9 | **4 098.4** (11.1 %) | 28 919.7 bus cycles, 12 216.5 instructions |
| SystemControlUnit | **67 386.6** | 32 952.3 | 34 434.4 | 63 273.4 | **4 113.2** (6.1 %) | 28 919.7 bus answers, 4 001.3 groups, 8 923.8 beam events |
| Video | **4 401.5** | 4 001.3 | 400.1 | 4 201.4 | **200.1** (4.5 %) | 4 001.3 group chunks processed, each with its 16 pixels |
| TimersAndEvents | **2 195.8** | 2 191.8 | 4.0 | 204.1 | **1 991.7** (90.7 %) | 4.0 Timer C expiries, 200.1 DE counts |
| Controllers | 455.3 | 0.0 | 455.3 | 455.3 | 0 | 455.3 column scans |
| Sound | 1.0 | 0.0 | 1.0 | 1.0 | 0 | 1 frame-end block a frame |
| Blitter | 1.5 | 0.9 | 0.6 | 0.6 | 0.9 | 0.6 bus accesses (8 transfers in the run) |
| U201 ACIA | 0.1 | 0.0 | 0.1 | 0 | 0.1 | — |
| Disk (DMA/FDC chip) | 0.03 | 0.02 | 0.003 | 0 | 0.03 | — |
| **the machine** | **111 422.1** | **68 161.8** | **43 260.3** | **101 017.8** | **10 404.4** (9.3 %) | |

**It reconciles against the engine's own counters, before any ratio is quoted.** `pops_per_frame`
68 251.5 = 68 161.8 wire wakes + 89.7 stale wakes (`stale_wakes_per_frame` 90.6) — a wire wake is a pop,
and a stale pop is not a resume. The 43 260.3 held-date wakes are in no pop counter at all. And
`read_suspensions` (82 203.8 a frame) is a *different* counter (every dated read + subscription), not
the resume count — the traps of §48/§20 hold.

What moved against §18: the CPU's wake count is 2.6× its 14 408.8 (a bus cycle now crosses 1.28 wakes
instead of 1, and the boot issues 28 919.7 bus cycles a frame, not 14 227), the SCU's 67 386.6 is 1.8×
its 38 001.7 (the tube's groups on the same wire), Video's 4 401.5 is 1.1× its 3 994.5, and the Timers
chip's **6 008.7 Timer D expiries are gone** (#63), leaving 2 195.8 wakes of which 1 800 are the
MFPCS re-arms §31.4 names.

### 31.3 What a wake costs, and the machinery-versus-work split

Three alternating runs each of two modes, Release, 1400 frames: `mach` places one `Stopwatch.GetTimestamp`
pair around the engine's dispatch and one around the continuation; `null` is one bare pair per resume in
the same binary. Rent of a pair in situ: **17.03 ns** (median of 17.03 / 16.60 / 17.58). Every figure
below has one pair subtracted from each interval. "Machinery" is `DropDate`/`Disarm`, the clock write,
the debug hooks and the continuation's structure; "body" is the continuation itself — the coroutine's
step plus the chip's own code, which this bracket cannot split.

| chip | resumes a frame | ns a wake | **ms a frame** | share | machinery ns | body ns |
|---|---:|---:|---:|---:|---:|---:|
| CPU | 36 980.3 | **171.2** | **6.33** | 50.7 % | 2.9 | 168.3 |
| SystemControlUnit | 67 386.6 | **76.1** | **5.13** | 41.1 % | 2.7 | 73.4 |
| Video | 4 401.5 | **143.2** | **0.63** | 5.0 % | 2.9 | 140.3 |
| TimersAndEvents | 2 195.8 | **118.1** | **0.26** | 2.1 % | 3.1 | 115.0 |
| Controllers | 455.3 | 219.3 | 0.10 | 0.8 % | 2.9 | 216.4 |
| Sound | 1.0 | 17 722.9 | 0.02 | 0.1 % | 8.6 | 17 714.3 |
| **the chips** | **111 422.1** | | **12.48** | **100 %** | **0.31** | **12.16** |

The three bracketed series (CPU body 185.34 / 194.53 / 183.95 ns; SCU 90.42 / 93.05 / 90.96; Video
157.29 / 157.12 / 153.50; Timers 132.07 / 131.28 / 120.42; machinery 19.76–20.84 ns before the 17.03 ns
rent) are a spread of ±6 %, the box's own; the median is the number. **Closure: 12.48 ms of chips
against the clean Release boot's 12.42 ms** (`frame_n` 1 399, `loadavg` 4.04, same host — `frame_budget_ms`
11.50); the unnamed rest (the drain's switch and pick, the dequeue, the prologue, GC at 0.00 ms) sits
inside that 0.06 ms and the host's spread, as §22's 0.01 ms closure did.

- **The engine's resume path is 2.7–3.1 ns a wake, 0.31 ms of the frame (2.5 %)** — the §18 bracket's
  8–18 ns under `ValueTask` is gone with `SimTask` (#168): a resume is a struct continuation call.
- **Allocation is 0.00 MB a frame and GC 0.00 ms a frame** (clean Release; §29's landing). There is no
  allocation lever left to price.
- **Video is 5.0 % of the chips' bill**, up from 3.2 % in §18: the tube paints its pixels inside the
  chip's own continuation (4 001.3 groups a frame, 140.3 ns a body wake against §18's 133.3 under the
  old geometry, on a machine whose groups now carry a per-pixel raster).
- **The Timers chip is 0.26 ms but 90.7 % of its wakes find no work** — the MFPCS re-arm wakes of §31.4.

### 31.4 The workload, found beside the bill: a desktop boot spends 20.7 s of its 28 s polling GPIP

The census's MFP register histogram has one entry that dominates everything: **2 515 373 guest reads of
register 1, GPIP (`$FFFA01`) in 1 400 frames — 1 796.7 a frame**. The first reads show the loop's own
cadence: after frame 18.6 a read every **264 ticks (8.25 µs)** for the rest of the run; 2 515 373 × 264
ticks = 664 M ticks = **20.7 s of the boot's 28 s emulated time**. It is EmuTOS 1.4's empty-drive
timeout loop (`bios/mfp.c` `timeout_gpip`: `while (hz_200 < next) if ((mfp->gpip & 0x20) == 0) return 0;`),
and at 8–10 instructions a pass the loop's ~1 258 000 passes are **about 10–12 M of the run's 17.1 M
instructions (≈2/3)**. The run's own `waits=` line names the same three empty-drive probes
(`f328-577@e0a2b6/5005ms`, `f638-880@e0a2c0/4865ms`, `f170-275@e13ca2/2120ms`, …).

Two consequences for how the boot's G8 row is read:

- **The Timers chip wakes once per one of those reads.** Every MFP access writes one `MFPCS` crossing
  (one record per access, design's own rule), so the Timers chip gets **1 800 register-select records a
  frame** and wakes for each — to re-arm the same deadlines, because a GPIP *read* moves none. Of its
  2 195.8 wakes a frame, 1 991.7 find no work, and their share of its 118.1 ns wake is **0.23 ms a
  frame**. §18 met the same record at 206.2 a frame; the 1 800 is this loop.
- **An idle boot is an idle loop, not an idle machine.** The desktop boot's frame is ~20 % real desktop
  and ~74 % a tight poll on a 200 Hz tick; that is the guest's own behaviour (a real ST does the same
  with an empty drive), but it means the boot says little about a machine under a workload that plays
  a disk — which is what the second clock in §31.5 is for. With the disk mounted the same poll drops
  to 1 034 944 reads / 2 600 frames = **398 a frame**, and the Timers chip to 804 wakes a frame.

### 31.5 The second clock: a workload that plays a disk

`boot` gained the `keys` verb's raw schedule on the frame clock (`--scancode`, `--stick` — parsed by the
same `RawInjection`, posted at the same boundary, never `--inject`), a frame-price window (`--window
NAME:FROM:TO`, the harness's own timing loop, the warm-up frame excluded as G8 excludes it), and a
frame-boundary peek (`--peek-at FRAME:ADDR:LEN`); `check-play` runs the S4 start schedule on the owner's
Rick Dangerous image (never in the tree, ADR 0010 §4: a documented skip without it, and a skipped row in
`validate.sh` under `PLAY_DISK`). Schedule: `0x14` (T) 1300–1301, `0x39` (Space) 1600–1601, trigger
`0x80` held 1700–2100, right `0x08` held 2200–2225; 2 600 frames; four windows: **boot 1–1300, title
1301–1700, briefing 1701–2100, play 2101–2600**. The desktop boot stays G8's row — the play windows are
reported, never gated.

`check-play --floppy <disk>` PASS (Release, 2026-12-28, 1 m 18 s): both runs exit 2 (the guest is the
game, never the AES desk), 8 schedule postings, and the guest's own words at the boundaries: f1701
`0x3C33E` = `0008 008b` (`level_load`'s start position), f2230 = `0022 008b` (the right hold moved the
player from 0x0008 to 0x0022), f2600 `0x3D172` = `0000` (`current_level` 0 — the first level is the play
level), `0x3C33A` = `0001` (the player entity — the play loop, not the title), `0x3C340` = `008b 0100`.
Two runs of the schedule read identical `--peek-at` rows.

| window | run A | run B | frames |
|---|---:|---:|---:|
| boot 1–1300 | 13.20 ms | 14.23 ms | 1 299 (warm-up excluded) |
| title 1301–1700 | 16.01 | 15.50 | 400 |
| briefing 1701–2100 | 15.20 | 16.86 | 400 |
| **play 2101–2600** | **16.72** | **15.88** | 500 |

(Release, shared box, `loadavg` 4.9–6.4; an earlier boot at `loadavg` 6.4 read 15.34 / 19.03 / 26.20 /
24.61. The windows are the host's numbers and move with its load — reported, never gated.)

The same workload through the census (Release, 2 600 frames, 0.00 MB allocated a frame): **109 532
resumes a frame** — CPU 36 619.8, SCU 67 243.0, Video 4 400.8, Timers 804.2, Controllers 455.3 — 66 961.2
pops a frame, `frame_mean_ms` 12.06 over 2 599 frames. It is priced **in the same chips as the desktop
boot**: the play window is not a second machine, it is the same machine doing the game's two-frame pass
instead of EmuTOS's tick poll.

### 31.6 The ladder, re-priced

| lever | old price (§15–§30) | today | what settles it |
|---|---|---|---|
| **L1** runtime async | 3.72 ms, landed then superseded by `SimTask` (#168) | gone; alloc 0.00 MB/frame, GC 0.00 ms | closed |
| **L2** pooled boxes | subsumed by `SimTask` (no boxes exist) | alloc 0.00 MB/frame | closed |
| **L3** fold the instruction layer into one dispatch | ~375 ns a cycle ≈ 5.3 ms (ADR 0009 decision) | the CPU runs **1.28 wakes a bus cycle** (36 980.3 / 28 919.7; 1.42 resumes a cycle in the bench) — one dispatch removes the extra 0.28–0.42 a cycle = 8 100–12 150 wakes a frame = **1.4–2.1 ms** at 171.2 ns a wake; the coroutine frame that is not a suspension (bench B−C, §31.7) is 8–18 ns a cycle = **0.23–0.52 ms** | one line, no build: the prize shrank 2.5–4× with #62/#169; still an ADR 0009 decision |
| **L4** the memory leaf (#42) | 0.16 ms, measured no | unchanged; permission (ADR 0008 §7 condition 5) untouched | closed |
| **L5** Timer D (#63) | 6 008.7 expiries a frame, 0.52 ms | landed: 4.0 expiries a frame (Timer C only) | closed |
| **L6** the residual | "never decomposed" (24 450 `ApplyWrite`, 36 007 instants) | the engine's resume path is **2.7–3.1 ns a wake = 0.31 ms**; the chips' 12.48 ms closes on the clean 12.42 ms, so the rest (switch, pick, dequeue, prologue, GC) is ≤ ~0.1 ms | closed as a question — there is no second residual to file |
| **new: the Timers MFPCS re-arm wake** | not on the old ladder | **1 800 of 2 195.8 wakes a frame; the 1 991.7 that find no work cost 0.23 ms** — a GPIP *read* moves no deadline, yet wakes the chip to re-arm | a guard (wake on a write or on a moved deadline) is 0.23 ms and a stream question (a removed wake renumbers arrivals, #44's precedent); filed on this ledger, not built |
| **new: the tube** | not on the old ladder | Video 0.63 ms = **5.0 %** of the chips (3.2 % in §18), 4 001.3 groups a frame, 140.3 ns a body wake; the play workload prices the same line | no lever inside it: one group one wake (`GroupsProcessed` = resumes) |
| **new: the sound render** | not on the old ladder | 1 wake a frame, 17.7 µs = **0.02 ms** a frame | not a lever today; it would be one if the mixer or PSG work per frame grew |
| **new: the workload's own polling** | — | the boot's 20.7 s of 28 s in `timeout_gpip`; mounting the disk takes the GPIP poll from 1 797 to 398 reads a frame and the Timers chip from 2 196 to 804 wakes | a workload ruling, not a machine lever: a second clock that plays (§31.5) |

**The budget is the owner's word and this ticket did not move it** (11.50 ms, #467): today's clean
Release boot reads 12.42 ms at `loadavg` 4.04 on this shared box (the brief's 12.5 with a session
running; the closing sweep's quiet reading was ~11.1) — a host figure, not a machine verdict.

### 31.7 §15's per-cycle split, re-taken on today's core

`tools/cpu-dissection` needed one fix before it could replay a current boot (§"found beside"): its
`AppendAnswer` wrote the Answer record before the MD record, the reverse of what the System Control Unit
writes at one instant (#467) and of what `EndCycle`'s `ReadAnswerWord` reads. With MD appended first
(`6cc02784`) a fresh trace replays: `check` — **300 000 cycles, 158 076 instructions, pc `e0cdc2`, sr
2300, d0 `0001049a`, a7 `00000f16`, A/D resumes 425 377 (1.42 a bus cycle), B/C 0, `same_work yes`**.
(The trace: `boot --frames 120` Debug with a temporary `DissectCapture`, 3.7 M cycles captured, the
first 300 000 kept — a replay must start at cycle 0.) The capture and the scratch copies stay outside
the checkout.

`gen.py` (Sync + Folded) and a Release build of the bench on today's CPU sources, then `bench` with
alternating passes — three 8-pass series at `loadavg` ~4 and one 16-pass series at `loadavg` 8 (sibling
harness boots were running through the session):

| series | passes | A (suspend) | B (answer inline) | C (no async) | **A − B (suspension)** | **B − C (async frame)** |
|---|---:|---:|---:|---:|---:|---:|
| 1 (load 4.0) | 8 | 242.7 ns/cy | 109.8 | 101.5 | **132.9** (paired 127.1) | **8.3** (paired 18.4) |
| 2 (load 4.0) | 8 | 275.4 | 127.1 | 106.9 | **148.3** (paired 142.2) | **20.1** (paired 15.3) |
| 3 (load 4.0) | 8 | 423.4 | 210.9 | 199.0 | **212.6** (paired 229.1) | **11.9** (paired 7.9) |
| 4 (load 8.0) | 16 | 335.8 | 155.3 | 116.8 | **180.5** (paired 166.1) | **38.5** (paired 34.6) |

(Each figure is the median of the passes' ms × 10⁶ / 300 000 cycles; the paired column is the median of
the per-pass differences, which is the protocol's own datum.) §15's pre-`SimTask` split was suspension
**421 ns**, state machine **42.7 ns**, work **40.8 ns** a bus cycle; today the suspension is **133–213 ns** a cycle across the three load-4 series (181 at load 8), the
async frame with the answer inline **~8–20 ns** (38 at load 8), and the no-async variant's
own work (C) reads **101–107 ns** a cycle on this host and load (against 40.8 in §15 — the core's own
work has grown with the 4-clock answer grid and the full die, and the absolute moves with the host's
load: 199 ns/cycle at load 8). The census is the arbiter for the frame's own bill (171 ns a wake,
1.28 wakes a cycle = 219 ns a cycle); the bench's split says where inside a cycle it sits.

### 31.8 Inertness and the bar (this ticket lands tools and docs only)

- `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` = **`1cfd9ee2f836…`**, identical on `origin/main`
  and on this branch; `git diff origin/main HEAD -- src` is empty; the branch touches
  `tools/validation-harness/*`, `tools/cpu-dissection/Engine.cs` and `scripts/validate.sh` only.
- The folds are the bar's: Debug 1400 frames on this branch's machine code (census build, proved inert
  above) reproduces `82335cea…` / `8c4f675e…`, desktop 1121; the clean boot's counters are the clean
  Release boot's to the digit (§31.1).
- `scripts/validate.sh` on the branch: see the record (`the-st-65-after-measures-refresh.md`) — G8's row
  is quoted there with the host, cores and `loadavg`, and `check-blitter` still reads 106.

### 31.9 Found beside the ticket

- **`cpu-dissection`'s replay order — fixed in `6cc02784`**: `AppendAnswer` wrote Answer before MD;
  the machine (#467) writes MD then Answer and `EndCycle` reads the MD immediately before the answer.
  Answer-first replayed the previous cycle's word and diverged at cycle 4 of a current trace.
- **Named only, not filed**: `Chips/Disk.cs` and `Chips/Floppy.cs` both construct with the chip name
  `"Disk"` (two chips answer to one name in a census); and `Sound.Run` is `async ValueTask` — the one
  remaining compiler-state-machine coroutine after #168 (1 wake a frame, 17.7 µs). Neither moves a
  reading; a two-line rename and a `SimTask` swap if a sweep asks.


## 32. Timer D back on the wake list (#738): the gated design costs ~0.1 ms a frame, the always-armed model 0.80

The owner lifted ADR 0013 §4's "Timer D stays arithmetic" ruling on 2026-12-31. Two shapes were built and
measured on the same ticket:

1. **Always armed** (commit `42af7ee2`): Timer D's expiry was a date every period, as Timer C's is. EmuTOS
   programs `TCDCR 0x51` / `TDDR 2`, so the model expired **8 524 341 times in 1 400 frames = 6 088.8 a
   frame** and the boot paid **+0.80 ms overall / +0.70 ms desktop, 6/6 pairs** (base 7.77/6.95 → 8.56/7.65;
   131 ns an expiry against the 0.72 ms wake-only floor), with batches +7 964 697, subscriptions +30 444 a
   frame, anchors overwritten +8 520 261 and the Debug frame 94.67 → 100.81 ms. That is the price of
   waking for a timer whose pending bit cannot latch: `SetPending` returns on a disabled channel.
2. **Gated — the owner's ruling the same day, and the branch's final shape**: the expiry is a date **only
   while source 4 is enabled** (`IERB` bit 4); while disabled the counter's rollovers are closed-form
   arithmetic at the accesses that see them (`CatchUpTimerD`: a `TDDR` read/write, `TCDCR`, `IERB`), with no
   wake, anchor or pending bit; enabling source 4 arms the next expiry from the current phase. `TDDR` stays
   live at the `DS` edge either way.

**The gated measurement.** `timer_d=` in the 1 400-frame boot is **167**, not 8 524 341: EmuTOS 1.4 briefly
enables source 4 in its early init (a ~17 000-tick window; the trace's first divergence is frame 12), so the
guest genuinely takes 167 Timer D interrupts and nothing else wakes. Six adjacent alternating Release pairs
(`boot --frames 1400`, `loadavg` 0.44–1.00, n 1399, alloc 0.00 both sides, pops 68 251.5 → 68 249.9):

| pair | base overall | gated overall | base desktop | gated desktop | cost overall | cost desktop |
|---|---:|---:|---:|---:|---:|---:|
| 1 AB | 7.72 | 7.72 | 6.92 | 6.67 | 0.00 | −0.25 |
| 2 BA | 7.82 | 7.86 | 7.03 | 6.92 | +0.04 | −0.11 |
| 3 AB | 7.72 | 7.80 | 6.89 | 6.86 | +0.08 | −0.03 |
| 4 BA | 7.60 | 7.73 | 6.82 | 6.90 | +0.13 | +0.08 |
| 5 AB | 7.68 | 7.92 | 6.84 | 7.05 | +0.24 | +0.21 |
| 6 BA | 7.72 | 7.84 | 7.02 | 6.89 | +0.12 | −0.13 |
| **mean** | **7.71** | **7.81** | **6.92** | **6.88** | **+0.10** | **−0.04** |

The gated design is within the pair's noise band around zero and ~0.7 ms cheaper than the always-armed
model. The guest path itself moved the same way in both designs (instructions 17 103 054 → 17 100 107,
pops 68 251.5 → 68 249.9, desktop still 1121): the 167 Timer D interrupts EmuTOS enables for itself. What
the arithmetic reading ("6 089 expiries × 118 ns = 0.72 ms") could not see is still what the pair counted on
the always-armed build: the chip's re-entry in a denser regime, the anchors and the batches a 104-tick date
splits — which is why the gated shape, not a re-priced multiplication, is what the boot can afford.

**Folds (moved by the guest's 167 interrupts; the always-armed build's extra records are gone).** Colour
`82335cea…` / `8c4f675e…`, desktop 1121 → **`b89e6db9…` / `07382306…`**, desktop 1121, pops 68 249.9,
batches 58 630 683, instructions 17 100 107, bus cycles 40 486 928. Mono `12c25539…` / `7ab87ff8…`, desktop
1191 → **`6683cf56…` / `9be8d6ec…`**, desktop 1191, pops 73 449.0, batches 65 010 742, instructions
17 796 652, bus cycles 42 168 815. Both desktops unchanged. **The owner blessed the pair on 2027-01-01**
(*"bless the pair and merge"*) and the constants are applied in `scripts/cpu-shape-check.sh`; the gates
were not re-run after the bless at the owner's word.

**Trace goldens.** `check-mfp-trace` scripted unchanged (`53565343…`, 5 225 lines, 4 840 wakes); boot
re-blessed `--boot-only` **218 905 → 219 062 wakes**, `3837fd09…` → `32cb303e…` (agreed to frame 6, first
moved at 12). `check-scu-trace` scripted unchanged (`ceb186d6…`, 29 807 lines); boot re-blessed `--boot-only`
**7 134 840 → 7 135 545 wakes**, `db10fffa…` → `912f83e3…`.

**Witnesses.** `check-timers-interrupts` **67 ok / 0 Timer D notes** (was 59 / 3): the live `TDDR` row, the
`CheckIntervalExpiry("D")` source-4 row, the CPU vector `$44` row, the D twins for restart/armed
write/stop-restart/reset, and `TheDisabledTimerD` — no expiry, no pending, no date and no anchor while
disabled (past ~9 silent periods), the preserved count is the live remainder (1–3, not the reload 4), and
enabling source 4 arms the next expiry from the phase and sets pending bit 4. `check-mfp-corners` **23 ok**
(was 15): `ArmedWriteD`, `TheLatchD`. **Speedball 2** reaches its intro under EmuTOS 1.4 (`final.ppm`
sha256 `bc00805f…a7006`) and TOS 1.62 (`6340cce7…`). **Spectrum 512** (v1.01, sha256 `1a6a7c18…`, the
#693 handle; P1-patched disk, sha256 `caefdd35…`) reaches its Timer D handler and its **editor** under
EmuTOS 1.4: clicks `800:33:44:d`, `1000:310:128`, `1100:310:128`, `1300:55:88:d`; at frame 3000
`timer_d=1262` (1 095 expiries after the launch), `pc 0206cc`, `IERB=$70`, `ISRB=$10`, the Spectrum 512
menus on the tube. The unpatched disk still panics under EmuTOS because of C1 (#693), and the TOS 1.62
click route was not tuned past the A: window.

## 33. The second clock priced by ablation (#65): a reference disk, 17 runs, and the STE sound channel at 2.8 ms of 11.0

§31 took the desktop boot's bill (12.42 ms then, 7.76 ms on this tree) and §31.5 the play windows of the
owner's game (15–27 ms, the image never in the tree). Neither said what one *component* costs against
another on one guest: the boot is EmuTOS's own work and the game is un-ablatable. This section adds that
guest: a fixture disk the tree can regenerate, whose program is assembled here and can be re-assembled
with any one block left out.

### 33.1 The workload: `scripts/make-reference-disk.py`

A 720 KB, 80 × 2 × 9 FAT12 floppy with a root `REFER.PRG` (5.7 KB text, emitted by a ~200-line 68000
assembler inside the script) and `REFER.DAT` (4 KB of pattern). Started from the desktop with
`boot --pexec 1140:A:\REFER.PRG` (the #719 door). The guest's register use is a6 = its own variables
block; its setup runs once and its loop is keyed on `_frclock` ($466): one pass per frame does

| block | what one frame does | setup or loop |
|---|---|---|
| `timerb` | MFP Timer B, delay mode, TBCR /100, TBDR 49 → ~500 Hz, own handler on vector $48, `ISRA`/`IPRA` cleared: 10 interrupts a frame | setup + 10 handler entries a frame |
| `ym` | YM2149 tone A enabled (R7 = $7E — port A's drive/side latch stays an output, or the floppy's drive select never reaches the pins); tone A's period pair rewritten every frame | setup + 4 register writes a frame |
| `dma` | STE DMA sound: SAMPMOD $82 (mono, 12 517 Hz), SCNTL 3 (enable + repeat), a 4 KB square-wave buffer looped | setup, then the channel plays |
| `disk` | GEMDOS Fopen, then Fread(handle, 512, buf) every fourth frame (TOS's own FDC path, DMA bursts, the FDC interrupt) | 1 call + 4 frames |
| `palette` | 16 palette entries rotated by (frames & 15) through a doubled table | 16 word writes a frame |
| `blit` | two blits through U101: a 16 × 8 word copy (LOP 3, 128 words, 256 accesses' worth of reads) and a 40 × 4 word fill (LOP 0, 160 words), `tas $FF8A3C` polled between them | 2 blits / 288 words / 304 accesses a frame |
| `compute` | 1 200 rounds of `add`/`sub`/`dbra` over a scratch long (9 instructions a round) | 10 800 instructions a frame |

Two things had to be right before any number was worth taking. `--keep-frames`, or `boot` breaks 150
frames after the desktop settles and the guest has not started. And the guest writes **witnesses**: the
progress words at `$F000 + 4n` (0 entry, 1 timer, 2 YM, 3 DMA, 4 Fopen, 5 before the loop), the Fopen
handle at `$F080` ($0000 0006) and the Fread result at `$F084` ($0000 0200). `--peek F000:20 --peek
F080:8` reads them; a row whose witnesses are missing is a guest that crashed, not a fast frame. The
instruction, pop and subscription counts are identical run to run, so they are the structural witnesses
the host times cannot be.

**Found making it, for the record.** (1) `$FF8201/03/05` are write-only: the first version read the
screen base from them, got $00FFFF0F, and the blits wrote to 0x00FFxxxx — over low memory and the DMA
chip's buffers. The FDC then lost bytes (`disk_fdc_lost` 12 500, `disk_dropouts` 782), GEMDOS timed out
on the Fread, its "drive A not responding" alert could not be drawn because the AES was blocked in
`Pexec(0)`, and the machine sat in the alert. Reading `_v_bas_ad` ($44E) instead fixes it. (2) R7's bit 6
is port A's direction: a mixer value of $3E clears it, the ROM's `set_psg_porta` latch no longer reaches
the pins, drive A is deselected and the same GEMDOS timeout follows. Both are guest bugs, both cost hours.

> **Corrected 2027-01-02 (#741, #740, #742).** Re-measured with the read guest on HEAD: the base
> bytes are **latches** — the model answers `$FF8201` = `$0F`, `$FF8203` = `$80` for base `$0F8000`
> (`$FF8205` = the counter's high byte `$0F`); the `$00`/`$FF`/`$0F` reading above does not
> reproduce (Hatari and Steem both read the stored latch back too — `design/video.md` §4's
> 2027-01-02 note). `$44E` stays the fixture's route because TOS's own shadow is portable, not
> because the register is write-only. The alert's outcome is also measured now: the machine is not
> blocked in a deadlock by the emulator — under `--pexec` EmuTOS's `fq()` spins on the AES's null
> `rlr` (a VBL-interrupt context a real ST never calls Pexec from), while a desktop-launched child
> shows the same alert and waits in the AES's normal event loop (`design/disk-path.md` §5.3).

### 33.2 The matrix: 17 runs, frames 1400–2400, Release, loadavg 1.0–1.4

`scripts/measure-reference.py` (one run → one JSON line: the window mean, the process's CPU seconds via
`rusage` beside the Stopwatch mean, and every `run.state` counter) and `scripts/ablate-reference.py`
(`--skip` is the ablation switch: the guest is re-assembled without the named blocks). `--skip` is a
study switch, not a mode of the workload.

| row | window ms | cpu ms/frame | instructions | pops/f | subscriptions/f | interrupts | blitter words | FDC cmds |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `floor` (no blocks — the `_frclock` spin) | 7.76 | 6.63 | 21 609 702 | 59 562.1 | 97 026.1 | 12 177 | 880 | 36 |
| `only disk` | 7.63 | 6.60 | 21 774 638 | 59 504.0 | 98 011.4 | 12 177 | 880 | 56 |
| `only timerb` | 7.77 | 6.64 | 21 532 063 | 59 578.6 | 97 163.9 | 23 593 | 880 | 36 |
| `only palette` | 7.73 | 6.67 | 21 631 570 | 59 562.9 | 96 925.2 | 12 177 | 880 | 36 |
| `only ym` | 7.88 | 6.75 | 21 608 483 | 59 557.5 | 97 076.8 | 12 177 | 880 | 36 |
| `only blit` | 7.99 | 6.87 | 21 496 544 | 59 453.5 | 97 276.0 | 12 177 | 328 048 | 36 |
| `only compute` | 8.05 | 6.79 | 25 181 355 | 58 052.1 | 93 648.7 | 12 177 | 880 | 36 |
| **`only dma`** | **10.50** | **7.97** | 21 611 976 | 59 917.5 | **137 511.6** | 12 177 | 880 | 36 |
| `minus disk` | 10.62 | 8.00 | 24 993 328 | 58 332.3 | 132 384.9 | 23 483 | 324 880 | 38 |
| `minus timerb` | 10.59 | 7.99 | 25 031 612 | 58 347.6 | 133 146.8 | 12 177 | 306 736 | 58 |
| `minus palette` | 10.65 | 8.05 | 24 932 337 | 58 363.3 | 133 158.5 | 23 483 | 306 736 | 58 |
| `minus ym` | 10.65 | 8.07 | 24 961 210 | 58 367.7 | 133 464.5 | 23 593 | 309 616 | 56 |
| `minus blit` | 10.70 | 8.05 | 25 067 146 | 58 454.5 | 133 465.2 | 23 593 | 880 | 56 |
| `minus compute` | 10.39 | 7.88 | 21 624 293 | 59 763.8 | 137 741.4 | 23 483 | 307 024 | 58 |
| **`minus dma`** | **8.18** | **6.89** | 24 950 604 | 58 012.1 | **94 918.4** | 23 483 | 306 736 | 58 |
| `full` (two runs) | 11.29 / 10.80 | 8.44 / 8.11 | **24 950 568** | **58 364.8** | **133 157.6** | 23 483 | 306 736 | 58 |

**The reading.** The guest's frame costs **11.0 ms** — 34 ns an emulated cycle over the frame's 320 000.
Its `floor` (`the guest's spin`, 7.76 ms) is the desktop boot's own row to the hundredth, so **24 ns a
cycle is the machine's price with the guest asking for nothing** (EmuTOS's idle loop, the tube's raster,
the SCU answering the CPU, the timers): the workload's own work is the 3.2 ms above it.

Leaving one block out prices it by contrast, net of the spin it displaces:

| block | leave-one-out | only-this block (vs floor) |
|---|---:|---:|
| **STE DMA sound** | **−2.85 ms** | **+2.74 ms** |
| compute (10 800 instructions a frame) | −0.61 | +0.29 |
| Timer B (10 interrupts a frame) | −0.41 | +0.01 |
| disk (Fread every 4th frame) | −0.38 | −0.13 |
| palette (16 word writes a frame) | −0.35 | −0.03 |
| YM (4 register writes a frame) | −0.35 | +0.12 |
| blit (288 words / 304 accesses a frame) | −0.30 | +0.23 |

**The caveat the spin forces.** The guest polls `_frclock`: whatever cycles its work leaves it burns in a
four-instruction spin, which is cheap per cycle but not free (the `floor` is that spin). So a
leave-one-out delta is the block's cost **minus** the spin it displaces — and the six small deltas sum
to 2.4 ms against `full − floor` = 3.24 ms because each removal also changes how many cycles the spin
gets. `only-X` is the other side of the same coin: with X alone the guest's work is still ~0.01–0.3 ms
because the spin takes the rest. A guest cannot yield the CPU on an ST without the supervisor, so this is
the shape of every measurement on a single-tasking 68000; the `cpu ms/frame` column (the process's own
CPU seconds, immune to the box's load) tells the same story to ±0.15 ms.

### 33.3 The STE sound channel: 2.8 ms of the 11.0, and where in it

The sound channel alone is **40 486 subscriptions a frame** more than the floor (`only dma` 137 511.6 vs
97 026.1) for **+355 pops a frame** and the same instruction count: the SCU's loop watches `SREQ` on
every wake while the channel plays (`SystemControlUnit.cs` `WaitFor(... Wires.SoundRequest ...)`), so
**36 813 of the frame's 133 158 subscriptions are that one arm**. Two builds on `65-exp` (alternating
pairs, Release):

- **E1 — drop the `SREQ` arm while the channel plays** (the SCU wakes on its own raster's dates instead).
  **−0.40 ms, 3/3 pairs** (−0.41 / −0.37 / −0.43; subscriptions 133 158 → 96 344 a frame). **Rejected**:
  the folds move — digest `4dccc119…` → `2d6af2aa…`, stream `f30639e7…` → `6efa3910…`, batches
  40 276 303 → 40 278 172 — because `SoundSlotAt()` never returns a slot in the past, so a request
  noticed one raster event later loses its window and the refill shifts.
- **E2 — keep the arm, cache `SREQ`'s level** in the SCU (`ConsumeSoundRequest` already walks the wire's
  records once a wake: keep `_sreqLevel` there and let `SoundSlotIsOwed()` read the field instead of
  re-reading the wire at every `NextEvent()`). **Folds identical** (digest `4dccc119…`, stream
  `f30639e7…`, instructions 9 688 693, 380 desktop frames) and **−0.09 ms median, 3 pairs** (−0.03 /
  −0.09 / −0.15) — **neutral**: the wire reads were not the cost.

So the 2.4 ms that is not the `SREQ` arm is *inside* the sound-on path per wake and was named, not
isolated: `ConsumeSoundRequest()` a wake, the Sound chip's `SLOAD` wakes while it plays, and the SCU's
four-channel wait shape (`WaitFor` with 2 real arms). The next step is §31.1's census build on this
workload (per-chip work deltas across a wake), not another ablation — the guest cannot split the SCU's
own body from its subscriptions.

**Not levers, by this matrix**: the disk path (0.4 ms for 30 sector reads a run; the FDC's bit-serial
search has nothing to bite on at the guest's rate), the blits (0.3 ms for 304 accesses a frame; the
per-word `Logic[_lop].Apply` delegate and the halftone checks are not where a frame's 11 ms is), the YM
registers (0.35 ms for four writes — the writes cross the SCU's register-select path, not the YM's
mixer), the palette (0.35 ms for 16 words). The ladder's remaining big lever is unchanged from §31.6:
**#168/#169's wake count** — 58 365 pops a frame at ~190 ns each against the 111 422 and 171 ns §31
measured on the boot — and that is ADR 0009's decision, not a local edit.

### 33.4 Inertness and what is in the tree

- `scripts/make-reference-disk.py` (the fixture: assembler, FAT12 writer, `--skip`), `scripts/measure-reference.py`
  (one run → JSON), `scripts/ablate-reference.py` (the 17-row matrix), `scripts/ab-reference.py`
  (alternating pairs). The image and the run outputs stay in `runs/` (gitignored), as `design/validation.md`
  §2 asks; the fixture is 737 280 bytes regenerated byte-identically from the script.
- `src/` is untouched on this branch: every number above is `main` at `60110d2f` and the two builds of
  `65-exp` (`git diff origin/main..65-exp -- src` is the E2 three-line change, uncommitted).
- How to re-run: `python3 scripts/ablate-reference.py all` (17 runs, ~12 min at loadavg 1–2; ~25 min at
  loadavg 15 — and at loadavg 15 two identical rows read 13.08 and 15.41 ms, which is #176's noise with
  the box's load on top: quote `cpu ms/frame` beside the window mean there).

### 33.5 The sound channel's 2.85 ms split (#751, M5): the SCU body pays +1.94 ms, the Sound chip +0.17, and the await shape is the open lever

Taken 2027-01-02 on the same host, base `60110d2f`, material branch `65-abl` at `42891f75` (`src/`
untouched; `main` has since taken the #740–#742 guest fixes, not in these numbers). The contrast is
**full vs `--skip dma`** — the same guest, sound on and off — so every delta below belongs to the
channel, not to the guest's other blocks. Scratch census build `/opt/data/cache/scratch/m5/census`
(§34's instrument: `WakeCensus.cs`, the three resume hooks, region wrappers, the per-chip work
counters, plus window-gated single-level probes); window 1400–2400 (1001 frames); the timing build's
rent is **13.70 ns** measured in the session's own binary (`ST_CENSUS_MODE=null`, 128 334 539 pairs).
Counts from `ST_CENSUS_MODE=count`; per-chip body times from `ST_CENSUS_MODE=time`, three alternating
full/dma runs (medians, loadavg 4.7–7.7). Clean Release means from `scripts/measure-reference.py` on a
pristine build of `42891f75` (harness apphost sha `ac52137cec04`, loadavg 2.4–3.5).

**The bar, reproduced.** full: 24 950 568 instructions, 58 364.8 pops/f, 133 157.6 subscriptions/f;
`--skip dma`: 24 950 604 instructions, 58 012.1 pops/f, 94 918.4 subscriptions/f — both match §33.2
exactly. Clean window means today: full **11.12 ms** (three runs 11.12 / 11.07 / 11.12), `--skip dma`
**8.63** (8.76 / 8.55 / 8.63) → **delta 2.49 ms** against §33.2's 2.85 (11.0 → 8.18, loadavg 1.0–1.4).
Debug folds at 1400 frames on `42891f75`: full digest
`4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`, stream
`f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9`, instructions 9 688 693, batches
40 276 303; `--skip dma` digest `8c2d2e62a609dca030ce6708b10e94e4f5d06f78c8af7dac35f8335232f71a46`,
stream `10b861d0401b1fdddf53af96a457e8d7808e8bbbace52cd552f68558ae16a210`, instructions 9 688 726,
batches 40 191 325.

**Where the channel appears — counts (`counted`, per frame).** The channel moves **only the SCU and
the Sound chip's wake counts**; every other chip's wakes, origins and work are identical.

| chip | resumes full | resumes dma | Δ | origins full (date / wire) | origins dma | work units Δ |
|---|---:|---:|---:|---:|---:|---:|
| CPU | 42 955.5 | 42 955.5 | 0 | 9 998.4 / 32 957.0 | same | 0 |
| SystemControlUnit | **78 592.5** | **77 862.1** | **+730.4** | 38 251.0 / 40 341.5 | 38 004.2 / 39 858.0 | +250.7 |
| Video | 4 400.0 | 4 400.0 | 0 | 400.0 / 4 000.0 | same | 0 |
| Sound | **753.2** | **1.0** | **+752.2** | 502.4 / 250.7 | 1.0 / 0.0 | +1 530.5 |
| TimersAndEvents | 438.0 | 438.0 | 0 | 14.1 / 424.0 | same | 0 |
| Controllers | 455.3 | 455.3 | 0 | 455.3 / 0.0 | same | 0 |
| Blitter | 611.9 | 611.9 | 0 | 296.0 / 315.9 | same | 0 |

**Times (`counted`; medians of three alternating runs; one rent of 13.70 ns subtracted from each
body ns/wake; machinery is ~2–10 ns a wake and moves by <0.1 ms a frame over the machine).**

| chip | full body ns/wake | full ms/f | dma body ns/wake | dma ms/f | Δ ms/f |
|---|---:|---:|---:|---:|---:|
| SystemControlUnit | 73.6 | 5.783 | 49.4 | 3.846 | **+1.937** |
| CPU | 118.3 | 5.081 | 120.1 | 5.159 | −0.078 |
| Video | 85.5 | 0.376 | 87.9 | 0.387 | −0.011 |
| Sound | 310.4 | 0.234 | 61 994.5 | 0.062 | **+0.172** |
| TimersAndEvents | 122.8 | 0.054 | 127.6 | 0.056 | −0.002 |
| Controllers | 157.4 | 0.072 | 160.6 | 0.073 | −0.001 |
| Blitter | 91.6 | 0.056 | 87.8 | 0.054 | +0.002 |
| **the chips** | | **11.66** | | **9.64** | **+2.02** |

The time build's own window mean reads 19.73 ms (full) against 17.42 (dma) = +2.31 ms — the
instrument tax (clean 11.1), never quoted as a frame mean. The reading is the **share**: the SCU's
body grows **+24.2 ns a wake** (49.4 → 73.6) at nearly the same wake count.

**Inside the SCU body (+1.94 ms).** Window-gated single-level probe pairs (calls `counted`; the
pair's own rent subtracted):

| SCU part | full calls/f | dma calls/f | cost/call full → dma | Δ ms/f |
|---|---:|---:|---:|---:|
| `NextEvent()` (1.117 calls a wake) | 87 765 | 86 784 | 6.90 → 4.01 ns | **+0.254** |
| `ConsumeSoundRequest()` | 78 592 | 0 | 4.21 ns | **+0.07–0.33** |
| `HandleEvent()` | 9 173 | 8 922 | 78.7 → 71.8 ns | **+0.081** |
| remainder — `Run` loop and its await path | 78 592 wakes | 77 862 wakes | — | **≈ +1.37** |

`ConsumeSoundRequest` reads 0.33 ms/f from the probe and 0.227 ms/f from §34.4's normalised body
model (2.9 ns a wake); the region build reads 0.12–0.37 depending on rent, so quote **0.07–0.33**.
`HandleEvent`'s slot work is inside its 0.081 ms: **250.7 granted slots a frame** (one SLOAD word
each, the 12.5 kHz word rate), ~31 ns a slot = **0.008 ms/f** — not a lever.

**The remainder is the wait shape.** In the window every one of the 78 592 SCU waits takes the
sound-on no-burst branch: the 4-channel `WaitFor(...)` overload → `WaitForAwaiter` (12 fields) →
`Engine.WaitForEither` (13 arguments) with **two real subscribers** (Bus + SREQ) — **157 185
`AddSubscriber` calls a frame**. Sound off awaits the 1-wire `WaitForOneAwaiter` (4 fields) →
`Engine.WaitForOne` with one subscriber — **77 862 calls a frame**. Delta **+79 323 subscribers a
frame** (`counted`). The burst branch (4 wires) is **0 waits in the window** — the guest's 8 Freads
finish by ~frame 1320 (§34.3). Of the 1.37 ms: the extra **SREQ subscriber** alone is **−0.40 ms**
when dropped (E1, §33.3; folds move `4dccc119… → 2d6af2aa…`; M4 #750 owns it; not re-measured here),
and E2 (cache SREQ's level) stays **−0.09 ms median, neutral**, folds identical. The residual
**≈ 0.97 ms/f** is the await shape itself (the 4-channel awaiter on a 2-wire wait against the 1-wire
one) — magnitude **unverified** (see the controls below).

**What the probes do not say.** The probe's timing of the wait methods themselves (`WaitForEither`
62.6 ns against `WaitForOne` 27.0 ns, rent-adjusted) is not quotable: that differential (2.8 ms)
exceeds the census body delta it sits in (1.94 ms). Only the call counts and `NextEvent`'s
differential are quoted from the probes; the census body delta is the bound.

**The Sound chip while playing.** **753.2 wakes a frame** (502.4 by a date, 250.7 by the `SoundLoad`
wire — one per granted slot) against **1.0** silent; **310.4 ns body/wake** → **0.234 ms/f** against
0.062 silent = **+0.172 ms/f** (it agrees with §34.3's 0.24 ms and 317.7 ns). §34.4 splits it:
`BlockPath` (`ConsumeLoads`/`ConsumeMicrowire`/`AdvanceTo`) **0.208 ms/f (89 %)**, `PublishRequest`
**0.026 ms/f (11 %)**; its `Run` is the compiler-driven `ValueTask` coroutine.

**Reconciliation.** Clean full − `--skip dma` today **2.49 ms** (bar §33.2: 2.85 ms); SCU body Δ
1.937 ms + Sound chip Δ 0.172 ms = **2.11 ms explained (counted / derived)**, **0.38 ms unexplained**
(0.74 against the §33.2 bar) — it sits outside every chip's continuation (the engine-side dispatch
and stale-subscriber handling, plus the box's spread while sibling sessions ran). Inside the SCU's
1.94 ms the parts now close: await shape 1.02 (measured quiet-box on the sound-off guest, below) +
SREQ arm 0.40 (E1) + `NextEvent` 0.25 + `ConsumeSoundRequest` 0.23 (§34) + `HandleEvent` 0.08 =
**1.98 ms against 1.94 ms measured (within 0.04 ms)**. The whole split closes to **~85 % of today's
clean delta**, not to ±0.2 ms — the 0.38 ms residual is outside every chip body.

**Differential checks (the ticket's §3.3).**

- **Muting `ConsumeSoundRequest()` hangs the run.** Debug, 1400 frames, 180 s timeout, rc 124:
  `_sreqSeq` stays `long.MinValue`, the SREQ subscription's `HasRecordAfter` is permanently true,
  `WaitForAwaiter.IsCompleted` is true on every pass, and `Run` spins synchronously at one instant —
  the #434 failure shape. The cursor walk is required, not rent; its cost is the 0.07–0.33 ms above.
- **The sound-off 1-wire wait while sound plays?** Not as-is: dropping the SREQ arm moves the folds
  (E1); that is M4's re-bless question.
- **Three await-shape builds, each pushed from `60110d2f`, each fold-identical (full digest
  `4dccc119…`, stream `f30639e7…`, instructions 9 688 693, batches 40 276 303):**
  - `65-exp-m5-shape2` (`9e4000e5`): the sound-off 1-wire await rewritten to the 4-channel
    `WaitForAwaiter` overload (3 absent channels), same wakes and subscribers — folds identical on
    full (`4dccc119…`) and skip-dma (`8c2d2e62…`). **Quiet-box (`--skip dma`, loadavg 1.0–1.5):
    +1.02 ms/f median** (3/3: +1.25 / +0.85 / +1.02); the earlier loadavg 2.6–3.2 reading was
    +1.10 (+1.01 / +1.10 / +1.20). **The await-shape cost is confirmed at ≈1.0 ms/frame** — ≈13 ns
    a wait over 77 862 waits. On the **full** guest, whose window never takes the sound-off branch,
    the window mean is unchanged (**−0.04 ms**, 3/3: −0.15 / +0.03 / −0.15) while process CPU rises
    **+0.295 ms/frame** over the whole run — the boot's ~67 400 sound-off waits paying the same
    shape (≈8 ns a wait).
  - `65-exp-m5-lean-pair` (`2fcf02e6`): a new 6-field `WaitForTwoAwaiter` + `Engine.WaitForPair`
    for the sound-on 2-wire wait — quiet-box **+0.38 ms/f slower** (3/3: +0.12 / +0.80 / +0.38;
    dC +0.222), folds identical — **rejected** (earlier loadavg 2.4–2.8 reading +0.78).
  - `65-exp-m5-one-type` (`16808485`): extend `WaitForOneAwaiter` with an optional second wire (no
    new awaiter type in `Run`'s state machine) — quiet-box **+1.14 ms/f slower** (3/3: +1.06 / +1.25
    / +1.14; dC +0.814), folds identical — **rejected** (earlier reading +0.83).
- **Quiet-box controls (2027-01-02 09:46–09:57 UTC, loadavg 1.0–2.1, the sibling sessions stopped).**
  The same pair protocol on the same builds: **same-binary A/A −0.07 ms median** (spread −0.15 ..
  +0.35) and **identical-source build control −0.12 ms** (−0.35 .. +0.20) — the earlier +0.55 /
  +1.20 ms were the box's load; the quiet-box pair spread is **±0.2 ms**. Under these conditions the
  sound-off `shape2` delta is +1.02 ms and the two lean variants are +0.38 and +1.14 ms slower,
  agreeing with §35's "smaller awaiters +0.28 slower".

**Candidates for D1, ranked (ms a frame; folds status).**

1. **SCU sound-on await shape** — **1.02 ms measured** on the sound-off guest (shape2, quiet-box
   3/3, folds identical): the sound-on SCU pays the 4-channel `WaitForAwaiter` → `WaitForEither`
   path with a second real channel where the sound-off SCU pays the 1-wire `WaitForOneAwaiter` →
   `WaitForOne`. Behaviour-preserving in principle, but **the lever is not the smaller-awaiter
   rewrite**: both concrete attempts were slower (`lean-pair` +0.38, `one-type` +1.14; §35's smaller
   awaiters +0.28 too). The cost is in how the await path sits in `Run`'s state machine (the
   12-field awaiter is hoisted; adding a new awaiter type or widening `WaitForOneAwaiter` costs more
   than it saves), so the next step is that codegen, not another field-count variant.
2. **The SREQ arm (E1)** — **0.40 ms measured** (3/3 pairs, loadavg 1.0–1.4), **folds move**
   (`4dccc119… → 2d6af2aa…`): an owner re-bless decision, **owned by M4 (#750)**.
3. **`NextEvent` per-call overhead** — **0.25 ms counted** (2.9 ns × 1.117 calls a wake): E2's cached
   level was −0.09 ms neutral (folds identical); the rest is the `SoundSlotIsOwed` branch and the
   `SoundSlotAt` arithmetic when owed — ceiling 0.25 ms.
4. **`ConsumeSoundRequest`** — **0.07–0.33 ms** (§34: 0.227); cannot be muted (hangs); the only safe
   shape is a cheaper empty-cursor check (count/seq before `Log()` + `IndexAfter`), folds identical
   if cursor-equivalent, **0.05–0.2 ms estimated**.
5. **Sound chip while playing** — **0.17–0.24 ms** (BlockPath 89 %, 753 wakes at 310 ns; its
   `ValueTask` coroutine): a wake-count (M3) question, low ceiling.
6. **`HandleEvent` slot work** — **0.08 ms** (250.7 slots a frame at 31 ns): not a lever.

**In the tree / how to re-run.** No `src/` or instrument is committed; the scratch build is rent
(§34.1's path, plus `ST_CENSUS_PROBES=1,3,4,5,13` for the window-gated single-level probes and
`ST_CENSUS_MODE=null` for the rent). The three await-shape builds are branches `65-exp-m5-shape2`,
`65-exp-m5-lean-pair`, `65-exp-m5-one-type` on `60110d2f`. Re-run:

```bash
cd /opt/data/cache/scratch/m5/census
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
ST_CENSUS_MODE=count ST_CENSUS_WINDOW=1400:2400 ST_CENSUS_OUT=count-full.json \
  python3 scripts/measure-reference.py --out runs --tag count-full
ST_CENSUS_MODE=count ST_CENSUS_WINDOW=1400:2400 ST_CENSUS_OUT=count-dma.json \
  python3 scripts/measure-reference.py --out runs --skip dma --tag count-dma
ST_CENSUS_MODE=time ST_CENSUS_WINDOW=1400:2400 ST_CENSUS_OUT=time-full.json \
  python3 scripts/measure-reference.py --out runs --tag time-full
ST_CENSUS_MODE=time ST_CENSUS_WINDOW=1400:2400 ST_CENSUS_OUT=time-dma.json \
  python3 scripts/measure-reference.py --out runs --skip dma --tag time-dma
```

## 34. The between-wakes cost table (#747, M1): every component's body split by code part, on the boot and the reference workload

Where a frame's host time goes **inside the chips' wake bodies** — the column §31.3 lacked. Taken
2027-01-02 on this WSL host (Intel Core Ultra 9 285K, 24 cores, `loadavg` 4.4–4.7 while sibling
sessions W1/M2/M4/M5 ran), base `60110d2f` (`git diff origin/main..HEAD -- src` empty; the material
branch `65-abl` at `42891f75`). Two scratch builds outside the checkout — `/opt/data/cache/scratch-747/st-census`
(the region build: `WakeCensus.cs`, one hook at each of the engine's three resume sites, a hook in
`SimTaskBuilder+Box<T>.MoveNext`, and named-region wrappers) and `/opt/data/cache/scratch-747/st-brackets`
(the timing build: `WakeCensus.cs` and the engine hooks only, no region wrappers — the per-chip table's
times come from this one, the body split from the first). Nothing under `src/` changed.

### 34.1 The instrument, its inertness, and its tax

- **The brackets.** `WakeCensus.BeginWake(chip, origin)` at each of `ExecuteDate`, `ExecuteImmediate`
  and `Execute(QueuedResume)` (after the stale-token test), `BeginBody(chip)` immediately before
  `continuation.MoveNext()`, `EndWake(chip)` immediately after. `mach` = `t1 − t0` (the dispatch:
  `DropDate`/`Disarm`, clock write, debug hooks, `CountRun`), `body` = `t2 − t1` (the continuation).
  `origin` is by call site: a held date (`ExecuteDate`) or a wire/own-write pop (`ExecuteImmediate`,
  `Execute(QueuedResume)`); `awaited_writes` is 0.0 on both workloads, so every pop wake is a wire wake.
- **Work deltas (count mode).** `WorkSum(chip)` read before and after the continuation: CPU bus cycles +
  instructions; SCU bus answers + group deliveries + events + line ends + bus faults + register writes +
  burst cycles/bursts/grants + the address-lane assertions (`Mask == 0xFF00`) `ConsumeBusRecords` takes
  (a scratch-only `CensusBusRecords` counter; without it the SCU "found no work" share is 48 % — the
  assertion is the work a wire wake does); Video groups + pixels + word loads + reloads + palette
  replays; Timers expiries A–D + DE counts + IRQ assertions + register writes + TAI edges +
  acknowledges; Sound reads/writes + block completions + samples drained + request edges + words
  latched + envelope/noise/tone events + Microwire + underruns/overruns; Controllers columns + bytes +
  events + port reads; ACIA reads/writes; Blitter accesses/grants/transfers/yields/register accesses;
  Disk reads/writes/bursts/sector-count loads/dropouts; Floppy commands/interrupts/lost bytes/search
  revolutions/writes. A zero delta is a wake that found no work by the chip's own counters.
- **Inertness, proven on the final build.** Debug, 1400 frames, the reference workload, count mode
  (`ST_CENSUS_MODE=count ST_CENSUS_WINDOW=2:1400`): `digest_sha256`
  `4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`, `stream_sha256`
  `f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9`, `instructions` 9 688 693,
  `frames_to_desktop` 380, `batches` 40 276 303 — identical to the clean tree's folds. **Counts are
  quotable; no frame mean is taken from the census builds.**
- **Counts reconcile with §31.2 before any time is read.** Boot, 1399 frames (2–1400): 111 405.0 resumes
  a frame (CPU 36 974.8, SCU 67 373.8, Video 4 401.2, Timers 2 197.3, Controllers 455.3, Blitter 1.5,
  Sound 1.0, ACIA 0.06, FDC 0.024) against §31.2's 111 422.1; the zero-work rows agree with §31.2 to
  ≤1.5 a frame (CPU 4 099.6/11.1 %, SCU 4 114.0/6.1 %, Video 200.1/4.5 %, Timers 1 993.2/90.7 %,
  Blitter 0.9/57.2 %). And `wire resumes 68 149.5 + stale 90.5 + 9.9 ApplyWrite pops = pops_per_frame
  68 249.9` — a wire chip resume is a pop, a stale pop is not a resume, and an `ApplyWrite` pop is not a
  chip resume.
- **Rent and tax.** `ST_CENSUS_MODE=null` does one bare `Stopwatch.GetTimestamp` pair per resume in the
  same binary: **13.0 ns** on the boot, **13.66 ns** on the reference workload. One rent is subtracted
  from each interval. The time build is taxed: its own window mean reads 13.86 ms on the boot against
  the plain build's 7.89 ms and 18.67 ms on the reference workload's window against 11.00 ms (three
  timestamps and ~15 static reads a wake, ~60 ns × 111–128 k wakes); the measured intervals exclude
  that bookkeeping, its frame mean is never quoted.
- **The region pairs (split only).** `st-census` wraps the named synchronous methods
  (`BeginCycle`/`EndCycle`; SCU `NextEvent`, `HandleEvent`, `ConsumeBusRecords`, `ConsumeGrantChain`,
  `ApplyReset`, `ConsumeSoundRequest`, `PerformBusCycle`, `BurstCycle`, `EndBurst`, `RecomputeIpl`,
  `SoundSlotAt`; Video `ProcessGroup`, `TryEmitLowBlock`, `EmitLowBulk`, `EmitOne`,
  `AdvancePixelClockBefore`, `ApplyDeUpTo`, `DrainGroupsBefore`, `FlushHeld`, `FlushRun`; Timers
  `NextDeadline`, `ExpireTimerA–D`, `UpdateTimerA–D`, `SetPending`; Sound `PublishRequest`,
  `ConsumeLoads`, `ConsumeMicrowire`, `AdvanceTo`; Blitter `PerformAccess`, `BeginWord`, `FinishWord`,
  `FetchSource`, `Merge`, `ReadWord`, `WriteWord`; Disk `Register`/`RegisterZero`/`RegisterOne`/
  `Status`; Floppy `Search`) and, in `SimTaskBuilder+Box<T>.MoveNext`, each async state machine's
  `StateMachine.MoveNext()` (name parsed from `T`'s compiler name → `Async:<owner>.<method>`). Only
  **1 in 32 wakes** (multiplicative hash of the per-chip wake sequence, not `n % 32`, which would alias
  with the machine's periodic wakes) carries the pairs; the region calls are then recorded with a
  parent→child call histogram. One in-situ region call has a floor of **~15 ns** (the cheapest leaf
  regions read 15.5–18 ns a call across chips — the timestamp pair itself plus stack bookkeeping).
  The split is derived as: for every region except the root, `raw_self − 15 ns × calls − o × direct
  child calls`, with `o = C − 15 ns` and `C = (sampled body mean − unsampled body mean) / region calls
  per sample` (the overhead of the wrapper's outside-interval call, charged to the parent that holds
  it), clamped at zero, then **normalised to the chip's measured body** (share × total); cells below
  ~0.01 ms a frame are folded into the chip's remainder. The model's un-normalised sum lands within
  ±10 % of the chip body on every chip. **Evidence tiers**: resumes, origins, zero-work, calls and the
  per-chip mach/body times are **counted**; every part's ms a frame is **derived** from its share ×
  the chip's counted body total.
- **The sampling profiler was tried and rejected.** `dotnet-trace` 11.0.756701 was installed
  (`~/.dotnet/tools`, as the handoff invited). `dotnet-sampled-thread-time` on the clean boot trace
  attributed **91.03 %** exclusive to `Buffer.BulkMoveWithWriteBarrier` and 41.5 % of sample stacks
  ended in startup frames (`AppContext.Setup`/`InitHelpers`) that run once in the first second — the
  managed stack walk on this WSL/.NET 11 build is unusable. It is not the source of any number below.

### 34.2 The boot: per-chip table (1400 frames, window 2–1400, 1399 frames, Release, loadavg 4.4–4.6)

Times from `st-brackets` (`ST_CENSUS_MODE=time`), counts from `st-census` (`ST_CENSUS_MODE=count`).

| chip | resumes/f | by a wire | by a date | found no work | machinery ns | body ns | **ms/f** | share |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| CPU | 36 974.8 | 29 008.4 | 7 966.4 | 4 099.6 (11.1 %) | 2.7 | 109.6 | **4.15** | 49.6 % |
| SystemControlUnit | 67 373.8 | 32 945.9 | 34 427.9 | 4 114.0 (6.1 %) | 3.9 | 48.5 | **3.53** | 42.2 % |
| Video | 4 401.2 | 4 001.1 | 400.1 | 200.1 (4.5 %) | 7.9 | 87.7 | **0.42** | 5.0 % |
| TimersAndEvents | 2 197.3 | 2 193.2 | 4.1 | 1 993.2 (90.7 %) | 8.4 | 74.0 | **0.18** | 2.2 % |
| Controllers | 455.3 | 0.0 | 455.3 | 0 (0.0 %) | 2.7 | 142.5 | **0.07** | 0.8 % |
| Sound | 1.0 | 0.004 | 1.0 | 0.004 (0.4 %) | 6.7 | 10 264.8 | **0.01** | 0.1 % |
| Blitter | 1.5 | 0.9 | 0.6 | 0.9 (57.2 %) | 3.2 | 750.0 | **0.00** | 0.0 % |
| U201 ACIA | 0.06 | 0.03 | 0.03 | 0.06 (100 %) | 4.7 | 9 351.3 | **0.00** | 0.0 % |
| Floppy (FDC) | 0.024 | 0.021 | 0.003 | 0.001 (5.9 %) | 22.0 | 105 530.2 | **0.00** | 0.0 % |
| **the chips** | **111 405.0** | **68 149.5** | **43 255.5** | | | | **8.36** | **100 %** |

**Closure and comparison.** The clean plain Release boot on the same build reads **7.89 ms** a frame
(`frame_n` 1399); the chips sum to **8.36 ms** (+6.0 %). The gap is the pair's true in-situ cost: the
back-to-back null pair is 13.0 ns, and at §31.3's in-situ **17.03 ns** the same intervals give
**7.46 ms** (−5.4 % against 7.89); the truth lies between the two rents. The shares are the reading and
they reproduce §31.3 (on the older host and tree): CPU 50.7 → **49.6 %**, SCU 41.1 → **42.2 %**,
Video 5.0 → **5.0 %**, Timers 2.1 → **2.2 %**, Controllers 0.8 → **0.8 %**, Sound 0.1 → **0.1 %**. The
absolute fell 12.48 → 8.36 ms with this host and tree (clean 12.42 → 7.89). The engine's own resume
path is not in the table (it is the machinery + ~0.31 ms of §31.3 and sits inside the closure gap).

### 34.3 The reference workload: per-chip table (window 1400–2400, 1001 frames, Release, loadavg 4.4–4.7)

| chip | resumes/f | by a wire | by a date | found no work | machinery ns | body ns | **ms/f** | share |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| SystemControlUnit | 78 592.5 | 40 341.5 | 38 251.0 | 7 933.4 (10.1 %) | 3.6 | 72.5 | **5.98** | 50.0 % |
| CPU | 42 955.5 | 32 957.0 | 9 998.4 | 7 415.1 (17.3 %) | 2.6 | 117.3 | **5.15** | 43.1 % |
| Video | 4 400.0 | 4 000.0 | 400.0 | 200.0 (4.5 %) | 7.5 | 83.7 | **0.40** | 3.4 % |
| Sound | 753.2 | 250.7 | 502.4 | 0 (0.0 %) | 5.0 | 317.7 | **0.24** | 2.0 % |
| TimersAndEvents | 438.0 | 424.0 | 14.1 | 224.0 (51.1 %) | 9.7 | 120.5 | **0.06** | 0.5 % |
| Controllers | 455.3 | 0.0 | 455.3 | 0 (0.0 %) | 2.6 | 137.8 | **0.06** | 0.5 % |
| Blitter | 611.9 | 315.9 | 296.0 | 317.9 (52.0 %) | 2.4 | 92.9 | **0.06** | 0.5 % |
| Floppy (FDC) | <0.01 | 0.0 | <0.01 | 1 wake (100 %) | 8.3 | — | **0.00** | 0.0 % |
| **the chips** | **128 206.3** | **78 289.1** | **49 917.2** | | | | **11.95** | **100 %** |

**Closure.** Clean plain Release window mean **11.00 ms** (1001 frames; matches §33's 11.0);
the chips sum **11.95 ms** (+8.6 %); at 17.03 ns rent the same intervals give **10.94 ms** (−0.5 %).
**Sound-on flips the order**: SCU takes 50.0 % against the boot's 42.2 % and CPU falls 49.6 → 43.1 %;
SCU goes 3.53 → 5.98 ms a frame (+2.45 ms, of which the SCU body +2.28 ms: Run remainder +1.51,
NextEvent +0.32, ConsumeSoundRequest +0.23, PerformBusCycle +0.14, HandleEvent +0.02, the consume/
reset/grant lines +0.06) — the 2.85 ms sound channel of §33.2 is mostly inside the SCU's own wake
body, with the Sound chip 0.24 ms and the rest spread over the other chips. The FDC has one wake in
this window (0.001 a frame): the guest's eight 512-byte Freads finish by ~frame 1320 (58 FDC commands
in the 2400-frame run, none after the window starts), so the disk row is empty by design; `Sound` is
753.2 wakes a frame at 318 ns (its DMA block loop, 3.4× its silent 1 wake).

### 34.4 The body split by code part

CPU grouped by code part (`microcode scripts` = every async state machine declared in
`M68000.Scripts.cs`; `bus helpers` = the async read/fetch/refill/close state machines of `M68000.cs`;
`arbitration` = `ClocksAsync`, `ReturnBusAsync`, `WaitForStop`; `instruction loop` = `M68000.Run`'s own
segments). Calls a frame are **counted**; ms a frame are **derived** (normalised share × the chip's
body in 34.2/34.3).

| CPU part | boot calls/f | boot ms/f | boot % body | ref calls/f | ref ms/f | ref % body |
|---|---:|---:|---:|---:|---:|---:|
| instruction loop (`Run` own segments) | 16 092 | 1.460 | 35.2 % | 15 359 | **1.900** | **38.3 %** |
| bus cycle begin/end (`BeginCycle`+`EndCycle`) | 57 824 | 1.479 | 35.7 % | 65 895 | **1.585** | **32.0 %** |
| microcode scripts (104 async state machines) | 49 222 | 0.937 | 22.6 % | 75 665 | **1.242** | **25.0 %** |
| bus helpers (Read/Fetch/Refill/TrailingFetch/CloseInstruction async) | 29 131 | 0.225 | 5.4 % | 33 152 | 0.191 | 3.9 % |
| arbitration / grant (`ClocksAsync`, `ReturnBusAsync`, `WaitForStop`) | 8 073 | 0.037 | 0.9 % | 10 029 | 0.027 | 0.5 % |
| exception path (`TakePendingException`/`CheckInterrupt`/`ResetSequence`) | 74 | 0.009 | 0.2 % | 147 | 0.014 | 0.3 % |
| **CPU body** | | **4.15** | **100 %** | | **4.96** | **100 %** |

Largest named scripts on the reference workload: `ReadLongOperandAsync` 0.226 ms/f (10 176 calls),
`MoveScriptAsync` 0.199 (7 884), `ReadLongEaAsync` 0.184 (9 096), `AluLongShapeAsync` 0.176 (7 214),
`AluIntoRegisterAsync` 0.134 (12 059), `RefillAsync` 0.113 (5 234), `DecrementAndBranchAsync` 0.059
(2 434), `BranchAsync` 0.054 (2 741); none of the 104 scripts exceeds 4.5 % of the CPU body.

SystemControlUnit body — the whole wake, once per wake; the `Run loop/await remainder` is the async
`Run`'s own time (the `WaitFor` 2/4-arm awakes, the enabled branches, the loop) net of the named calls:

| SCU part | boot calls/f | boot ms/f | boot % body | ref calls/f | ref ms/f | ref % body |
|---|---:|---:|---:|---:|---:|---:|
| `Run` loop / await remainder (async `Run` self) | 67 374 | 1.254 | 36.7 % | 78 592 | **2.766** | **48.6 %** |
| `PerformBusCycle` | 28 925 | 0.806 | 23.6 % | 32 913 | **0.949** | **16.7 %** |
| `HandleEvent` | 8 936 | 0.677 | 19.8 % | 9 158 | **0.695** | **12.2 %** |
| `NextEvent` | 76 310 | 0.314 | 9.2 % | 87 751 | **0.631** | **11.1 %** |
| `ConsumeBusRecords` | 67 374 | 0.271 | 7.9 % | 78 592 | 0.283 | 5.0 % |
| `ConsumeSoundRequest` | — (SoundEnabled false) | — | — | 78 592 | 0.227 | 4.0 % |
| `ApplyReset` | 67 374 | 0.076 | 2.2 % | 78 592 | 0.093 | 1.6 % |
| `ConsumeGrantChain` | 67 374 | <0.01 | <0.3 % | 78 592 | 0.035 | 0.6 % |
| `RecomputeIpl` + `SoundSlotAt` | 630 | 0.012 | 0.4 % | 641+1 254 | 0.016 | 0.3 % |
| **SCU body** | | **3.42** | **100 %** | | **5.70** | **100 %** |

Per call: `NextEvent` 4.1 ns on the boot and 7.2 ns on the reference workload (1.12 a wake);
`PerformBusCycle` 27.9 / 28.8 ns; `HandleEvent` 75.8 / 75.9 ns; `ConsumeSoundRequest` 2.9 ns a wake;
`ConsumeBusRecords` 4.0 / 3.6 ns a wake.

Video body:

| Video part | boot calls/f | boot ms/f | boot % body | ref calls/f | ref ms/f | ref % body |
|---|---:|---:|---:|---:|---:|---:|
| async `Run` remainder | 4 401 | 0.140 | 31.4 % | 4 400 | 0.121 | 32.5 % |
| `TryEmitLowBlock` | 4 001 | 0.104 | 23.4 % | 4 000 | 0.076 | 20.5 % |
| `ApplyDeUpTo` | 15 162 | 0.081 | 18.3 % | 13 490 | 0.071 | 19.0 % |
| `FlushHeld` | 3 801 | 0.060 | 13.5 % | 3 800 | 0.052 | 14.0 % |
| `ProcessGroup` | 4 001 | 0.015 | 3.3 % | 4 000 | 0.017 | 4.5 % |
| `EmitLowBulk` | 201 | 0.014 | 3.2 % | 200 | 0.013 | 3.4 % |
| `DrainGroupsBefore` | 4 601 | 0.013 | 2.9 % | 4 600 | 0.013 | 3.4 % |
| `AdvancePixelClockBefore` | 4 557 | 0.013 | 2.9 % | 2 889 | 0.004 | 1.2 % |
| `FlushRun` | 3 404 | 0.006 | 1.3 % | 3 400 | 0.006 | 1.5 % |
| `EmitOne` (and sub-floor rest) | 3 004 | <0.01 | <1 % | 3 000 | <0.01 | <1 % |
| **Video body** | | **0.45** | **100 %** | | **0.37** | **100 %** |

(Pixel work is 16 pixels a group — 4 001 groups a frame — and 4 001 `ProcessGroup` calls a frame;
its 0.10 ms a frame is 1.2 % of the boot and 0.8 % of the reference workload's frame.)

The small chips, coarse by construction: **Timers** — async `Run` 97 % of its 0.17 ms boot body
(2 197 wakes, 74 ns a wake), 80 % of its 0.05 ms reference body (438 wakes); `SetPending` 8 %, the
rest `NextDeadline` and `ExpireTimerB/C`. **Sound** — reference only (753 wakes): `BlockPath`
(`ConsumeLoads`/`ConsumeMicrowire`/`AdvanceTo`) **0.208 ms/f (89.0 %, 2 259 calls/f)**,
`PublishRequest` 0.026 ms/f (11.0 %, 753 calls/f); boot: 1 wake a frame, body 10.3 µs (async
`ValueTask`, no split). **Blitter** — reference: async `Run` 80.9 %, `WriteWord` 7.1 %, `PerformAccess`
5.5 %, `BeginWord` 3.4 %, `Merge` 1.9 %, `FinishWord` 1.1 % of 0.05 ms; boot 1.5 wakes a frame,
0.001 ms. **Controllers** — async `Run` 100 % of 0.06 ms (455.3 column scans, 138 ns a scan).
**FDC/Disk** — boot 0.024 wake/frame (34 wakes in 1399 frames, 106 µs a wake), reference window none.

### 34.5 Reconciliation

- Counts vs §31.2 (boot): resumes 111 405.0 vs 111 422.1; zero-work each chip within 1.5/frame; pops
  `68 149.5 wire + 90.5 stale + 9.9 ApplyWrite = 68 249.9` exactly.
- Body sums: every chip's parts sum to its counted body by construction (normalised share × total);
  before normalisation the region model lands within ±10 % of the body on every chip (the leftover is
  the probe floor on sub-15 ns calls). Each chip's machinery + body × resumes/frame is the table's ms.
- Closure: boot chips **8.36** vs clean **7.89 ms** (+6.0 %; 7.46 at 17.03 ns rent, −5.4 %); reference
  chips **11.95** vs clean window **11.00 ms** (+8.6 %; 10.94 at 17.03 ns, −0.5 %). Shares reproduce
  §31.3 on the boot to ≤1.1 points.
- Witness counts beside every row: the deterministic `instructions`, `bus_cycles`, `queue_pops`,
  `subscriptions`, `pops_per_frame` are unchanged by the instrument (`24 950 568` instructions,
  `133 157.6` subscriptions/frame on the reference workload; `17 100 107` instructions, `112 989.5`
  subscriptions/frame on the boot).

### 34.6 The ranked list handed to D1 (#752)

1. **SCU wake body's own remainder — the `WaitFor` arm and loop** (`Async:SystemControlUnit.Run` self):
   **2.77 ms/f on the reference workload (48.6 % of the SCU body, 25.2 % of the 11.0 ms clean frame)**,
   1.25 ms/f on the boot (36.7 % of SCU, 15.9 % of 7.89 ms). It is the code between the named calls of
   every wake: construction and registration of the 2-/4-arm `WaitFor` (133 158 subscriptions/frame on
   the reference workload; 36 813 of them the `SREQ` arm, §33.3), the `SoundEnabled`/burst branches
   and the loop. It more than doubles when the DMA channel plays (1.25 → 2.77 ms) — this is where most
   of the 2.85 ms sound cost sits. Movable by fewer/fatter SCU wakes (D2) or a cheaper arm (E1's −0.40
   ms moved the folds; E2's field cache was neutral; M4/M5 own the shapes).
2. **CPU bus cycle begin/end** (`BeginCycle` + `EndCycle`): **1.59 ms/f on the reference workload
   (32.0 % of the CPU body, 14.4 % of the frame)**, 1.48 ms/f on the boot (35.7 %, 18.7 %); 32 953 and
   28 914 bus cycles a frame, ~48 ns a cycle across the two calls. Both are invoked ~0.77× a wake;
   the two record appends, the log lookups and the state bookkeeping are what a fold or a leaner pair
   would attack (ADR 0008's record shape).
3. **CPU instruction loop** (`M68000.Run`'s own async segments): **1.90 ms/f on the reference workload
   (38.3 % of CPU, 17.3 % of the frame)**, 1.46 ms/f on the boot (35.2 %, 18.5 %). 15 359 CPU wakes a
   frame resume at the `Run` box itself (16 092 on the boot); the CPU still crosses 1.28 wakes a bus
   cycle. The L3 fold of the instruction layer (ADR 0009 decision) is this part; the microcode
   scripts are the other 1.24 ms/f (25.0 %), spread over 104 small state machines, the largest 4.5 %
   of CPU — a script-level rewrite has no single hot script to bite.
4. **SCU event path** (`NextEvent` + `PerformBusCycle` + `HandleEvent`): **2.28 ms/f on the reference
   workload (0.63 + 0.95 + 0.70; 40.0 % of the SCU body, 20.7 % of the frame)**, 1.80 ms/f on the boot
   (52.6 % of SCU). `NextEvent` runs 1.12× a wake (87 751 calls/frame, 7.2 ns each) re-evaluating its
   ~12 conditions; `PerformBusCycle` is 29 ns a call at 32 913 calls; `HandleEvent` 76 ns at 9 158.
   Worth a cheaper event evaluation only after item 1's arm/loop (shared wake budget).

### 34.7 How to re-run (instrument stays scratch — rent, §14)

```bash
# base: worktree of ~/the-st on 65-abl (42891f75; src == origin/main 60110d2f)
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
# scratch builds outside the checkout: st-census (region build), st-brackets (bracket timing build)
dotnet build TheST.sln -c Release -v q --nologo
# the reference disk is regenerated by the script (never commit the image):
python3 scripts/make-reference-disk.py runs/m1/refer-full.st
H=tools/validation-harness/bin/Release/net11.0/validation-harness
# counts (inert; also the Debug fold check under -c Debug):
ST_CENSUS_MODE=count ST_CENSUS_WINDOW=2:1400 ST_CENSUS_OUT=count-boot.json \
  $H boot --frames 1400 --window w:2:1400 --out runs/m1/boot-count
ST_CENSUS_MODE=count ST_CENSUS_WINDOW=1400:2400 ST_CENSUS_OUT=count-ref.json \
  $H boot --frames 2400 --keep-frames --floppy runs/m1/refer-full.st \
  --pexec '1140:A:\\REFER.PRG' --peek F000:24 --peek F080:8 --window w:1400:2400 --out runs/m1/ref-count
# timing (st-brackets for §34.2–34.3; st-census for the §34.4 split) and rent (null, same binary):
ST_CENSUS_MODE=time ST_CENSUS_WINDOW=2:1400 ST_CENSUS_OUT=time-boot.json  $H ... (same command)
ST_CENSUS_MODE=null ST_CENSUS_WINDOW=2:1400 ST_CENSUS_OUT=null-boot.json  $H ... (same command)
```

Each `ST_CENSUS_OUT` JSON holds per chip: resumes, date/wire, zero-work, work delta, machinery/body
ticks, sampled/unsampled body ticks, and (region build) each region's calls, inclusive/self ticks and
parent→child call counts. `ST_CENSUS_MODE=off` leaves the hooks inert. Scratch paths:
`/opt/data/cache/scratch-747/st-census`, `…/st-brackets`, outputs `runs/m1/` in each; all are rent and
may be pruned.

### 34.8 Found beside the ticket

- **`dotnet-trace` installed and rejected for the split** (11.0.756701 in `~/.dotnet/tools`): the
  managed sampled-thread-time profile of the clean boot put 91.03 % exclusive in
  `Buffer.BulkMoveWithWriteBarrier` and 41.5 % of stacks in startup frames that ran once — the
  EventPipe stack walk is corrupt on this WSL/.NET 11 preview. Quote this rather than re-trying it
  for a body split; the scratch Stopwatch instrument is the working method.
- **The census time build's tax is ~60 ns a wake** with three `Stopwatch.GetTimestamp` calls plus the
  static counter writes (window mean 13.86 vs 7.89 ms boot, 18.67 vs 11.00 ms reference). A future
  instrument can keep the same brackets with two timestamps by taking the machinery boundary from a
  single pair; the shares would be unchanged.
- **`ConsumeBusRecords`'s work unit is the address-lane assertion** (`Mask == 0xFF00`), not every bus
  record: counting every record the loop consumes hides the SCU's no-work wakes entirely (0.0 % vs
  §31.2's 6.1 %). This is the census's rule for a wire wake's "did work" on the SCU, worth keeping in
  M3's mute-and-compare build.
- **Sound-on doubles the SCU's `NextEvent` calls** (76 310 → 87 751 a frame) and adds
  `ConsumeSoundRequest` on every wake (78 592 calls, 0.227 ms/f) — the E1/E2 path priced from the
  inside; the 4-arm `WaitFor` arm itself sits in the `Run` remainder (2.77 ms/f).

## 35. What one wake costs (#748, M2): the JIT'd x64, pooled boxes, 24 cache lines, and one lever worth 0.59 ms

Ticket #748's question: *what does one wake cost on this host, in the code that actually runs, and
which part of that cost is reachable without changing the machine?* Taken 2027-01-02 on this WSL
host — Intel Core Ultra 9 285K, 24 logical CPUs, WSL2 kernel 6.18.58.1, `cpu MHz` 3686, no governor
files under WSL2; .NET SDK **11.0.101**, runtime **Microsoft.NETCore.App 11.0.1**; AVX2 supported,
**AVX-512F not supported** (`Avx512F.IsSupported == false`); L1d 48 KiB / L2 3 MiB a core / L3 36 MiB
shared; 64-byte cache line. Base `60110d2f` (`src` identical to `origin/main`; the measurement
branch `65-abl` at `42891f75`); the findings land on branch **`748-cost-of-one-wake`** on top of
`747-cost-table` (`f7055b1a`, §34) — no `src/` change, three prototype diffs and one line-count
instrument in scratch (`/opt/data/cache/scratch/m2`). The box was shared throughout with the sibling
sessions; every series below records its `loadavg`.

The frame's bill is §34.3's census (128 206.3 resumes a frame on the reference workload, clean window
**11.00 ms**, chips **11.95 ms**); this section explains what sits inside one of those wakes and
prices the levers that a change to the wake itself could reach. Nothing below replaces §34's counts
or moves the 11.50 ms budget.

### 35.1 The cost model of one wake, on this host

A wake is: **engine pick → resume machinery → `cont.MoveNext()` → chip body (and the suspension that
ends it)**. On the reference workload window (frames 1400–2400, §34.3) the per-chip counts and totals
are M1's census; the split inside a body is the bench's.

| chip | resumes/f | machinery ns | body ns | total ns a wake | ms/frame | source |
|---|---:|---:|---:|---:|---:|---|
| SystemControlUnit | 78 592.5 | 3.6 | 72.5 | **76.1** | **5.98** | §34.3 census |
| CPU | 42 955.5 | 2.6 | 117.3 | **119.9** | **5.15** | §34.3 census |
| Video | 4 400.0 | 7.5 | 83.7 | **91.2** | **0.40** | §34.3 census |
| Sound | 753.2 | 5.0 | 317.7 | **322.7** | **0.24** | §34.3 census |
| TimersAndEvents | 438.0 | 9.7 | 120.5 | **130.2** | **0.06** | §34.3 census |
| Controllers | 455.3 | 2.6 | 137.8 | **140.4** | **0.06** | §34.3 census |
| Blitter | 611.9 | 2.4 | 92.9 | **95.3** | **0.06** | §34.3 census |
| **the chips** | **128 206.3** | | | | **11.95** | §34.3 census |

The segments, with the code that runs and the source of each number:

1. **The batch pick (not in the chip bracket).** `Engine.Run` calls `NextInstant()` — 142 B of Tier1
   x64, which calls `PriorityQueue<Entry,Key>.TryPeek` out of line — and `DrainInstant(t)` — 1978 B,
   13 PGO inlinees + 35 single-block inlinees — picks the smallest `Seq` among the ready dated,
   immediate and queued sources and has `ExecuteDate`/`ExecuteImmediate` inlined into it. This is
   per *batch*, not per wake, and M1's chip brackets start after it; the census closure puts it in
   the rent gap (§34.5), so no ns a wait is claimed for it here (open item, 35.9).
2. **The resume machinery: 2.6–9.7 ns a wake (counted, §34.3).** The x64 is small and inlined:
   `Chip.Disarm` is 2 stores (`Armed = 0; WakeToken++`, 10 B), `Chip.DropDate` is a test + a null
   store + a flag clear (25 B), `Chip.TakeDate` 15 B; `Engine.DropDate` (222 B) removes the chip from
   `_datedList` only when it held a date; `CountRun` is a bounds-checked increment of `_runs[index]`.
   `Chip.Arm` is `Armed++` and a load (8 B). The 7.5–9.7 ns on Video/Timers is the census's bracket
   seeing the same machinery plus their dated-list and timer work.
3. **`cont.MoveNext()` — the continuation dispatch.** `ISimContinuation.MoveNext` is an interface
   call. PGO guards the hot engine call sites (`DrainInstant`, `ExecuteImmediate`) with a type
   compare against `SystemControlUnit`'s `Box<Run>` and calls its state machine directly, with the
   `Box.MoveNext` wrapper inlined (Done test, `Version++`, free-list push with two
   `CORINFO_HELP_ASSIGN_REF` write barriers, guarded parent cascade, else `tail.jmp` through
   `ISimContinuation`). A **CPU wake misses that guard** (its continuation is
   `Box<M68000+<ReadCycleAsync>>`) and takes the interface resolution-cell call at that site.
   `Box<T>.MoveNext` itself (117–248 B) calls its state machine directly; one completed async frame
   is the bench's **B − C** contrast.
4. **The body: 43.1–50.0 % of the frame's chip time (counted, §34.3).** The chip's own code plus
   the suspension that arms its next wake. Bench split on a fresh trace (16 alternating passes after
   a 4-run warm-up; steady-state tail of the 16, load 4.4–4.6): A (suspend) **112.3**, B (answer
   inline) **54.3**, C (no async) **42.3**, D (= A's control) **111.5 ns/bus cycle**; **A − B
   (suspension) ≈ 58 ns/cycle**, **B − C (async frame) ≈ 12 ns/cycle**, A − D ≈ 0. With 1.42 resumes
   a bus cycle that is **≈ 41 ns a resume for the suspension** and **≈ 8.7 ns a resume for the async
   frame** (the bench's split; the census is the arbiter for the frame's bill).
   **Caveat**: the bench allocates its `Wake` (48.4 B a resume, 20.58 MB over 425 097 resumes) while
   the machine pools `QueuedResume` and uses the struct `_imm` ring (`alloc_mb_per_frame` 0.01); the
   bench also links only the CPU, no SCU/chips.
5. **The suspension side, inside the body.** At an `await` the compiler spills the whole awaiter
   into the state machine: **40 B** for `WaitForOneAwaiter` (CPU, Video, Controllers) and **136 B**
   for `WaitForAwaiter` (SCU, Timers) — Tier1 code carries a `CORINFO_HELP_BULK_WRITEBARRIER` call
   around each spill. The first suspension of a coroutine invocation rents a pooled
   `Box<TStateMachine>` and copies the whole state machine into it (112 B for
   `M68000+<ReadCycleAsync>`, 200 B for `SystemControlUnit+<Run>`) with `CORINFO_HELP_CHECKED_ASSIGN_REF`
   + `BULK_WRITEBARRIER`; later suspensions reuse the box. Then `Engine.WaitForOne`/`WaitForEither`
   arms the chip, holds the date (`HoldDate`), looks up the log/subscriber set and inserts the
   40 B `Subscriber` (`AddOrReplace`/`InsertOrdered`, a write barrier). A completed frame returns its
   box to the per-type free list with **two** `CORINFO_HELP_ASSIGN_REF` write barriers
   (`_nextFree = s_free; s_free = this`).

**Conversion.** On this workload 10 ns a wake is **1.28 ms/frame** across all 128 206 resumes
(0.43 ms if only the 42 956 CPU wakes; 0.79 ms if only the 78 593 SCU wakes). The measured prototype
in 35.7 is the check on that arithmetic: removing a dead 32-byte argument from the enqueue path
read −0.59 ms/frame.

### 35.2 The generated x64 (sub-question 1)

Captured with `DOTNET_JitDisasm=<method>` and `DOTNET_JitDisasmSummary=1` on the Release harness
(boot, 60–80 frames; Tier1 listings; `DOTNET_JitStdOutFile` keeps the disassembly out of the
harness's own stdout). `DOTNET_TieredPGO` is on by default, so the shipping code is Tier1 with
Dynamic PGO; `Engine.Run` is Tier1-OSR. **There is no `SimContinuation` struct in the tree** —
`ISimContinuation` is implemented by `SimNode`; concrete continuations are the pooled
`SimTaskBuilder.Box<TStateMachine>` class and `ActionContinuation` (external `ValueTask` test chips
only). The interface dispatch answer is therefore: **the hot engine call sites are guarded
devirtualised to a concrete Box type (one class compare + direct call) with an interface tail jump
fallback; the awaiter `Register(ISimContinuation)` call is a generic constrained call resolved to
the struct method, never boxed.** No call site boxes a struct continuation.

| method (Tier1 unless noted) | code | PGO inlinees + single-block | RNGCHK blocks | what the x64 shows |
|---|---:|---:|---:|---|
| `Engine.DrainInstant(long)` | 1978 B | 13 + 35 | 1 shared | `ExecuteDate`/`ExecuteImmediate` inlined; branchy pick (`pick` 1/2/3), `PriorityQueue.TryPeek` call per turn, 3-source `Seq` compare; guarded type compare → direct `SystemControlUnit+<Run>:MoveNext`; fallback `call [r11] ISimContinuation:MoveNext` |
| `Engine.ExecuteImmediate(long)` | 554 B | 5 + 16 | 1 (3 jump sites: `_imm`, `_datedList`, `_runs`) | 24 of the 32 B slot read scalar, two refs nulled; `DropDate`/`Disarm`/clock/`CountRun` inlined; two `tail.jmp ISimContinuation:MoveNext` (guard misses) |
| `Engine.EnqueueResume(...)` | 444 B | 0 + 2 | 1 (`_imm`) | immediate path stores Chip/Continuation with **2× `CORINFO_HELP_ASSIGN_REF`**, Token/Seq; queued path calls `QueuedResume.Reset` and `tail.jmp PriorityQueue.Enqueue` |
| `Engine.FireSubscriptionsSet` | 913 B (654 B in P1) | 2 + 28 | 1 | prologue zeroes **96 B of stack** for the `WakeReason` temp (GC ref); fast `HasSingle` path copies 40 B `Subscriber` to regs, zeroes its 5 qwords, builds `WakeReason` on stack, calls `EnqueueResume` (inlines its immediate path) |
| `Engine.NextInstant` | 142 B | 0 + 2 | 0 | `TryPeek` is a call; `_minDateDirty` branch; O(1) min date |
| `Engine.Execute(Entry,long)` | 658 B (**Tier0** in boot) | — | — | switch on `QueuedResume`/`ApplyWrite`; queued resume path not promoted in the boot capture |
| `ValueLog.IndexAfter` / `IndexBefore` / `HasRecordAfter` / `Append` | 133 / 100 / 61 / 169 B | small | 1 each | ring index `& _mask` still bounds-checked; `IndexAfter` bounds check **inside the walk loop**; `Append` copies 40 B `Record` (vmovdqu + mov) and calls `CORINFO_HELP_ASSIGN_REF` for `Channel.Name` |
| `SubscriberSet.AddOrReplace` | 1051 B | 2 + 10 | 1 | `HasSingle` fast path; promotes to `List<Subscriber>` only on a second subscriber |
| `WaitForOneAwaiter.IsCompleted` / `Register` | 178 / 1047 B | — | — | inlined into `M68000+<ReadCycleAsync>:MoveNext` (1383 B) at the hot suspend; `WaitForAwaiter.IsCompleted` (3×) and `Register` (3×) remain calls in the SCU's 2916 B `Run` state machine |
| `SimTaskBuilder.AwaitUnsafeOnCompleted<...>` | 171 B | 2 + 5 | 0 | rent box, `CHECKED_ASSIGN_REF`, `BULK_WRITEBARRIER` 112/200 B (first suspension), then `WaitForOne` call |
| `Box<T>.MoveNext` | 117 (SCU) / 248 (CPU ReadCycle) B | 0–1 | 0 | direct call to `TStateMachine.MoveNext`; on Done: `Version++`, 2× `ASSIGN_REF` free-list push, guarded parent direct call or interface `tail.jmp` |
| `Chip.Arm` / `Disarm` / `DropDate` / `TakeDate` | 8 / 10 / 25 / 15 B | 0 | 0 | 1–4 instructions each |

`[MethodImpl(AggressiveInlining)]` is honoured on the tiny awaiter/builder members (`GetResult`,
`SetResult`, `Start`), but `AwaitUnsafeOnCompleted` still appears as a call (171 B) despite the
attribute, and the big multi-input `WaitForAwaiter` accessors are not inlined into the SCU's state
machine. Bounds checks are present on every ring array access (`_imm`, `_datedList`, `_dueChips`,
`_runs`, `_records`, `SubscriberSet.Extra`): one shared `CORINFO_HELP_RNGCHKFAIL` block per method
with several jump sites; the JIT does not prove the masked index (`& (len − 1)`) is in range. The
`BreakWhen` condition is one null test per batch in `Run`; `Paused` one byte test. No `PauseWhen`
exists in this tree.

### 35.3 The stack and the stacks (sub-question 2)

`SimTask.cs` is 287 lines: `ISimContinuation`, `ISimAwaiter`, `SimTask`/`SimTask<T>`, the two builders
and their two pooled `Box<TStateMachine>` classes. The coroutine's "stack" is a **linked chain of
pooled Box objects**, one per active async frame: `Parent` (ISimContinuation) at +0x08, `Version`
+0x10, `Done` +0x14, `_nextFree` +0x18, `StateMachine` at +0x20. Measured box sizes (managed struct
size + 32 B from the method table: `SimNode`'s Parent/Version/Done/_nextFree plus the method table;
the GC sync block sits in the 8 B before it): CPU `Run` 88 B, `ClocksAsync` 96, `ReadCycleAsync` 144; SCU `Run`
232; Timers `Run` 192; Video `Run` 96; Sound `Run` 192; Controllers 192; Blitter 232; Disk 112;
Floppy 208; ACIA 192. Sum of every box type the CPU can make: **13 000 B** (attr). The sampled async
chains on the 300k-cycle bench trace run **1–14 frames** (most common 4: `ClocksAsync<IdleAsync<MoveNext`,
then 1, 3, 8, 10; deepest 14: `ReadCycleAsync<ReadWordAsync<...<ExecuteAsync<MoveNext`), typically 2–4;
each chip has its own chain (the SCU's `Run` is one frame of 200 B state + its awaited sub-frames).

What a suspend costs in stores: the continuation is one object reference (8 B in `Chip.DateContinuation`,
`Subscriber`, `ImmediateResume`, `QueuedResume`) — there is **no struct continuation to shrink**.
The bytes are in the **awaiter spill**: 40 B (`WaitForOneAwaiter`: Chip 8 + Channel 16 + instant 8 +
afterSeq 8) or **136 B** (`WaitForAwaiter`: chip 8 + 5 channel/seq pairs) written into the box's state
machine with a `BULK_WRITEBARRIER` call each suspension; plus the one-time whole-state-machine copy at
first suspension (112/200 B), plus `Subscriber` 40 B on each subscription insert, plus the 2 write
barriers when a frame completes. A prototype replacing each 16 B `Channel` in both awaiters with a
4 B (Kind, Id) key (40 → 32 B, 136 → 72 B, no channel-name GC refs) was **slower** — see 35.7, P3
(+0.28 ms/frame, 3/3): reconstructing the `Channel` at each `IsCompleted`/`Register` costs more than
the 56 B spill it saves. Shrinking the struct is not a local change worth making; a shared shape
would need the async lowering itself (#168's territory).

### 35.4 Data locality (sub-question 3)

**Layout (measured):** pointer 8; object 24 B; `Engine` 248 B (the hot loop touches 5 lines of it);
`M68000` chip object **368 B / 7 lines** (the chip base class plus the CPU's fields); continuation box
average **112.7 B / 2.8 lines** on a CPU wake; `ValueLog` object 2 lines; `Channel` 16 B; `Record`
40 B; `SimTask`/`SimTask<T>` 16 B; `WaitForOneAwaiter` 40 B, `WaitForAwaiter` 136 B; `Subscriber` 40 B
in memory as **Chip, Continuation, From, Token, AfterSeq** (the runtime has already put the two GC
refs first); `ImmediateResume` 32 B (Chip, Continuation, Token, Seq).

**Counted lines a real CPU wake walks.** Scratch instrument (`LocalityProbe.cs` in the scratch copy:
pins nothing, reads the object base from the reference itself, adds the 64-byte lines of each hot
object span/slot, deduplicates per wake; boot 25 frames Release, loadavg 5.76, 240 000 sampled CPU
wakes of 960 000, every 4th):

| what the wake touches | distinct lines (average) |
|---|---:|
| `Engine` object (240 B) | 5.00 |
| CPU chip object (368 B) | 7.00 |
| continuation box (112.7 B) | 2.80 |
| queue entry / `_imm` slot (32 B, avg) | 1.03 |
| Answer `ValueLog` object | 2.00 |
| Answer ring, two newest records (2 × 40 B) | 3.00 |
| `SubscriberSet` (single subscriber inline) | 2.00 |
| `_runs` slot | 1.00 |
| `_wireLogs` table slot | 1.00 |
| `_datedList` slot (when the chip held a date, 31 % of wakes) | 0.31 |
| **union distinct lines per CPU wake** | **24.27** (histogram: 23: 19 870; 24: 140 993; 25: 72 598; 26: 6 539) |

**Cache cost on this host** (pointer chase in one 64-byte-strided array, median of 5 reps, loadavg
4.19–4.42): 4 / 32 / 48 KB **0.76 ns/load** (L1); 1 MB **4.17** and 3 MB **6.88** (L2); 12 MB
**20.57** (L3, 24.56 in an earlier series); 32 MB **144.6–146.4** and 128 MB **166.7** (DRAM under
the shared box's load). The 24.3 lines span ~1.5 KB and are the reused working set of every wake
(the same 40-odd logs, boxes and subscriber sets), so most are L1/L2-resident; there is no
pointer-chase-style miss chain to remove. Reordering `ImmediateResume`/`Subscriber` is already done
by the runtime (refs first) or costs at most a line; the engine/chip objects are multi-line by size.
**No locality lever is priced as a win**: a 2–3 line reduction at L1 is ~2 ns/wake (0.1 ms/frame at
58k–128k wakes), below the readability cost of splitting fields into hot/cold objects, and it was
not prototyped.

### 35.5 SIMD / intrinsics (sub-question 4)

Host supports AVX2, **not AVX-512** (`Avx512F.IsSupported == false`; `Vector256.IsHardwareAccelerated
== true`). Scratch microbenchmarks (`/opt/data/cache/scratch/m2/microbench`, Release, loadavg 6.4):

| candidate | scalar today | vector / alternative | measured delta | projected on the reference frame | verdict |
|---|---|---|---:|---:|---|
| video 16-pixel group (`Video.TryEmitLowBlock`, 4 000–4 001 groups/f) | **13.1 ns/group** (16-iteration shift/mask + palette lookup; verified against AVX2 on 1 000 random word sets) | AVX2 `ShiftRightLogicalVariable` + `GatherVector256` + `Vector256.Narrow`: **2.9 ns/group** | **10.2 ns/group** | 10.2 × 4 000 = **0.041 ms/frame** (0.4–0.5 % of the frame); `TryEmitLowBlock` itself is 0.076–0.104 ms/frame (§34.4) | **not worth it**: ~35 intrinsic lines + AVX2 guard/fallback for 0.04 ms |
| blitter word loop (`Blitter.Logic[_lop].Apply` delegate) | **2.17–2.70 ns/word** | switch statement **1.60–1.64 ns/word** | **0.55–1.06 ns/word** | ~128 words/frame full run (306 736 accesses / 2 400) → **≤0.0003 ms/frame** | **not worth it**; SIMD does not apply to a word-at-a-time bus-access FSM |
| sound block (`Sound.AdvanceBlock` → `MixEntry`, 5 008 entries/frame) | not microbenchmarked: the **whole** sound BlockPath is **0.208 ms/frame** on the reference workload (§34.4, 753 wakes, 2 259 calls) | table-driven 3-channel volume lookup + signed DAC; AVX2 gather + fallback | not measured (ceiling below) | ceiling **< 0.21 ms/frame**, mix is a fraction of it | **not worth it** on the owner's readability bar; M5 owns where the 2.4 ms sound-on cost actually sits |

The video prototype was verified output-identical (1 000 random `r0..r3` against the scalar loop)
before timing; the first two reps (54 → 13 ns) were tiering warm-up, the steady readings are quoted.

### 35.6 The runtime and its switches (sub-question 5)

**Runtime version (counted):** `dotnet --list-sdks` 11.0.101; `dotnet --list-runtimes`
`Microsoft.NETCore.App 11.0.1` and `Microsoft.AspNetCore.App 11.0.1`; the releases index's newest
entry is **11.0.1** (2026-12-08, active, STS); the newest LTS is **10.0.16** (older, cannot run a
`net11.0` build without retargeting); `12.0/releases.json` is 404. **No newer runtime exists to
pair** — the installed 11.0.1 is the latest GA, so there is no runtime-version lever today.

**Host JIT switches, alternating pairs** (default vs switch off; 3 pairs each, `scripts/measure-reference.py`,
loadavg 3.5–9.3; window mean and the load-robust `cpu ms/frame`; A = default, B = switch off, so a
positive delta is a regression):

| switch off | median Δ window ms | spread | median Δ cpu ms/frame | spread | sign | instructions |
|---|---:|---|---:|---|---|---|
| `DOTNET_TieredPGO=0` | **+5.08** | +4.50 .. +5.66 | **+3.171** | +2.978 .. +3.382 | regressions 3/3 | 24 950 568 = |
| `DOTNET_TieredCompilation=0` | **+6.09** | +5.65 .. +6.20 | **+3.652** | +3.004 .. +3.819 | regressions 3/3 | 24 950 568 = |
| `DOTNET_TC_QuickJitForLoops=0` | **+1.13** | +1.03 .. +1.34 | **+0.723** | +0.525 .. +0.736 | regressions 3/3 | 24 950 568 = |
| `DOTNET_ReadyToRun=0` | +0.07 | −0.75 .. +0.58 | 0.000 | −0.158 .. +0.190 | neutral (signs mixed) | 24 950 568 = |

**The defaults are the levers**: the shipping configuration is already the fastest one; turning
tiering/PGO/QuickJit-for-loops off costs 1.1–6.1 ms a frame, and ReadyToRun off is neutral. If a
switch were ever applied, it must be applied to the harness process's environment (not the build);
none is worth applying. **Folds verified once** with all four off on the Debug build, 1 400 frames,
reference workload: `digest_sha256 4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`,
`stream_sha256 f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9`, `batches 40 276 303`,
`frames_to_desktop 380`, `instructions 9 688 693` — identical to the clean baseline.

### 35.7 The three scratch prototypes (measured pairs, 3 alternating pairs each, clean base at `42891f75`, loadavg 2.6–3.0)

| # | what changes | files | result vs clean base | instructions | folds | verdict |
|---|---|---|---|---|---:|---|---|
| **P1** | `WakeReason` is built and passed into `EnqueueResume` on every fire even in Release, where it is never read. Prototype: make the struct empty under `#else` (Debug sees the original text). | `src/TheST.Machine/Wakes.cs` (+12 lines, `#if DEBUG` guard/stub) | **−0.59 ms window** (−0.72 / −0.57 / −0.59), **−0.373 cpu ms/frame** (−0.489 / −0.294 / −0.373), **3/3 negative**; `FireSubscriptionsSet` Tier1 **913 → 654 B** | 24 950 568 = | Debug build (original struct) digest `4dccc119…` / stream `f30639e7…` / batches 40 276 303 / instructions 9 688 693 / desktop 380 = baseline | **the one measured win**; landable as an internal `#if DEBUG` parameter/call-site (leave public `WakeReason` untouched) |
| **P2** | Store `Record` without `Channel.Name` (40 B + GC ref → 32 B, no write barrier): custom struct exposes `Channel` by (Kind, Id) and an empty name. | `src/TheST.Machine/Record.cs` (24-line struct) | −0.13 ms window (−0.16 / −0.13 / +0.06), −0.057 cpu ms/frame; 2/3 negative, not decided; microbench says `ValueLog.Append` 1.55–1.81 vs 0.38 ns/append (1.2 ns saved × ~192k appends/frame predicted 0.23 ms, not seen) | 24 950 568 = | Debug digest `4dccc119…` / stream `f30639e7…` / batches 40 276 303 / instructions 9 688 693 = baseline | **neutral / not worth**: public `Record` shape changes, `Channel.Name` lost in traces; the barrier was not the cost |
| **P3** | Replace each 16 B `Channel` in `WaitForOneAwaiter`/`WaitForAwaiter` with a (Kind, Id) key and reconstruct at `IsCompleted`/`Register` (40→32 B, 136→72 B, drops channel-name GC refs). | `src/TheST.Machine/Chip.cs` (awaiters) | **+0.28 ms window** (+0.28 / +0.10 / +0.65), +0.190 cpu ms/frame, **3/3 positive** (slower) | 24 950 568 = | not claimed (no win) | **rejected**: reconstructing the Channel per check/registration costs more than the spill bytes saved |

### 35.8 The ranked lever list for D1 (#752) / D2 (#753)

**Reachable per-wake levers with a measured number on the reference workload:**

1. **P1 — compile the dead `WakeReason` argument out of the Release enqueue path. −0.59 ms/frame
   window (−0.37 cpu ms/frame), folds identical.** Changes: `Wakes.cs` + the internal
   `Engine.EnqueueResume`/`QueuedResume` signature or call sites under `#if DEBUG` (the prototype
   only emptied the struct in Release, +12 lines; the engine's internal callers can instead omit the
   argument in Release, leaving the public `WakeReason` API as is). Readability cost: ~10–15 lines
   of conditional compilation and a comment; no model change. **Evidence tier: counted** (3/3
   alternating pairs, clean base; JIT code 913 → 654 B; instructions equal; Debug folds equal).
   **Landed** on branch `752-p1-wakereason` (`0505252f`) in the owner's chosen shape A — `WakeReason`
   is a DEBUG-only payload (see 35.11).

**Not levers, measured (ranked after the one win):**

- P2 `Record` 40 → 32 B / no GC ref: **−0.13 ms window, −0.06 cpu, 2/3 negative → neutral**. Readability
  and API cost (public `Record` shape, `Channel.Name` lost in trace text) — do not land on this
  evidence. **Counted.**
- P3 smaller awaiters (channel keys): **+0.28 ms, 3/3 slower** — reject. **Counted.**
- **P4 dispatch-guard split** (scratch, on top of P1): split the resume call site by `chip.Id` so the
  CPU gets its own PGO type profile. The Tier1 x64 then guards a CPU Box type where the profile is
  single (`Box<AluIntoRegisterAsync>` in `DrainInstant`) and calls a few state machines directly, but
  the CPU continuation is **polymorphic across its async state machines** — most CPU wakes still
  take the interface fallback — and the dispatch code grows (`DrainInstant` 1978 → 2323 B,
  `ExecuteImmediate` 554 → 637 B). Pairs vs P1: **+0.05 ms window** (+0.05 / +0.18 / −0.30), **+0.09
  cpu ms/frame**, signs mixed → neutral; rejected, scratch only (see 35.11). **Counted.**
- Video AVX2 group loop: **−0.041 ms/frame projected** (10.2 ns × 4 000 groups; microbench 13.1 → 2.9
  ns/group verified equal), ~35 intrinsic lines + fallback — below the owner's bar. **Measured
  microbench + derived projection.**
- Blitter delegate → switch: **≤0.0003 ms/frame** (0.55–1.06 ns/word × ~128/frame) — not worth.
  **Counted microbench.**
- Sound block SIMD: whole Sound BlockPath ceiling **0.208 ms/frame**; mix is a fraction, requires
  gathers/fallback — not worth. **Counted ceiling (§34.4) + derived.**
- Bounds-check elimination (`Unsafe`/`MemoryMarshal`) on the ring arrays: 1 shared `RNGCHKFAIL` block
  per hot method with 2–10 jump sites; est. **≤0.1 ms/frame derived**, not prototyped; unsafe and
  readability cost — not worth without a pair. **Derived/unverified.**
- Data-locality compaction / field reordering: **24.3 distinct 64 B lines per CPU wake** counted;
  runtime already refs-first; lines are the reused working set (L1 0.76 ns, L2 4–9, L3 20–25, DRAM
  145–167 ns measured) — headroom ~2 ns/wake, below readability cost. **Counted + derived.**
- Runtime switches: defaults are already optimal (off costs +1.1 to +6.1 ms; ReadyToRun off neutral);
  runtime 11.0.1 is the newest available. **Counted.**

**Unpriced, and why:** the batch pick (`NextInstant` + `DrainInstant`'s 3-source pick) is per batch,
not per wake, and sits in the census's rent gap (§34.5); the fresh x64 shows a `PriorityQueue.TryPeek`
call and a 1978 B inlined dispatcher, but its cost is inside 34's closure spread and is not claimed
here. It belongs to M1's between-wakes work, and to D2's "fewer and fatter wakes" question rather
than to this per-wake list.

### 35.9 What was measured and found not worth it (the neutral findings)

- `DOTNET_ReadyToRun=0`: neutral (median +0.07 ms, cpu 0.000, signs mixed) — the only switch that
  did not cost.
- `Record` without its 8-byte `Channel.Name` ref: 1.2 ns/append microbench saving not visible on the
  full workload (−0.13 median, 2/3) — a neat micro-win that dies in the frame.
- Shrinking the awaiters (P3): slower, not faster — the spill is not the bottleneck the arithmetic
  suggested.
- AVX2 video, AVX2 sound, blitter switch: all below 0.05 ms/frame or not applicable to the protocol.
- Ring bounds checks: present and visible in every hot listing, but the compare+branch is below the
  bar for an unsafe rewrite.
- **Found beside the ticket (tree-level):** `tools/cpu-dissection/Program.cs`'s `Report` prints the
  paired delta as **`deltas.Average()`** while §31.7/FINDINGS call it the paired **median** (the
  alternating protocol's datum), and `Bench`'s 4 warm-up runs are not enough for tiered PGO to
  promote: on this host the first 7–8 timed passes are still the tiering ramp (A 210 → 34 ms/pass),
  so a `bench 8` median (193 ns/cycle) is ~1.7× the steady state (112 ns/cycle). Filed as **#755**
  with the symptom and the fix (median + warm-up/tail). A fresh trace was also needed: the old
  300k-cycle trace predates #738, so the tree now replays to **157 816 instructions / 425 097 A/D
  resumes** (was 158 076 / 425 377 in the brief), `pc e0cdc2`, `sr 2300`, `a7 00000f16`,
  `same_work yes`.

### 35.10 Recipe and what is in the tree

All scratch (rent, under `/opt/data/cache/scratch/m2`; the trace stays in
`/opt/data/cache/scratch/dissect`): `trace-src` (capture + locality instrument), `base-src` (clean
`42891f75`), `proto-src` (P1), `proto2-src` (P2), `proto3-src` (P3), `microbench`, `ab-env.py`,
`ab/`, `jit/`.

```bash
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
cd <worktree on 65-abl>                         # base 42891f75 (src == 60110d2f)
dotnet build TheST.sln -c Release -v q --nologo
uptime                                          # record loadavg
python3 scripts/measure-reference.py --tag m2-smoke     # 11.89 ms, cpu 8.81, 24 950 568 instr, 58 364.8 pops/f

# JIT disassembly (one method per run; JitStdOutFile keeps stdout clean):
DOTNET_JitStdOutFile=out.txt DOTNET_JitDisasm='TheST.Machine.Engine:DrainInstant' \
  tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 80 --out /tmp/m2-jit
# methods read: DrainInstant, ExecuteImmediate, EnqueueResume, NextInstant, FireSubscriptionsSet,
# Execute, DropDate, CountRun, HoldDate, SubscribersOf, ValueLog.{IndexAfter,IndexBefore,HasRecordAfter,Append},
# SubscriberSet.AddOrReplace, SimTaskBuilder.AwaitUnsafeOnCompleted, Box<T>.MoveNext,
# SystemControlUnit/Timers/Video/M68000 Run + ClocksAsync/ReadCycleAsync MoveNext, Video.TryEmitLowBlock

# bench: fresh trace (boot --frames 120 Debug + temporary DissectCapture in M68000.BeginCycle/EndCycle
# and Engine.Debug.cs AfterRecordAppended, first 300 000 cycles kept in /opt/data/cache/scratch/dissect)
cd tools/cpu-dissection && python3 gen.py && dotnet build -c Release
dotnet bin/Release/net11.0/cpu-dissection.dll check     # 300 000 cy, 157 816 instr, 425 097 A/D, same_work yes
for i in 1 2 3; do dotnet bin/Release/net11.0/cpu-dissection.dll bench 16; done
# quote the tail 8 passes: A 112.3, B 54.3, C 42.3, D 111.5 ns/cy; A-B 58, B-C 12 ns/cy

# switch pairs: python3 /opt/data/cache/scratch/m2/ab-env.py {pgo,tc,qjfl,r2r} (3 alternating pairs each)
# microbench: cd /opt/data/cache/scratch/m2/microbench && dotnet run -c Release -- layout|chase|simd|blitter|record
# prototypes: scripts/ab-reference.py base-src/harness proto-src/harness --pairs 3 --out ...
# folds: Debug 1400 frames reference workload -> digest/stream/batches/instructions equal baseline
```

**In the tree (this branch `748-cost-of-one-wake`, on top of `747-cost-table`):** this FINDINGS §35
only; no `src/`, no tool, no script (the instrument stayed scratch, as §31.1/§34.7 require). The three
prototype diffs and their outputs are named in 35.7 and stay scratch; the win in 35.8 is the input to
D1, not a change made by this ticket.

### 35.11 Landed: P1 shape A, and the dispatch-guard split prototyped (2027-01-02)

**P1 landed as shape A — `WakeReason` is a DEBUG-only payload.** Branch `752-p1-wakereason` on top
of `748-cost-of-one-wake` (rebased onto `main` for landing): `src/TheST.Machine/Wakes.cs` keeps the
three-word witness under `#if DEBUG` and compiles an empty Release `WakeReason` (no payload, same
public members, defaults — ADR 0008 §6). Source commit `0505252f` on the branch; no other `src/`
change. Re-measured after the edit against the clean `42891f75` build, 3 alternating pairs at
loadavg 2.8–2.9: window **−0.60 ms/frame** (−0.60 / −0.55 / −0.61), cpu **−0.423 ms/frame**
(−0.462 / −0.346 / −0.423), 3/3 negative; `instructions 24 950 568` identical; peeks correct.
Debug 1 400 frames reference workload folds on the pre-#740 tree:
`digest_sha256 4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`,
`stream_sha256 f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9`, batches
40 276 303, frames_to_desktop 380, instructions 9 688 693 — all equal to that baseline. On the
current `main` tree (with #740–#742) the same reference Debug run reads
`digest_sha256 1eb490524eadffe6b78213d387c100a30f0b153857baa657058a177ac19bb7df`,
`stream_sha256 1d273f9ca0dc18ade2409385f7f457960737df7e81e45d76281e3effb8237a15`, same
batches/instructions/desktop; the rebased P1 branch matches it as well.

**P4 — the dispatch-guard split, scratch only.** `proto4-src` (on top of the P1 branch) branches each
of the three resume sites (`ExecuteDate`, `ExecuteImmediate`, `Execute(QueuedResume)`) on
`chip.Id == Machine.CpuId` so the CPU gets its own call site and PGO type profile. The Tier1 x64
shows the split worked mechanically (`DrainInstant` now guards `Box<AluIntoRegisterAsync>` and calls
`TrailingFetchAsync`/`Box<ClocksAsync>` directly in places), but the **CPU's continuation is
polymorphic across its 104 async state machines**, so most CPU wakes still take the interface cell;
the code grew (`DrainInstant` 1978 → 2323 B, `ExecuteImmediate` 554 → 637 B). Against the P1 build,
3 alternating pairs (loadavg 2.1–2.2): window **+0.05 ms** (+0.05 / +0.18 / −0.30), cpu **+0.09
ms/frame** (−0.156 … +0.100), signs mixed → **neutral**. Rejected; no source change, the prototype
stays in `/opt/data/cache/scratch/m2/proto4-src`. The "CPU misses the guard" finding is therefore
not a missing single type guard: a call-site split cannot give a polymorphic continuation a direct
call, and the fallback is already a predictable indirect call.

## 36. W1 measured from play (#744): Brain Damage end to end (99.5 M blit words) and Rick Dangerous in play

The reference workload's mix (§33) is the six blocks the fixture's author guessed from the chips, and
the only software this tree had been measured *running* was the desktop boot and §31.5's windows of
the owner's game. #744 asked for the census over the titles the tree can boot, and the first pass
answered it with plain-boot title/menu windows (no input, no Pexec). The owner's correction was
plain: **measure games while they are played**. This section records the two played runs that were
taken — a downloaded Atari STe demo run end to end, and a 1989 game played from its revival guide —
with the end-to-end statistics, before the sample is widened. All rows are deterministic machine
counters or bus-cycle I/O reads; wall time is unused.

### 36.1 The two runs, the instrument and the witnesses

**Instrument (scratch, not committed).** A copy of this tree at `42891f75` (`w1-harness`) moves
`CycleObserver` out of `#if DEBUG` in `M68000.Emulator.cs`, invokes it unconditionally in
`M68000.Bus.cs`, and adds `tools/validation-harness/IoHistogram.cs` and two switches to
`BootCommand.cs`: `--iohist FROM:TO:FILE` (window histograms of reads/writes per I/O address, ack
vectors, value histograms, and the last value written to held registers `$FF8900/01/20/21`,
`$FF8A3A–3D`, `$FF8260/64/65`, `$FF820A`) and `--ioseries FILE:FROM:TO` (one row per frame of deltas:
instructions, bus cycles, interrupts, ack vectors, blitter transfers/words/grants, disk commands,
YM select/data writes, palette words, mode/sync/scroll/base writes, sound writes, blitter register
writes, video-counter/GPIP/IKBD/`_frclock`/`_hz_200` reads, total I/O). Built `-c Release`; the
instrumented frame loop costs ~10 ms a frame as before, and nothing in the repo's `src/` changed.

**Brain Damage (Aggression & Kruz, Atari STe, 1993).** Provenance: pouët prod 4631 →
`https://ftp.untergrund.net/users/ltk_tscc/fujiology/ST/A/AGGRESSN/BRAINDMG.ZIP` (1 379 807 B, sha256
`59839d689309c40f1c7a16ec031fd93fd02e299d6026470bc52a400f44301280`); members `BRAIND_A.MSA`
(839 428 B, sha256 `515c0b4a762c4bc9…`), `BRAIND_B.MSA` (836 990 B, `335b7b0abc593c2d…`) and
`BDAMAGE.DOC` ("boot from disk 1. Insert disk 2 when prompted"). One run:

```
boot --frames 22500 --keep-frames --floppy BRAIND_A.MSA --insert-at 2300:BRAIND_B.MSA \
     --ioseries bd-series.json:2:22500 --iohist 7568:8568:bd-iohist.json \
     --frame-out bd-22500.ppm --out bd-end
```

The demo's own `Insert disk 2` screen is up at frame 2300; the swap at that boundary carries it on
with no further prompt. Screen witnesses: the disk-1 text at 600–2100, `Insert disk 2` at 2300,
the logo at 6000, the Necronomicon contact card at 12000, a glenz scene at 18000, and **`AMEN.`**
at 22500. The demo body ends at **frame 20 249**; from 20 262 on the machine is in the final `AMEN.`
loop (2 239 frames measured, constant per-frame signature below), not back at the desktop.

**Rick Dangerous (Core Design, 1989).** The owner's copy already in the cache
(`~/corpus-cache/blobs/05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B)
and the guide in `revivals/rick-dangerous/guide/` (`00-manual.md`, `03-walkthrough.md`; the measured
start schedule is `the-st-573`). Played on joystick port 1 with the manual's controls — `T` +
`space` at the cracktro, fire from 1700 to leave the title and the mission text, then right to
walk, fire+right for free flat shots, fire alone for an up-shot — 4 000 frames:

```
boot --frames 4000 --keep-frames --floppy 05a43357dff2f9ab.st \
  --scancode 0x14:1300:1301 --scancode 0x39:1600:1601 \
  --stick 1:0x80:1700:2100 --stick 1:0x08:2200:2600 --stick 1:0x88:2600:2640 \
  --stick 1:0x08:2680:3000 --stick 1:0x80:3000:3010 --stick 1:0x08:3020:3400 \
  --stick 1:0x88:3400:3420 --stick 1:0x08:3440:3900 \
  --ioseries rick-series.json:2:4000 --iohist 1753:3900:rick-iohist.json
```

Witnesses that the machine is *playing*: player x (`0x03C33E`, the guide's address, 16-byte peek
at `0x03C33C`) reads `0x0008` at f 1701 (level loaded), then `0x004A` (74) at 2600, `0x0090` (144)
at 3000, `0x0034` (52) at 3400, `0x0054` (84) at 3900 — he walks, the x resets at 3400 (a room
change or a respawn) and he walks again; the frame at 4 000 is the playfield (score 000000, 6
bullets, 6 dynamite, 6 lives); the IKBD delivered 2 ACIA interrupts per schedule boundary — 22
inside the 1 753–3 900 window, 51 in the whole 4 000-frame run — so every injected event reached
the 68000.

### 36.2 Brain Damage, end to end

Per-frame figures in the phases (all means unless marked; frames 2–22 500 recorded):

| phase | frames | instructions mean / med / max | bus cycles mean | interrupts mean (max) | blitter transfers mean (max) | blitter words mean (max) | palette words mean (max) | FDC cmds |
|---|---:|---|---:|---|---:|---:|---:|---:|
| pre-swap (boot, disk 1, prompt) | 2 299 | 12 828 / 14 434 / 20 323 | 32 011 | 2.33 (25) | 0 | 0 | 0.15 (16) | 0.67/f |
| **demo body (2301–20 249)** | **17 949** | **14 203 / 14 540 / 30 899** | **28 218** | **3.85 (76)** | **13.19 (217)** | **5 541.5 (39 855)** | **91.1 (754)** | **1 409 total** |
| end loop (20 262–22 500) | 2 239 | 2 408.3 / 2 408 / 2 432 | 7 313 | 1.00 (1) | 8.00 (8) | 21 600 (21 920) | 8.00 (8) | 0 |
| whole run (2–22 500) | 22 499 | 12 882 / 14 434 / 30 899 | 26 514 | 3.41 (76) | 11.32 (217) | 6 570.9 (39 855) | 73.51 (754) | 2 947 total |

Demo-body totals: **254 923 137 instructions**, 506 482 383 bus cycles, **236 705 blit commands /
99 464 217 blit words**, 1 635 745 palette words, 49 829 Timer B acks, 1 409 FDC commands, 19 516
video-base writes, 501 frames of fine-scroll writes, 363 DMA sound control writes. Distribution over
the body's 17 949 frames (p50 / p90 / p99 / max):

| per frame | p50 | p90 | p99 | max |
|---|---:|---:|---:|---:|
| instructions | 14 540 | 19 929 | 21 564 | 30 899 (f 3471) |
| bus cycles | 31 762 | 36 232 | 37 397 | 40 020 (f 10 745) |
| interrupts | 1 | 2 | 76 | 76 (f 7570; 75 Timer B) |
| blitter transfers | 1 | 15 | 202 | 217 (f 10 501) |
| blitter words | 3 200 | 14 544 | 19 206 | 39 855 (f 13 626) |
| palette words | 0 | 754 | 754 | 754 (f 18 168) |
| Timer B acks | 0 | 0 | 75 | 75 |
| video-counter reads | 0 | 1 676 | 2 578 | 5 020 (f 18 187) |
| queue pops | 70 619 | 84 551 | 84 901 | 84 987 |
| subscriptions | 191 589 | 213 691 | 353 802 | 354 593 |

- **Blitter is the demo's dominant path**: 11 244 of 17 949 frames issue a blit (21.1 blits a frame
  on the 11 235 active frames), 11 235 frames have grants; the end loop is 8 blits / 21 600 words
  every frame (a 2-blit 39 855-word frame, f 13 626, executes 43 instructions — a HOG blit nearly
  starves the CPU; two more such frames are 938 and 312 instructions with 37 746–39 180 words).
  Blit commands (window 7568–8568): control `$FF8A3C` written 83 364 times = `0xC0` (BUSY + HOG, no
  SMUDGE, line 0; one write of `0x00`), `HOP` `$FF8A3A` = 0 (301), 1 (632), 2 (631) — all-ones,
  halftone word, skewed source; `LOP` `$FF8A3B` = 0 (631), 3 (549), 6 (82); `$FF8A3D` (FXSR/NFSR/SKEW)
  **never written** — skew amount 0 throughout.
- **DMA sound, not YM**: 0 YM data writes in the window (141 whole demo body, 0.01/frame); `SAMPMOD`
  held `0x0081` = **mono, 12 517 Hz**; `SCNTL` (`$FF8901`) toggled 0/1 12 times each in the window;
  `$FF8907/09/0B/0D` read 1 001 times each (once a frame, the buffer check).
- **Timer B** is the demo's raster clock: 42.59 interrupts/frame in the window (vector `$48`, ≈ 2 130
  Hz), bursts up to 75/frame on 1 130 frames; Timer A 0, Timer C 0, Timer D 0 in the body.
- Palette: 8 379 frames write palette words, up to 754/frame (f 18 168), mean 91.1 over the body.
- Loads are bursts, and only bursts: five disk windows carry the whole body's 1 409 commands —

| load window | frames | FDC commands | commands / minute | FDC interrupts | mean instructions |
|---|---:|---:|---:|---:|---:|
| 598–2 017 (disk 1, pre-swap) | 1 420 | 1 493 | 3 154 | 1 493 | 14 434 |
| 4 862–5 333 | 472 | 496 | 3 153 | 496 | 14 434 |
| 5 490–5 845 | 356 | 374 | 3 152 | 374 | 14 434 |
| 11 845–11 973 | 129 | 136 | 3 163 | 136 | 14 430 |
| 15 884–16 259 | 376 | 395 | 3 152 | 395 | 14 430 |

- **Idle share**: 882 demo-body frames (4.9 %) run under 2 000 instructions and issue no blit — the
  guest stops the CPU between parts (11–1 831 instructions, 5 259–14 089 pops, 18 790–49 166
  subscriptions): the only "spin" here is STOP, not polling; GPIP reads are 0 across the body
  (15.5/frame whole run, all in the loader).
- Loads are not the only disk use: the body also reads the video counter for beam sync on 1 879
  frames (up to 5 020 reads/frame), writes fine scroll on 501 frames (`$FF8264`, values 0x02…0x2E),
  and flips the screen base 19 516 times (1.09/frame mean; 383 word writes at `$FF8200` per 1 001-frame
  window). Mode stays low-res and sync 50 Hz.

### 36.3 Rick Dangerous, end to end

| phase | frames | instructions mean / med / max | bus cycles mean | interrupts mean (med / max) | Timer A/f | YM data writes mean / med / max | base writes | palette frames |
|---|---:|---|---:|---|---:|---|---:|---:|
| boot + disk load (2–657) | 656 | 10 892 / 14 402 / 17 754 | 25 984 | 5.26 (5 / 25) | 0 | 0.13 / 0 / 3 | 2 | 1 |
| cracktro wait (658–1 299) | 642 | 8 356 / 13 243 / 17 390 | 15 878 | 5.01 (5 / 6) | 0 | 0.25 / 0 / 3 | 0 | 1 |
| startup / title (1 300–1 700) | 401 | 10 756 / 10 664 / 17 451 | 37 121 | 5.01 (5 / 6) | 0 | 10.39 / 11 / 15 | 2 | 27 |
| **play (1 701–4 000)** | **2 300** | **12 152 / 11 235 / 14 324** | **36 053** | **18.46 (5 / 106)** | **13.44 (318 frames)** | **49.85 / 11 / 297** | **2 222 total** | **20** |
| play loop (1 753–4 000) | 2 248 | 12 185 / 11 440.5 / 14 324 | 36 015 | 18.77 (5 / 106) | 13.75 | 50.75 / 11 / 297 | 2 222 | 0 |

Play-loop detail (frames 1 753–4 000, N = 2 248): instructions median 11 440.5 (p90 13 938, p99
14 295, max 14 324, min 8 419 — even/odd frames 11 224 / 12 684: the guide's **two-frame pass**);
bus cycles median 36 527 (max 39 897); interrupts median 5 = VBL 1 + Timer C 4 (the TOS 200 Hz tick),
with **Timer A bursts to 99/frame** on 318 frames (30 906 acks — the gun and effect sounds); **YM2149
data writes median 11, mean 50.75, max 297** (114 076 writes in the loop; registers 0–13: tone/noise/
mixer 0–7 each 0.88/f, volumes 8–10 each 12.9/f, envelope 11–13 occasional); **video base flipped
every two frames** (`$FF8201/03` 1 063 writes each in the 2 148-frame window, 0 or 2 a frame);
palette 0 during the loop (the 20 palette frames in the play phase are the four 5-step fades of
1702–1751, up to 42 words/frame); **blitter 0, DMA sound 0, fine scroll 0, FDC commands 0, GPIP
reads 0, `_frclock` reads 0** in play — the game spins on its own VBL counter and never polls the
OS during play. Queue pops median 82 761, subscriptions median 126 587. Boot/load (436–648): 235
FDC commands in 213 frames = **3 310 commands/minute**, GPIP polled 1 577 times/frame on average in
the boot phase (up to 2 411)
— EmuTOS's `timeout_gpip`, not the game.

### 36.4 The reference guest, the boot-only sample and the two played rows side by side

| activity (per frame) | §33 guest, same instrument (window 1400–2400) | boot-only 24 windows (no input) | Rick Dangerous play | Brain Damage demo body |
|---|---|---|---|---|
| compute | 15 262 instr | 263–22 628, med 12 952 | 11 440 med (8.4–14.3 k) | 14 540 med (mean 14 203, max 30 899) |
| blit | 2 cmds / 288 words | **0 / 0** | 0 | **13.2 cmds / 5 541 words**, max 39 855 |
| palette | 16 words | 11/24 use, med 16, max 237 | 0 (title fades 16) | 91 mean, max 754 |
| YM writes | 2 data | 13/24 use, med 11 | **11 med / 50.8 mean** (max 297) | 0 |
| DMA sound | on, mono 12 517 Hz, loop | **0/24** | 0 | **on, mono 12 517 Hz**, SCNTL toggling |
| Timer B | ~10/frame | 6/24, med 1, max 237 | 0 | 2.8 mean; 42.6 in raster window, max 75 |
| Timer A | 0 | 3/24, max 160 | 13.4 mean bursts (max 99) | 0 |
| Timer C / Timer D | 4 / 0 | 20/24 4/f, 0/24 0 | 4.01 / 0 | 0 / 0 (body) |
| FDC commands | 0 in window (hits EOF), 58 a run | 0 | 0 in play; 3 310/min in load burst | 0 in parts; ~3 152–3 163/min in 5 load bursts |
| fine scroll | 0 | 0/24 | 0 | 501 frames (`$FF8264` 0x02–0x2E) |
| raster | low-res, 50 Hz | low-res, 50 Hz; sync switch 1/24 | low-res, 50 Hz | low-res, 50 Hz |

The two played rows are the ones the mix should be sized from; the boot-only table stays as the
title/idle baseline (STOP-idle rows at 263 instructions/frame, TOS keyboard-wait rows at 17 471).
Read together: the STe demo spends its frames in the blitter and DMA sound — 99 464 217 blit words
in 236 705 blits over 17 949 frames, a blit on 62.6 % of the frames — while the 1989 game plays at
~11 400 instructions/frame, 11 YM writes a frame and a base flip every two frames; neither title
polls the OS or touches the disk while it plays.

### 36.5 What the two runs cover, and what is still open for #744

Covered by the two played runs (counted): blitter HOG with LOP 0/3/6 and HOP 0/1/2 (halftone and
skewed-source pre-merge, no `FXSR/NFSR/SKEW` bits); DMA sound mono 12 517 Hz with SCNTL enable
toggling and a once-a-frame buffer read; Timer B raster bursts; fine scroll; palette rotation up to
754 words/frame; base flip every frame / every two frames; YM registers 0–13; Timer A effect bursts;
STOP-idle frames (4.9 % of the demo body); FDC load bursts at ~3 150–3 310 commands/minute.

Still open before #744 can close, in the ticket's own terms:

1. **N = 2 played experiences, one per path.** Every played row above rests on one title (Brain
   Damage for blitter, DMA sound, fine scroll, Timer B, palette; Rick Dangerous for gameplay, YM,
   Timer A). #744's witness rule is "every row's source is a run and a counter; the sample size is
   on the ticket, and no row is quoted from a single title" — the 24-window table meets N but not
   play; this section meets play but not N. A played sample across the corpus (drive input from
   `recipes.jsonl` / `check-play` schedules, both ROMs, playable titles — say 6–10 titles with
   play windows) is needed to take min/median/max with N beside every row.
2. **Spin/idle share** is still a proxy: poll reads (`GPIP`, `_frclock`, `_hz_200`) and the STOP-idle
   frame count (4.9 % for Brain Damage; 0 for Rick play). The ticket asks for "the share of the
   frame spent in a spin/idle loop" — either a PC-range/loop-share instrument or an agreed
   definition (cycles under a tight poll loop vs STOP) is still to be fixed.
3. **The rare/never list** is thin with two titles: mid/high-res, 60 Hz switching, overscan, DMA
   sound stereo / 16-bit / other rates (Brain Damage is mono 12 517 Hz only), blitter SMUDGE,
   `FXSR/NFSR/SKEW` (0 here), Timer D, FDC search/STX, IKBD/mouse polling, YM port B — each still
   needs the played sample to be called rare or never with an N.
4. Then the final activity → range table and the W2 (#745) owner ruling; W3 (#746) re-measures after
   it. The recipe and raw files stay on #744; this section is the FINDINGS record of the two runs.

## 37. The SREQ arm (E1) to the bottom (#750): 6 248 refills slip one strobe, and a shape that keeps both folds

§33.3 priced E1 (drop the SCU's `SREQ` arm while the STE DMA sound channel plays) at −0.40 ms a frame
and rejected it because the folds move. M4 (#750) takes that diff apart record by record, counts the
refills, and measures the shapes that try to keep the saving without the fold move. Everything below
is on `main@60110d2f`, the reference workload (`boot --frames 1400 --keep-frames --floppy refer-full.st
--pexec '1140:A:\REFER.PRG'`), loadavg as noted per row.

### 37.1 What moves: the `SLOAD` and the `SREQ` falling edge, one 16-tick strobe later

Debug runs, 1 400 frames. Baseline (`/tmp/dbgA`): digest `4dccc119…c3cd`, stream `f30639e7…d2d9`,
40 276 303 batches. E1 (`65-exp-e1` `c92cff95`): digest `2d6af2aa…1c10`, stream `6efa3910…7759`,
40 278 172 batches.

- **First differing `run.stream` line: 29 537 132** (both runs) = digest batch **34 213 009**,
  instant **817 093 586** (the sparse index brackets it at 817 091 536–817 106 032; the exact
  instant is from the scratch record dump) — frame **1 274.7**, the guest's channel has just started.
- At that instant the baseline has three records in one batch: `SREQ=1` (Sound, drv 14), `SLOAD`
  (SCU, drv 11, value `0000`), `SREQ=0` (Sound). E1 has only `SREQ=1`: the `SLOAD` and the falling
  edge move to **817 093 602**, the next 16-tick strobe window (+16 ticks = 4 CPU clocks).
- Over the whole sound-on span (instants 814 047 840–897 431 200, every batch with sound playing), a
  scratch per-instant summary keyed by **instant** (not by batch) gives **identical class totals in
  both runs** — 31 426 `SREQ` rises, 31 426 falls, 31 429 `SLOAD`s (WordsLatched 31 430), 33 490 791
  other records (bus, MD, group, DE, anchors…) — and **no other-class difference at any instant**:
  no SCU anchor, no sound block, no bus or video record moved or was reordered.
- **6 248 of the 31 429 refills (19.9 %) are served one or more strobes late**: 5 116 move from an
  instant that existed only for them in the baseline (the old instant disappears in E1) and 1 132
  move off the shared `SREQ`-rise instant (where the baseline had rise+`SLOAD`+fall in one batch).
  Every delay is a whole number of 16-tick strobe windows: **16 ticks for 6 062**, 32 for 49, 48 for
  4, 64 for 9, 80 for 2, 96 for 4, 112 for 12, … and **1 296 ticks for 51** (a rise in the blanking
  just before `DE` opens: the Sound's sample instant lands 5–15 ticks before the window opens and
  the next SCU owner is the DE-close test, so the refill waits the whole 1 280-tick display window).
  Median non-zero delay 16 ticks (4 CPU clocks), mean 28.9 ticks.
- E1 carries **+737 empty batches** — instants drained with no record: the speculative next-slot
  date the SCU arms after serving a slot (it computes `NextEvent()` before the Sound's fall record
  lands, still sees the standing level, and arms the next strobe); in the baseline the `SREQ`
  subscription fires on the fall record at the same instant and pre-empts that date. The accounting
  closes: +1 132 new instants with records + 737 empty = **+1 869 batches** (40 276 303 →
  40 278 172), and the stream's +1 132 lines (34 937 377 → 34 938 509) is exactly those 1 132 new
  instants.

### 37.2 The counters: the arm removes no work — it removes subscriptions and moves instants

Sound-side counters (scratch instrument, Debug runs; identical in both, and identical across every
shape below): `RequestEdges` 62 854, `WordsLatched` 31 430, `SamplesDrained` 62 851, `Underruns` 0,
`SlotOverruns` 0, `BlockCompletions` 1 400, SCU `SoundFetches` 31 430, `SoundInterrupts` 0,
`instructions` 9 688 693. SCU `Events` 12 533 444 in both.

| counter (Debug, 1 400 frames) | baseline A | E1 | delta |
|---|---:|---:|---:|
| `scu_wake_loops` | 62 989 981 | 62 934 859 | −55 122 |
| `queue_pops` | 61 216 605 | 61 157 438 | −59 167 |
| `subscriptions` | 118 441 694 | 109 152 210 | **−9 289 484** |
| `stale_wakes` | 164 904 | 162 736 | −2 168 |
| batches | 40 276 303 | 40 278 172 | +1 869 |

Release, window 1400–2400 (per frame): subscriptions **133 157.6 → 96 344.3 (−36 813.3)** — one
`SREQ` subscriber per SCU wait while the channel plays — and pops **58 364.8 → 58 131.2 (−233.6)**;
`instructions` 24 950 568 both.

So the arm adds one subscription for **every** SCU wait while the channel plays (36 813 a frame,
only 233.6 of which are pops) and the Sound publishes ~500 `SREQ` records a frame (two per refill,
rise and fall), which fire 233.6 pops a frame. What each one does: the **rise** wake is what keeps
the refill in its strobe for **6 248 refills (19.9 %)**; for the other 25 181 the SCU wakes anyway
inside the same window and serves identically. The **fall** wake's only job is to pre-empt the
speculative slot date (the 737 empty wakes without it). No refill is lost: 31 430 fetches in both,
0 underruns, 0 slot overruns — the FIFO is four words and the guest's word drain is 2 557 ticks.

The guest's rate is **25 033 Hz mono**: `SAMPMOD` `$82` is code 10 = 25 033 Hz on the board's table
(`Sound.cs`'s `Rate => All[3 - (mode & 3)]`), 250.8 refills a frame — §33.1's "(mono, 12 517 Hz)" is a
mislabel of `$82`, and §36's 0x0081 rows (code 01 = 12 517 Hz) are the true 12.5 kHz setting.

### 37.3 The shapes: folds (Debug, boot and workload) and pairs (Release, vs main@60110d2f)

Baseline folds to beat: **boot** `b89e6db9…` / `07382306…` / 58 630 683 batches (desktop at 1 121,
17 100 107 instructions); **workload** `4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`
/ `f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9` / 40 276 303 batches
(9 688 693 instructions).

| shape | branch | boot folds | workload folds | subs/f | pops/f | Release pairs (median; spread; loadavg) | verdict |
|---|---|---|---:|---:|---:|---|---|
| baseline A | `main@60110d2f` | — | — | 133 157.6 | 58 364.8 | — | — |
| **E1** drop the arm | `65-exp-e1` `c92cff95` | identical | **moved**: digest `2d6af2aa…`, stream `6efa3910…`, batches 40 278 172 | 96 344.3 | 58 131.2 | −0.41 / −0.37 / −0.43 → **−0.41** (load 1.1–1.9); re-taken at load 7.8–8.4: −1.43 / −0.23 / −0.42 → **−0.42** | moves folds (6 248 refills slip a strobe, +737 empty batches) |
| **a** arm only while `SREQ` is low | `65-exp-a` | identical | **stream identical**, digest `6a76474f…` (+769 empty batches), batches 40 277 072 | 128 790.9 (−4 366.7) | 58 248.0 (−116.8) | +0.37 / +0.27 / +0.22 → **+0.27** (load 1.4–2.2); cpu +0.154 / +0.124 / +0.095 | **worse**: the per-wake `Pads.SREQ` wire read costs more than the 4 367 subscriptions it avoids; drops the fall subscription → 769 empty batches |
| **b** arm only outside the display window (`!_de`) | `65-exp-b` | identical | **moved**: digest `333c8c6a…`, stream `c4d343ab…`, batches 40 276 303 (same) | 118 255.1 (−14 902.5) | 58 318.2 (−46.6) | −0.03 / −0.20 / −0.23 → **−0.20** (load 1.6–2.9); cpu median −0.053 | moves folds by **ordering**: first diff batch 34 272 955, instant 817 883 584 — same 9 records, same seqs, the video group's 5 and the CPU's 4 bus records swap append order (the SCU's `DateSeq` at the shared instant is later in the baseline because it re-armed at the rise) |
| **c** date the wake at Sound's next FIFO pop (wire read kept) | `65-exp-c` | identical | **stream identical**, digest `6a76474f…` (+769 empty), batches 40 277 072 | 96 448.9 | 58 131.2 | load 2.8–3.0: −0.01 / −0.14 / −0.15 → **−0.14** (cpu median −0.054); load 3.7–9.0: −0.82 / −0.23 / −0.35 → −0.35 | stream identical, digest moves only by 769 empty batches; the per-wake `Pads.SREQ` read + `NextPopInstant()` arithmetic eat most of the gain |
| **c2** ask Sound for the owed state (`RequestOwedAt`) + pop date | `65-exp-c2` | identical | **identical** | 96 446.5 | 58 131.2 | +1.53 / +0.59 / +0.12 / −0.03 / −0.30 → **+0.12** (load 3.1–4.7); cpu median +0.169 | folds kept, but **neutral**: the Sound query on every `NextEvent` costs what the arm saved |
| **c3** as c + no second slot at a served instant | `65-exp-c3` | identical | **identical** | 96 446.5 | 58 131.2 | load 1.8–3.5: +0.12 / +0.12 / +0.42 → **+0.12** (cpu median +0.211); load 4.4–8.9: −0.53 / −0.50 / +0.12 / −2.26 / −0.04 → −0.50 | folds kept, **neutral-to-worse**: the per-wake wire read and `NextPopInstant()` arithmetic still eat the 0.4 ms |
| **c4** cached level (E2) + Sound's cached next-pop field + no second slot | `65-exp-c4` `dea00eb3` | **identical** | **identical** (digest `4dccc119…`, stream `f30639e7…`, batches 40 276 303, instructions 9 688 693) | 96 446.5 (−36 711.1) | 58 131.2 (= E1) | −0.33 / −0.25 / −0.40 / −0.48 / −0.26 → **−0.33** (5/5 negative; load 1.9–2.3); cpu median −0.119 (5/5 negative) | **fold-identical, four-fifths of E1's gain — candidate diff for D1** |
| **d** subscribe once per block from the Sound side | — | — | — | — | — | — | **not viable as written**: one wake per sound block (frame) cannot feed the FIFO — 250.8 refills a frame. The implementable reading — one Sound-named wake per refill instead of the wire's two records per refill — is what c4 does (pops 58 364.8 → 58 131.2, the 737 empty batches gone) |

The shape of the result: **any shape that keeps a per-wake query of the requester costs within ~0.4 ms
of the arm itself.** c/a/c3 read the wire on every wait (`ValueAt`), c2 asks the Sound chip's
arithmetic in `NextEvent`; each is neutral or worse. Only c4 makes the per-wake check two field
reads (`_sreqLevel`, Sound's cached `_nextPop`) and keeps the saving.

### 37.4 The recommendation for D1

**Take c4 (`65-exp-c4` `dea00eb3`).** It removes the `SREQ` arm entirely — subscriptions −36 711.1 a
frame, pops −233.6 a frame, **−0.33 ms median over 5 alternating pairs, 5/5 negative** — and **both
folds stay identical** on the boot and the reference workload (`4dccc119…` / `f30639e7…` / 40 276 303
batches / 9 688 693 instructions; sound counters identical), so it needs **no re-bless**. Its diff is
~45 lines: `Sound.cs` (a `_nextPop` field updated in `AdvanceTo` / `ChannelEnabled` / `Reset`, and
`NextPopInstant`) and `SystemControlUnit.cs` (E2's `_sreqLevel` cursor field, `SoundSlotIsOwed()`,
the pop-date arm, `_soundSlotServedAt` suppressing the second slot at a served instant) — no engine
change. E1's −0.41 is the ceiling and costs a re-bless for 0.08 ms more; not worth it while c4 is
free. Caveats: the box was shared (loadavg 1.9–2.3 for c4's five pairs; c3/c2 rows were taken at
3–9 and carry ±0.2 spread, the c row is quoted at both loads); the `cpu ms/frame` column agrees in
sign on every pair of c4 but is smaller than the wall delta (median −0.119), as usual on a quiet box.

### 37.5 Re-run

```bash
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
cd <worktree of 65-exp-c4>; dotnet build TheST.sln -c Debug -v q --nologo
tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --keep-frames \
  [--floppy ~/the-st-wt/65-abl/runs/65-abl/refer-full.st --pexec '1140:A:\REFER.PRG'] --out /tmp/c4-dbg
cd ~/the-st-wt/65-abl
python3 scripts/ab-reference.py /tmp/ab/A/validation-harness <worktree>/tools/validation-harness/bin/Release/net11.0/validation-harness --pairs 5 --out /tmp/ab-c4
```

The stream classification used two scratch instruments in a private build (never committed): a
per-batch record dump gated on `M4_DUMP` / `M4_DUMP_FROM` / `M4_DUMP_TO` (or `M4_DUMP_IFROM` /
`M4_DUMP_ITO` by instant) in `Engine.Debug.cs::AfterBatch`, and a per-instant class summary
`instant n sreq_rise sreq_fall sload other` gated on `M4_SUMMARY` / `M4_SUMMARY_FROM`;
`scripts/sreq-summary-diff.py` aligns two summaries by instant and reports the class deltas. The
instrumented Debug build produced the same digest as the clean build, so it moved no fold.
## 38. The W1 census sample closed at four (#744): three games, one mono word processor, and their disk patterns

The owner limited the census to **three games + one utility** — Brain Damage (§36), Rick Dangerous (§36),
Speedball II and 1st Word Plus — and ruled that enough: this supersedes §36.5's open item 1. Both new
runs use the same scratch instrument (`w1-harness`, base `42891f75`, `--ioseries` + `--iohist`; no repo
change) and the windows below are the game's own play loop / the utility's editor.

**Two new runs and their provenance.**

- **Speedball II — Brutal Deluxe (Bitmap Brothers / Image Works, 1990)**, Pasti-original disk
  `Speedball 2 (Pasti Original).stx`, 1 284 652 B, sha256
  `c2ddc582ed2993177cede7de23e289603974e4907f16aef5a8557208300430cb` (catalogue title 440; 80 tracks ×
  2 sides × 10 spt, 6 248-byte track; the copy in `/opt/data/cache/scratch/turn2/img/sb2_pasti.stx`).
  `boot --frames 20000 --keep-frames --floppy sb2_pasti.stx --stick 1:0x80:5100:5104 --stick
  1:0x80:6000:6004 … 11000:11004 --stick 1:0x02:12100:12120 --stick 1:0x80:12500:12504` then play input
  (right/left/up/down/fire) from 12 800 to 16 630 with `--ioseries 2:20000 --iohist 12600:15000`.
  The match arena is up from **frame 12 600** (frame 20 000 shows the court, players, 0–0 score bar);
  its title/menus (1 000–7 000) run Timer A 225.7 interrupts/frame and YM 452.6 writes/frame, while the
  **play loop is VBL-only** (1.01 interrupts/frame).
- **1st Word Plus 2.02 (GST, 1986)** on `--monitor mono` (640 × 400, high res). Owner's original
  `718297d3b38e787b.stx` was not on this box; used the AtariMania 21866 dump's disk 1
  `1st_word_plus_2.02_disk_1_1986_gst_software.stx`, 817 532 B, sha256
  `af2f4088c466758165523b3a20beef0b1238265c8f94b273c93f56365fe2a8e1` (same witness: desktop frame 381,
  4 clicks, `type_read` `1e/61,30/62,2e/63,1c/0d`, editor at ~2 150). `boot --frames 3000 --keep-frames
  --floppy <disk1.stx> --monitor mono --click 470:33:44:d --click 700:225:237:d --click 1650:252:362
  --click 1950:271:229 --type abc --type-frame 2250 --scancode 0x1C:2300:2301 --scancode 0x39:2320:2321
  --ioseries 2:3000 --iohist 2180:2980`. Frame 3 000 is the editor with `abc`, a space and the cursor
  on line 2; **high-res raster** (`$FF8260` held `2`, read 1 143 times in the 801-frame window; VBL
  acks 1.43/frame).

### 38.1 Per-frame means in the four active windows

| title (window, frames) | instr mean (med / max) | bus cyc | int/f | blit tr / words (max) | YM data/f | pal/f | base/f | disk cmd/f | GPIP/f | q-pop/f | STOP-idle |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Brain Damage 2301–20 249 (17 949) | 14 203 (14 540 / 30 899) | 28 218 | 3.85 | 13.19 / 5 541.5 (217 / 39 855) | 0.01 | 91.1 | 1.09 | 0.08 | 0 | 65 278 | 4.9 % |
| Rick Dangerous 1753–4 000 (2 248) | 12 185 (11 440.5 / 14 324) | 36 015 | 18.77 | 0 / 0 | 50.75 | 0 | 0.99 | 0 | 0 | 81 494 | 0 |
| Speedball II 12 600–20 000 (7 401) | 13 115 (13 455 / 19 552) | 35 027 | 1.01 | 0 / 0 | 11.00 | 0 | 0.93 | 0 | 0.01 | 80 125 | 0 |
| 1st Word Plus 2 150–3 000 (851) | 4 926 (4 821 / 12 186) | 16 367 | 5.45 | 0.04 / 31.6 (5 / 18 125) | 0.43 | 0 | 0 | 0 | 4.29 | 41 705 | 0 |

### 38.2 Activity → per-frame ranges, N of 4 (per-title means; min / median / max over the titles that use it)

| activity | N | min | median | max | titles at 0 |
|---|---:|---:|---:|---:|---|
| instructions | 4 | 4 926 | 12 650 | 14 203 | — |
| bus cycles | 4 | 16 367 | 31 622 | 36 015 | — |
| interrupts (all) | 4 | 1.01 | 4.65 | 18.77 | — |
| VBL interrupts | 4 | 1.00 | 1.00 | 1.43 | — |
| Timer A interrupts | 1 | 13.75 | 13.75 | 13.75 | BD, SB2, WP (SB2 title: 225.7) |
| Timer B interrupts | 1 | 2.78 | 2.78 | 2.78 | Rick, SB2, WP (BD peak 75) |
| Timer C (200 Hz) interrupts | 2 | 4.01 | 4.01 | 4.01 | BD, SB2 |
| Timer D interrupts | 0 | — | — | — | all 4 |
| ACIA interrupts | 3 | 0.01 | 0.01 | 0.01 | BD |
| FDC interrupts | 1 | 0.08 | 0.08 | 0.08 | Rick, SB2, WP |
| blitter transfers | 2 | 0.04 | 6.61 | 13.19 | Rick, SB2 |
| blitter words | 2 | 31.64 | 2 786.57 | 5 541.49 | Rick, SB2 |
| FDC commands | 1 | 0.08 | 0.08 | 0.08 | Rick, SB2, WP |
| YM data writes | 4 | 0.01 | 5.71 | 50.75 | — |
| palette words | 1 | 91.13 | 91.13 | 91.13 | Rick, SB2, WP |
| fine scroll (`$FF8264`) writes | 1 | 0.03 | 0.03 | 0.03 | Rick, SB2, WP |
| sync (`$FF820A`) writes | 0 | — | — | — | all 4 |
| video base writes | 3 | 0.93 | 0.99 | 1.09 | WP |
| video counter reads | 1 | 222.73 | 222.73 | 222.73 | Rick, SB2, WP |
| DMA sound control/rate writes | 1 | 0.02 | 0.02 | 0.02 | Rick, SB2, WP |
| GPIP reads | 2 | 0.01 | 2.15 | 4.29 | BD, Rick |
| `_frclock` reads | 2 | 1.11 | 2.07 | 3.03 | Rick, SB2 |
| `_hz_200` reads | 4 | 0.25 | 4.22 | 8.01 | — |
| IKBD reads | 3 | 0.01 | 0.02 | 0.02 | BD |
| SCU queue pops | 4 | 41 705 | 72 702 | 81 494 | — |
| subscriptions | 4 | 79 167 | 123 600 | 183 950 | — |
| video groups | 4 | 4 000 | 4 002 | 5 712 | — |

Held raster state: low-res 50 Hz on Brain Damage, Rick Dangerous and Speedball II; **mono high-res
640 × 400, 50 Hz** on 1st Word Plus (`$FF8260` held 2; `$FF820A` held 2 everywhere — 50 Hz). Spin/idle
proxies: STOP-idle frames only Brain Damage (4.9 %); the heaviest poll read in each play window is
Speedball II's low-memory `$447` **1 677 reads/frame** (plus `$4CC/4CE` 16.9/frame each), 1st Word Plus
GPIP 4.29/frame + `$4A2/4A4` 26.2/frame, Rick Dangerous `_hz_200` 8.01/frame, Brain Damage video
counter 222.7/frame mean (up to 5 020) — no title takes a timer/STOP spin share beyond these.

### 38.3 The disk patterns of all 3 games + 1 utility

Counted from the same per-frame series (`disk_commands`, ack vector `$47`, `search_revs`). A burst is a
cluster of frames with a command, gaps of at most 2 frames merged; commands/minute is over the burst's
frames.

| title | image(s) | FDC cmds (run) | burst pattern (commands / frames = commands per minute) | FDC irqs | search revs | cmds in active window |
|---|---|---:|---|---:|---:|---:|
| Brain Damage | 2 × MSA: `BRAIND_A.MSA` 839 428 B `515c0b4a…` + `BRAIND_B.MSA` 836 990 B `335b7b0a…` (swap at 2300) | 2 947 | 598–2 017: 1 493/1 420 = **3 154**; 4 862–5 333: 496/472 = 3 152; 5 490–5 845: 374/356 = 3 152; 11 845–11 973: 136/129 = 3 163; 15 884–16 259: 395/376 = 3 152 | 2 939 | 0 | 1 409 |
| Rick Dangerous | 1 × `.st` 368 640 B `05a43357…` | 272 | 436–648: 235/213 = **3 310**; 37 single-command boot probes else | 0 | 0 | 0 |
| Speedball II | 1 × `.stx` Pasti 1 284 652 B `c2ddc582…` | 1 527 | 366–1 021: 1 209/668 = **5 430** mean; inside it, regular 20-frame bursts of 40 commands (6 000/min) with two 80- and one 160-command merge; later 7 214–8 517: five small bursts of 5–8 commands (1 071–2 100/min) | 0 | 0 | 0 |
| 1st Word Plus | 1 × `.stx` Pasti 817 532 B `af2f4088…` (disk 1) | 500 | 847–1 180: 369/334 = **3 314**; 1 265–1 310: 51/46 = 3 326; scattered 1–15-cmd reads during the launch | 0 | 0 | 0 |

Read as patterns: Brain Damage loads in five long bursts at ~3 150/min (four of them inside its body,
between parts); Rick Dangerous and 1st Word Plus in one long burst at ~3 300/min plus short probes;
Speedball II's Pasti original is the odd one — regular 40-command bursts two commands a frame
(6 000/min) for its boot/load, then five small bursts around the menus. **No FDC command occurs inside
the played windows themselves** (Rick Dangerous play, Speedball II arena, 1st Word Plus editor);
Brain Damage's only body-time commands are its four inter-part load bursts (1 409 commands). Both
Pasti images show **0 search revolutions** — the STX search path is not exercised by these two titles
in this tree.

*STOP-idle* in the table means frames under 2 000 instructions with no blit.

### 38.4 What the four-title sample covers, and what is accepted as still missing

Covered now (counted): low-res 50 Hz (3 titles) and **mono 640 × 400 high-res** (1st Word Plus); blitter
**no-HOG** (1st Word Plus, control `$FF8A3C` = 0x82–0x8E with line numbers, BUSY only) and **HOG**
(Brain Damage, 0xC0 on 83 364/83 365 writes); LOP 0/3/6, HOP 0/1/2 (all-ones, halftone word, skewed
source); **`$FF8A3D` FXSR/NFSR/SKEW written 0x88, 0xC0, 0xC8, 0x00** (1st Word Plus — the skew path of
#686); DMA sound mono 12 517 Hz (`SAMPMOD` 0x81, SCNTL toggling); Timer B (BD), Timer A (Rick bursts;
Speedball title 225.7/frame), Timer C (Rick, WP); palette rotation up to 754 words/frame (BD); fine
scroll (BD); base flip every 1–2 frames (BD 1.09, Rick 0.99, Speedball 0.93); YM registers 0–13 (Rick
incl. envelope, Speedball 0–10, WP key-click writes); STOP-idle 4.9 % (BD); disk-load burst rates
above.

Accepted as still missing / proxy (recorded, not blocking the N=4 sample the owner ruled enough):
mid-resolution; 60 Hz switching during play (held 50 Hz in all four); overscan/interlace; DMA sound
stereo, 16-bit or rates other than 12 517 Hz; blitter SMUDGE (bit 5 never set); Timer D in play (0
everywhere; 167 acks at boot in §36); FDC search revolutions on STX (0 on both Pasti images); YM
port B; IKBD/mouse polling beyond ACIA status reads; and the **spin/idle share** is still measured by
proxy (STOP-idle frames plus poll-read rates above), not as cycles inside a polling loop. Rows with
N = 1 (Timer A/B, FDC interrupts/commands, palette, fine scroll, video-counter reads, DMA sound) stay
labelled as single-title rows. Next is W2 (#745, the owner's mix ruling), then W3 (#746).

## 39. The reference workload v2 (#746, W3): the ruled mix re-assembled — 38 runs across `low` and `mono`

> **Supersedes §33's 17-row table as the second reading**; §33 stays as the first reading. The mix is
> the owner's ruling on #745; the sample it is tuned to is §38 (N = 4). No `src/` change in this ticket.

W3 re-assembles `scripts/make-reference-disk.py` to the ruled family of two guests — `low` (the
low-res 50 Hz mixed workload retuned to the §38 ranges) and `mono` (the 1st Word Plus 640 × 400 shape,
trimmed run) — adds `--variant` to the measurement scripts, regenerates the two fixtures, and retakes
the ablation matrix at 19 rows a variant (2 full + 8 minus + 8 only + floor = **38 rows**).

### 39.1 The two guests as built

The fixture is still a 720 KB, 80 × 2 × 9 FAT12 volume with `REFER.PRG` and `REFER.DAT` (4 KB → **180 224 B**,
deterministic pattern). Both fixtures regenerate byte-identically from the script:

| fixture | bytes | sha256 |
|---|---:|---|
| `refer-low-full.st` | 737 280 | `2662a72957ecbe4068f799737d9a4ab655236d88e3dc6caab29d38fcb605f849` |
| `refer-mono-full.st` | 737 280 | `5d17f68cc507a3774260fb5cf1f90e3bb9fdd2957e9c7887d8fcba38bc4b708b` |

| block | `--variant low` (as built; target in parentheses) | `--variant mono` (built, inactive in the window unless noted) |
|---|---|---|
| compute + spin | **unchanged**: 1 200 rounds (`add`/`sub`/`dbra`, 9 instructions a round = 10 800 instr/f) + `_frclock` spin | 403-round chunk a frame (~547 rounds with poll/Vsync overhead) → **4 925 instr/f** window mean (target 4 926); no spin: 3 poll rounds + XBIOS Vsync |
| palette | 91 word writes a frame cycling the 16-entry doubled table (5 × 16 + 11) | inactive (0 in the window) |
| blit | 7 blits / **2 848 words**: 5 × (16 × 32) HOG copies over LOP 0/3/6 and HOP 0/1/2, one (16 × 8) skewed no-HOG copy (`$FF8A3D` 0x88/0xC0/0xC8) and one (40 × 4) fill LOP 0 (target ≈6.6 tr / ≈2 787 w; the §4 exact edits are 2 848 in 7) | 5 × (29 × 125) = **18 125 words** no-HOG skewed blits (`$FF8A3D` 0x88/0xC0/0xC8/0x00, control 0x82–0x8E) every 179th Vsync ≈ every 125 emulator frames at 1.43 VBL/f → **0.04 tr/f** (target 0.04 tr / 31.64 w) |
| ym | 11 data writes a frame, registers 0–10, R7 = 0x7E (port A stays an output) | R13 = 0x00 on 3 of every 7 Vsyncs → **0.43 writes/f** (target 0.43) |
| dma | SAMPMOD **`$81`** (mono, 12 517 Hz), SCNTL 3, 4 KB loop; `$FF8907/09/0B/0D` read once a frame; stale `$82` comments fixed | inactive (no DMA sound) |
| timerb | burst on every 16th frame: TBDR 11, TBCR /100 → 2 234 Hz ≈ 45 interrupts a burst → **2.78/f** mean (target ≈2.8 mean, ≈42.6 burst) | inactive (0) |
| timera | burst on every 7th frame: TADR 5, TACR /100 → 4 915 Hz ≈ 98 a burst → **14.0/f** mean (target 13.75; source 13, vector `$4D`, IERA/IMRA bit 5, ISRA/IPRA `0xDF`) | inactive (0) |
| disk | 1 500-frame cycle: quiet countdown, Fopen `A:\REFER.DAT`, **one 180 224-byte Fread** (352 sectors), Fclose, 1 148 quiet frames — see the note below | inactive (0) |
| raster / mode | low-res 50 Hz (`$FF8260` = 0, `$FF820A` = 2); base flip every 2 frames between the two pages via the `$FF8201`/`$FF8203` pair, own base shadow in `vars` for `screen_offset` (no `$44E` read after setup) | mono 640 × 400 50 Hz (`$FF8260` = 2, `$FF820A` = 2); no base writes |

**The disk burst, and the one measured deviation from §4's edit form.** §4 item 8 asks for one
512-byte Fread a frame for 352 frames. On this machine EmuTOS's single-sector Fread costs ≈10 frames
(2 FDC commands; a 512-byte transfer sits one disk revolution, 6 400 000 ticks at 32 MHz, behind the
sector-ID search), so 352 of them span ≈3 500 frames — more than two 1 500-frame cycles, and the
window could not hold one burst. A whole-file Fread returns the same 352 sectors as one GEMDOS call
and produces the ruled observable: TOS reads it back-to-back at ≈1 FDC command a frame. Measured in
the low full run: **413 FDC commands over ≈1 540–1 975 (0.98 cmd/f burst ≈ 3 400 cmd/min, §38's burst
rate 3 152–3 314)**; `REFER.DAT` returned 180 224 B at `$F084`. In the 1 001-frame window that is 415
commands (0.41 cmd/f; target 0.35, the difference being the 100 frames of quiet tail the window sees
after the burst).

### 39.2 The matrix: 38 runs, 19 a variant

`scripts/ablate-reference.py all` — `low`: frames 2400, window `work:1400:2400`; `mono`: frames 1900,
`--monitor mono`, window `mono:1400:1900`. `--skip` remains the study switch (8 block names in both
variants). The rows are in the gitignored `runs/65-abl/results.jsonl`; `full-a`/`full-b` are identical
in every counter on both variants (instructions, pops, subscriptions, interrupts, blitter, disk,
bus cycles), so the counters are structural witnesses and the window/cpu times are the host's
(loadavg recorded per row).

**`low`** (loadavg 2.7–4.1):

| row | window ms | cpu ms/f | instructions | pops/f | subscriptions/f | interrupts | blit tr | blit accesses | FDC cmds | load |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `full-a` | 10.83 | 8.321 | 23 856 992 | 56 556.6 | 150 463.0 | 22 740 | 4 586 | 2 616 880 | 472 | 3.6 |
| `full-b` | 10.82 | 8.201 | 23 856 992 | 56 556.6 | 150 463.0 | 22 740 | 4 586 | 2 616 880 | 472 | 3.1 |
| `minus-compute` | 10.89 | 8.288 | 21 801 868 | 57 422.1 | 153 336.5 | 22 740 | 4 593 | 2 620 880 | 472 | 3.1 |
| `minus-palette` | 10.91 | 8.283 | 23 795 716 | 56 543.1 | 150 480.3 | 22 625 | 4 593 | 2 620 880 | 472 | 3.6 |
| `minus-blit` | 11.10 | 8.365 | 24 703 405 | 58 503.4 | 153 000.4 | 23 223 | 8 | 880 | 470 | 4.0 |
| `minus-ym` | 10.94 | 8.312 | 23 852 866 | 56 559.5 | 150 502.1 | 22 740 | 4 586 | 2 616 880 | 472 | 4.1 |
| `minus-dma` | 9.06 | 7.403 | 23 857 626 | 56 381.3 | 115 253.8 | 22 740 | 4 586 | 2 616 880 | 472 | 3.9 |
| `minus-timerb` | 10.84 | 8.180 | 23 868 979 | 56 552.8 | 150 488.9 | 20 989 | 4 586 | 2 616 880 | 472 | 3.7 |
| `minus-timera` | 10.82 | 8.250 | 23 913 803 | 56 543.4 | 150 424.8 | 13 937 | 4 586 | 2 616 880 | 472 | 3.4 |
| `minus-disk` | 10.18 | 8.005 | 23 722 835 | 54 961.4 | 127 797.8 | 30 194 | 7 820 | 4 464 880 | 57 | 3.1 |
| `only-compute` | 8.49 | 7.229 | 25 165 765 | 58 059.7 | 94 549.2 | 12 177 | 8 | 880 | 53 | 3.1 |
| `only-palette` | 7.84 | 6.843 | 21 758 322 | 59 562.1 | 97 918.4 | 12 177 | 8 | 880 | 55 | 3.0 |
| `only-blit` | 7.71 | 6.822 | 20 212 297 | 56 215.9 | 96 980.8 | 12 177 | 7 834 | 4 472 880 | 55 | 3.0 |
| `only-ym` | 8.08 | 6.977 | 21 655 983 | 59 551.7 | 97 918.6 | 12 177 | 8 | 880 | 55 | 2.9 |
| `only-dma` | 10.65 | 8.266 | 21 647 807 | 59 722.7 | 136 511.6 | 12 177 | 8 | 880 | 55 | 3.0 |
| `only-timerb` | 7.97 | 6.858 | 21 628 123 | 59 553.6 | 97 957.6 | 15 213 | 8 | 880 | 55 | 2.8 |
| `only-timera` | 8.14 | 7.029 | 21 547 638 | 59 570.9 | 98 030.1 | 27 858 | 8 | 880 | 55 | 2.9 |
| `only-disk` | 9.17 | 7.548 | 22 630 722 | 59 174.9 | 117 272.8 | 12 177 | 8 | 880 | 470 | 2.9 |
| `floor` | 8.52 | 7.138 | 21 646 681 | 59 547.7 | 98 035.8 | 12 177 | 8 | 880 | 53 | 2.7 |

**`mono`** (loadavg 4.3–10.3 — the box was busy; counters exact, times indicative; `exit` is 1 on
every mono row because the harness gates G5/G6 to the colour desktop — see 37.3):

| row | window ms | cpu ms/f | instructions | pops/f | subscriptions/f | interrupts | blit tr | blit accesses | FDC cmds | load |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `full-a` | 6.60 | 8.544 | 10 972 098 | 38 910.3 | 78 832.2 | 10 491 | 27 | 182 010 | 55 | 5.6 |
| `full-b` | 7.87 | 10.004 | 10 972 098 | 38 910.3 | 78 832.2 | 10 491 | 27 | 182 010 | 55 | 4.9 |
| `minus-compute` | 4.81 | 7.836 | 8 148 889 | 33 267.5 | 71 647.1 | 10 491 | 27 | 182 010 | 55 | 4.3 |
| `minus-palette` | 7.22 | 9.371 | 10 972 098 | 38 910.3 | 78 832.2 | 10 491 | 27 | 182 010 | 55 | 6.1 |
| `minus-blit` | 7.26 | 9.616 | 10 941 480 | 38 651.2 | 78 161.5 | 10 491 | 2 | 760 | 55 | 7.5 |
| `minus-ym` | 7.60 | 9.631 | 10 963 264 | 38 885.4 | 78 818.6 | 10 491 | 27 | 182 010 | 55 | 8.5 |
| `minus-dma` | 7.51 | 9.644 | 10 972 098 | 38 910.3 | 78 832.2 | 10 491 | 27 | 182 010 | 55 | 9.1 |
| `minus-timerb` | 7.22 | 9.599 | 10 972 098 | 38 910.3 | 78 832.2 | 10 491 | 27 | 182 010 | 55 | 9.6 |
| `minus-timera` | 7.35 | 9.450 | 10 972 098 | 38 910.3 | 78 832.2 | 10 491 | 27 | 182 010 | 55 | 9.9 |
| `minus-disk` | 6.78 | 9.045 | 10 972 098 | 38 910.3 | 78 832.2 | 10 491 | 27 | 182 010 | 55 | 9.6 |
| `only-compute` | 6.90 | 8.883 | 10 932 499 | 38 626.2 | 78 120.1 | 10 491 | 2 | 760 | 55 | 9.3 |
| `only-palette` | 4.65 | 7.882 | 8 060 153 | 32 881.6 | 70 731.8 | 10 491 | 2 | 760 | 53 | 8.5 |
| `only-blit` | 4.76 | 7.896 | 8 140 031 | 33 242.2 | 71 619.3 | 10 491 | 27 | 182 010 | 55 | 7.9 |
| `only-ym` | 4.71 | 7.900 | 8 082 778 | 32 942.2 | 70 890.3 | 10 491 | 2 | 760 | 55 | 7.0 |
| `only-dma` | 4.95 | 7.952 | 8 060 153 | 32 881.6 | 70 731.8 | 10 491 | 2 | 760 | 53 | 6.9 |
| `only-timerb` | 5.16 | 8.868 | 8 060 153 | 32 881.6 | 70 731.8 | 10 491 | 2 | 760 | 53 | 8.0 |
| `only-timera` | 5.21 | 8.863 | 8 060 153 | 32 881.6 | 70 731.8 | 10 491 | 2 | 760 | 53 | 9.0 |
| `only-disk` | 5.15 | 9.110 | 8 060 153 | 32 881.6 | 70 731.8 | 10 491 | 2 | 760 | 53 | 9.8 |
| `floor` | 5.25 | 8.837 | 8 060 153 | 32 881.6 | 70 731.8 | 10 491 | 2 | 760 | 53 | 10.3 |

In `mono` the five blocks the Word Plus window shows at 0 (palette, dma, timerb, timera, disk) are
built but inactive: their `minus` rows repeat `full` (or `full-a`'s counters) and their `only` rows
repeat `floor` exactly — recorded as null rows, not hidden. The `full-a`/`full-b` window means spread
by 1.27 ms on the loaded box while every counter is identical.

### 39.3 The witnesses, and what the rows say

**Witnesses.** Every low row: exit **0**, `frames_run` 2400, `--peek F000:24` shows the setup marks
`AB000000`–`AB000005`, `$F018` (guest frame counter, written every frame) and `$F01C` (disk state:
`AD000001` opened, `AD000002` read, `AD000003` closed); `--peek F080:8` shows Fopen handle **0000 0006**
and Fread result **0002 c000** (180 224) on full/block rows. `full-a` ends at `F018 = 0x28e` (654 guest
frames; the burst stops the guest frame counter for ≈430 frames) and `F01C = AD000003`; `floor` ends at
`F018 = 0x460` (1 120). Every mono row: `frames_run` 1900 and the marks, `F018 = 0x36a` (874 Vsync
iterations) on full and `0x377` (887) on floor, `F080` zero (no GEMDOS call in mono), `FF8260` reading
`0000`. L1 is green on both full rows — low `cpu at the last frame running`, mono `stopped (a STOP the
guest executed itself: an interrupt starts it again…)`, 0 stuck frames of 2 020 / 1 526 on the desktop —
the Vsync idle, not a dead guest.

Three witness notes, measured rather than assumed:

- **Mono exits 1 on the harness, by the gates' own calibration.** With `--monitor mono` the harness's
  G5 compares video groups / DE records / Timer B against the colour desktop's 4 000 / 400 / 200 and
  reads 5 700 / 1 140 / 570, and G6 requires `_frclock` to advance ≈1 a frame while the mono machine
  delivers **1.43 VBL a frame** (`run.state` vbl = 2 712 over 1 900 = 1.427; the ruled mono shape, §3).
  `boot` returns 1 whenever G5/G6 is red; that is the harness's colour-desktop gate, not a guest
  failure — the same run's L1 and `frames_run` are clean. The VBL rate 1.43/f is itself the mono
  raster witness.
- **`$FF8260` cannot be the "peek = 2" witness**: the register has no read net
  (`SystemControlUnit.HasReadNet` lists `$FF8201/03/05/07/09/A/D/F` and the sound block only;
  `ReadRegister` returns the open-bus image 0xFF), so the harness peek shows the bus image
  (`0000`/`FFFF`), never the Shifter's readback cell. The mode is witnessed by `run.report`'s
  "screen face not read (a mono machine…)" / `--monitor mono` and by the VBL 1.43/f above;
  the guest's `$FF8260 = 2` write is in the script.
- **The disk burst witness**: low full `F080` = handle 6, `F084` = 180 224, `F01C = AD000003` (closed);
  `disk_commands` 472 = boot 57 + burst **415** in the window (floor 53); `minus-disk` 57, `only-disk` 470.

**The `low` reading (the spin caveat from §33 still applies).** The guest is busy the whole frame:
its `floor` (the `_frclock` spin alone) is 8.52 ms, the full guest 10.83/10.82 ms, so `full − floor` is
**+2.31 ms** and the window/cpu columns still show the block's emulated-cycle mix, not wall work. Read
by contrast: **STE DMA sound** is the one large block — `minus-dma` 9.06 (−1.77 ms), `only-dma` 10.65
(+2.13 ms vs floor) with **+38 475.8 subscriptions/f** (98 035.8 → 136 511.6) and **+175.0 pops/f**
(59 547.7 → 59 722.7), instructions unchanged — the same `SREQ`-arm shape §33.3 priced, now on the
ruled mix. **The disk burst** is the second: `minus-disk` 10.18 (−0.65 ms), `only-disk` 9.17
(+0.65 ms), **+415 FDC commands** in the window (`only-disk − floor` 984 041 instructions: the burst's
own work displaces the spin).
**Blit** keeps its 7 transfers / 4 000 accesses a guest frame (**2 848 words**; `full` 4 586 transfers /
2 616 880 accesses vs `minus-blit` 8 / 880, `only-blit` 7 834 / 4 472 880). **Timer A** shows in the
interrupt counter (`only-timera` 27 858 vs floor 12 177; `minus-timera` 13 937 vs full 22 740) and not
in the window mean on this box; **Timer B** likewise (15 213 vs 12 177; 20 989 vs 22 740). Palette, YM
and compute are inside the spin's displacement noise (palette writes 91/f, YM 11/f, compute 10 800
instr/f are all in the row counters and the instruction totals).

**The `mono` reading.** Full 10 972 098 instructions over the run, `full − minus-compute` 2 823 209 and
`only-compute − floor` 2 872 346: the 403-round chunk is the frame's work, and the 4 925 instr/f
window mean (by the 1400→1900 instruction difference: 2 462 328 / 500) sits on the §3 sample's 4 926.
The light poll is three rounds of GPIP/`_hz_200`/`$4A2`/`$4A4`/`_frclock` reads a Vsync (≈4.3 reads/f at
1.43 Vsync/f) and XBIOS Vsync supplies the supervisor STOP; `full − minus-ym` 8 834 instructions
(0.43 writes/f on R13); the blit burst is **5 × 18 125 words every 179 Vsyncs** — 27 transfers in the
run vs floor's 2 (25 = 5 bursts), 182 010 accesses vs 760. The five null blocks repeat full/floor
exactly (palette/dma/timerb/timera/disk).

**Accepted gaps repeated from §38.4** (unchanged): mid-resolution; 60 Hz in play; overscan/interlace;
DMA sound stereo, 16-bit or rates other than 12 517 Hz; blitter SMUDGE; Timer D in play; FDC search
revolutions on STX; YM port B; IKBD/mouse polling beyond ACIA status; spin/idle as a proxy. The N=1
rows stay labelled (Timer A, Timer B, FDC commands/interrupts, palette, fine scroll, video-counter
reads, DMA sound). The guest's own spin is not a block: the whole-window totals sit beside the block
work above, and the 10 800 instructions are never quoted as "compute" alone.

## 40. The wake census (#749, M3): on the finalised machine every remaining wake is carried by work — the two situational arms are SREQ and the MFP's DE, and DE moves the fold for ≤0.13 ms

M3 generalises #738's Timer D question — is a wake *situational*, observable only while some other
condition holds, so the chip can arm nothing while the condition is false — across every arm site of
§3's table. All numbers here are taken on **`65-abl` at `e6e6a8ea`** (the brief's `3e0ed90c` is its
parent; the handoff commit only adds docs and scripts). No `src/` change lands from this ticket: every
instrument and mute is a scratch copy under `/opt/data/cache/scratch/m3/` (`base` = census build,
`de-gated`, `de-gated2` = the two mute shapes), never committed.

### 40.1 Instrument, workloads and witnesses

**Instrument (scratch, count-only).** A `WakeCensus.cs` in the scratch copy hooks the engine and is
inert when `ST_WAKES_OUT` is unset: `Resume` at the three dispatch sites by reason kind (date / wire
/ own-write), `Sub` in `Subscribe`/`AddSubscriber` per `(chip, channel)`, `Fire` in
`FireSubscriptionsSet` on the token-matched subscriber only, and `Record` in `AppendRecordAndFire` /
`AppendRecord` per channel. The window is by frame, `instant / Ticks.Frame` (`641 024` ticks), the same
frame numbering the harness gates use. It reproduces §39's counters exactly — low: instructions
23 856 992, pops/f 56 556.6, subscriptions/f 150 463.0, interrupts 22 740, timer_d 167, blitter
4 586 / 2 616 880, FDC 472; mono: 10 972 098, 38 910.3, 78 832.2, 10 491, 27 / 182 010, 55 — so the
hooks move no machine behaviour. **Tax:** the instrumented Release frame mean is 35.78 ms in the low
window (the per-record dictionary cost); every instrumented run returns exit 1 on G8 red, which is
the instrument, not the guest (`boot: … G8 is red` in each log). No ms figure below is from the
census build.

**Workloads.** Seven runs, all on the same build; the four titles are §38's N=4 sample.

| workload | recipe (as run) | window (frames n) | exit | frames_run | witnesses (run.state) |
|---|---|---|---:|---:|---:|---|
| boot | `boot --frames 1400 --keep-frames` (EmuTOS 1.4 colour desktop) | 0:1399 (1 400) | 1 (G8 red, instrument) | 1400 | desktop 1 121; 17 100 107 instr; 7 170 interrupts; 68 249.9 pops/f; 112 989.5 subs/f |
| low | `boot --frames 2400 --keep-frames --floppy runs/65-abl/refer-low-full.st --pexec '1140:A:\REFER.PRG' --window work:1400:2400` (sha `2662a729…`) | 1400:2400 (1 001) | 1 (G8 red, instrument) | 2400 | desktop 380; 23 856 992 instr; 22 740 interrupts; 472 FDC; 56 556.6 pops/f; 150 463.0 subs/f |
| mono | `boot --frames 1900 --keep-frames --floppy refer-mono-full.st --monitor mono --pexec '1140:A:\REFER.PRG' --window mono:1400:1900` (sha `5d17f68c…`) | 1400:1900 (501) | 1 (G5/G6/G8 red) | 1900 | desktop 374; 10 972 098 instr; 10 491 interrupts; 55 FDC; 38 910.3 pops/f; 78 832.2 subs/f |
| Brain Damage | `boot --frames 22500 --keep-frames --floppy BRAIND_A.MSA --insert-at 2300:BRAIND_B.MSA` (§36 recipe) | 2301:20249 (17 949) | 2 (took the machine) | 22500 | 289 840 312 instr; 254 622 blits / 147 839 352 accesses; 2 947 FDC; 76 790 interrupts |
| Rick Dangerous | `boot --frames 4000 --keep-frames --floppy 05a43357…st` + §36's scancode/stick schedule | 1753:3900 (2 148) | 2 (took the machine) | 4000 | 44 779 693 instr; 0 blits; 272 FDC; 51 123 interrupts |
| Speedball II | `boot --frames 20000 --keep-frames --floppy sb2_pasti.stx` + §38's fire/down/play schedule | 12600:20000 (7 401) | 2 (took the machine) | 20000 | 261 636 352 instr; 1 527 FDC; 1 430 540 interrupts (title/menus average) |
| 1st Word Plus | `boot --frames 3000 --keep-frames --floppy 1st_word_plus_…disk_1.stx --monitor mono` + §38 clicks/type | 2150:3000 (851) | 1 (mono gates) | 3000 | desktop 381; 24 690 023 instr; 500 FDC; 16 665 interrupts |

All four titles ran (N = 4); the exit codes are the §39 normals (mono gates, exit 2 for a disk that
takes the machine), not a guest failure. Counts below are **window counts ÷ window frames**; the
harness's `pops_per_frame` in `run.state` divides by `frames_run` (the whole run), which is why
§39's 56 556.6 is not the window's mean — the low window itself carries 124 464.5 resumes/f (its
1 001 frames hold 124.6 M of the run's 135.7 M queue pops). Totals per frame across all sources:
low 124 464.5 wakes / 244 020.4 subs / 244 590.0 records; mono 55 856.6 / 61 062.2 / 93 984.8;
boot 111 418.0 / 112 989.5 / 226 286.2; BD 111 910.1 / 183 945.9 / 217 911.8; Rick 129 122.5 /
124 795.4 / 273 628.5; SB2 127 797.3 / 122 057.7 / 257 760.0; WP 73 056.9 / 79 075.5 / 144 583.2.

### 40.2 The counts, per wake source

Wakes per frame on each window (a wake is a token-matched resume; subscriptions are quoted where
they differ from the wake count, because a subscription that never fires is cost without a wake):

| source | low | mono | boot | BD | Rick | SB2 | WP |
|---|---:|---:|---:|---:|---:|---:|---:|
| MFP timer dates (A/B/C, D gated) | 13.0 | 4.0 | 4.1 | 4.0 | 16.0 | 4.9 | 4.0 |
| MFP DE wake | 399.6 | 1 140.1 | 400.1 | 400.0 | 400.0 | 399.9 | 1 141.0 |
| MFP DE subscription | 1 509.9 | 1 152.1 | 2 196.1 | 406.8 | 443.9 | 404.9 | 1 153.2 |
| MFP MFPCS wake | 1 102.2 | 8.2 | 1 801.0 | 2.6 | 28.1 | 0.0 | 8.3 |
| MFP SINT wake | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| MFP FDINT wake | 0.8 | 0.0 | 0.0 | 0.2 | 0.0 | 0.0 | 0.0 |
| MFP RESET wake | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| SCU date wake (raster/burst/slot) | 36 816.0 | 22 214.1 | 34 434.0 | 33 919.2 | 40 737.7 | 39 727.2 | 28 403.2 |
| SCU Bus wake | 37 614.2 | 11 641.1 | 33 031.4 | 32 188.9 | 41 054.4 | 40 653.4 | 17 600.8 |
| SCU Bus subscriptions | 74 316.2 | 33 472.6 | 67 384.9 | 65 922.6 | 81 255.8 | 79 835.6 | 45 799.1 |
| SCU SREQ wake | 250.5 | 0.0 | 0.0 | 213.2 | 0.0 | 0.0 | 0.0 |
| SCU SREQ subscriptions | 74 316.2 | 0.0 | 0.0 | 59 809.5 | 0.0 | 0.0 | 0.0 |
| SCU RDY wake / subscriptions | 22.6 / 22 488.8 | 0.0 | 0.0 | 4.8 / 5 124.0 | 0.0 | 0.0 | 0.0 |
| SCU BG wake / subscriptions | 22.6 / 22 488.8 | 0.0 | 0.0 | 4.8 / 5 124.0 | 0.0 | 0.0 | 0.0 |
| Video line-date wake | 399.6 | 1 140.1 | 400.1 | 400.0 | 400.0 | 399.9 | 1 141.0 |
| Video Group wake | 3 996.0 | 5 700.6 | 4 001.3 | 4 004.9 | 4 000.0 | 3 999.5 | 5 705.1 |
| Blitter date wake | 2 160.6 | 294.1 | 0.6 | 5 567.9 | 0.0 | 0.0 | 32.2 |
| Blitter Bus wake | 236.5 | 351.5 | 0.7 | 13.2 | 0.0 | 0.0 | 40.7 |
| Blitter BG wake | 7.0 | 4.6 | 0.0 | 13.2 | 0.0 | 0.0 | 0.5 |
| Blitter control wake / subscriptions | 3.8 / 2 407.8 | 0.0 / 650.2 | 0.1 / 1.5 | 13.2 / 5 607.4 | 0.0 | 0.0 | 5.1 / 78.5 |
| Disk DMA date wake | 11.3 | 0.0 | 0.0 | 2.4 | 0.0 | 0.0 | 0.0 |
| Disk DMA FDRQ wake | 0.7 | 0.0 | 0.0 | 0.1 | 0.0 | 0.0 | 0.0 |
| Disk DMA BGACK wake | 22.6 | 0.0 | 0.0 | 4.8 | 0.0 | 0.0 | 0.0 |
| Floppy date wake | 0.4 | 0.0 | 0.0 | 0.1 | 0.0 | 0.0 | 0.0 |
| Floppy FDC-command wake | 0.4 | 0.0 | 0.0 | 0.1 | 0.0 | 0.0 | 0.0 |
| Sound date wake (sample / block end) | 251.5 | 2.9 | 1.0 | 214.2 | 1.0 | 1.0 | 2.9 |
| Sound SLOAD wake | 125.2 | 0.0 | 0.0 | 106.6 | 0.0 | 0.0 | 0.0 |
| Controllers date wake (column scan) | 454.8 | 454.4 | 455.3 | 455.3 | 455.3 | 455.2 | 454.8 |
| ACIA date / rx wake | 0.0 | 0.0 | 0.06 | 0.0 | 0.01 | 0.0 | 0.0 |
| CPU date wake | 9 425.6 | 3 587.0 | 7 962.6 | 6 496.5 | 6 560.0 | 7 816.4 | 1 567.1 |
| CPU Answer wake | 31 507.5 | 8 671.6 | 28 919.2 | 28 216.2 | 36 006.4 | 34 884.8 | 16 348.7 |
| CPU BR wake | 18.3 | 4.6 | 0.0 | 15.6 | 0.0 | 0.0 | 0.5 |
| CPU BGACK wake | 35.0 | 9.3 | 0.0 | 30.5 | 0.0 | 0.0 | 1.0 |
| CPU IPL wake | 0.0 | 1 015.8 | 95.8 | 41.6 | 0.0 | 0.0 | 805.6 |

**Timer A/B/C expiries while disabled** (counted at `SetPending`, `TimersAndEvents.cs:1232`): every
expiry on low (A 7 546 / 7 546 enabled, B 1 452 / 1 452, C 4 007 / 4 007), mono (C 2 004 / 2 004),
boot (C 5 584 / 5 584, D 167 / 167), Rick (A 25 755 / 25 755, C 8 605 / 8 605) and WP (C 3 406 / 3 406)
occurred with the source enabled. The only disabled expiries are **Timer C in the two 50 Hz
VBL-only play windows** — Brain Damage 71 911 (4.0/f) and Speedball II 36 431 (4.9/f) — because both
games leave `TCDCR` running with source 5 masked. Disabled port-line edges are GPIP3 (blitter BINT:
3.8/f low, 13.2/f BD, 0.04/f WP) and GPIP5 (FDC: 0.4/f low); they arrive through `DrivePin` inside
the MFP's own wake, not as wakes of their own.

### 40.3 The mute: the MFP's DE arm, gated on Timer B counting events

Timer B reads `DE` only in event-count mode (`IsEventField(_r[0x1B] & 0x0F)`, `CountDe`,
`TimersAndEvents.cs:1215`); in delay mode the model still subscribed the MFP to every `DE` record, so
the MFP woke on each line edge for nothing. The scratch shape (`de-gated`): `Run` passes `DE` only
while the event field is set, `UpdateTimerB` re-anchors the cursor on the mode switch, and
`ApplyInputs` fast-forwards `_deSeq` to the last `DE` at or before `Clock` without scanning while
disabled (a cursor left behind the ring trips Debug assertion 8 — the first attempt failed on
exactly that, 944 records overwritten).

| measure (window frames) | baseline | `de-gated` | delta |
|---|---:|---:|---:|
| low MFP wire wakes /f (1 001) | 1 496.9 | 1 103.0 | **−393.9** |
| mono MFP wire wakes /f (501) | 1 148.1 | 8.2 | **−1 139.9** |
| boot MFP wire wakes /f (1 400) | 2 192.0 | 1 801.0 | **−391.0** |
| low total subscriptions /f | 244 020.4 | 240 934.9 | −3 085.5 |
| mono total subscriptions /f | 61 062.2 | 55 350.4 | −5 711.8 |
| boot total subscriptions /f | 112 989.5 | 109 229.5 | −3 760.0 |
| low/boot/mono instructions | 23 856 992 / 17 100 107 / 10 972 098 | identical | 0 |
| low interrupts | 22 740 | 22 740 | 0 |
| low `timer_b_counts` | 480 093 | 0 | all skipped `DE` records (the `DeCounts` side counter no longer runs while the arm is off; not in any fold) |

**Folds (Debug, 1 400 frames each; the workload run is the low fixture with `--pexec 1140:A:\REFER.PRG`
and no window, as §37.5's re-run).** Both moved with the *same batch counts and instructions*:

| fold | baseline | `de-gated` | `de-gated2` (register anchor at the bus instant) |
|---|---|---|---|
| boot digest / stream | `b89e6db9…` / `07382306…`, 58 630 683 batches, 17 100 107 instr, desktop 1 121 | `dd37fd09…` / `0ca170ad…`, same counts | `fc8af0f8…` / `27f1a959…`, same counts |
| low-workload digest / stream | `39c74d13…` / `b52163f0…`, 40 178 705 batches, 9 587 724 instr, 9 071 interrupts | `7dd9070a…` / `9a8bc9ec…`, same counts | `7e37bc55…` / `ce5fe73a…`, same counts |

**The record that moves.** First differing digest batch on the low workload: **60 034**
(`run.batches` brackets it at instants 827 176–840 552, frame 1.30). A record dump of 827 000–841 000
(the scratch `ST_DUMP_FROM/TO/OUT` hook in `WakeCensus.DumpRecord`) shows the moved record is an
**MFP internal `register` anchor** (chip 13, slot 0, value `0x0100`): baseline appends it at instant
**835 360** — the `DE` wake had just set the chip's clock — while the bus select for that write
(`MFPCS`) is at **835 832**. With `DE` muted the anchor follows the chip's next real wake;
stamping it at the bus `instant` instead (`de-gated2`) puts it at 835 832 and still moves both folds.
The `DE` wake was keeping the MFP's clock fresh for `Anchor(Channels.Slot(0, "register"), …)`
(`TimersAndEvents.cs:606`), which stamps the chip's clock; so **no gating shape of this arm keeps
the fold**.

**Checks the candidate touches** (run on `de-gated` Debug): `check-mfp-trace --scripted-only`
**FAIL** — golden `53565343…` 5 225 lines vs run 3 933 lines (3 548 wakes + 385 grid, trace
`2814250b…`), because the trace golden records the `DE` wakes themselves (line 14: `wire:DE#299` →
grid); the scripted leg never enters event mode, so the golden would be re-blessed on both legs
(`--boot-only` loses ~560 000 wakes: 400.1/f × 1 400). `check-timers-interrupts` **PASS 67**,
`check-mfp-corners` **PASS**; `check-scu-trace` untouched (SCU not changed).

**Price.** A Timers wake is 111.1 ns (the landed lowering, §20.5): −393.9/f × 111.1 ns = **0.044 ms/f**
on low/boot/BD; −1 140/f × 111.1 ns = **0.127 ms/f** on mono/WP — below the 0.3 ms floor, and it costs
both folds and the MFP trace goldens. It is a real situational arm, and not worth taking.

### 40.4 The table for D1

| wake source | count/frame (low / mono / boot / titles N) | digest-identical on (workloads, N) | record that moves when muted | candidate for D1? | re-bless needed |
|---|---|---|---|---|---|
| MFP `DE` wire arm | wakes 399.6 / 1 140.1 / 400.1 / 400.0–1 141.0 (BD, Rick, SB2 400.0; WP 1 141.0); subs 1 509.9 / 1 152.1 / 2 196.1 / 404.9–1 153.2 | **no** — boot + low moved (same batches 58 630 683 / 40 178 705, same instructions); mono/titles not fold-run | MFP internal `register` anchor instant (835 360 → later; batch 60 034, frame 1.30); `check-mfp-trace` scripted 5 225 → 3 933 lines | yes, measured, but 0.044–0.127 ms/f → **not worth taking** | folds boot+low re-bless; `check-mfp-trace` scripted + boot goldens; `check-scu-trace` untouched |
| MFP `SINT` wire arm | 0.0 wakes on all 7 (subscription only) | n/a — not muted: pin level feeds `GPIP7` (monitor detect) and `TAI` | — | no | — |
| MFP `FDINT` wire arm | 0.8 / 0 / 0 / ≤0.2 | n/a — pin level for `GPIP5` polls | — | no | — |
| MFP `MFPCS` wire arm | 1 102.2 / 8.2 / 1 801.0 / 0.0–28.1 | n/a — a register write must re-arm at its access | — | no | — |
| MFP timer dates A/B/C | 13.0 / 4.0 / 4.1 / 4.0–16.0 | not muted; disabled expiries only Timer C on BD 4.0/f, SB2 4.9/f | — | no (≤4.9 wakes/f, needs `CatchUp`) | — |
| MFP timer D | 0 in low/mono/title windows, 0.12 boot (167) | already gated (§32, `CatchUpTimerD`) | — | landed (reference shape) | — |
| MFP `RESET` wire arm | 0.0 all | subscription only | — | no | — |
| SCU `SREQ` arm | wakes 250.5 / 0 / 0 / 0.0–213.2 (BD); subs 74 316.2 / 0 / 0 / 59 809.5 (BD) | **identical** on boot + 1 400-frame workload (`c4`, §37.4) | none | **yes — `c4` (§37.4)** | none |
| SCU `Bus` wire arm | wakes 37 614.2 / 11 641.1 / 33 031.4 / 17 600.8–41 054.4; subs 74 316.2 / 33 472.6 / 67 384.9 / 45 799.1–81 255.8 | n/a — every bus cycle's answer (deadlock without it) | — | no | — |
| SCU date wakes (raster/burst/slot) | 36 816.0 / 22 214.1 / 34 434.0 / 28 403.2–40 737.7 | n/a — the chip's own next-event clock | — | no | — |
| SCU `RDY` / `BG` wire arms | wakes 22.6 each low, 4.8 each BD, 0 elsewhere; subs 22 488.8 each low, 5 124.0 each BD | already situational (only while `ArmBurst` publishes a FIFO) | — | already gated | — |
| Video `Group` wire arm | 3 996.0 / 5 700.6 / 4 001.3 / 3 999.5–5 705.1 | n/a — the paint | — | no | — |
| Video line-date wakes | 399.6 / 1 140.1 / 400.1 / 399.9–1 141.0 | n/a — line geometry | — | no | — |
| Blitter idle `blitter control` arm | wakes 3.8 / 0 / 0.1 / 0.0–13.2; subs 2 407.8 / 650.2 / 1.5 / 0.0–5 607.4 | already wire-only (no date while idle) | — | already minimal | — |
| Blitter busy dates / `Bus` / `BG` | dates 2 160.6 / 294.1 / 0.6 / 0.0–5 567.9 | n/a — access and grant instants | — | no | — |
| Disk DMA `FDRQ`/`BGACK` + `flushAt` dates | dates 11.3 / 0 / 0 / 0.0–2.4; FDRQ 0.7; BGACK 22.6 (low) | already wire-only and transfer-only | — | already minimal | — |
| Floppy `_motorOffTick` + command/Reset | date 0.4 / 0 / 0 / ≤0.1; command wake 0.4 | already situational (`_motorOffTick = long.MaxValue` while the motor is off; wire-only otherwise) | — | already gated | — |
| Sound sample dates / `SLOAD` | dates 251.5 / 2.9 / 1.0 / 1.0–214.2; `SLOAD` 125.2 / 0 / 0 / 106.6 (BD) | already playing-gated; a silent, stopped chip wakes once a frame for `BlockEnd` | — | no | — |
| IKBD `Controllers` column scan | 454.8 / 454.4 / 455.3 / 454.8–455.3 | not muted — the scan is where every key/mouse event is found (Rick: 22 ACIA interrupts in the window; WP: the typed `abc` and its scancodes) | — | no | — |
| ACIA 6850 | 0.06 boot / ~0.01 titles | already idle (`wake = long.MaxValue` until a byte is offered/receiving) | — | already gated | — |
| CPU `Answer` wire arm | 31 507.5 / 8 671.6 / 28 919.2 / 16 348.7–36 006.4 | n/a — bus-cycle completion | — | no | — |
| CPU own date wakes (`ClocksAsync`) | 9 425.6 / 3 587.0 / 7 962.6 / 1 567.1–7 816.4 | n/a — the clock wait | — | no | — |
| CPU `BR` / `BGACK` / `IPL` (arbitration, STOP) | BR 18.3 / 4.6 / 0 / 0.0–15.6; BGACK 35.0 / 9.3 / 0 / 0.0–30.5; IPL 0 / 1 015.8 / 95.8 / 0.0–805.6 | arms only in arbitration/STOP and fires on its own crossings | — | no | — |

**The candidate list handed to D1 (#752) / D2 (#753):**

1. **`SREQ` arm removal (`65-exp-c4`, `dea00eb3`) — take; no re-bless.** Already priced in §37.4
   (folds identical on boot and workload, −36 711.1 subs/f, −0.33 ms median 5/5); the new mix's count
   is 74 316.2 `SREQ` subscriptions/f on the low window and 59 809.5/f on Brain Damage's body, the
   largest single situational arm in the machine.
2. **MFP `DE` arm gated on Timer B event mode — drop while the floor is 0.3 ms.** Rent wake measured
   (−393.9/f low, −1 139.9/f mono, −391.0/f boot) but priced at 0.044–0.127 ms/f, and it moves both
   folds through the MFP `register` anchor and the `check-mfp-trace` goldens (scripted and boot).
   If ever wanted, the re-bless list is: the colour boot fold, the low-workload fold, and both
   `check-mfp-trace` legs; `check-timers-interrupts` (67 ok) and `check-mfp-corners` already pass.
3. **Timer A/B/C gating — not a candidate.** Every expiry is on an enabled source except Timer C in
   Brain Damage (4.0/f) and Speedball II (4.9/f) play windows; gating needs `CatchUp` arithmetic for
   the counter reads and is worth <0.001 ms/f.
4. **Everything else in the table is carried by work** — the bus answer, the raster group and line
   dates, the MFP register selects, the CPU clock waits, the IKBD scan, the sound sample clock, the
   blitter access dates and the FDC/disk transfers. Where a wake is already situational (`RDY`/`BG`
   while a FIFO is published, `_motorOffTick` while the motor runs, the sound chip while silent, the
   ACIA while idle, the CPU's arbitration/STOP wires) the table says so.

### 40.5 Accepted limits

- Folds were taken only on the **colour boot** and the **low workload** (Debug, 1 400 frames each);
  mono and title folds were not built for the DE gate (N = 0 fold rows for those). The census counts
  on all seven workloads are Release, window-gated, deterministic counters.
- Debug runs of titles (17 949–22 500 frames at ~107 ms a frame) were not attempted; the title rows
  rest on the Release census and the existing §36/§38 witnesses, as §38 already accepted.
- The census build is an instrument (35.78 ms/frame low window); its frame means are never quoted
  as performance, and its G8 red is the instrument's tax. No `src/` file changed on `65-abl`.
