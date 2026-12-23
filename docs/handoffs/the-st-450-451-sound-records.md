# #450–#451 — CLOSED on the branch, bless pending: the STE DMA sound capture and the PSG register anchor

> **Closing state written 2026-12-23** on branch `450-451-sound-records` (PR
> [#526](https://github.com/laurentprudhon/the-st/pull/526), **open**): `3518fda6` (#450) +
> `196f3ef0` (#451) + `535f93e9` (merge of `origin/main` `664e40a0`, docs-only — sources identical
> to `ec4ea3c4`, tree hash `1f03c118…`) + `c2b6a43e` (docs: design §3.2/§6/§9 and the
> analysis-toolchain reference). **The one thing blocking the merge is the owner's bless**: the
> folded PSG anchor moved both tubes' fold pair and the two boot wake chains with every work count
> identical to the parent — colour `90dd15a9… / d9c67e7d…` → `ec6d726f… / 09ac2451…` (desktop 1121,
> 68 221.3 pops, 17 097 140 instructions, 40 467 379 bus cycles, 58 631 007 batches both trees),
> mono `f51dbedf… / fd8dcfd0…` → `7e4061c2… / e1657716…` (desktop 891, 66 575.3 pops, 13 894 488
> instructions, 33 414 352 bus cycles, 53 357 076 batches both trees); SCU boot chain
> `404ac1b1…` → `5fe5d73d…` at 7 134 899 wakes (identical), MFP `166b6399…` → `09cd4d0d…` at
> 218 858 wakes (identical); scripted trace legs unchanged. `EXPECT_*` is untouched; the word was
> asked in the turn PR #526 opened and was not received (the question timed out) — silence is no.
> The record is `docs/handoffs/the-st-450-451-after-sound-records.md`.
>
> **Next**: the bless named above, then the `bless(#451)` commit (the four `EXPECT_*` constants +
> `check-scu-trace --boot-only --re-bless` + `check-mfp-trace --boot-only --re-bless`) and the
> gates on the blessed tree, the merge, the ticket closes. The frontier's briefs on `main`:
> `the-st-516-518-output-instruments.md`, `the-st-517-519-verification-instruments.md`,
> `the-st-479-depack.md`, `the-st-490-input-inject.md`, `the-st-485-487-asset-decoders.md`; #492
> is with its own session.

## What the branch hands you (taken on `c2b6a43e`, 2026-12-23)

| fact | value |
|---|---|
| #450 landed (`3518fda6`) | `SteDmaCapture` / `SteDmaRecorder` in `TheST.Emulator.Analysis.Assets` beside `PsgCapture`; `check-assets` section 9 (`SteDmaChecks.cs`, 15 rows); `src/TheST.Machine` untouched by that commit |
| #451 landed (`196f3ef0`) | `Sound.Register` → `Channels.PsgRegisters` (0x4B): one record per accepted data-port write, `Mask 0xFFFF`, `Value = (register 0–15 << 8) | byte`; select and ignored writes none; `Channels.PsgEnvelope` (0x4C) settled as the arithmetic exception like `TimerD` (ADR 0013 §4) |
| the three decisions | samples = the chip's committed `FrameBlock` via `FrameSnapshotProjection.Of`; the cut = the completed block's `FirstTick` stamps (reset 60 Hz field 534 416 ticks vs `Ticks.Frame` 641 024); the LMC commands = `MicrowireLog` records by block — in `SteDmaCapture`'s doc and design §6 |
| quick readings | `check-assets` **71 ok** (was 54), `check-sound` **126 ok** (was 124), `check-debugger` 36, `check-input-map` 26, `check-probe` 42, `check-trace-diff` 18, `check-volume` 64; `check-layers.sh` PASS 16; Debug/Release + harness Debug 0/0 |
| red proofs | #450: mutate one expected byte (`0xFF8911` 0x0004→0x0025) → check-assets 70 ok 1 FAIL, restored; #451: delete the anchor emission → check-sound 124 ok 2 FAIL, check-assets 69 ok 2 FAIL, restored |
| the pair | moved (both tubes, both folds), every work count identical to the parent; bless pending, `EXPECT_*` untouched (PR #526 body carries the full sha256s) |
| the chains | boot legs moved in hash only (wake counts identical, bisect frames (6, 12]); scripted legs pass unchanged; re-bless asked with the pair |
| findings | **#527** `RasterNow.Colour60` line ticks 2 288 vs the 2 032-tick line the SCU wraps (Sound's `BlockEnd` late on the 60 Hz field); **#528** slot 0x44 claimed twice (`BlitterCommand` / `MicrowireLog` share one `ValueLog`) |

## The residue that is not #450/#451's

- The owner's bless and the gates on the blessed tree (PR #526 stays open; the record's §9 names
  the steps).
- **#527**, **#528** (filed). **#516** (audio WAV output + per-frame sound-state log) is the S8
  instrument on `main`; `Channels.AudioFifo` (0x4D) still has no writer — a machine ticket of the
  owner's making.
