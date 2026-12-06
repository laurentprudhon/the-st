# the-st — `#164` after the engine: one access a resume, a window of `AS` edges, and two rows the campaign found green

**Repo**: worktree `/opt/data/the-st-wt/164-blitter`, branch `164-blitter` (kept — its
`runs/20261206T131135Z/mutations/` is the campaign's evidence). **Pushed to `main`** as `98ee62b`; the
ticket's record is its closing comment.

**Tree**: `main` at `98ee62b`, with `#81`'s MOVEM decode and `#154`'s bless already in it. **Next
ticket**: `#165` — the brief is `docs/handoffs/the-st-165-the-decode-flip.md`, re-taken on this tip.

## 1. What landed, by slice

| commit | slice | what moved |
|---|---|---|
| `f93a66f` | the engine | `Chips/Blitter.cs`: the register file (31 words, the counts the counters), the loop at one bus access a resume, the window's 7-bit counter, `INT` as a pin level, the pads; `SystemControlUnit.MasterWordCycle`; `Channels.BlitterCommand`; `Machine` constructs, adds and launches it; `check-blitter` + its `validate.sh` row |
| `921a216` | the premise | the four byte fields are byte-addressed — `design/blitter.md` §2 corrected with its date, B12 re-stated; five rows |
| `1d2d7ea` | the instrument | the class-1 figure beside the timetable, counted over `ValueLog.Overwritten + Count` |
| `52169fd` | the instrument | the line-end Y row (a two-line blit whose increments carry the wrap) and the byte row the campaign found unable to fail |
| `c71a294`, `87867b1`, `6ccd780`, `98ee62b` | the record | §8.1 *as built*, B1/B6/B11/B12 in code, `design/crossings.md` §5's "a master's words are not records", the stamp, #165's brief |

## 2. Each witness, before and after

| witness | before | after |
|---|---|---|
| `check-blitter` | absent | **98 assertions**, PASS (`runs/20261206T133528Z/check-blitter.log`) |
| the 16 × 4 sweep | — | 64 rows, **0 disagreements** with the check's own transcription of the table |
| `check-bus` / `check-arbitration` | 17 / 29 | **17 / 29**, unmoved |
| `cpu-tests --corpus mame` | 317 500 / 317 500 | **317 500 / 317 500**, exact-clock 317 500 |
| folds (`run.digest` / `run.stream`) | `abaa6970…` / `781ad6cc…`, desktop 787 | **byte-identical** — the tip's own `EXPECT_*` |
| the gate | — | **PASS, 1 218 `ok` rows**, `runs/20261206T133528Z` |
| G8 | not measured as a pair on the parent — see §5 | **6.18 ms** at load 1.37, 6.57 on the desktop, 39 077.2 pops a frame at 2.49 a bus cycle |
| the timetable | design prose (`design/blitter.md` §4, §5 of the study) | measured **8.00 / 16.00 / 24.00 ms** in HOG; **49.2 ms** for the shared copy against 16.0 hogged |
| the window | B1's published 63-of-64, a measurement nobody in this tree had made | **64** clean, **63** with one scripted `AS` edge inside the four-clock latency |
| mutations | — | **10 of 10 red**, one per rule, file restored and its sha256 proved |

**The sharpest witness is the 63-of-64 row, not the sweep.** The sweep proves the table twice over and
would catch a wrong LOP; the window row proves the *counter's start point* — that the counter counts the
guest's edges as the blitter's own — which is the one claim no source states twice and the one a model is
tempted to smooth into "64, always". It fails on a counter that counts only the blitter's accesses, and it
is the row that makes `HOG`'s gate and the yield's wrap falsifiable rather than asserted.

## 3. What the session found beside the ticket

1. **The ticket's "word-only: a byte access is dropped" is wrong, and design §2's reason for it is a
   misreading of the strobes.** On the die `UDS`/`LDS` select *which byte of a shared word* is written;
   EmuTOS declares the four fields `UBYTE` and its VDI polls with `tas $FF8A3C`. Landed (`921a216`), with
   the correction dated in §2 and the rule written into `the-st-virtual-chips`' pitfalls so the next part
   does not repeat it.
2. **"16/32/48 ms non-HOG" is a count, not a time.** The 64+64 is accesses; a real guest's 64 cost more
   than the blitter's 64 (measured 49.2 ms against 16.0). The row asserts the structure and prints both
   numbers; the manual's "twice as long" is a nominal.
3. **`NFSR`'s suppressed read has three answers in three sources** (the RTL latches `bltOut` at the write,
   Steem reproduces that and shifts at the read, Hatari shifts in its last bus word). The model takes the
   RTL's operand and omits the latch; B7's coverage stays `open` and `#103`'s sweep is where it is decided.
   The study's §4.1 sentence about `FXSR` was already corrected; this is the other half of that corner.
