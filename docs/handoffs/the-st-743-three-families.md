# #743 — the three families: the cost of one wake, the number of wakes, the code between two wakes

> **Brief for the first sitting of the map.** Written 2027-01-02 from the #65 measurement session
> (2027-01-01). Map **#743** (*Cutting the frame's price — the per-wake, wake-count and
> between-wakes optimization pass*), children #744–#753, all wired as sub-issues with native blocking
> edges. Base `60110d2f` (`origin/main`); the measurement material is on branch **`65-abl`**
> (`f909cdb8`, pushed): the four scripts and FINDINGS **§33**. Experiments on branch **`65-exp`**
> (`7de52979`, pushed): E2 only (E1 is described below, not committed — it moves the folds).
> Comment posted on #65 (`issuecomment-8301031843`). Three tree-level defects filed along the way:
> **#740** (YM port A direction / `R7` bit 6 gates the floppy's drive and side select), **#741** (a
> read of `$FF8201/03/05` answers the read net's held record, not the video base), **#742** (a GEMDOS
> floppy timeout inside a `--pexec` child deadlocks in the AES alert). Smoke today (load 0.6):
> `scripts/measure-reference.py --tag smoke` → window **11.15 ms**, `cpu ms/frame 8.397`,
> `instructions 24 950 568`, `pops/frame 58 364.8`, `subscriptions/frame 133 157.6`, exit 0.

## 1. the map and where to start

Map **#743** carries execution (the override is declared in its Notes): the measurement tickets deliver
counts, the optimization tickets deliver diffs, the two `grilling` tickets are the owner's rulings.

