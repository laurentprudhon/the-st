# #561 — the sound render: the after-record

> **Executed and landed 2026-12-27** on `origin/main` `c63945c9` (the branch was cut at `57a855d6`
> and rebased over the #623 docs commit; sources unchanged above `57a855d6`), host
> `7aecd6e9d21c`. Ticket **#561**, one sitting; **PR #628**. Slices: `2ae54cc3` (code: the Timer A ISR, the
> synth, `TrackerBookings`, `assets sndh render`, `check-sound-render`), `4ac99e2d` (the design
> docs and the skills' corrected rule), this record and the rewritten brief (the docs commit that
> carries this file). The clips landed in `the-st-software` on `main` as `6e76ec6`
> (`revivals/rick-dangerous/guide/audio/`: 29 MP3s, `catalogue.json`, `render.py`, the READMEs and
> the two corrected cells of chapter 13).

**Done is met.** All 29 bookings of the channel table — 9 songs, 17 effect bookings, 3 timer
lanes — render to clips from the tree alone, the catalogue is written beside them, and every row
of the bar is green: 29 clips, each non-silent, ended by the engine's own rule, with the negative
proof that a booking with no writes is silent and the row's predicate says so.

## The commits

| slice | sha | what |
|---|---|---|
| code | `2ae54cc3` | `Analysis/Sound/YmLevels.cs` (the measured table), `Analysis/Sound/PsgSynth.cs` (the analysis YM2149), `Analysis/Assets/SoundTrackerRender.cs` (`TrackerBookings`: `RenderBooking`, `Synthesize`, `RenderAll`), `Analysis/Assets/SoundRenderCli.cs` (`assets sndh render`), `SoundTracker.cs` (`TrackerEngine` body window, `Mode`/`Finished`/`EffectSounding`, `TimerInterrupt`, `TimerRate`), `AssetsCli.cs` (the verb's option list), `tools/validation-harness/CheckSoundRender.cs` (24 rows), `Program.cs`, `scripts/validate.sh` |
| docs | `4ac99e2d` | `design/analysis-toolchain.md` (the tracker paragraph and the check table), `design/game-revival.md` (the sound bullet and the tooling register), the skills (below) |
| clips | `the-st-software` `6e76ec6` | 29 MP3s, `guide/audio/catalogue.json`, `guide/audio/render.py`, `guide/README.md`, `revivals/rick-dangerous/README.md`, root `README.md`, chapter 13's two cells |

## The witnesses

| witness | before | after |
|---|---|---|
| `check-assets` | 113 `ok`, 0 FAIL | **113** `ok`, 0 FAIL |
| `check-sound-record` | 33 `ok`, 0 FAIL | **33** `ok`, 0 FAIL |
| `check-sound-render` | — (new check) | **24** `ok`, 0 FAIL (Debug; `scripts/validate.sh` row, own `^  ok  ` prefix) |
| `scripts/check-layers.sh` | PASS | **PASS** |
| builds | Debug + Release clean | **Debug + Release clean** (harness project built explicitly) |
| `src/TheST.Machine` | `a2fec345…` tree | **empty diff** — the machine did not move; the machine gates were not run (owner's ruling: tooling only) |
| the table | — | **0 of 32 768** cells differ from `Ym2149Volume.Sum`; 0 of 16 four-to-five entries |
| the synth vs the chip | — | one PSG tone ($11C, R8 $0F): machine block `{0, 15458}` (17 344 through its own LMC gain `0xE429`), synth grid `{0, 17344}`, 17 toggles in 5 008 steps |
| the 29 bookings | — | 29 = 9 + 17 + 3, 29 ended, 29 non-silent; two renders byte-identical (1 583 584 bytes of fixture WAVs) |
| the negative proof | — | a timer lane whose stream is a zero byte: peak 0, rms 0 — the non-silence row **FAILs** with that clip fed to it, PASSes removed |
| the guide's citations | 0 unresolved (219 tokens, 331 mentions) | **0 unresolved** (219 tokens, 331 mentions; the two edited cells added one mention) |
| the title tune | 59.33 s (guide's machine recording) | **59.26 s** (2 963 frames incl. the reset tick; 2 962 audible), RMS-envelope correlation **0.808** at lag −1 |
| mission 1 | 16.30 s (guide's machine recording) | **16.30 s** (815 frames; 814 audible), RMS-envelope correlation **0.932** at lag +2 |
| the three earlier clips | 59.33 / 16.30 / 8.05 s (quoted) | re-measured with `ffprobe`: 59.3316 / 16.3015 / 8.0473 s |

**The ticket's sharpest proof** is the 29-clip run with its negative twin: the renderer walks the
channel table itself (not a list typed into the check), every booking ends on the engine's own
word, and the same predicate that passes all 29 fails on a booking whose stream is empty — so a
row that could pass with the change absent does not exist. The second proof is the table
equality: 32 768 cells of the analysis copy against the machine's own `Ym2149Volume` through
`InternalsVisibleTo`, which is what keeps the synth's scale the chip's and not an invented one.

## The 29 clips (the catalogue's own numbers, `render.json` on `a2fec345…`)

| id | kind | param | frames | seconds | peak | rms |
|---|---|---|---|---|---|---|
| 0 | song | 0 | 815 | 16.30 | 17829 | 7094.7 |
| 1 | song | 1 | 1167 | 23.34 | 12499 | 4345.5 |
| 2 | song | 2 | 594 | 11.88 | 10167 | 5230.8 |
| 3 | song | 3 | 1258 | 25.16 | 13521 | 6147.8 |
| 4 | song | 7 | 779 | 15.58 | 13521 | 4696.3 |
| 5 | song | 4 | 2963 | 59.26 | 17829 | 7546.6 |
| 6 | song | 5 | 299 | 5.98 | 13521 | 4014.2 |
| 7 | song | 6 | 79 | 1.58 | 13521 | 3233.5 |
| 8 | timer | 0 | 79 | 1.58 | 18280 | 9800.0 |
| 9 | effect | 1 | 5 | 0.10 | 2591 | 799.0 |
| 10 | timer | 0 | 46 | 0.92 | 18280 | 10118.9 |
| 11 | effect | 3 | 34 | 0.68 | 1752 | 375.3 |
| 12 | effect | 4 | 8 | 0.16 | 2591 | 448.9 |
| 13 | effect | 5 | 15 | 0.30 | 2591 | 792.1 |
| 14 | effect | 6 | 28 | 0.56 | 5216 | 1139.7 |
| 15 | effect | 7 | 63 | 1.26 | 17344 | 3541.1 |
| 16 | effect | 8 | 35 | 0.70 | 17344 | 5923.0 |
| 17 | effect | 9 | 71 | 1.42 | 17344 | 4137.3 |
| 18 | effect | 10 | 71 | 1.42 | 17344 | 4133.5 |
| 19 | timer | 0 | 55 | 1.10 | 18280 | 9811.3 |
| 20 | effect | 12 | 28 | 0.56 | 17344 | 3453.1 |
| 21 | effect | 13 | 140 | 2.80 | 17344 | 4849.3 |
| 22 | effect | 14 | 129 | 2.58 | 17344 | 4717.3 |
| 23 | effect | 15 | 135 | 2.70 | 17344 | 4267.1 |
| 24 | effect | 16 | 95 | 1.90 | 17344 | 4751.3 |
| 25 | effect | 17 | 261 | 5.22 | 5216 | 2048.2 |
| 26 | effect | 18 | 15 | 0.30 | 17344 | 9542.2 |
| 27 | song | 8 | 327 | 6.54 | 32767 | 20027.3 |
| 28 | effect | 0 | 21 | 0.42 | 17344 | 3555.4 |

9 615 frames in all. The timer lanes are 4 915.2 Hz streams (TACR 6 = /100, TADR 5): 7 530,
4 277 and 5 150 events (the 31-byte lane tables carry R8/R9/R10 as 256-entry level ramps; two
lane-2 entries write R13). Effects are rendered with replay 1 (the alternate voice, voice 2 — the
flag the player's call sites pass); songs and timer lanes with 0. An effect's replay flag only
picks the voice: `Play` command 2 ignores `d1` and stores replay 0 itself.

## What the session found beside the ticket

1. **The brief's trap 2 had the two commands swapped.** `Play` command 1 does **not** leave the
   effect to the Timer A ISR: it writes the record's initial channel into a voice, sets mode 0,
   and each following `Tick` runs `sound_mix_update` — the voice's attack/decay/sustain/release
   ramp and its duration countdown (the record's `level` at +12) until the voice lets go of flag
   bit 7. The ISR continues command 2, the timer lanes — measured both ways on the real driver
   (booking 9: 5 ticks to the mute, no ISR involved; bookings 8/10/19: the ISR at 4 915.2 Hz).
   Corrected in `assets-and-inputs.md`, the game-revival traps row and `guide-writing.md`.
2. **Chapter 13's two "no call in the body code" rows were wrong** — **fixed in `the-st-software`
   `6e76ec6`**: id 4 (song 7) is the epilogue (`level_briefing` starts `sound_play(current_level,
   0)` with `current_level = 4` and waits for it to end at `0x3D36A`); id 27 (song 8) is object
   type 67's touch sound — the object-type table's `type_word` column carries the sound id
   `generic_object_handler` passes (19, 20–28; types 59 and 64 carry `0x9A`, i.e. 26 with bit 7).
   The catalogue notes both, with the object types that carry each id.
3. **The ticket's cross-check recording is silence.** `/opt/data/the-st-analysis/rick-dangerous/
   work/sound-record/boot-1200-1400.wav` is 177 566 frames (4.03 s) of **zero** samples: at frames
   1200–1400 the title's cracktro is waiting for a key and nothing has called `sound_play`. The
   cross-check is therefore against the guide's two machine-recorded clips (the same PSG output,
   from the game running): durations 59.33 s / 16.30 s (render 59.26 / 16.30) and RMS-envelope
   correlations 0.808 / 0.932 — durations and note onsets agree; the mp3's ringing doubles the
   zero-crossing count, so frequency content is not a witness here.
4. **The guide's "2 963 frames" for the title is the reset tick included.** The engine's loop is
   2 962 audible ticks (`Finished` before tick 2 962; the reload would be tick 2 963); with replay
   0 the reset tick is 2 963. Mission 1: 814 audible ticks, reset tick 815 — the guide's 814
   frames is the audible count. The catalogue quotes the clip's own frame count (2 963, 815).
5. **The `Ym2149Volume` table had to be transcribed, not shared.** The analysis layer may not edit
   `src/TheST.Machine` and the class is `internal`; `YmLevels` carries the 4 096 measured values
   plus the same interpolation, and `check-sound-render` proves the copy equal to the machine's
   (`InternalsVisibleTo`) so the two cannot drift silently.
6. **The guide's README said "the audio clips were recorded from the game running in the
   emulator"** — updated (`6e76ec6`) to say the 29 clips are the driver played by a
   re-implementation, with the three earlier clips recorded from the machine.

## Traps that were real

1. **A longword at `$FF8800` is one register write, not two**: register in byte 0, data in byte 2;
   the odd bytes are the YM's void aliases (byte 4/8 of the lane longword). Decoding the timer lane
   as `(b0,b1)` and `(b2,b3)` pairs gives two writes per long and a wrong lane value — the check's
   first-event row (R8, R9, R10) is what catches it.
2. **The timer events do not fall on the 250 kHz step lattice**: 2 457 600 / 100 / 5 = 4 915.2 Hz is
   50.86 steps an event. Accumulate in MFP clocks over the grid (threshold `250 000 × divider ×
   count`) or the clip drifts by a frame over a long stream.
3. **A fresh engine's mixer byte is the driver image's own `$FF`** (the body's `0x37026`), not 0:
   an effect's end read as `(mixer & 0x3F) == 0x3F` works only with that initial byte, and a
   fixture driver zeroed at `$82A` never ends its effects (measured: 4 000 frames, the frame cap).
   The engine's own word is the voice's flag bit 7 (`EffectSounding`).
4. **The machine's `Sound.Block` is the chip's table times the LMC's gain** (`Sound.ChannelGain`
   = `0xE429` at the fixture's 0 dB setting, −1 dB in the model's own formula): comparing the
   block's peak with the table's 17 344 reads 15 458 and looks like a synth bug.
5. **The timer lanes' streams are outside the driver region** (`0x3FB72`, `0x418DE`, `0x42994`
   against a region `0x367FC..0x38782`): the renderer needs the body image, and a check's literal
   driver must carry a body window of its own.
6. **A test that never re-reads its own silence test**: feeding the empty-stream clip to the
   non-silence row is the negative proof; without it the row is a predicate nobody has seen fail.

## The bar as it now stands

- `check-assets` **113**, `check-sound-record` **33**, `check-sound-render` **24**, all 0 FAIL on
  `2ae54cc3`; `scripts/check-layers.sh` PASS; Debug and Release build clean; the machine untouched.
  The machine's gates (`scripts/validate.sh`) were **not** re-run: only analysis tooling changed
  and `src/TheST.Machine` is byte-identical to `c63945c9`.
- `the-st-software` `6e76ec6`: 29 clips (9 songs, 17 effects, 3 timer lanes), `catalogue.json`
  (29 bookings, 20 effect records — 17 booked, records 2, 11 and 19 unreferenced), `render.py`;
  `check-citations` 0 unresolved over 17 guide files.
- The three earlier clips kept: 59.3316 / 16.3015 / 8.0473 s.

## What is left

The frontier (map #549): **#563** (level scene data), **#565** (the guide builder) and **#569**
(the standalone book) each carry a brief on `main`; **#562** (the book's sound) is blocked by
#565, #569, #574 and #575 — B1 (#561) no longer blocks it: `guide/audio/catalogue.json` holds
each booking's `clip` name and `slug` for the players, and chapter 13's own table is the one #562
rewrites. The compiler residue is #612/#616/#620 and the EmuTOS naming residue #623.
