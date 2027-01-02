# #749 (M3) — the wake census: which wakes are situational on the finalised machine

> **Handoff for `wayfinder:task` ticket M3** (map [#743](https://github.com/laurentprudhon/the-st/issues/743),
> frontier). Written 2027-01-02. Base branch **`65-abl`** at `3e0ed90c` (W3's FINDINGS §39 landing).
> W3 (#746) is **closed** — its ledger comment carries the two fixture hashes, the 38-row matrix and the
> measured deviations; #749 is unblocked, **unclaimed**, and its only open dependency (#746) is done.
> No `src/` change in this ticket: it measures and names; D1 (#752) decides.

## 1. the question, and why it exists

The per-wake price (#747, §34), one wake's anatomy (#748, §35), the SREQ arm (#750, §37.4) and the
sound-path split (#751, §33.5) have priced *how much* a wake costs; the remaining family is *how many*
wakes the machine arms. A wake is **situational** when its record can be observed only while some other
condition holds (a source enabled, a channel playing, a transfer running, a bus cycle open), so the chip
can arm nothing while the condition is false and expire the event in arithmetic instead. The precedent
is **Timer D** (#738, §32): expiry armed only while `IERB` bit 4 is enabled — 167 wakes on the 1 400-frame
boot instead of 8 524 341 expiries (6 088.8/f), the gated design within noise of zero (−0.04 ms desktop)
against +0.80 ms always-armed. M3 generalises that question across **every** wake source and names the
situational ones for D1.

**Deliverable**: one table per wake source — count/frame, digest-identical on which workloads (N), the
record that moves when muted if any, and the candidate list for D1 with the re-bless each would need.
No `src/` change; findings recorded in FINDINGS as a new numbered section and a ledger comment on #749.

## 2. §0 — the one thing first

```bash
cd <worktree on 65-abl @ 3e0ed90c>
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q --nologo
uptime
python3 scripts/measure-reference.py --variant low  --tag smoke-low   # ~35 s
python3 scripts/measure-reference.py --variant mono --tag smoke-mono  # ~25 s
```

Before touching a chip copy, confirm the finalised reference guests read as FINDINGS §39:

- **low**: exit **0**, `frames_run=2400`, window **10.82–10.83 ms** (at loadavg 2.7–4.1), `cpu ms/frame`
  8.20–8.32, instructions **23 856 992**, pops/f **56 556.6**, subscriptions/f **150 463.0**, interrupts
  **22 740**, blitter **4 586** transfers / **2 616 880** accesses, FDC **472**; peeks `F000:24` marks
  `AB000000`–`AB000005`, `F018=0x28e`, `F01C=AD000003`, `F080:8` = handle `0000 0006` and Fread
  `0002 c000` (180 224 B). Fixture `refer-low-full.st` sha256
  `2662a72957ecbe4068f799737d9a4ab655236d88e3dc6caab29d38fcb605f849`.
- **mono**: exit **1** (the harness's G5/G6 gates are the colour desktop's — mono VBL is 1.43/f; not a
  guest failure), `frames_run=1900`, instructions **10 972 098** total, **4 925 instr/f** by the
  1400→1900 difference, pops/f **38 910.3**, subscriptions/f **78 832.2**, interrupts **10 491**,
  blitter **27** / **182 010**, FDC **55**; peeks `F000:24` marks, `F018=0x36a`, `F080` zero,
  `FF8260` = `0000` (the register has **no read net** — `HasReadNet` omits it, `ReadRegister` returns the
  open-bus image; the mode witness is `--monitor mono`, the "screen face not read (a mono machine)"
  report line and `vbl=2 712` over 1 900 = **1.427/f**). L1: stopped in its Vsync STOP, 0 stuck frames.
  Fixture `refer-mono-full.st` sha256
  `5d17f68cc507a3774260fb5cf1f90e3bb9fdd2957e9c7887d8fcba38bc4b708b`.

The two fixtures regenerate byte-identically from `scripts/make-reference-disk.py --variant low|mono`.

## 3. what the tree hands: every wake arm

A wake is one `WaitFor(...)` (one deadline and up to five channel subscriptions). `Chip.cs:167`
(`WaitForOne`), `Chip.cs:186`/`:199` (multi-wire `WaitFor`), `Chip.cs:279` (`WaitForAwaiter` →
`WaitForEither`), `Chip.cs:431` (`WaitForOneAwaiter` → `WaitForOne`); the engine's arms are
`Engine.cs:651/685/696/712`; the protocol is `Wakes.cs:7` and ADRs 0006/0007/0008/0009/0013. The arm
sites, at `65-abl` `3e0ed90c`:

| # | chip / source | arm site (`src/TheST.Machine/…`) | what is armed (date / wires) | already situational? |
|---|---|---|---|---|
| 1 | MFP timers A–D + port lines | `Chips/TimersAndEvents.cs:241` | `NextDeadline()` over `_a/_b/_c/_dExpiry`, plus `Wires.MfpSelect`, `Wires.De`, `Wires.SoundFrameEnd`, `Wires.FloppyDone`, `Wires.Reset`; expiries at `:217–233` | **D** gated by `TimerDEnabled` (source 4), `RestartCounters` arms none while disabled (#738, §32) — the template; check whether A/B/C and port lines arm while their enable bits are clear |
| 2 | SCU — sound off, no burst FIFO | `Chips/SystemControlUnit.cs:325` | date `wakeAt` + `Wires.Bus` | — |
| 3 | SCU — sound on + burst FIFO published | `Chips/SystemControlUnit.cs:333` | date + `Bus`, `DiskReady`, `Bg`, `SoundRequest` | `DiskReady`/`Bg` only while a FIFO is published (`ArmBurst`); **SREQ** (`SoundRequest`) is armed the whole time sound is enabled |
| 4 | SCU — sound on, no FIFO | `Chips/SystemControlUnit.cs:350` | date + `Bus`, `SoundRequest` + two empty slots | same SREQ arm; `SoundSlotIsOwed()` `~:500`, `SoundSlot` `~:547` |
| 5 | SCU — sound off + FIFO published | `Chips/SystemControlUnit.cs:360` | date + `Bus`, `DiskReady`, `Bg` | — |
| 6 | Video — group/line wake | `Chips/Video.cs:520`, `:528` | wire-only `Wires.Group` at line end, or date (line end / post-cycle-56 check) + `Wires.Group` | one live wake; dates computed from SCU `LineGeometryAt`; no enable gate to check yet |
| 7 | Blitter — idle / busy | `Chips/Blitter.cs:430`, `:525` | idle: wire-only `Channels.BlitterCommand`; busy: date + wire + `Channels.BlitterCommand` (`WaitBusy`) | idle already arms one subscription and no date ("only `$FF8A3C` can start it"); check grant/yield/BG yields in the bus arbitration path |
| 8 | Disk DMA controller | `Chips/Disk.cs:495`, `:541`, `:620`, `:663` | wire-only `Wires.FloppyRequest`; date `flushAt` + `FloppyRequest`; wire-only `Wires.Bgack`; `flushAt` + `FloppyRequest` | always suspends on the wire, never loops |
| 9 | Floppy (FDC) | `Chips/Floppy.cs:708`, `:1913`, `:2043` | `_motorOffTick` + `Channels.FloppyCommand` + `Reset`; next index/revolution + command + Reset; instant + command | motor-off tick is armed even when the motor is off? Check `_motorOffTick` gate; search revolutions and `FloppyDone` (FDC IRQ) are separate sources |
| 10 | Sound chip — SLOAD / microwire | `Chips/Sound.cs:1442` | date `next` + `Wires.SoundLoad`, `MicrowireLog`, `Reset` | block-end date is predicted; `next <= Clock` re-looks one tick on; `PublishRequest` raises `SoundRequest` only when `_playing && _fifoCount < FifoDepth` |
| 11 | IKBD / keyboard controller | `Chips/Controllers.cs:770` | `NextWake()` date + `Channels.KeyboardCommand` + `Reset` | `NextWake()` is `long.MaxValue` when idle? Check |
| 12 | ACIA 6850 | `Chips/Acia6850.cs:473` | `wake` (load/pending date) + `_receive`, `_transmit` | — |
| 13 | CPU — bus answer / arbitration / STOP | `Cpu/M68000.cs:717, 741, 766, 852, 892, 937, 1024, 1150, 1203, 1228, 1350`; `M68000.Bus.cs:401`; `M68000.ControlStores.cs:271, 375`; `M68000.cs:226` (`Bgack`/`Br`), `:1654` (`Reset`), `:1687`/`:1743` (`WaitForStop`: `IPL`, `Br`, `Bgack`, `Reset`) | wire-only `Wires.Answer` per bus cycle; `Br`/`Bgack` in arbitration; STOP waits on `Ipl` + bus | `Wires.Answer` is the CPU's own answer wake — the biggest single source by count (§34: CPU 119.9 ns × 42 955 wakes/f) |

Wires that appear above: `Bus` (`Wires.Bus`, address-lane assertion `Mask 0xFF00`), `De` (400/f),
`Group` (4 000/f low-res, 5 712/f in the titles that vary), `SoundFrameEnd`, `FloppyDone`,
`MfpSelect`, `SoundLoad`, `MicrowireLog`, `DiskReady`, `Bg`, `FloppyRequest`, `Bgack`, `Br`, `Answer`,
`Ipl`, `Reset`, `KeyboardCommand`, `BlitterCommand`. `SoundRequest`/`SREQ` is the one the previous
tickets already priced.

## 4. the method (Timer D's, generalised)

1. **Workloads** (state N on every row; same fixture/hash and window per workload):
   - **boot** — EmuTOS colour desktop, `boot --frames 1400`; and the mono boot for the raster shape.
   - **low** — `boot --frames 2400 --keep-frames --floppy runs/65-abl/refer-low-full.st --pexec
     '1140:A:\REFER.PRG' --window work:1400:2400` (fixture sha `2662a729…`).
   - **mono** — `boot --frames 1900 --keep-frames --floppy runs/65-abl/refer-mono-full.st --monitor
     mono --pexec '1140:A:\REFER.PRG' --window mono:1400:1900` (fixture sha `5d17f68c…`; exit 1 is
     the gate, see §2).
   - **titles** — the N=4 sample of §38.3 (Brain Damage 2 × MSA `515c0b4a…`/`335b7b0a…`,
     Rick Dangerous `.st` `05a43357…`, Speedball II Pasti `.stx` `c2ddc582…`, 1st Word Plus `.stx`
     `af2f4088…`) with the recipes/windows in `references/title-workloads.md` and §36/§38. A title that
     never reaches the desktop exits **2** (normal for a game disk); the images live in the corpus
     cache (`~/corpus-cache/…`, see the reference). Label every row N = how many of these actually
     ran, and which.

2. **Mute the source in a private scratch tree** (`git archive 65-abl | tar -x` — never in a shared
   worktree). Muting means: do not add the subscription or the date that only that source can fire;
   where the record can still be consumed at a later access, keep the arithmetic (Timer D's shape:
   `CatchUpTimerD`, no wake, no anchor, no pending bit while disabled). Do not delete the chip's state
   — a cursor left at `long.MinValue`/behind the ring's newest record makes `HasRecordAfter` permanently
   true and the chip spins at one instant (#434: `ConsumeSoundRequest` muted → the run hangs, rc 124).
   A hang is an observation (the wake is the only progress), not a tooling failure: record it and try
   the gated form instead.
3. **Measure the count and the change**:
   - Counts: the deterministic `run.state` counters (`pops_per_frame`, `subscriptions_per_frame`,
     `interrupts`, `timer_b_counts`, `timer_c`, `timer_d`, `disk_commands`, `blitter_transfers`,
     `blitter_accesses`, `bus_cycles`, `instructions`) plus the per-wire record counts. The census
     instrument (scratch, never committed; `references/census-instrument.md`, FINDINGS §31) gives
     per-chip wakes and ns/wake; §36's scratch `IoHistogram`/`IoSeries` gives per-address and per-window
     deltas. Quote counts/frame on the window, not over the run, and reconcile (e.g. `only dma`
     subscriptions vs floor in §39).
   - Identical **Debug** folds (`digest_sha256`, `stream_sha256`, instructions, batches, desktop
     frame) on a workload ⇒ the wake is **rent** there (not observable while muted). Any fold moving
     ⇒ the moved records are the evidence of what the wake guards; write down the first differing
     frame/instant and the record class (`references` §37.5's per-instant summary is the pattern).
   - Run `--keep-frames` with every `--pexec`, pass the same fixture and `--peek F000:24 --peek F080:8`
     as the measurement script; a missing witness is a dead guest, not a rent wake.
4. **Re-run the checks the candidate would touch** and list them beside it in the D1 list: folds
   (digest/stream), instruction/pop/subscription counters, the boot `check-mfp-trace`/`check-scu-trace`
   wake goldens (§32/§37.5 — Timer D's gating re-blessed them), `check-timers-interrupts`/corners for
   MFP gating, and the `cpu-shape-check.sh` constants if a gate moves a shape. `SREQ` c4's precedent
   (§37.4: folds identical, −0.33 ms median, 5/5) is the bar for "no re-bless"; anything else needs
   the owner's re-bless like Timer D did.

5. **Write the table per wake source**, exactly these columns, and hand it to D1:

   | wake source | count/frame (low / mono / boot / titles N) | digest-identical on (workloads, N) | record that moves when muted | candidate for D1? | re-bless needed |
   |---|---:|---|---|---|---|

## 5. starting counts (already counted — reconcile, don't re-derive)

- **Reference low** (§39, full 2400 f, window 1400–2400): pops/f 56 556.6, subscriptions/f 150 463.0,
  interrupts 22 740, blitter 4 586/2 616 880, FDC 472; **floor** pops/f 59 547.7, subscriptions/f
  98 035.8, interrupts 12 177; **minus-dma** subs 115 253.8 vs full 150 463.0, pops 56 381.3 vs
  56 556.6; **only-dma** subs 136 511.6 vs floor 98 035.8 (+38 475.8), pops +175.0. `only-timera`
  interrupts 27 858 vs floor 12 177 (+15 681); `minus-timera` 13 937 vs full 22 740; `only-timerb`
  15 213 vs 12 177 (+3 036); `minus-timerb` 20 989 vs 22 740.
- **Reference mono** (§39, 1900 f): pops/f 38 910.3, subscriptions/f 78 832.2, interrupts 10 491,
  blitter 27/182 010, FDC 55, floor pops/f 32 881.6, subs 70 731.8; full−`minus-compute` 2 823 209
  instructions.
- **Titles** (§38.1): q-pops/f 65 278 (BD) / 81 494 (Rick) / 80 125 (SB2) / 41 705 (WP);
  subscriptions 79 167–183 950; interrupts 1.01–18.77 (VBL 1.00–1.43, Timer C 4.01 on two, Timer A
  13.75 mean/99 burst on Rick, Timer B 2.78 mean/42.6 burst on BD, FDC IRQ 0.08 on one, ACIA 0.01
  on three). Raster records: DE 400/f, groups 4 000/f low-res (5 712 where fine-scroll/mono vary),
  HBL 626 per two frames, VBL 1/f (1.43/f mono).
- **Priced already** (§33.5, §34, §35): SCU chip 76.1 ns/wake (5.98 ms/f), CPU 119.9 ns/wake
  (5.15 ms/f), 128 206.3 resumes/f on the old guest; Sound chip 753.2 wakes/f at 310 ns (0.234 ms/f)
  vs 1 silent; SREQ arm 36 813 subscriptions/f in §33.3 and c4 removes 36 711.1 subs/f + 233.6 pops/f
  (−0.33 ms median, 5/5, folds identical, `65-exp-c4` `dea00eb3`, §37.4); Timer D: 6 088.8 expiries/f
  always-armed → 167 wakes on the boot when gated (§32).

## 6. traps

- **Do not touch `src/` in the landing branch.** Every mute/gate is a private scratch copy; only
  FINDINGS/the ledger/scripts (if any) land on `65-abl`.
- **A wake that cannot be muted is still an answer**: the #434 spin and the D1-cursor hang mean the
  cursor is required work; record it as such and gate the arm instead (`if (sourceEnabled) await
  WaitFor(...)`), never leave the cursor behind the ring.
- **`_frclock`/`_hz_200`/GPIP poll counts are guest work, not wakes**; do not count them as the
  machine's wakes (the census is per chip arm, `Wires.*` records). The low guest's own spin is not a
  block (§39.3), and `floor` is the spin alone.
- **The low guest's busy spin hides small blocks in window means** (§33.2/§39.3); use the
  deterministic counters and `minus`/`only` contrasts, and quote `cpu ms/frame` beside the window
  mean when the box is loaded (`os.getloadavg()` is in every JSON row).
- **Mono boots exit 1** (G5 colour catalogue, G6 `_frclock` 1/f vs 1.43 VBL/f) and **`$FF8260` has no
  read net** (peek is the open-bus image); the mono raster witness is `vbl` 1.427/f + `--monitor mono`.
  L1's `stopped` on mono is the guest's own Vsync STOP, not a dead guest.
- **Titles exit 2 when they take the machine** (normal); `--keep-frames` is required with `--pexec`;
  titles never put an FDC command in a played window (loads are bursts); Brain Damage needs the
  `--insert-at 2300:BRAIND_B.MSA` disk swap; Speedball II is a Pasti `.stx` (`search_revs` 0).
- **Probe/instrument tax**: the census/time build raises the frame mean to ~14 ms; quote shares and
  ns/wake, never its frame mean (§references/census-instrument.md); gate any counter to the window
  (`_active`) or the boot frames mix in.
- **Determinism**: instruction/pop/subscription/interrupt record counts are identical run to run;
  window ms is not (box load). A row whose counters equal `floor` is a broken skip/mute, not a cheap
  frame.
- **Known already-situational/rent results**: `E2` wire reads ~0 ms (§33.3), `c4` fold-identical
  SREQ removal (ready D1 candidate, no re-bless), the sound-path await-shape 1.02 ms (§33.5, a
  codegen lever, not a wake source), Timer D gated (reference shape). Do not re-run those as if new;
  put them in the table as already-priced rows where they belong.

## 7. reading list

1. Map #743 (Notes, Decisions so far), #749 body, #745's ruling comment, #746's ledger comment
   (`#issuecomment-8310878253`) and FINDINGS **§39** (the finalised guests, witnesses, §39.1
   deviations), **§38** (title sample + accepted gaps), **§34** (per-chip wakes), **§37** (§37.4 the
   SREQ recommendation, §37.5 re-run instrument), **§33.5** (sound-path split), **§36.1** (the W1
   scratch instrument), **§31** (census method), **§32** (#738 Timer D gated design).
2. `scripts/make-reference-disk.py`, `scripts/measure-reference.py`, `scripts/ablate-reference.py`,
   `scripts/ab-reference.py`; fixtures in `runs/65-abl/`.
3. The arm sites in the §3 table: `Chip.cs`, `Engine.cs`, `Wakes.cs`, `Chips/TimersAndEvents.cs`,
   `Chips/SystemControlUnit.cs`, `Chips/Video.cs`, `Chips/Blitter.cs`, `Chips/Disk.cs`,
   `Chips/Floppy.cs`, `Chips/Sound.cs`, `Chips/Controllers.cs`, `Chips/Acia6850.cs`, `Cpu/M68000*.cs`.
4. `references/census-instrument.md` and `references/title-workloads.md` in the
   `st-frame-cost-measurement` skill; `design/crossings.md`, `design/validation.md`,
   `references/engine-seams.md`; ADRs 0006–0009, 0013.
5. `docs/handoffs/the-st-743-three-families.md` (M3's place), `the-st-744-reference-mix-from-titles.md`
   (§4–§6 instruments/traps), `the-st-746-reference-v2.md` (W3's brief).

## 8. what not to do / what a closed M3 shows

- Do **not** change `src/` here, do not reopen the census (N=4 is ruled), do not add a third variant
  beyond `low`/`mono`; do not turn `--skip` into a documented harness verb (its own decision after
  W3; the map's fog says so).
- Do **not** quote a row without its witnesses: Debug digest+stream on the workload named, the
  `run.state` counters, exit/frames_run, marks `F000:24`, `F080:8` (and `F018`/`F01C`/`vbl` for the
  reference guests), and the loadavg for any timing.
- **A closed M3**: FINDINGS section (next free number, likely §40) with the per-wake table and the
  candidate list, a ledger comment on #749 naming that section and commit on `65-abl`, the candidates
  handed to D1 (#752) with their re-bless list (and D2 #753, which unblocks alongside), then #749
  closes and the two grilling decisions become the frontier. No `src/` diff.
