# #450–#451 — CLOSED: the STE DMA sound capture and the PSG register anchor

> **Closing state written 2026-12-23** off `origin/main` `a8c5f31e`: landed as `Merge #450–#451`
> (`d26585a4`) from branch `450-451-sound-records` — `3518fda6` (#450), `196f3ef0` (#451),
> `c2b6a43e` (docs), `20309e50` (record + this brief), `9f78e674` (merge of `origin/main`
> `a8c5f31e`: #479/#485–#487/#492/#516/#517), `11138613` (**bless(#451)** on the owner's word of
> 2026-12-23, *"ok bless the folds, merge and push everything"*). Record:
> `docs/handoffs/the-st-450-451-after-sound-records.md`.
>
> **Blessed pair** (cut in `11138613`, measured on the merged tree against `a8c5f31e`): colour
> `ec6d726f… / 09ac2451…` (desktop 1121, 68 221.3 pops, 17 097 140 instructions, 40 467 379 bus
> cycles, 58 631 007 batches), mono `7e4061c2… / e1657716…` (desktop 891, 66 575.3 pops, 13 894 488
> instructions, 33 414 352 bus cycles, 53 357 076 batches) — every work count identical to the
> parent to the digit; boot wake chains re-blessed (SCU 7 134 899 wakes, `404ac1b1…` → `5fe5d73d…`;
> MFP 218 858 wakes, `166b6399…` → `09cd4d0d…`; scripted legs unchanged).
>
> **Next**: the frontier's open briefs on `main`: `the-st-492-braindamage-after-3d.md` (round 3),
> `the-st-490-input-inject.md`, `the-st-517-519-verification-instruments.md`; #479, #485–#487 and
> #516–#518 have landed with their records.

## What the branch hands you (taken on `11138613`, 2026-12-23)

| fact | value |
|---|---|
| #450 landed (`3518fda6`) | `SteDmaCapture` / `SteDmaRecorder` in `TheST.Emulator.Analysis.Assets` beside `PsgCapture`; `check-assets` section 9 (`SteDmaChecks.cs`, 15 rows); `src/TheST.Machine` untouched by that commit |
| #451 landed (`196f3ef0`) | `Sound.Register` → `Channels.PsgRegisters` (0x4B): one record per accepted data-port write, `Mask 0xFFFF`, `Value = (register 0–15 << 8) | byte`; select and ignored writes none; `Channels.PsgEnvelope` (0x4C) settled as the arithmetic exception like `TimerD` (ADR 0013 §4) |
| the three decisions | samples = the chip's committed `FrameBlock` via `FrameSnapshotProjection.Of`; the cut = the completed block's `FirstTick` stamps (reset 60 Hz field 534 416 ticks vs `Ticks.Frame` 641 024); the LMC commands = `MicrowireLog` records by block, driver-filtered — in `SteDmaCapture`'s doc and design §6 |
| quick readings | `check-assets` **109 ok** on the merged tree (92 from #485–#487/#516/#518 + 15 #450 + 2 #451), `check-sound` **126 ok** (was 124), `check-debugger` 36, `check-input-map` 26, `check-probe` 42, `check-trace-diff` 18, `check-volume` 64; `check-layers.sh` PASS 16; Debug/Release + harness Debug 0/0 |
| red proofs | #450: mutate one expected byte (`0xFF8911` 0x0004→0x0025) → check-assets 70 ok 1 FAIL, restored; #451: delete the anchor emission → check-sound 124 ok 2 FAIL, check-assets 69 ok 2 FAIL, restored |
| folds | blessed in `11138613`: colour `ec6d726f… / 09ac2451…`, mono `7e4061c2… / e1657716…`, desktop 1121 / 891; every work count identical to `a8c5f31e`; read identical on the merge `9f78e674` (the #492 machine change beside the anchor moved nothing) |
| chains | re-blessed in `11138613`: SCU 7 134 899 wakes / MFP 218 858 wakes (counts identical, hashes moved by the first PSG writes in frames 6–12); scripted legs unchanged |
| gates | `validate.sh` PASS — **3 091 ok**, 0 FAIL (stamp `runs/20261223T222935Z`, G8 11.16 ms of 20.03, budget 11.50); `cpu-shape-check.sh a8c5f31e` (stamp `runs/20261223T234318Z`): corpus 317 500 / 317 500, folds PASS, mono fold PASS, G8 PASS, interface PASS |
| findings | **#527** `RasterNow.Colour60` line ticks 2 288 vs the 2 032-tick line the SCU wraps (Sound's `BlockEnd` late on the 60 Hz field); **#528** slot 0x44 claimed twice (`BlitterCommand` / `MicrowireLog` share one `ValueLog`) |

## The residue that is not #450/#451's

- **#527**, **#528** (filed). `Channels.AudioFifo` (0x4D) still has no writer — a machine ticket of
  the owner's making; the sound-record WAV output (#516) is already on `main`. **#531** (a sibling's
  finding on the VBL handler's PC at frame boundaries) is likewise filed, not this batch's.
