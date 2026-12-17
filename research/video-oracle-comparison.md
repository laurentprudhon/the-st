# The video subsystem as seen from the CPU — Steem SSE and Hatari comparison

Source material: the test suite `tools/validation-harness/VideoOracleChecks.cs` + `video-oracle-probes.tsv`
+ `video-oracle-scenarios.tsv` (`check-video-oracles`). Oracles: vendored
`steemsse-V4.2.0_R10/steem/{ior,iow,mmu,shifter,glue}.cpp` and
`hatari/src/{video,ioMemTabSTE,ioMem,m68000}.c`. Primary-source reading:
`research/gst-shifter-implementation.md`, `research/gstmcu-silicon-implementation.md`,
`research/archive/ste-hardware-overview.md` §6.5–6.6, `research/archive/ste-study-transcript.md` §3–10,
`design/video.md`, `design/system-control-unit.md`.

Run: `validation-harness check-video-oracles` — 105 rows (92 probes + 13 scenarios),
422 assertions, 38 divergences against both oracles and 21 oracle splits. The suite is green on the
current tree because it records the model's present law; each row carries its verdict and evidence.

## What both oracles settle (our implementation is the outlier)

| area | Steem | Hatari | ours | verdict |
|---|---|---|---|---|
| `$FF820F` LINEWIDTH | `vc += LINEWID*2`, words extra | `pVideoRaster += LineWidth*2` after the normal line | value used as a mode code: 0→160, 1→320, 2→640; ignored in mono | oracles-right |
| video counter advance | continuous from `CyclesIn`, 2 bytes / 16 ticks | continuous `Video_CalculateAddress` | 4 words moved at once by `DeliverGroup` (8 bytes / 64 ticks) | oracles-right |
| video base high `$FF8201` | `& $3F` (≤4 MiB) | `&= DMA_MaskAddressHigh()` (`$3F` ≤4 MiB) | full byte stored and read back | oracles-right |
| video counter high `$FF8205` write | `VideoCounter &= $003FFFFE` | `&= $3F` high byte | only bit 0 cleared, high byte raw | oracles-right |
| palette byte read | Hi on even, Lo on odd (`io_read_b`) | Hi on even, Lo on odd (`IoMem_bget`) | full word returned for either lane; CPU takes low lane → Lo for both | oracles-right |
| `$FF8202`-`$FF820F`/`$FF8240` gap `$FF8210-$FF823F` | BERR (`$10-$3F` forbidden) | default bus-error region | catch-all `$FF`, stores accepted | oracles-right |
| past the video block `$FF8280-$FF82FF` | BERR (`> $7E`) | default bus-error region | catch-all `$FF`, stores accepted | oracles-right |
| `$FF8265` scroll readback | low 4 bits (`shifter_hscroll`) | low 4 bits (`HWScrollCount`) | raw byte | oracles-right |
| shared HSCROLL latch `$FF8264/$FF8265` | one `shifter_hscroll` | one `HWScrollCount` | two independent byte cells | oracles-right |
| `$FF820A` readback | bits 2–7 forced 1 | bits 2–7 forced 1 | stored byte raw (D2) | oracles-right* |
| `$FF820B`, `$FF8266-$FF827F` | `$00` on STE | `IoMem_VoidRead_00` = `$00` | `$FF` idle image (D3) | oracles-right* |
| `$FF8262/$FF8263` | ignored, read `$00` | void, read `$00` | Shifter latches, store/readback (D3) | oracles-right |
| `$FF8260` value 3 | mapped to HIRES, 71 Hz/501 lines | GLUE bit 1 = high res, 71 Hz/501 lines | colour raster, 313 lines | oracles-right |
| `$FF8261` plane mode | sets `Shifter.ShiftMode` | `Video_WriteToShifterRes` only | stored but never read by Mode/Raster | oracles-right |
| `$FF820A` 50/60 Hz | `Glue.nLines` 313/263 | `nScanlinesPerFrame` 313/263 | stored and ignored, always 313 | oracles-right† |
| mid-line `$FF8260` colour→mono | accepted timed write | accepted timed write | scheduler assertion (line re-timed to 896 ticks while clock is 1032) | oracles-right |
| `/RESET` timing | mode/scroll reset → 313 lines | mode reset → 313 lines | single latch keeps mode 2 → 501 lines | oracles-right (timing) |

