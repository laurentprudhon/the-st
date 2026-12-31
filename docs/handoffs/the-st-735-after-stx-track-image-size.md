# #735 — after: a `.stx` track image is read at its stored `TrackImageSize`

> **Record, 2026-12-31** (host WSL2). Branch `735-stx-track-image-size`, cut at `origin/main` `08c0e29f`
> (the brief), code commit `12aeb2aa`; merged with `origin/main`'s #734 landing (`27bd6ff3`) in
> `d59fbf90` for the merged-tree gate. Files: `src/TheST.Emulator/Media/StxReader.cs`,
> `tools/validation-harness/CheckStx.cs`, `design/disk-loader.md`, this record; no image bytes
> committed. `src/TheST.Machine` untouched.
>
> **Verdict: #735's reader defect met; the boot criterion is blocked by a ruled machine difference.**
> `image-report` accepts `c2ddc582…stx` and `check-stx` is **84 ok** (was 76); the 5000-frame boot
> loads the disk under both EmuTOS 1.4 UK and TOS 1.62 UK and then parks in the guest's own timer-D
> calibration wait because the-st's Timer D read is the ruled static read (ADR 0013 §4). A scratch
> live-Timer-D build (not committed) reaches the Speedball 2 intro screen from the same boot.

## 1. What landed

**`StxReader.ReadImageTrack`** — the payload span is the stored image size, not `MfmSize`:
`int length = imageSize > 0 ? imageSize : block.MfmSize;` (the stored size from the image header at
`TrackData+0`, or `+2` on sync tracks). The `imageSize < length` refusal ("a truncated record") is
removed; the file-bounds refusal stays (`imageStart + length > bytes.Length`). `ParseTimings` keeps the
stored `imageSize` it already received (line unchanged), and `MfmSize` remains the declared track length
for the long-track test (`MfmSize > DiskFormat.DoubleDensityLength`) and geometry. The class summary and
`design/disk-loader.md` §5.4 state the rule (Hatari `stx.c`: `TrackSize = pStxTrack->TrackImageSize`).

**`CheckStx.cs`** — section `#735`, 8 new rows on literal fixtures:

| fixture | rows |
|---|---|
| image 1 byte short (6 251 against 6 252), last payload byte at the image's last CRC pair, revision-2 variable-time sector with the timing record immediately after the image | accepted; `TrackMap.Length == 6 251`; last map byte is the field's CRC low byte, not the timing record's first byte; sector's byte 511 intact; the timing table parsed from the true image end (`$0100…$030F`) |
| image 21 bytes short (6 227 against 6 248), sync-header (4-byte) track-0 shape, nine 512-byte sectors | accepted; `TrackMap.Length == 6 227`; all nine payloads intact |
| genuinely truncated copies | stored image past the file end refused; track block past the file end refused |

Red proof: on the parent library (`git stash push -- src/TheST.Emulator/Media/StxReader.cs`) the two
acceptance rows `FAIL` (`shorter than … — a truncated record`), the refusals stay `ok`; on a mutant
that only relaxes the throw and keeps `MfmSize` as the span, three rows `FAIL` (map length 6 252,
last byte `$00` against `$5F`, the 21-byte fixture refused past the file). Green after the fix:
`stx PASS`, `grep -c '   ok '` = **84** (baseline **76**).

## 2. Reproducer before/after