4. **Two mutations came back green, and both were findings about the check.** No row separated the X and Y
   increments at a line's end, and the byte-fields row wrote `OP = 9` over a word write that had left 9
   there. Both rows were fixed and the campaign re-run; had it reported "10/10 red" the first time, two
   rows would have been trusted that could not fail.
5. **The pair had been blessed twice between the brief and the session.** This brief's `d96821e9…` was
   pre-#171; the tip carries `abaa6970…`/`781ad6cc…` (#154, with #81's MOVEM decode). The stamp now names
   the tip's `EXPECT_*`, and the lesson is in the stamp and in #165's brief.

## 4. The traps that turned out to be real

1. **A busy-state wait must carry the command log.** The first engine never ran: `BUSY` was set, the chip
   sat on `WaitFor(date, Wires.Bus, …)`, and a mid-state control write could only land at the next access
   — an `ASSERTION 7` write dated 8 ticks before the chip's clock. Every busy wait now names
   `Channels.BlitterCommand`.
2. **The cursor before the level, on every wire.** A release that lands between "read `_grant.Br.Level`" and
   "subscribe from `LastSeq`" is missed and the chip waits for an edge that already happened. The rule is
   one line: take the seq, then read the level.
3. **`Engine.Run(t)` leaves `MachineTime` at the last instant it drained, not at `t`.** A bench that stamps
   a grant at `t` enqueues it instead of applying it, and the row reads "the chip never asked".
4. **A fixture's clock must clamp to `MachineTime`.** A row whose `at` falls behind the engine writes at the
   engine's instant while computing later ones from `at`, and the transfer runs in the past — the sweep
   passed for nine rows and then silently stopped.
5. **`ValueLog` is a ring; the class-1 figure needs `Overwritten + Count`.** A window's six records survive;
   a screen's 1 500 do not, and the tail reads 6.
6. **The pair moves under a growing repo** — see §3.5. Read `scripts/cpu-shape-check.sh`, never a brief.

## 5. The bar as it stands

| reading | value | stamp |
|---|---|---|
| the gate | PASS, **1 218 `ok` rows** | `runs/20261206T133528Z` |
| G8 | **6.18 ms** a frame of 20.00 (bar 6.66), 6.57 on the desktop, load 1.37 | the same run |
| `check-blitter` | **98** assertions | the same run |
| `check-bus` / `check-arbitration` | **17** / **29** | the same run |
| the corpus | **317 500 / 317 500**, exact-clock 317 500 | the same run (`corpus.log`) |
| the folds | `abaa6970…` / `781ad6cc…`, desktop 787 | the same run, equal to the tip's `EXPECT_*` |
| the campaign | 10 mutations, 10 red, restored | `runs/20261206T131135Z/mutations/` |

Two tree states to note. The quoted gate ran before a peer `docs(#172)` commit (`f6fdef2`, two files
under `docs/handoffs/`) and before this record; neither compiles, and the ticket's comment says so.

**An earlier gate stamp is deliberately not quoted.** `runs/20261206T131135Z` was started on the pre-#81
tree at 13:11:35 and was still running when the byte-door correction and the new check row landed — the
tree changed under it, which is exactly the state a stamp must not describe. Its gate artefacts are
deleted; what survives there is what was produced *after* it, on a quiet tree: `mutations/` (the ten
mutation logs the record cites) and `corpus.log`. The G8 row above therefore has no "before": this
session did not run alternating parent/tip Release pairs, and the 6.54 ms one runs of that stamp printed
belongs to a tree that no longer exists.
