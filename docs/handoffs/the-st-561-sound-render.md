# #561 — the sound render: the closing state

> **Executed and landed 2026-12-27; this brief rewritten as the closing state on the same day**
> (numbers re-taken on the branch tip `4ac99e2d`, cut from `origin/main` `c63945c9`; host
> `7aecd6e9d21c`). Ticket **#561** (map #549), closed with the after-record
> `docs/handoffs/the-st-561-after-sound-render.md`. The slices: `the-st` `2ae54cc3` (the Timer A
> ISR, `TrackerBookings`, `PsgSynth`/`YmLevels`, `assets sndh render`, `check-sound-render`),
> `4ac99e2d` (design docs and skills), and `the-st-software` `6e76ec6` (the 29 clips,
> `guide/audio/catalogue.json`, `guide/audio/render.py`, the READMEs, chapter 13's two corrected
> cells). The clips live in `the-st-software` `revivals/rick-dangerous/guide/audio/`.
>
> **A later sitting reads this file for the state, not for a program**: every mechanism this
> ticket built exists, the counts below are the tip's own, and the frontier is §3.

## 1. What the tree hands you (taken on `4ac99e2d`)

| fact | value |
|---|---|
| the renderer | `src/TheST.Emulator/Analysis/Assets/SoundTrackerRender.cs`: `TrackerBookingKind` (Song / Effect / Timer), `TrackerRenderEvent(Step, Writes)`, `TrackerBookingRender`, `TrackerBookingClip`; `TrackerBookings.RenderBooking(driver, booking, replayFlag, body, bodyBase, maxFrames)` drives a fresh `TrackerEngine` to the booking's own end and answers the timeline at 250 kHz steps; `Synthesize` plays it through `PsgSynth` and box-averages onto 44.1 kHz; `RenderAll(driver, body, bodyBase, replayFor)` walks the whole channel table |
| what ends a booking | songs with replay 0: the tick `sound_tick` calls `psg_reset` (`Mode` 0, R7 = `$FF`); songs with replay 1: one tick earlier at the loop point (`Finished`, the reload is not rendered — the loop length is the replay-0 end minus its reset tick); effects: when `EffectSounding` goes false (the voice Play used loses flag bit 7 — the mix update's ramp, **not** the ISR); timer lanes: the stream's zero byte (`Mode` 0, shadow TACR 0), then one quiet VBL whose mix update writes the muted shadow |
| the Timer A ISR | `TrackerEngine.TimerInterrupt()` is `sound_timer_isr` (`0x00036C0E`): the cell's byte steps the stream; a non-zero byte indexes the three 1 024-byte lanes at `0x373B8` and each lane's longword is **one register write — register in byte 0, data in byte 2** (the long at `$FF8800`; the odd bytes are the YM's void aliases); a zero byte stops the timer with replay 0 or reloads the cell from `sound_timer_stream` with replay set. `TrackerEngine.TimerRate(tacr, tadr)` = 2 457 600 / prescaler (/4,/10,/16,/50,/64,/100,/200) / count (TADR 0 = 256): the real timer table's entry 0 (TACR 6, TADR 5) is **4 915.2 Hz**; step with an accumulator in MFP clocks over the 250 kHz grid (events do not fall on the step lattice) |
| the body window | the timer lanes' streams are outside the 8 070-byte region (`0x3FB72`, `0x418DE`, `0x42994` against `0x367FC..0x38782`): `TrackerEngine(driver, body, bodyBase)` is the constructor that reads them, and a pointer outside both the region and the body is refused by name (`ReadByteAt`) |
| the synth | `src/TheST.Emulator/Analysis/Sound/PsgSynth.cs` (250 kHz counter grid, three tone dividers, the noise LFSR `0x12000`, the envelope position/shapes) + `YmLevels.cs` (the measured 16×3 table, a transcription of the machine's internal `Ym2149Volume`, since the analysis layer may not edit `src/TheST.Machine`); `check-sound-render` proves it equal to the machine's (all 32 768 triples + the four-to-five map) and compares the synth's levels with a machine block for one PSG tone. Output: mono, unipolar 0…32 767, the chip's pin (no LMC gain, no DC removal) |
| the verb | `analysis-cli assets sndh render <driver> [--body <project-dir>] [--booking N] [--replay 0|1] [--max-frames N] [--wav <file>] [--wavs <dir>] [--catalogue <file>]` (`Assets/SoundRenderCli.cs`); `--body` is the ROM-kind body project whose manifest image carries the streams; `--wavs` writes `booking-NN.wav`; `--wav` needs `--booking` |
| the check | `check-sound-render` — **24 `ok`** on this tip (Debug; `Program.cs`, `scripts/validate.sh` row, prefix `^  ok  `): the table equality, the synth against the chip, a literal 29-booking driver and body (9/17/3, all ended, all non-silent, the negative proof on an empty stream, byte-identical second render, loop length, effect end, ISR rate/lanes/stop), and the verb's envelope, its 29 WAVs read back through `Wav.Read`, the catalogue, the re-run and the named refusals |
| `check-assets` / `check-sound-record` | **113** / **33**, 0 FAIL on this tip; `scripts/check-layers.sh` PASS; Debug + Release build clean |
| the clips | `the-st-software` `guide/audio/`: 29 MP3s (mono 64 kb/s, 44.1 kHz) + `catalogue.json` + `render.py`; 9 songs, 17 effect bookings, 3 timer lanes; 9 615 frames in all. The titles: `song-00-mission-1-south-america.mp3` 16.30 s (815 frames), `song-05-title.mp3` 59.26 s (2 963 frames), `timer-08-upshot.mp3` 1.58 s, `timer-10-explosion.mp3` 0.92 s, `timer-19-death.mp3` 1.10 s, `effect-09-empty-click.mp3` 0.10 s … The three earlier clips stay beside them (59.3316 / 16.3015 / 8.0473 s) |
| the catalogue | `guide/audio/catalogue.json` (`the-st/rick-dangerous/sound-catalogue/1`): per booking id, kind, param, name, slug, clip, loop flag, frames, seconds, samples, peak, rms, replay, byte count, sha256, mp3Seconds, the constant `sound_play` call sites (function, address, d0, d1), the dynamic ones (`level_briefing` with `current_level`, `generic_object_handler` with `entity->type_word`), and the 20 effect records (17 booked; records 2, 11, 19 unreferenced) |
| the renderer's own naming tool | `guide/audio/render.py` (in `the-st-software`, title-specific by design: the naming table, the call-site extraction from `statements.c`, the object-type table's sound-id column, ffmpeg mp3 encode) — `ANALYSIS_CLI=<cli> python3 render.py` regenerates the clips and the catalogue in ~2.5 s |
| what the driver's own tables say | driver `a2fec345…` 8 070 B at `0x367FC`; 29 channel entries = 9 music (0–7, 27) + 17 effect bookings + 3 timer lanes (8, 10, 19); effect records referenced by params `0,1,3..10,12..18`; booking 5 = song 4 = the title; id 4 = song 7 = the epilogue; id 27 = song 8 = object type 67's touch sound |

## 2. The calls the renderer makes (do not re-derive)

- **Replay flag**: songs and timer lanes 0, effects 1 (the alternate voice — the player's call
  sites pass 1). `Play` command 2 ignores `d1` and stores replay 0 itself; an effect's `d1` only
  picks the voice, so the audio is the same on either.
- **Scale**: the table's values, unipolar, mono — the machine's `Sound.Block` scale (its block adds
  the LMC's gain, `Sound.ChannelGain`). A clip that needs to match a `sound-record` capture's
  amplitude must be scaled by that gain; the clips do not.
- **The end tick**: a song's clip includes its reset tick (mission 1: 815 frames = 814 audible +
  the reset; the guide's "814 frames" and its 16.30 s recording are the audible count). The title's
  loop is 2 962 audible ticks + its reset tick when rendered with replay 0.

## 3. The frontier (what this ticket did not own)

- **#562** — the book's sound: a player at every mention, chapter 13 rewritten. Still blocked by
  **#565** (guide builder), **#569** (standalone book), **#574**, **#575**; no longer by #561: the
  catalogue's `clip` and `slug` are what the players name, and chapter 13's table is already
  corrected for ids 4 and 27.
- **#563** (level scene data), **#565** (the guide builder), **#569** (the standalone book) — each
  carries its own brief on `main` (`the-st-563-level-scenes.md`, `the-st-565-guide-builder.md`,
  `the-st-569-book-standalone.md`); they are the takeable doors.
- **The HTML edition** is stale against the markdown until #565's builder (no builder in the tree;
  do not rebuild it by scratch).
- **The compiler and EmuTOS residue** — #612/#616/#620 (Rick Dangerous statements) and #623 (the
  244 EmuTOS `sub_` heads); the EmuTOS naming campaign is not this map.
- **A residue nobody asked for**: the effect records 2, 11 and 19 are unreferenced by any booking
  and by any object type — recorded in the catalogue as unreferenced, not a ticket.

## 4. Reading list

- The after-record: `docs/handoffs/the-st-561-after-sound-render.md` (the witness table, the 29
  clips' figures, the findings beside the ticket, the traps that were real).
- `src/TheST.Emulator/Analysis/Assets/SoundTracker.cs` (`TrackerEngine`: body window, `Mode`,
  `Finished`, `EffectSounding`, `TimerInterrupt`, `TimerRate`), `SoundTrackerRender.cs`
  (`TrackerBookings`), `SoundRenderCli.cs`, `Analysis/Sound/PsgSynth.cs`, `YmLevels.cs`.
- `tools/validation-harness/CheckSoundRender.cs` (the literal driver, body and tone fixtures).
- `the-st-software` `revivals/rick-dangerous/guide/audio/catalogue.json` and `render.py`.
- The toolchain skill's `references/assets-and-inputs.md` → "Rendering every booking to a clip";
  `the-st-game-revival/references/guide-writing.md` §"The second pass" rule 3.
- `design/analysis-toolchain.md` (the tracker paragraph, the check table) and
  `design/game-revival.md` (the sound bullet, the tooling register).
