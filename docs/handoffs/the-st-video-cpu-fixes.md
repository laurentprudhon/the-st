# #387–#391 — the video subsystem as the CPU sees it — closing state

**All five tickets are implemented on branch `video-cpu-fixes`** (suite `091109b`, then `4b0ac6d`
#387, `b043bb0` #388, `b16608e` #389, `30ed7f8` #390, `a8985de` #391, `2c19255` goldens, `bfb209a`
follow-ons), rebased on `origin/main` `c6820a0` (the #392 design + docs landings; sources unchanged).
The after-record is `docs/handoffs/the-st-video-cpu-fixes-after.md`; the PR carries the graded table.
`#392` is the frontier and its design has landed (`9c35e37`, `design/video.md` §Raster timing
revision + `research/raster-midframe-design.md`); the ticket is open on its five §R6 owner rulings
before slice tickets A–C. **Do not reopen the five fix tickets' code**: the suite's remaining 8
divergences are #392's five rows, the two palette power-on `open` rows, and `scn.reset.regs`
(`ours-right`).

## The suite, now

```
video-oracles PASS — 422 check(s); 8 divergence(s) vs both oracles, 21 oracle split(s)
summary: agree=76 diverges-both=8 oracle-split(Hatari-only)=20 oracle-split(Steem-only)=1 oracle-split(neither)=0 total=105
```

`check-io-widths` PASS with **2 named divergences** (D6 odd PSG/ACIA aliases + `$FF8900`, D8
`$FF9000`/port gaps/`$FFFA30–3F`/RTC); D2 and D3 are retired. Both fold pairs and both boot wake
chains are byte-identical to the parent (`6ab59f69…`/`ba2b2d98…`, desktop 864; mono
`a7714bb5…`/`1fd9b6fd…`, desktop 929; scripted goldens re-blessed `06d53909…` / `24dc644a…`).

## What the tree hands you (re-derived on `bfb209a`)

| ticket | law now in the tree | witness |
|---|---|---|
| #387 | `$FF8210–$FF823F`, `$FF8280–$FF82FF` fault (BERR, read/write, word cycles); `$FF820B`, `$FF8262/63`, `$FF8266–$FF827F` are STE void-zero (`IsVoidZero`: read `$00`, stores dropped, no Shifter latch); even holes keep `$FF` | 13 suite rows agree; `check-io-widths` registry rows are `ignored-write` |
| #388 | `$FF8201` stores `& $3F` (middle full; both reset `$FF820D`); `$FF820A` reads `$FC | stored` (`$FE00` word); palette byte reads take the CPU lane (even high / odd low) | 9 suite rows agree + `base.8200.word.read` split-H `FF3F` |
| #389 | one shared HSCROLL latch (`value & $0F`) written by `$FF8264` or `$FF8265`, used by `PixelOffset`/`PixelPhase`; `$FF8264` raw cell, `$FF8265` effective readback, word read `$0303`; prefetch follows last `$FF8265` write | 5 suite rows agree + `scroll.8264.word.read` split-H |
| #390 | `$FF820F` additive word stride: `(mono ? 80 : 160) + 2*value`; values 3..255 ordinary; raster timing untouched | `scn.linewidth.stride` agree (`160/162/164`, `80/82`) |
| #391 | video counter = `VideoAddressAt(instant)`: line base + 2 bytes per 16-tick slot while DE open, floor at edge, clamped 80/40 words; reads and `AddressFor(Video)` use it; `DeliverGroup` fetches `lineBase + 2*(4*groupIndex+word)`; STE writes mask `& 0x3FFFFE` and re-anchor `lineBase = written − 2*slotsAt(instant)` | `scn.counter.quantum` `deltas=4,4,4,4`; `scn.counter.high_mask` `high=3F`; boundary rows in `check-counters` |

## Residue — not these tickets

- **#392 owns the 5 remaining scenario rows**: `scn.mode3.raster`, `scn.mode8261.shifter`,
  `scn.reset.timing`, `scn.sync.60hz`, `scn.mode_switch_midline`; its brief is
  `docs/handoffs/the-st-392-raster-timing-design.md` and the design landed in `9c35e37` (R1–R8,
  five owner questions open). The model's single `$FF8260` latch still drives `Raster`; `$FF8261`
  is stored but not applied; `/RESET` keeps the Shifter latches (`scn.reset.regs` ours-right, now
  `820A=FC 8260=02 8265=01`).
- **Palette power-on open rows** (`rst.8242.pal1`, `rst.825E.pal15`): both oracles 0, model keeps
  constructor `$0777`; a model choice, not a hardware fact — leave open.
- **D6, D8** remain deliberate model choices / unresolved oracle questions in `check-io-widths`.
- **Gate note:** `scripts/validate.sh` stamp `runs/20261216T232543Z` has 2 413 `ok`, every functional
  row PASS, and G8 red as a host reading (`8.06 ms`, desktop `7.36` vs budget 7.00; `pops/frame`
  38 154.8 unchanged; branch re-reads `7.46`/`7.51 ms`, desktop `6.75`/`6.85`; the unchanged parent
  `0bfdb56` alone reads `7.38 ms`, desktop `6.76`, with the same 38 154.8 pops and 2.48 pops/cycle).
  The PR waits on the owner's read; do not call it a regression while `pops_per_frame` and both
  folds are unmoved.

## Do not change — sustained rows in the suite

- **Power-on palette latches** (`rst.8242.pal1`, `rst.825E.pal15`, `open`): constructor `$0777` is a
  test/paper-white default; real latches have no reset pin. Do not change.
- **Even-byte holes** `$FF8200/$02/$04/$06/$08/$0C/$0E` (`open`): Hatari `$FF` vs Steem `$FE`; keep
  the global `$FF` idle image. `$FF820B` and the STE void range are the only `$00` locations.
- **`$FF820D` bit 0 readback** (`oracle-split`): Hatari raw (`$A5`), Steem masked (`$A4`); ours
  matches Hatari; keep.
- **Scroll readback lanes** after #389 (`scroll.8264.FF/03`, `scroll.8264.shared.clear`,
  `scroll.word.write.bytes`, `scroll.word.read.0304`, `scroll.8265.word.bytes`, `oracle-split`):
  keep Hatari-style raw-cell/effective split; #389 fixed only the shared value and mask.
- **`$FF8261` byte/word readback splits** (`mode.8261.byte.FF`, `mode.pair.write`,
  `mode.word.write.read`, `mode.word.low`, `mode.word.mask`, `hatari-right`): separate-latch storage
  already matches Hatari; applying `$FF8261` to the raster is #392's.
- **Mono-monitor readback** (`scn.mono.readback`, `steem-right`): keep the stored register.
- **`/RESET` readback split** (`scn.reset.regs`, `ours-right`): Shifter has no reset pin; its
  mode/scroll latches survive while `$FF820A` clears (`$FC` after reset). #392 designs the
  two-latch/raster timing; do not change reset here.

## Reading

- `docs/handoffs/the-st-video-cpu-fixes-after.md` — commits by slice, witness table, findings,
  traps, gate series.
- `docs/handoffs/the-st-392-raster-timing-design.md`, `design/video.md` §Raster timing revision,
  `research/raster-midframe-design.md` — the frontier.
- `research/video-oracle-comparison.md`, `tools/validation-harness/video-oracle-*.tsv` — the suite
  and its remaining 8 divergences / 21 splits.
