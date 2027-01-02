# #745 (W2) — the reference workload's mix: what the second clock must carry

> **Handoff for `wayfinder:grilling` ticket W2** (map [#743](https://github.com/laurentprudhon/the-st/issues/743),
> frontier). Written 2027-01-02. Base branch **`65-abl`** at `a4068379` — it carries FINDINGS **§33**
> (the reference workload and its 17-row matrix), §33.1's correction, **§34** (Brain Damage and Rick
> Dangerous played), **§35** (the SREQ arm study, with §35.2's SAMPMOD rate correction) and **§36**
> (the census sample closed at four: three games + one 1st Word Plus utility, with the N=4 ranges and
> the four disk patterns). W1 (#744) is **closed**; W2 is **unblocked** and is the owner's ruling. Its
> ruling feeds W3 (#746, re-assemble `REFER.PRG` and re-take the §33 matrix). This ticket changes no
> `src/` and no `REFER.PRG`.

## 1. the question, and why it is the owner's call

#745's question: *Given W1's counted table, what mix must the reference workload carry — block sizes
(blit words, YM writes, interrupts, FDC rate, palette writes, compute share), and does it stay one
guest or become a family (a second variant: high-res/scroll, 60 Hz, sound-off)?*

Why the owner: the mix is a scope choice for the second clock — every extra block costs W3 session
time and every missing one leaves a path unpriced. The owner rules on **the block ranges to encode**,
**whether the workload gains variants**, and **whether §33's table is re-taken after** (W3).
**Deliverable**: one ledger comment on #745 with the three rulings (and the dropped options with their
reasons); then #745 closes and W3 (#746) becomes the frontier.

## 2. what W1 settled — the input to the ruling (counted, deterministic; FINDINGS §34, §36)

The sample is the owner's **N = 4: three games + one utility** (the 24-title plain-boot windows on
#744's first comments are the idle/title baseline, not play):

| title | active window | what it is |
|---|---|---|
| Brain Damage (STE demo, 2 MSA disks, swap at 2300) | 2301–20 249 (17 949 frames) | HOG blitter, DMA sound, Timer B raster, palette, fine scroll, STOP-idle between parts |
| Rick Dangerous (owner's `.st`) | 1753–4 000 (2 248) | YM music/effects, Timer A bursts, flip every 2 frames, no blitter/disk |
| Speedball II (Pasti `.stx`, `c2ddc582…`) | 12 600–20 000 (7 401) | arena playfield; VBL-only, YM 11 writes/frame, flip ~every 2 frames; title/menus before it: Timer A 225.7/f, YM 452.6/f |
| 1st Word Plus 2.02 (mono 640×400, `--monitor mono`) | 2 150–3 000 (851) | high-res editor; no-HOG blitter with FXSR/NFSR/SKEW, GPIP polls; disk only while loading |

**Per-frame ranges over the four windows** (per-title means, min / median / max, N beside the row;
FINDINGS §36.2 has the full table):

| activity | N | min | median | max | the guest today (§33.1) |
|---|---:|---:|---:|---:|---|
| instructions | 4 | 4 926 | 12 650 | 14 203 | 10 800 work + spin = 15 262 in the window |
| bus cycles | 4 | 16 367 | 31 622 | 36 015 | 32 945 (window) |
| interrupts (all) | 4 | 1.01 | 4.65 | 18.77 | 15.1 |
| VBL | 4 | 1.00 | 1.00 | 1.43 | 1.0 |
| Timer A interrupts | 1 | 13.75 | 13.75 | 13.75 | 0 (Speedball title 225.7 outside its play window) |
| Timer B interrupts | 1 | 2.78 | 2.78 | 2.78 | ~10 (500 Hz, own handler) |
| Timer C (200 Hz) interrupts | 2 | 4.01 | 4.01 | 4.01 | 4 (TOS tick, free) |
| Timer D interrupts | 0 | — | — | — | 0 |
| FDC interrupts | 1 | 0.08 | 0.08 | 0.08 | 0 in window (Fread every 4th frame hits EOF; 58 cmds a run) |
| blitter transfers | 2 | 0.04 | 6.61 | 13.19 | 2 |
| blitter words | 2 | 31.64 | 2 786.57 | 5 541.49 (peak 39 855) | 288 words / 304 accesses |
| YM data writes | 4 | 0.01 | 5.71 | 50.75 | 4 |
| palette words | 1 | 91.13 | 91.13 | 91.13 (peak 754) | 16 |
| fine scroll `$FF8264` writes | 1 | 0.03 | 0.03 | 0.03 | 0 |
| sync `$FF820A` writes | 0 | — | — | — | 0 |
| video base writes | 3 | 0.93 | 0.99 | 1.09 | 0 (single screen) |
| video counter reads | 1 | 222.73 | 222.73 | 222.73 | 0 |
| DMA sound writes | 1 | 0.02 | 0.02 | 0.02 | on, channel playing |
| GPIP reads | 2 | 0.01 | 2.15 | 4.29 | 0 |
| `_frclock` reads | 2 | 1.11 | 2.07 | 3.03 | **1 328/frame (the guest's own spin)** |
| `_hz_200` reads | 4 | 0.25 | 4.22 | 8.01 | 4 |
| IKBD reads | 3 | 0.01 | 0.02 | 0.02 | 0 |
| SCU queue pops | 4 | 41 705 | 72 702 | 81 494 | 78 859 |
| subscriptions | 4 | 79 167 | 123 600 | 183 950 | 201 136 |

**What the sample covers** (counted, FINDINGS §36.4): low-res 50 Hz (3 titles) and **mono 640×400
50 Hz** (1st Word Plus, held `$FF8260 = 2`); blitter **no-HOG** (Word Plus, control `$82–$8E` line
numbers) and **HOG** (Brain Damage, `0xC0` on 83 364/83 365 writes); LOP 0/3/6, HOP 0/1/2, and
`$FF8A3D` FXSR/NFSR/SKEW = 0x88, 0xC0, 0xC8, 0x00 (the #686 skew path); **DMA sound mono 12 517 Hz**
(Brain Damage: `SAMPMOD` held `0x0081`, `SCNTL` toggling, `$FF8907/09/0B/0D` read once a frame);
Timer B bursts (BD, 42.6/f in its raster window, peak 75); Timer A bursts (Rick 13.75 mean peak 99;
Speedball title 225.7/f); palette up to 754 words/f (BD); fine scroll (BD, 501 frames); base flip
every 1–2 frames (BD/Rick/Speedball); YM registers 0–13 (Rick), 0–10 (Speedball), key-click writes
(WP); STOP-idle 4.9 % (BD only).

**Accepted gaps** (owner's N=4 ruling; listed in §36.4): mid-res, 60 Hz during play (held 50 Hz in all
four), overscan/interlace, DMA sound stereo/16-bit/rates other than 12 517 Hz, blitter SMUDGE,
Timer D in play (0 everywhere), FDC search revolutions on STX (0 on both Pasti images), YM port B,
IKBD/mouse polling beyond ACIA status; spin/idle share is a proxy (STOP-idle frames + poll reads);
Timer A/B, FDC commands/interrupts, palette, fine scroll, video-counter reads and DMA sound are
**N = 1 rows** and must stay labelled that way.

**Disk patterns of all 3 games + 1 utility** (FINDINGS §36.3): loads are bursts and **played windows
have zero FDC commands** — BD five bursts 3 152–3 163 cmds/min (2 MSA disks, swap at 2300); Rick one
burst 3 310/min (`.st`); Speedball II Pasti `.stx` 5 430/min mean (regular 40-command bursts at
6 000/min, then small bursts 1 071–2 100/min); 1st Word Plus `.stx` 3 314/min while launching. Both
Pasti images show 0 search revolutions.

**Two corrections to carry into the ruling**:

- **The guest's DMA sound rate is 25 033 Hz, not 12 517 Hz.** `SAMPMOD` `$82` is code 2 → 25 033 Hz
  (`Sound.cs` `Rate => All[3 - (mode & 3)]`); §35.2 corrects §33.1's label, and §34's `0x0081` rows
  (code 1 = 12 517 Hz) are the true 12.5 kHz setting. The one title measured with DMA sound (Brain
  Damage) is mono **12 517 Hz**. `scripts/make-reference-disk.py`'s comment still says "12 517 Hz
  mono (SAMPMOD $82)" — that comment is stale; W3 must fix it if the DMA block is touched.
- **The guest's 15 262 instructions/frame includes its own spin**: 10 800 are the `compute` block
  and the rest is the `_frclock` poll loop (1 328 reads/frame — at the top of the observed poll
  rates: Speedball II polls low-memory `$447` 1 677/frame, 1st Word Plus GPIP 4.29/frame, Rick
  Dangerous 0 GPIP / `_hz_200` 8/frame, BD video counter 222.7/frame mean). Compare block work with
  block work, not with the whole window.

## 3. the candidate mix — what the ruling has to pick, block by block

The current guest blocks (§33.1, `scripts/make-reference-disk.py`): `compute` 10 800 instructions
(`1 200` rounds `add`/`sub`/`dbra`), `palette` 16 word writes, `blit` 2 blits / 288 words / 304
accesses (16×8 copy LOP 3 + 40×4 fill LOP 0, `tas` polls BUSY), `ym` 4 writes (tone A period pair per
frame; R7 `$7E`), `dma` loop a 4 KB square wave at `$82` (25 033 Hz mono, SCNTL 3), `timerb` ~10
interrupts/frame at ~500 Hz (vector `$48`), `disk` one 512-byte `Fread` every 4th frame (750 calls/min; 58 FDC commands in the 2400-frame run, 0 in the window after EOF), keyed on `_frclock` (`$466`). `--skip` drops a block; `scripts/ablate-reference.py`
runs the 17-row matrix; `scripts/measure-reference.py` one run → JSON; `scripts/ab-reference.py`
alternating pairs.

For each block, the options the owner can pick (no recommendation is enforced here — put the
evidence beside each):

- **compute**: keep 10 800 work instructions, or move toward the sample median ~12 650
  (range 4 926–14 203, N=4), or cut the spin. Note the guest's spin is 1 328 `_frclock` reads/frame
  vs the sample max 1 293 (Charge of the Light Brigade boot) and title play 0–1 677.
- **blit**: keep 288 words / 2 blits (N=0 titles at that steady rate; 2/4 use blitter at all), or
  move to the observed users' median 2 787 words (~6.6 blits, N=2), or carry Brain Damage's heavy
  shape (5 541 mean, 39 855 peak, HOG, LOP 0/3/6, HOP 0/1/2) as a **variant**. A title-shaped blit
  block may also want a burstier frame (few frames of big HOG blits, most frames 0).
- **palette**: keep 16 (Brain Damage mean 91, peak 754; the other three 0), or raise to the observed
  user's mean 91.
- **ym**: keep 4 (N=4 median 5.71, max 50.75; Speedball 11/frame constant; Rick 11 median + bursts;
  registers 0–13 incl. envelope 11–13 occasional), or move to 11 writes/frame.
- **dma**: keep the playing channel but decide the rate — current `$82` = mono 25 033 Hz vs the one
  observed title's mono 12 517 Hz (`$81`), and whether on/off share is binary on or a fraction.
- **timerb**: keep 10 (500 Hz) or use the observed BD shape (mean 2.78, 42.6 in its raster window,
  peak 75); and decide whether to add a Timer A burst block (Rick 13.75 mean / 99 peak; Speedball
  title 225.7/f) and/or a Timer C tick (4/f is TOS's own, free) — Timer D is 0 in play.
- **disk**: keep one Fread every 4th frame (= 750 commands/min steady) or encode the burst pattern
  the titles actually show (0 in play; bursts of 3 154–5 430 commands/min during loads, e.g. 250–600
  frames of read burst between 0-command frames). The guest's steady 4-frame cadence is far above
  every title's played rate and far below their load rate.
- **spin / compute share**: the guest polls `_frclock` 1 328/frame; the sample's play-window poll
  rates are 0 (Rick), 4.29 GPIP/f (WP), 1 677/f on `$447` (Speedball), 222.7 video-counter/f (BD) —
  pick whether the reference guest keeps a busy `_frclock` spin or adopts a title-like poll rate.
- **raster / mode**: the sample holds low-res 50 Hz (3 titles) or mono 640×400 50 Hz (1 title); no
  mid-res, no 60 Hz in play, no overscan, no sync writes. Decide whether the single guest stays
  low-res 50 Hz and whether a **mono/high-res variant** is added (the Word Plus blocks: VBL 1.43/f,
  4 926 instr/f, small no-HOG blits 31.6 words/f with skew, GPIP 4.29/f, YM key clicks 0.43/f).
- **variants**: one guest retuned to the ranges, or a family. If a family, name each variant and its
  block list (candidates from the sample: (a) the STE demo shape — HOG blits 5 541 w/f, DMA sound
  12 517 Hz, palette 91 w/f, Timer B 42.6/f, fine scroll; (b) the mono high-res utility shape; (c) a
  60 Hz or sound-off variant only if the owner wants a path the sample never exercised). Each variant
  multiplies the W3 matrix runs (17 runs per guest; ~12 min at load 1–2, ~25 min at load 15 for the
  single guest).
- **W3**: whether §33's 17-row ablation table is re-taken after the re-assembly (yes per §33's
  convention: a workload change invalidates the table), and whether the findings land as an addendum
  to §33 / a new section.

## 4. how to run the grilling

1. Claim #745 (assign it to `laurentprudhon`) and work in a fresh worktree on `65-abl` (do not sit in
   another session's `65-abl` worktree — it is shared and gets branch-switched; `git worktree add
   <path> 65-abl` after `git fetch`).
2. Ask the owner the three rulings in order, with the numbers from §36 and the current guest block
   beside each: (a) the block ranges (the candidate table above, block by block — what to change,
   what to keep); (b) one guest or a family, and if a family each variant's blocks; (c) whether W3
   re-takes the §33 matrix.
3. Record one ledger comment on #745 with the ruling, the evidence (N and range per changed block),
   the dropped options and why, the variant list, and the accepted gaps (§36.4) that stay out.
4. Close #745; #746 (W3) opens as the frontier with the exact `scripts/make-reference-disk.py` edits
   and the run plan. Do not open W3's edits in this sitting.

## 5. traps and notes that cost time in W1

- **Don't use the 24 plain-boot windows as played rows.** They are title/menu/attract loops (STOP
  idle rows at 263 instructions/frame); the played sample is the four titles in §36. The boot table
  lives only on #744's comments and is the idle baseline.
- **N=1 rows**: Timer A/B, FDC commands/interrupts, palette, fine scroll, video-counter reads and DMA
  sound each rest on one title in the played sample; say N when proposing a block from them.
- **The guest's numbers include its own spin** (15 262 total vs 10 800 work); compare 10 800 with the
  sample's 4 926–14 203 work or state both.
- **DMA rate label**: `$82` = 25 033 Hz, `$81` = 12 517 Hz (§35.2); Brain Damage used `$81`. Fix the
  stale comment in `scripts/make-reference-disk.py` only when W3 edits that block.
- **Disk is bursty in every title**: 0 commands in every played window; load bursts 3 154–5 430
  commands/min. The guest's one Fread every 4th frame is neither of those.
- **Scratch runs are deterministic counters**: use `run.state`/series counts, not wall times; the box
  load moves wall times only (record loadavg anyway). The raw series and iohist files are in
  `/opt/data/cache/scratch/w1-play/` (`bd-series.json`, `rick-series.json`, `sb2-series.json`,
  `wp-series.json` and the `*-iohist.json` windows) — scratch, not committed.
- **The instrument is scratch**: `w1-harness` (a copy of `65-abl` at `42891f75` with `CycleObserver`
  out of `#if DEBUG`, `--iohist`, `--ioseries`); nothing committed. W2 does not need to re-run any
  census to rule; if a number is challenged, the recipe is on #744.

## 6. reading list

1. #745 (this ticket's question), #744's comments and FINDINGS **§34**, **§36**, **§33** (the
   reference workload and its 17-row matrix), **§33.1** (the blocks), **§35.2** (the SAMPMOD rate
   correction).
2. `scripts/make-reference-disk.py` (the blocks and `--skip`), `scripts/measure-reference.py`,
   `scripts/ablate-reference.py`, `scripts/ab-reference.py`; `tools/validation-harness/CheckPlay.cs`
   (how a play workload is scheduled and graded).
3. Map #743 and `docs/handoffs/the-st-743-three-families.md` §4 (W2 and W3 scope, the witnesses and
   the rules).
4. `/opt/data/cache/scratch/w1-play/` (raw series/iohist for the four titles; images and hashes in
   FINDINGS §36).

## 7. what not to do / what a closed W2 shows

- Do **not** change `REFER.PRG`, `scripts/make-reference-disk.py`, or `src/` in this ticket — the
  edit is W3 (#746) after the ruling. Do not add titles beyond the owner's N=4 sample or reopen the
  census.
- Every ruling line carries its evidence (N, range, title list); a single-title row is written as
  such; the accepted gaps stay stated.
- A closed W2: one ledger comment on #745 with the three rulings (block targets, variants, W3
  re-take), the dropped options with reasons, the accepted gaps; then #745 closes and W3 (#746) is
  the frontier. If the owner rules "single guest", W3 edits only the changed block constants in
  `scripts/make-reference-disk.py`; if "family", W3 adds a `--variant` switch and its run rows.