\* Both oracles agree, but the drawings give no read net and no die probe exists; the agreement is
convergent emulator evidence (T3), not a measured silicon fact. D2/D3 stay named divergences.
† Declared in `design/video.md` (sync selector stored and ignored); the GSTMCU study §5.3 records
that the 60 Hz mode differs only in the vertical counter's reload count, so this is a known deferral.

## Where the primary evidence supports the model (both oracles converge but are simplifying)

- **`/RESET` keeps the Shifter's own latches.** The Shifter has no reset pin (`research/gst-shifter-implementation.md`
  §8; its only reset is `LOAD` + `CS` asserted); only the GSTMCU's SYNCSEL (`$FF820A`) clears on the
  board's `/RESET` (`design/emulator-limitations.md`, #101). Both oracles reset `$FF8260`/scroll because
  they keep GLUE and Shifter in one file. Our readback `820A=00 8260=02 8265=01` after reset matches the
  silicon split for the Shifter-side latches; **but** our single `$FF8260` latch also drives the GLUE
  timing raster, so `reset_mode_timing` is wrong in the other direction (hardware: Shifter plane mode
  kept, GLUE timing mode reset → colour 313-line raster with a high-res plane). The model needs two mode
  latches (GLUE timing and Shifter plane), not one — the same split is visible in `$FF8261`.

## Oracle splits (no primary source settles them; keep our behaviour and note the split)

- **Even-byte holes `$FF8200/$02/$04/$06/$08/$0C/$0E`**: Hatari void `$FF` vs Steem STE idle `$FE`.
  No read net exists; our global `$FF` matches Hatari. `open`.
- **`$FF820D` bit 0 readback**: archive says only that bit 0 is ignored in the address; Hatari stores
  raw, Steem masks on store (`$A5` vs `$A4`), ours matches Hatari. `oracle-split`.
- **`$FF8264/$FF8265` byte lanes on read**: Hatari keeps the raw `$FF8264` cell and returns the masked
  `HWScrollCount` at `$FF8265`; Steem's word-addressed Shifter register returns 0 for the even byte and
  the 4-bit value for the odd byte. Word reads of the pair compose three different answers
  (`$0303` Hatari / `$0003` Steem / `$0300` ours) because Steem's Shifter sees no UDS/LDS and only
  words, while Hatari keeps two byte cells. The archive describes both addresses as byte registers
  holding the same 0–15 scroll value; Hatari and ours are closer to separate cells, but Steem's
  word-only view follows the board observation that the Shifter has only `CS` and takes a word.
  `oracle-split` — needs a scope/die check, not a guess. The *shared value* and *4-bit mask* are not
  split: both oracles agree and ours is wrong on those.
- **Monitor-configured `$FF8260` readback**: Hatari forces 2 when `bUseHighRes` (mono monitor chosen
  in config); Steem returns the stored register; ours returns the stored register. Monitor presence
  is the GPIP7 input, not a mode-latch write (`steem-right` / `ours-right`).
- **Power-on palette latches**: both oracles read 0; our constructor seeds colours 1–15 to `$0777`
  (paper white) for tests. Power-on state is undefined on real latches; `open` model choice.

## What the suite cannot decide

- Whether `$FF820A` bits 2–7 are physically driven high or floating (both oracles force them; our
  model stores raw bytes).
- Whether `$FF8264` or `$FF8265` readback is a byte cell per address or a word-addressed 4-bit latch
  (Hatari vs Steem split above).
- Whether `$FF820D` bit 0 is a real flop (Hatari raw) or dropped (Steem masked) on the die.