| | `image-report sb2.stx` |
|---|---|
| before (`9c74d708`) | `refused sb2.stx: Pasti: track 0 side 0's image is 6,227 bytes, shorter than the 6,248 it declares — a truncated record` |
| after (`12aeb2aa`) | accepted: `80 tracks × 2 side(s) × 10 spt, 6,248-byte track, DD, tracks 0–79, reach 81`; `160 present, 1600 sectors, lengths 6227/6251/6252/6253`; `digest c5955fcff0c99237cb70df10f6be84fe188a3ff43db158219d8e89ad328bf6b5 (1600 sector lines)`; flags: long track, `1600 field(s) placed from the descriptors at bitPosition` (the producer's `$14 + A1 A1` sync) |

## 3. The boot reproducer and the Timer D finding

`boot --floppy sb2.stx --frames 5000 --keep-frames` under **EmuTOS 1.4 UK** exits 2 (no desktop — the game
replaces it): `19552` bursts, `1219` commands, `1217` interrupts, drive reaches track 30, then the guest
spins at `$0108B6` and the 5000-frame `final.ppm` is blank (`sha256
07ef28475375bad8df5454fefc3f3b2598ba8757447d1a409be6f0338bc358c9`). **TOS 1.62 UK** is identical
(`1218` commands, `pc=0108bc`, same blank frame hash). The probe's `pc=0108bc` is the prefetch adder
four bytes ahead; the executing two-instruction loop is `$0108B6` (`cmp.b (a2),d3 ; bne.s $0108B6`).

Disassembled with `analysis-cli disasm` from a RAM peek (`boot --peek-at 1100:010700:512`), the guest
routine `$010850–$0108E8` snapshots `TACR`/`TBCR`/`TCDCR`, stops each timer, writes control `#2`
(`TCDCR = $22` for C+D), and for each of timers A, B, C, D waits until its data register reads `1` and
then until it leaves `1`, recording each read through `(a1)+`. The timer data table at `$010C92` sets
`TADR = TBDR = TDDR = 0`, `TCDR = $64`; A/B/C pass on their live counters, Timer D never does:

- the-st: `TimersAndEvents.CaptureCounters` sets `_dLatch = _dCounter` — the ruled static read (ADR 0013
  §4; owner ruling 2026-12-16: "Do not fix Timer D; no ticket exists", `TDDR` reads back the programmed
  value), so data `0` → `_dCounter = 256` → byte read `0` forever.
- Hatari: `MFP_TimerDData_ReadByte` calls `MFP_ReadTimer_CD` (`mfp.c:1632,1757`), computing the live
  countdown; `bPatchTimerD` only rewrites Timer D for PCs inside the TOS ROM (`pc >= TosAddress &&
  pc <= TosAddress + TosSize`), so a RAM guest sees the live timer. Steem likewise models it live.
- **Scratch experiment, not committed** (`TimersAndEvents.cs` reverted; `git diff --name-only` shows
  only the three files above): making the Timer D read a period-wrapped live count lets the same
  5000-frame EmuTOS 1.4 UK boot reach the Speedball 2 intro screen — "ATTEMPTING TO REGAIN PUBLIC
  INTEREST. THE SPOR" (`final.ppm` sha256
  `bc00805f737ac989759f3265c7a1f32b537ff4301046a345fec43ea9d75a7006`; PNG
  `35c377dde56226bd02916413aef71eda8c44fb376fb81510d646a83ed5038606`).

So the reader fix is complete; the boot's intro criterion waits on the Timer D ruling below.

## 4. Not changed

`ParseTimings` boundary (already the stored image size), the long-track/high-density tests on `MfmSize`,
the class's other refusal rows, and leniency for the three broken batch-01 `.st`/`.stx` containers (trim
patches in `the-st-software`). No image bytes committed.

## 5. Gate, ticket and catalogue state

- **Pre-merge gate** on `12aeb2aa` (stamp `20261231T000310Z`): exit 0, **3216 ok / 0 FAIL**, `stx: 84
  assertions`, G8 7.40 ms a frame of 20.03 (budget 11.50, 6.74 on the desktop, n 1399).
- **Merged-tree gate** on `d59fbf90` (stamp `20261231T003424Z`): exit 0, **3216 ok / 0 FAIL**, `stx: 84
  assertions`, `pexec: 13 assertions`, G8 7.44 ms a frame of 20.03 (budget 11.50, 6.63 on the desktop,
  n 1399); the host layer's rows unchanged.
- **Ticket #735**: updated with the before/after and this Timer D finding.
- **`the-st-software` `data/emulation/the-st/batch-01-refused.json` entry 4**: `final_status` →
  `resolved` (commit `cf3ddb0` on `origin/emu-pipeline`), with the `image-report`/`check-stx` readings
  and the Timer D caveat.

## 6. Ruling (given 2026-12-31)

**Ruling given 2026-12-31:** the static read is replaced by a live Timer D read and a full Timer D
model. Ticket **#738**, brief `docs/handoffs/the-st-738-timer-d-live-full.md` (main `de7b25f5`); the
consequence recorded above (Speedball 2 reaches its intro only with a live `TDDR` read; Spectrum 512
also waits on the source-4 interrupt, M10) is the ticket's scope. Until #738 lands, the ruled static
read stays in the tree.
