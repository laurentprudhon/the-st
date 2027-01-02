# #746 (W3) — the reference workload v2: the ruled mix, re-assembled and re-measured

> **Handoff for `wayfinder:task` ticket W3** (map [#743](https://github.com/laurentprudhon/the-st/issues/743),
> frontier). Written 2027-01-02. Base branch **`65-abl`** at `3a79f68f` (W2's handoff). W2 (#745) is
> **closed** on the owner's ruling — the resolution comment on #745 carries the evidence, the dropped
> options, the variant list and the accepted gaps; #746's body carries the same ruled mix in edit form.
> W3 is **unblocked** and **unclaimed**. Its output feeds M3 (#749, the situational-wake census, opens
> when W3 lands). No `src/` change in this ticket.

## 1. the question, and why it exists

The reference workload's first guest (§33.1) was sized from the chips' docs and §31's census buckets,
not from titles. W1 counted four played titles (§38: three games + one utility, N=4) and W2 ruled the
mix (#745, owner, 2027-01-02): **a family of two guests** — `low` (the low-res 50 Hz mixed workload
retuned to the §38 ranges) and `mono` (the Word Plus mono 640×400 shape, trimmed run) — with the
matrix re-taken. W3 re-assembles `REFER.PRG` to that ruling and takes the second reading.

**Deliverable**: the updated `scripts/make-reference-disk.py` (both variants, blocks and sizes as
ruled), the two regenerated fixtures (byte-identical from the script), the measurement scripts with
`--variant`, the matrix JSON (38 rows), the **new FINDINGS section** (the second reading, superseding
§33's 17-row table; §33 stays the first reading), and the witnesses that both guests survive to the
last frame. No `src/` change.

## 2. §0 — the one thing first

```bash
cd <worktree on 65-abl>
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q --nologo
uptime                                                   # record loadavg; see §5
python3 scripts/measure-reference.py --tag smoke         # ~35 s: 10.8–11.3 ms + the peeks
```

Before editing anything, confirm the *old* guest still reads as §33: one `measure-reference.py --tag
smoke` run should print a window mean near **11.0 ms**, `cpu ms/frame` near **8.1–8.4**, instructions
**24 950 568** (2 400 frames), `full` counters as in §33.2's table, and the peeks `F000:24`
(`AB000000`… marks) and `F080:8` (handle 0, Fread bytes). The fixture is 737 280 bytes, regenerated
byte-identically from the script.

## 3. the ruled mix — reference table (counted §38; N = titles using the block)

Owner's three rulings (#745): block ranges per the table; family of two with the mono run trimmed
(`--frames 1900`, window `mono:1400:1900`); matrix re-taken and landed as a new FINDINGS section.

| block | `--variant low` target | N; source (§38) |
|---|---|---|
| compute + spin | **unchanged**: `COMPUTE_ROUNDS` 1 200 → 10 800 instr/f + `_frclock` spin 1 328 reads/f | instructions N=4: 4 926 / 12 650 / 14 203; poll reads in play 0–1 677/f |
| palette | 16 → **91** word writes/f | N=1 BD: 91.13 mean, peak 754; 3 titles 0 |
| blit | 288 w / 2 blits → **≈6.6 blits / ≈2 787 words**, HOG, LOP 0/3/6, HOP 0/1/2, + one small no-HOG skewed blit (`$FF8A3D` FXSR/NFSR/SKEW = 0x88, 0xC0, 0xC8) | N=2 users: WP 0.04 tr / 31.64 w; BD 13.19 tr / 5 541.49 w (median 3 200, p90 14 544, max 39 855); median 6.61 tr / 2 786.57 w |
| ym | 4 → **11** data writes/f: registers 0–10 once a frame; keep R7 bit 6 (`0x7E`) | N=4: 0.01 / 5.71 / 50.75; SB2 constant 11.00 (regs 0–10), Rick median 11 (max 297, regs 0–13) |
| dma | `$82` → **`$81`** (code 1 = mono 12 517 Hz; `$82` is 25 033 Hz, §37.2), channel on, SCNTL 3, 4 KB loop, + once-a-frame reads of `$FF8907/09/0B/0D`; fix the stale `$82` comments (lines 17–18, 285, 301) | N=1 BD: `$81`, 12 517 Hz, SCNTL toggling, buffer registers read once a frame |
| timerb | ~10/f steady 500 Hz → **bursts**: mean ≈2.8/f, bursts ≈42.6/f, peak 75 | N=1 BD: 2.78 mean, 42.6 raster window, peak 75 |
| timera (new) | **burst block**: mean ≈13.75/f, bursts ≈99/f on ≈12 % of frames; source 13, IERA/IMRA bit 5 (`0x20`), ISRA/IPRA clear bit 5 (`0xDF`), vector `$4D` (`0x134`), TACR `$FFFA19`, TADR `$FFFA1F` | N=1 Rick: 13.75 mean, 99 peak (25 755 acks in 265 of 2 148 frames) |
| timer C / D | **unchanged / out**: Timer C is TOS's 200 Hz tick (4/f, free); Timer D 0 in all four | C N=2: 4.01/f; D N=0 |
| disk | every-4th-frame Fread (0 FDC cmds in window after EOF) → **recurring load burst**: 1 500-frame cycle, re-open `A:\REFER.DAT`, one 512 B Fread/frame for ≈352 frames (≈1.05 cmd/f ≈ 3 150 cmd/min), ≈1 148 frames of 0; `REFER.DAT` grown 4 KB → **180 224 B** (352 × 512, 720 KB volume); window contains one burst (e.g. f 1 500–1 851) | 0 cmds in every played window; bursts: BD 3 152–3 163/min, Rick 3 310, SB2 5 430 mean (40 cmds/20 f = 6 000), WP 3 314 |
| raster / mode | low-res 50 Hz (`$FF8260` = 0, `$FF820A` = 2), no sync; **base flip every 2 frames** (`$FF8201`/`$FF8203` pair, own base shadow in `vars`); no fine scroll, no video-counter reads | 3 titles low-res 50 Hz; base writes 0.93–1.09/f (3 titles); fine scroll N=1 BD 0.03/f; counter reads N=1 BD 222.7/f; sync 0/4 |

**`--variant mono`** (Word Plus shape, N=1, 1st Word Plus 2.02 editor window 2 150–3 000, 851 frames):
boot with `--monitor mono` (as Word Plus did); mono 640×400 50 Hz (`$FF8260` = 2); VBL 1.43/f, Timer C
4.01/f, Timer A/B 0; **4 926 instr/f** mean (median 4 821, max 12 186), 16 367 bus cycles; blit
**0.04 tr / 31.64 w per frame** mean (peak 5 tr / 18 125 w), no-HOG (control `0x82–0x8E`), LOP 6/3,
HOP 1/2, `$FF8A3D` = 0x88, 0xC0, 0xC8, 0x00; palette 0; YM **0.43** data writes/f (key clicks); GPIP
**4.29/f**; no DMA sound; 0 disk commands in the window; 0 base writes; poll `_frclock` 3.03/f,
`_hz_200` 4.22/f, `$4A2/4A4` 26.2/f. The 4 926 instructions/frame is the whole window including its
waiting — the mono guest waits TOS-tick-paced (light poll / STOP as Word Plus does); the low-res
guest's `_frclock` spin (1 328 reads ≈ 4 400 instructions alone) exceeds that total.

## 4. the exact edits

### `scripts/make-reference-disk.py`

1. **`--variant low|mono`** (default `low`): the variant selects the block values and, for `mono`,
   the mono shape; `--skip` stays the study switch and accepts the 8 block names in both variants.
   Block set: `compute`, `palette`, `blit`, `ym`, `dma`, `timerb`, `timera`, `disk` (8).
2. **`low`, palette**: 91 word writes/frame cycling the 16-entry doubled table (e.g. 5 full 16-word
   rotations + 11).
3. **`low`, blit**: 5 × (16 × 32) HOG copies (2 560 words, final control write `0xC0`) + 1 × (16 × 8)
   skewed no-HOG copy (128 words, `$FF8A3D` = 0x88/0xC0/0xC8) + 1 × (40 × 4) fill (160 words, LOP 0)
   = 2 848 words in 7 blits; controls cover LOP 0/3/6 and HOP 0/1/2. Trim to the 2 787-word median if
   a cleaner geometry exists.
4. **`low`, ym**: per frame select + write registers 0–10 (11 data writes); keep the setup table and
   R7 bit 6 (`0x7E`).
5. **`low`, dma**: `SAMPMOD` `$81`; once-a-frame byte reads of `$FF8907/09/0B/0D`; fix stale comments.
6. **`low`, timerb**: burst every 16th frame at ≈2 200 Hz (TBCR /100, TBDR 10 → 2 457 600/1 100 ≈
   2 234 Hz ≈ 45/f), Timer B off (clear IERA/IMRA bit 0, clear TBCR) on the other 15 → ≈2.8/f; keep
   vector `$48` (`0x120`) and the handler's ISRA/IPRA `0xFE`.
7. **`low`, timera**: new handler at vector `$4D` (`0x134`); TACR /100 delay mode, TADR 10; enable
   IERA/IMRA bit 5 (`0x20`), clear ISRA/IPRA bit 5 (`0xDF`); bursts on ≈12 % of frames (e.g. every
   8th frame at ≈99 interrupts → mean ≈12.4/f, tune to ≈13.75).
8. **`low`, disk**: 1 500-frame cycle — Fopen at cycle start; Fread 512 B on each of the first 352
   frames; Fclose; 1 148 frames idle. `REFER.DAT` = 180 224 B deterministic pattern.
9. **`low`, raster**: keep low-res 50 Hz; flip the screen base every 2 frames between two bases
   (`$FF8201`/`$FF8203` pair) and keep the guest's own base shadow in `vars` for `screen_offset`
   (`$44E` no longer mirrors once the guest flips).
10. **`mono`**: the Word Plus shape (§3): mono mode via the harness `--monitor mono`; `COMPUTE_ROUNDS`
    ≈547 (→ 4 926 instr/f) with a light TOS-tick-paced wait (GPIP polls 4.29/f); blit burst of 5
    no-HOG skewed blits (≈18 125 words) every ≈125th frame (control `0x82–0x8E`, `$FF8A3D` =
    0x88/0xC0/0xC8/0x00); YM key-click shape 0.43 data writes/f; palette/DMA/Timer A/B/disk/base
    inactive in the window.

### `scripts/measure-reference.py`

- add `--variant` (passed to `generate_disk`) and pass `--monitor mono` through `extra` for `mono`
  (`measure()` already takes `extra=()`); default window per variant: `work:1400:2400` (`low`) and
  `mono:1400:1900` (`mono`); default frames 2400 (`low`) / 1900 (`mono`).

### `scripts/ablate-reference.py`

- `BLOCKS` gains `timera`; add the `--variant` loop: 19 rows per variant — `full-a`, `full-b`,
  `minus` × 8, `only` × 8, `floor`.
- `low`: `--frames 2400 --window work:1400:2400`; `mono`: `--frames 1900 --window mono:1400:1900`.

## 5. the run plan and the witnesses

- **38 runs total** (19 + 19), ≈21–24 min at load 1–2, ≈45–50 min at load 15; record loadavg in the
  JSON (it is already a field). Use `run.state` counters (deterministic), not wall times; the window
  means are printed, never gated.
- In the mono variant the five blocks Word Plus's window shows at 0 (palette, dma, timerb, timera,
  disk) are built but inactive: their `minus`/`only` rows are expected to repeat `full`/`floor` by
  construction — record them as null rows rather than hiding them.
- Witnesses per run: `--peek F000:24` (every progress mark), `--peek F080:8` (Fopen handle, Fread
  bytes), exit 0 and `frames_run` = frames asked; for `mono`, a peek of `$FF8260` = 2 and VBL ≈1.43/f.
- The matrix JSON lands in `runs/65-abl/results.jsonl` (gitignored) and is summarised in FINDINGS;
  the fixture images are regenerated byte-identically from the script.

## 6. the FINDINGS section, and the traps

- Land the second reading as a **new section** (next free number) with a one-line pointer that it
  supersedes §33's 17-row table; leave §33 as the first reading. Repeat §38.4's accepted gaps
  (mid-res, 60 Hz in play, overscan/interlace, DMA stereo/16-bit/other rates, blitter SMUDGE, Timer
  D in play, STX search revolutions, YM port B, IKBD/mouse polling beyond ACIA status, spin/idle as a
  proxy) and label the **N=1** rows (Timer A, Timer B, FDC commands/interrupts, palette, fine
  scroll, video-counter reads, DMA sound).
- **The guest's own spin is not a block** — report block work beside block work and the whole-window
  total (10 800 work + spin = 15 262) beside the sample's totals; never quote 15 262 as "compute".
- **`$44E` stops mirroring once the guest flips the base** — read `screen_offset` from the guest's
  own shadow (the §33.1 failure mode: reading base bytes as write-only sent blits over low memory).
- **R7 bit 6** stays set (`0x7E`) or the ROM's floppy driver deselects drive A and GEMDOS times out.
- **`SAMPMOD` `$82` is 25 033 Hz, `$81` is 12 517 Hz** (§37.2) — do not carry the stale comment.
- **A Fread past EOF issues no FDC command** — the old disk block's 0 commands in the window came
  from that, not from the guest being idle; the burst needs `REFER.DAT` ≥ 180 224 B and a re-open.
- **Timer A is source 13, not source 8** — vector `$4D` (`0x134`), IPRA/ISRA bit 5; Timer B is source
  8, vector `$48` (`0x120`), bit 0 (the guest's existing handler).
- Every run with `--pexec` needs `--keep-frames`; the window must start after the guest's setup
  (`1 400` after `pexec 1140`, as today).

## 7. reading list

1. #745's resolution comment (the rulings, evidence, dropped options, gaps) and #746's body (the
   ruled mix in edit form); FINDINGS **§38** (the N=4 sample, per-block ranges, disk patterns,
   accepted gaps), **§33** (the first guest and its 17-row matrix), **§33.1**, **§37.2**.
2. `scripts/make-reference-disk.py` (the assembler, the blocks, `--skip`), `scripts/measure-reference.py`,
   `scripts/ablate-reference.py`, `scripts/ab-reference.py`.
3. `tools/validation-harness/BootCommand.cs` (`--window` repeats — `windowTexts` at :429; `--monitor`,
   `--pexec`, `--peek`, `run.state` counters), `tools/validation-harness/CheckPlay.cs` (how a play
   workload is scheduled and graded).
4. `docs/handoffs/the-st-743-three-families.md` §4 (W3's place), `the-st-744-reference-mix-from-titles.md`
   (§4–§6 for the instruments and the traps), `the-st-745-the-reference-mix.md` (§2–§3 for the counts).
5. Map #743's Notes (the witnesses and the rules).

## 8. what not to do / what a closed W3 shows

- Do **not** touch `src/TheST.Machine` or `src/`; do not reopen the census (N=4 is ruled) or add
  variants beyond `low` / `mono` (60 Hz, sound-off, mid-res stay accepted gaps).
- Do not change the window or pexec frame of the `low` variant (comparability with §33); do not
  turn `--skip` into a documented harness verb here (the map's fog says after W3, and it is its own
  decision).
- Do not claim the matrix without checking the 38 rows: 2 full rows per variant + 8 minus + 8 only +
  floor, loadavg recorded, fixtures regenerated, witnesses read.
- A closed W3: a ledger comment on #746 with the two fixture hashes, the 38-row summary (window ms,
  cpu ms/frame, counters per row), the FINDINGS section number and commit on `65-abl`, the witnesses,
  and the loadavg; then #746 closes and **M3 (#749)** — the situational-wake census — becomes the
  frontier, with D1/D2 opening once the measurements are in.