| handle | ticket | type | blocked by |
|---|---|---|---|
| W1 | [#744 The reference workload's mix, counted from the titles we can play](https://github.com/laurentprudhon/the-st/issues/744) | task | — (frontier) |
| W2 | [#745 The reference workload's mix: what the second clock must carry](https://github.com/laurentprudhon/the-st/issues/745) | grilling | W1 |
| W3 | [#746 The reference workload v2: the agreed mix, re-measured](https://github.com/laurentprudhon/the-st/issues/746) | task | W2 |
| M1 | [#747 The between-wakes cost table: every component, every part, in host ms a frame](https://github.com/laurentprudhon/the-st/issues/747) | task | — (frontier) |
| M2 | [#748 What one wake costs: the JIT'd x64, the stack, the caches](https://github.com/laurentprudhon/the-st/issues/748) | research | — (frontier) |
| M3 | [#749 The wake census: which wakes are situational on the finalised machine](https://github.com/laurentprudhon/the-st/issues/749) | task | W3 |
| M4 | [#750 The SREQ arm (E1) studied to the bottom: what moves, and the shapes that keep the saving](https://github.com/laurentprudhon/the-st/issues/750) | task | — (frontier) |
| M5 | [#751 The sound-path census: the 2.4 ms left in the sound-on wake body](https://github.com/laurentprudhon/the-st/issues/751) | task | — (frontier) |
| D1 | [#752 The optimization ledger: what lands, in what order, at what readability cost](https://github.com/laurentprudhon/the-st/issues/752) | grilling | M1, M2, M3, M4, M5 |
| D2 | [#753 The wake budget: fewer and fatter wakes, or a cheaper one?](https://github.com/laurentprudhon/the-st/issues/753) | grilling | M2, M3 |

**Claim a ticket by assigning it before any work** (the wayfinder skill's rule); one ticket a session,
except research tickets, which run in parallel. The frontier today is **W1, M1, M2, M4, M5**. If the
owner has not named one, take the first frontier ticket in order — **W1** — because M3 and both
decisions wait on the mix. The map itself is the low-resolution index; read it, not every child body.

## 2. §0 — the one thing first (about two minutes)

```bash
cd <worktree of ~/the-st on 65-abl or a descendant of it>
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q --nologo          # green, ~5 s
uptime                                                    # record loadavg — see §6
python3 scripts/measure-reference.py --tag smoke           # one run, ~35 s at load < 3
```

Expect `exit 0`, window mean **11.0–11.3 ms** at loadavg < 3, `instructions 24 950 568`,
`pops_per_frame 58 364.8`, `subscriptions_per_frame 133 157.6`, and the two `peeks` rows starting
`ab00 0000 ab00 0001 ab00 0002 ab00 0003` / `ab00 0004 ab00 0005 …` (the guest's progress words) plus
`peek 00f080 0000 0006 0000 0000` (Fopen handle 6; the Fread witness at `$F084` is 0 by the end because
the 4 KB file has been read to EOF). **If the peeks are zero the guest did not run** — go to §6 before
trusting any number.

## 3. what the tree hands you

- **`scripts/make-reference-disk.py`** — the fixture: a 720 KB FAT12 floppy (80×2×9) with root
  `REFER.PRG` (5.7 KB text emitted by the script's own 68k assembler) and `REFER.DAT` (4 KB pattern).
  Blocks, all switchable with `--skip`: `compute` (1 200 RMW rounds = 10 800 instructions/frame),
  `palette` (16 word writes a frame), `blit` (16×8 copy LOP 3 + 40×4 fill LOP 0 = 288 words / 304
  accesses a frame), `ym` (tone A set-up + 4 register writes a frame), `dma` (STE DMA sound looping
  4 KB at 12 517 Hz mono: SAMPMOD `$82`, SCNTL `3`), `timerb` (MFP Timer B delay, TBCR /100, TBDR 49 ≈
  500 Hz, own handler on vector `$48`, ~10 interrupts/frame), `disk` (GEMDOS Fopen + Fread(512) every
  4th frame). The guest's loop is keyed on `_frclock` (`$466`) — one pass per frame. The program is
  started by `boot --pexec 1140:A:\REFER.PRG` (#719 door; the child starts around frame 1277).
- **`scripts/measure-reference.py`** — one run → one JSON line: `window_<name>_mean_ms` (default
  `work:1400:2400`), `cpu_ms_per_frame` (the harness child's `rusage` user+sys ÷ frames — the
  load-immune reading), the deterministic counters (`instructions`, `pops_per_frame`,
  `subscriptions_per_frame`, `suspensions_per_frame`, `stale_wakes_per_frame`, `blitter_*`,
  `disk_*`, `interrupts`), `loadavg`, the `peeks`, and the harness's sha. `--harness PATH` picks the
  binary, `--out DIR` the result directory (default `runs/65-abl`), `--skip A,B` the guest's blocks.
  The image is **always regenerated** from the script unless `--disk` names one.
- **`scripts/ablate-reference.py`** — the 17-row matrix (`full`, `minus-*`, `only-*`, `floor`),
  ~12 min at loadavg 1–2, ~25 min at loadavg 15.
- **`scripts/ab-reference.py A B --pairs N`** — alternating pairs (AB, BA, AB …), prints every pair's
  window means and the median delta, and the two instruction counts side by side.
- **`tests/performance/FINDINGS.md` §33** — the landed table: the guest's frame **11.0 ms** (34 ns an
  emulated cycle) against a **7.76 ms** floor that is the desktop boot's own row (24 ns a cycle with
  the guest asking for nothing); the **STE DMA sound channel −2.85 ms / +2.74 ms** (the only big
  block); compute −0.61, Timer B −0.41, disk −0.38, palette −0.35, YM −0.35, blits −0.30; the sound
  channel's +40 486 subscriptions/frame for +355 pops and the same instructions; the two tested
  hypotheses (E1, E2 below); the caveats (spin, load).
- **E1 (`65-exp` records it, not committed)**: drop the SCU's `SREQ` arm while the channel plays —
  in `SystemControlUnit.Run`'s `SoundEnabled` / `_burstFifo is null` branch replace
  `Wires.SoundRequest, _sreqSeq,` with `default, 0,`. **−0.40 ms, 3/3 pairs** (−0.41/−0.37/−0.43;
  subscriptions 133 158 → 96 344 a frame), **folds move** (Debug digest `4dccc119…` → `2d6af2aa…`,
  stream `f30639e7…` → `6efa3910…`, batches 40 276 303 → 40 278 172). M4 (#750) is its deeper study.
- **E2 (`65-exp` commit `7de52979`)**: `_sreqLevel` kept by the cursor `ConsumeSoundRequest` already
  walks, `SoundSlotIsOwed()` reads the field — **folds identical** (digest `4dccc119…`, stream
  `f30639e7…`, 9 688 693 instructions at 1 400 frames, desktop at 380), **−0.09 ms** median (spread
  −0.15…−0.03) → neutral.
- **The Debug witness for behaviour** (run this before quoting any saving): build `-c Debug` in the
  worktree and run `boot --frames 1400 --keep-frames --floppy <refer-full.st> --pexec '1140:A:\REFER.PRG'`
  on both builds, then compare `digest_sha256`, `stream_sha256`, `batches`, `frames_to_desktop`,
  `instructions` in `run.state`. Baseline of those numbers: **digest
  `4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`, stream
  `f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9`, batches 40 276 303,
  frames_to_desktop 380, instructions 9 688 693**. A fold re-bless is an owner ruling, not an
  agent's call.
- **The scratch tools left in `/tmp`** (may be pruned; regenerate as needed): `/tmp/emutos-src` (the
  1.4 source for `floppy.c`, `mfp.c`, `psg.h`, `vectors.S`), `/tmp/ab/{A,B,C}/validation-harness`
  (Release builds: A = main at `60110d2f`, B = E1, C = E2), `/tmp/trace*` (7 traced runs' `cpu.trace`,
  ~670 MB each — not needed again).
- **The skill** `st-frame-cost-measurement` (engineering category) carries the protocol, the traps and
  the three families in one page — load it before measuring.
- **Two worktrees**: `~/the-st-wt/65-abl` (the scripts + §33; this file), `~/the-st-wt/65-exp` (E2).

## 4. the map's asks, in order

1. **W1 (#744, task, frontier)** — count what the titles we can actually play ask of the machine,
   per frame: blit words and commands (LOP/HOG), YM writes, palette and scroll writes, raster mode
   and rate, interrupts (VBL, timer A/C/D, FDC), FDC commands a minute, DMA sound on/off and rate,
   instructions and bus cycles, share of the frame in a spin. Output: a table (N beside every row)
   plus the **activity → per-frame range** each block should encode, plus the list of paths the
   titles never exercise. This is what settles *"is the mix right?"* — today the mix was sized from
   the chips' docs and §31's census buckets, not from titles, and §33 says so.
2. **W2 (#745, grilling, after W1)** — the owner rules the mix: block sizes, whether the reference
   stays one guest or gains variants (high-res/scroll, 60 Hz, sound-off).
3. **W3 (#746, task, after W2)** — re-assemble the guest to the ruling and re-take the §33 matrix
   (17 runs, loadavg < 3), landing its second reading.
4. **M1 (#747, task, frontier)** — the between-wakes cost table: the census build (§31.1's recipe: a
   scratch copy of the tree with the stopwatch instrument, never committed) on the reference workload
   **and** the boot, per component × code part × host ms a frame, ns per wake split machinery/body.
   This is the table the owner asked for before any micro-optimization.
5. **M2 (#748, research, frontier)** — what one wake costs in the code that actually runs: the JIT'd
   x64 of one continuation step (`DOTNET_JitDisasm`), the `SimContinuation` struct and stack count,
   the rings' data locality, where SIMD/intrinsics would bite, and the runtime version with a
   measured pair. No `src/` change.
6. **M4 (#750, task, frontier)** — E1 to the bottom: which records move (stream diff), how many
   refills slip, and behaviour-preserving shapes worth measuring (arm only while `SREQ` is *low*;
   only outside the display window; date the arm at the slot from SAMPMOD's rate; subscribe once per
   sound block). Pairs + digest for each; recommendation to D1.
7. **M5 (#751, task, frontier)** — split the 2.4 ms §33.3 leaves in the sound-on wake body
   (`ConsumeSoundRequest` per wake, `SoundSlotIsOwed`/`SoundSlotAt` per `NextEvent`, the 4-channel
   `WaitFor` shape, the Sound chip's `SLOAD` wakes, the internal slot work vs sound-off).
8. **M3 (#749, task, after W3)** — the situational-wake census, Timer D's method generalised: for
   each wake source mute it in a scratch build and compare Debug digest/stream across the workloads
   we have; identical ⇒ rent. Output: a table per source with the record that moves if any.
9. **D1 (#752) / D2 (#753)** — the owner's rulings, once the five measurements are in.

**Per-ticket briefs** (written 2027-01-02, same branch): `the-st-740-742-the-three-guest-defects.md`
(the three bugs filed from this session), `the-st-744-reference-mix-from-titles.md` (W1),
`the-st-747-between-wakes-cost-table.md` (M1), `the-st-748-the-cost-of-one-wake.md` (M2),
`the-st-750-the-sreq-arm-e1.md` (M4), `the-st-751-sound-path-census.md` (M5). Claim the map ticket and
read its brief before starting.

## 5. the bar to reproduce (§33.2, loadavg 1.0–1.4, frames 1400–2400)

| row | window ms | cpu ms/frame | instructions | pops/f | subscriptions/f |
|---|---:|---:|---:|---:|---:|
| `floor` (no blocks) | 7.76 | 6.63 | 21 609 702 | 59 562.1 | 97 026.1 |
| `only dma` | 10.50 | 7.97 | 21 611 976 | 59 917.5 | 137 511.6 |
| `minus dma` | 8.18 | 6.89 | 24 950 604 | 58 012.1 | 94 918.4 |
| `full` (two runs) | 11.29 / 10.80 | 8.44 / 8.11 | 24 950 568 | 58 364.8 | 133 157.6 |

`only blit` 7.99 / 328 048 blitter words; `minus disk` 10.62 / 38 FDC commands; `full` 58 FDC
commands, 2 132 blitter transfers, 23 483 interrupts. The exact table, per-row `disk_*`/`blitter_*`
counters and the caveats are in §33.2.

## 6. traps

- **`--keep-frames`** with `--pexec`, or `boot` breaks 150 frames after the desktop settles and the
  child has not started (window n = 0, no peeks).
- **A window starting before the guest runs** measures the desktop: install at frame 1140, child
  starts ~1277, so start at 1400. The smoke run's two `peeks` lines are the check.
- **The load moves every wall reading** (#176): identical rows read ±0.3 ms at loadavg 1–2 and
  ±1–2 ms at loadavg 15 (13.08 vs 15.41 in the first pass). Record `loadavg`, compare like with like,
  quote `cpu_ms_per_frame` beside the window mean, and for any before/after use 3 alternating pairs
  (`scripts/ab-reference.py`).
- **The spin subsidy**: the guest polls `_frclock`; a 68000 in user mode cannot stop, so the cycles
  work leaves are burned in a 4-instruction spin. Leave-one-out deltas are the block's cost *net of
  the spin it displaces*: the six small deltas sum to 2.4 ms against `full − floor` 3.24. Do not
  present them as a partition.
- **A stale disk in `runs/`** used to be reused after editing the generator (fixed: `--disk` is the
  only path that skips regeneration — pass `--disk` only for a deliberate image).
- **Guest bugs already paid for** (all in the script's comments too):
  - `$FF8201/03/05` are write-only on the board; read the screen base from `_v_bas_ad` (`$44E`).
    Reading them returns the read net's held record (see #741) and the blits then write over low
    memory — which corrupts the DMA chip's buffers and makes the FDC lose bytes
    (`disk_fdc_lost=12500`, `disk_dropouts=782`, `disk_fdc_search_revs=12`).
  - Floppy drive select is PSG port A, gated by YM mixer `R7` bit 6 (`0x40`): `R7 = 0x3E` deselects
    drive A and every GEMDOS disk call spins in TOS's floppy timeout; use `0x7E` (#740).
  - `_vblqueue` handlers are called with `jsr` → return `rts`, not `rte` (an `rte` falls into the
    vector table at address 0).
  - A GEMDOS floppy timeout inside a `--pexec` child deadlocks in the AES alert (#742): the run sits
    with `cpu_state=running`, no panic. When a guest seems to hang, read `disk_fdc_lost`,
    `disk_dropouts`, `disk_fdc_search_revs` first.
  - Hand-assembled 68k: the post-increment MOVEM restore is `0x4CD8|an` (`0x4C98` is pre-decrement
    and corrupts the stack); a store of an address register needs the `An` source form
    (`move.l a0,(a1)`); `align` pads **one** byte when the length is odd; an Fread's buffer argument
    is pushed from `a0`, not `d0`.
  - `--skip` names blocks the guest leaves out; `compute` must stay a label in every ablation (the
    branch target of the disk block's `bne`), which is why the label is hoisted above the guard.
- **The Debug digest is the behaviour witness**, not the Release instruction count alone: E1's
  instructions were identical (24 950 568) while its folds moved. Build Debug, compare
  `digest_sha256` and `stream_sha256`.
- **The harness rent is not the frame**: the timed window is `Engine.Run(frame * frameTicks)` only;
  the per-frame harness work after it (`ActivitySince`, peeks, waits) is outside `frameMs`.
- **Instruments are rent**: the census build is a scratch copy with its recipe in FINDINGS (§31.1),
  not a committed tool, unless a decision says otherwise.

## 7. reading list

1. `tests/performance/FINDINGS.md` §31 (the census method, the wake counts, the ladder) and §33 (this
   workload's matrix — read §33.2's caveat on the spin before quoting any delta).
2. `tests/performance/FINDINGS.md` §29–§30 (#168/#169's SimContinuation and the 6 ms bar) and §32
   (Timer D: the gated-wake design and its +0.10 vs +0.80 ms pair).
3. The skill `st-frame-cost-measurement` (with `references/reference-workload.md`).
4. The map #743 and the bodies of the five frontier tickets (#744, #747, #748, #750, #751).
5. `ADR 0009` (the wake protocol; #40's dates, #44's arrival ordering, #163's grant chain),
   `references/attributing-a-frame-delta.md`, tickets #167, #168, #169, #176.
6. `design/timers-and-events.md` §5 (the MFPCS re-arm wakes and the 0.23 ms `GPIP` read), for M3's
   first candidate.
7. `research/standard-parts-implementation.md` §6.1 (PSG port A → drive/side) for #740, and
   `design/video.md` §(the register table) for #741.
8. The `wayfinder` skill (its GitHub wiring reference: `addSubIssue` / `addBlockedBy` over
   `gh api graphql`, node ids from one query).

## 8. what is *not* decided, and what a session must not do

- Do not change `src/TheST.Machine` without a measured pair (3 alternating pairs, same sign) **and**
  an identical Debug digest on boot and reference workload, or an owner ruling on the re-bless.
- Do not gate a window mean, do not move G8's row or its 11.50 ms budget.
- Do not resolve more than one non-research ticket per session; do not answer a `grilling` ticket's
  questions for the owner.
- Do not re-derive the mix by feel: W1 and W2 exist for that.
- `65-abl` is not merged: the owner fast-forwards it (or a successor branch); a session adds its
  FINDINGS section and its diff on top of the branch it starts from and names it in the ticket.
