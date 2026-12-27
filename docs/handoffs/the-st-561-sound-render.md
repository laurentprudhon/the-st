# #561 — render all the game's sound: the 29 bookings (9 songs, 17 effects, 3 timer lanes) to clips and a catalogue

> **Brief written 2026-12-26 on `origin/main` `445e52e8`; re-taken and rewritten 2026-12-27 on
> `f1bd9ad0`** (docs-only: sources identical to `7d13969d`, the #560 landing's tip; host
> `7aecd6e9d21c`), from a throwaway worktree whose §0 block was run end to end; the readings it
> printed are quoted below. Ticket **#561** (map #549), open, unassigned — one sitting: the
> renderer and the catalogue, in `the-st`; the clips land in `the-st-software`
> `revivals/rick-dangerous/guide/audio/`; the book integration is #562. The other frontier doors
> are #563 (level scene data), #565 (the guide builder), #569 (the standalone book); the compiler
> residue is #612/#616/#620.
>
> **Since the filing (2026-12-26 → 2026-12-27):** the four Rick Dangerous projects moved to the
> **v2 notation** (#555) and the body got its **shared structs** (#556) and the four **naming
> passes** (#557–#560) — its statements read by name (`sound_play`, `sound_tick`,
> `sound_timer_isr` … see §1); `check-assets` is **113** now (was 111); the guide lives in
> `the-st-software` (`revivals/rick-dangerous/guide/`, 17 markdown files, 2 387 lines).
>
> **Correction to the filing-day numbers (measured, quoted from `assets sndh decode`):** the
> channel table holds **29 bookings = 9 music + 17 effect bookings + 3 timer lanes**; the effect
> *table* has 20 records of 13 bytes, of which the 17 effect bookings reference params
> `0,1,3..10,12..18` (2, 11, 19 unreferenced). Render all 29 bookings and list the 20 records in
> the catalogue — "20 effects" is the table's size, not the count of playable ids.

## Next ticket

**#561** — the sound render. Independent of every other door (it needs no table, no syntax, no
guide builder). It unblocks #562 (the book's audio: a player at every mention, chapter 13 rewritten).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-561; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 561-sound-render \
    /opt/data/the-st-wt/561-sound-render origin/main
cd /opt/data/the-st-wt/561-sound-render
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
git checkout -- roms/emutos-1.4/etos256uk-reversec/     # the shared clone may sit on an older branch
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 561-sound-render \
    /opt/data/the-st-wt/561-sound-render-software origin/main
H=$PWD/tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli    # absolute: ./verify runs from the-st-software
SW=/opt/data/the-st-wt/561-sound-render-software/revivals/rick-dangerous
DRV=$SW/project/body/assets/sound/sound_engine.bin
$H check-assets | grep -cE '^ *ok '                 # 113 ok, 0 FAIL
$H check-sound-record | grep -cE '^ *ok '           # 33 ok, 0 FAIL
sha256sum $DRV                                     # a2fec345…1b62acc, 8 070 B
$CLI assets sndh decode $DRV | python3 -c "import json,sys; d=json.load(sys.stdin); print(d['tables'], d['bookings'])"
#   {'channels': 29, 'songs': 9, 'periods': 84, 'instruments': 9, 'effects': 20, 'noteStreams': 1032,
#    'noteOffsets': 51, 'envelopes': 6} [{'song': 0, 'booking': 0}, {'song': 1, 'booking': 1}, …,
#    {'song': 4, 'booking': 5}, …, {'song': 8, 'booking': 27}]
ffmpeg -version | head -1                           # ffmpeg present, libmp3lame
```

Expected on `f1bd9ad0` (2026-12-27, measured): `check-assets` **113**, `check-sound-record` **33**,
0 FAIL; `assets sndh decode` answers `ok: true` with the tables and bookings above; the driver is
8 070 bytes, sha256 `a2fec345…`, region `0x367FC..0x38782`, base `0x00CB04`.

**`assets sndh decode` refuses the 8 118-byte SNDH wrapper** — measured: `{"ok":false,"error":
"channel-table entry 0 carries command 34816, not 0 (music), 1 (effect) or 2 (timer effect)"}`.
Pass the raw 8 070-byte driver `sound_engine.bin`, not `$SW/guide/audio/rick_dangerous.sndh`.

## 1. What the tree hands you (taken on `f1bd9ad0`)

| fact | value |
|---|---|
| the ported tracker | `src/TheST.Emulator/Analysis/Assets/SoundTracker.cs`: `SoundTrackerDriver.Read(bytes)` (tables, 29 channels, 9 songs, 20 effect records, 1 032-byte note streams, 6 envelopes), `TrackerEngine(driver)` with `Play(booking, replayFlag)` (`sound_play`, `0x000368BA`), `Tick()` (`sound_tick`, `0x000369F8`, one VBL = 20 ms), `RenderSong(driver, song, ticks)` (booking → `Play(_,1)` + N ticks, per-tick `TrackerRegisterWrite`s), `State` (the driver's 8 070 bytes as the engine's mutated state — read `EngineMode`/`EngineState`/`ReplayFlag` there); `SoundTrackerPlayer.Wrap` (the SNDH wrapper) |
| the body's v2 C (names, addresses, signatures) | `$SW/project/body/src/statements.c`: `sound_play(u8 booking_id @ d0, u8 replay @ d1) @ 0x000368BA`, `sound_tick() @ 0x000369F8`, `sound_timer_isr() uses(sound_timer_stream, sound_engine_mode, sound_replay_flag, sound_timer_psg_cell) @ 0x00036C0E`, `sound_load_track(u8 song @ d0) @ 0x00036D02`, `sound_update_channels() @ 0x00036DC6`, `sound_step_channel(struct PsgVoice* voice @ a6, struct PsgChannel* channel @ a4) @ 0x00036E18`, `sound_track_command(struct PsgChannel* channel @ a4, inout u8* cursor @ a0) @ 0x00036F2E`, `sound_channel_envelope(struct PsgVoice* voice @ a6, struct PsgChannel* channel @ a4) @ 0x00036F78`, `sound_apply_channel(struct PsgVoice* voice @ a6, struct SoundInstrument* patch @ a5, u16 duration @ d6, u16 period @ d7) @ 0x00037076`, `psg_mute() @ 0x00037114`, `sound_mix_update() @ 0x0003715A`, `sound_voice_tick(struct PsgVoice* voice @ a6, u8* mixer @ a4) @ 0x00037222`, `sound_voice_mute(voice @ a6, mixer @ a4) @ 0x000372BA`, `sound_voice_vibrato(voice @ a6, struct SoundInstrument* patch @ a5) @ 0x000372D4`, `psg_reset() @ 0x000367FC`. The structs are in `decl/declarations.c` (`SoundChannel` 8 B, `SoundTimer` 2 B, `SoundInstrument` 10 B, `SoundEffect` 13 B = the same 10-byte prefix + `period_lo/period_hi/level`, `PsgChannel` 33 B at a 0x22 stride, `PsgVoice` 26 B, `SoundSong` 6 B, `VolumeEnvelope` 8 B) with their field rows in the store; the placed arrays are `sound_channel_table[29]`, `sound_timer_table`, `sound_instruments[9]`, `sound_effects[20]`, `sound_note_streams[1032]`, `sound_song_table[9]`, `sound_song_streams[408]`, `sound_note_offsets[51]`, `sound_volume_envelopes[6]` |
| the port's argument order differs from the C's | the port's `SoundApplyChannel(a6, a5, period, duration, writes)` takes **period before duration**; the C's `sound_apply_channel` takes `duration @ d6` then `period @ d7`. In the C, `sound_play` reads the period from the `SoundEffect` record (+0x0A/0x0B) and its level (+0x0C) into d6 and calls `sound_apply_channel` with the same a5, while the routine is typed `struct SoundInstrument*` (the shared 10-byte prefix) — read the C's body and the port's call sites before trusting either |
| the bookings | music: channel entries 0–7 (params 0–3, 7, 4, 5, 6) and 27 (param 8); song→booking: `0→0, 1→1, 2→2, 3→3, 4→5, 5→6, 6→7, 7→4, 8→27`; **booking 5 is the title (song 4)**; effects: entries 9, 11–18, 20–26, 28 (params 1, 3–10, 12–18, 0); timer lanes: entries 8, 10, 19 (command 2, param 0, stream pointers `0x3FB72`, `0x418DE`, `0x42994`) |
| what `Tick()` does **not** port | the effect path's continuation. `Play` command 1 writes the effect record's initial channel (`SoundApplyChannel`, the 13-byte `SoundEffect` records at `TrackerLayout.Effects`) and sets mode 0; the re-stream of an effect is the **Timer A ISR** `sound_timer_isr` (`0x00036C0E`, 28 statements) stepping its stream through `sound_timer_psg_table` (`0x373B8`) — read the C for it and for `sound_apply_channel`, `psg_mute` |
| silence rule | `Play` command 1 returns no writes when `EngineMode == 1` or its high bit is set: an effect asked for while a song plays is silent (measured in the guide: shots were silent during the 16 s mission tune). Each clip rendered from a fresh engine keeps the game's own behaviour |
| the machine's PSG table | `src/TheST.Machine/Chips/Ym2149Volume.cs`: the measured 16-level × 3-voice table (Paulo Simoes) — use it for the sample scale instead of an invented amplitude; `sound_volume_envelopes` (6 × 8 B at `0x38752`, the C's envelope rows) is the chip's hardware envelope, not a mixer gain |
| the WAV writer and recorder | `src/TheST.Emulator/Analysis/Sound/Wav.cs`: 16-bit signed PCM, canonical 44-byte header, stereo; `SoundRecord` (`sound-record` verb) boots the machine (`--rom roms/emutos-1.4/etos256uk.img --floppy <image> --frames N --from-frame F --rate 44100 --wav out.wav [--log f.json] [--peek F:ADDR:LEN]…`) and resamples the PSG blocks |
| the three clips already in the book | `$SW/guide/audio/`: `title-tune.mp3` 59.3316 s / 475 262 B (song 5 = booking 5, 2 963 frames per the guide), `level-1-tune.mp3` 16.3015 s / 131 073 B (song 0, 814 frames), `sound-effects.mp3` 8.0473 s / 65 035 B (a montage of four effects cut from emulator recordings, a scratch `cut_audio.py`) — mono 64 kb/s MP3; `rick_dangerous.sndh` 8 118 B |
| an emulator recording to compare against | `/opt/data/the-st-analysis/rick-dangerous/work/sound-record/boot-1200-1400.wav` (+ `.json`), 44.1 kHz stereo, 710 308 B |

## 2. The asks, in order

### A1 — render the songs, the effects and the timer lanes

Extend the tracker engine (or add a verb beside it) so every booking renders to register writes over
time:

1. **songs (9)** — `RenderSong` at 50 Hz ticks until the song ends; detect the end from the engine's
   state (`EngineState`/`ReplayFlag`: a stream's end with replay 0 calls `psg_reset`, replay 1
   restarts) and set the clip length from that measurement, not from a guessed number; title
   (booking 5, replay 1) renders one full loop.
2. **effects (17 effect bookings)** — port `sound_timer_isr` and its stream table so the effect's
   continuation is generated as the game does it, ticked at the Timer A rate the effect record sets
   (`sound_tacr`/`sound_tadr`); start from a fresh engine each time. If a faithful ISR port turns out
   to be out of reach, record the alternative tried and why and still deliver the initial segment —
   but do not invent an envelope.
3. **timer lanes (3)** — the command-2 bookings (streams `0x3FB72`, `0x418DE`, `0x42994`): render what
   the game's Timer A ISR replays. Name them by their stream address and the call sites that ask
   for them (`sound_play` with id 8, 10, 19 in the body's `statements.c`).
4. **PSG synthesis** — a small YM2149 renderer in the analysis toolchain: per tick apply the tick's
   register writes, generate 882 samples at 44.1 kHz (20 ms) using `Ym2149Volume`'s table; mono
   output (the chip's two channels are one speaker on this machine's mono output — state what was
   summed); write through `Wav.Write`. Deterministic: two renders of a booking byte-identical.

### A2 — the catalogue and the clips

A catalogue JSON (say where: the clips belong to the book's `guide/audio/` in `the-st-software`, so
`guide/audio/catalogue.json` beside them is the natural home; the renderer and its check stay in
`the-st`): per booking — id, kind (`song` / `effect` / `timer`), parameter, name from the code and
the guide, loop or one-shot, duration in ticks and seconds, call sites of `sound_play` with that
constant id (function name + address from `src/statements.c`); plus the 20 effect records with the
3 unreferenced noted. Clips: one WAV (kept out of commit or kept small) and one MP3 mono 64 kb/s per
booking, named `audio/song-04-title.mp3`, `audio/effect-10-explosion.mp3`, `audio/timer-08.mp3` or
similar (the naming goes in the catalogue so #562 can place them). The existing three clips stay
(the montage may be replaced by per-effect clips once #562 places the players).

**Order of landing:** tooling + catalogue first (this ticket, `the-st`), the clips into
`the-st-software` `revivals/rick-dangerous/guide/audio/` in the same sitting (a second worktree,
same branch name; say in the record which commits went where). #562 rewrites chapter 13 and places
the players; the HTML edition is stale until #565's builder (do not rebuild it by scratch).

### A3 — the witness

- 29 clips, one per booking; each non-silent (peak/RMS above zero, duration from the render).
- Song durations equal the engine's own end-of-song frame count; the title clip against the guide's
  measured 2 963 frames (59.3 s) and mission 1 against 814 frames (16.3 s) — a mismatch is the
  engine port's finding, report it.
- Cross-check two clips against `sound-record` captures of the machine playing the same song (the
  recording in `work/sound-record/`), comparing **duration, note onsets and the PSG register state**,
  not sample-exact identity: the machine's 250 kHz block and the renderer's 44.1 kHz grid differ.
- `check-assets` 113 and `check-sound-record` 33 stay green; a new harness row for the rendered
  booking count (9 + 17 + 3) and the non-silence check, with a negative proof (a booking with no
  writes makes the row red). Register the new check in `Program.cs` and `scripts/validate.sh` with
  its own `ok` prefix.

## 3. The bar to reproduce

- On `f1bd9ad0`: `check-assets` **113**, `check-sound-record` **33** (measured 2026-12-27), 0 FAIL;
  the decode tables above; the four `./verify` equal (body 132 functions, 226 120 B).
- After the change: both green with the new assertions counted from the check's own printed count,
  after the last edit to the check file; the 29 rendered clip durations quoted from the catalogue.
- `src/TheST.Machine` unmoved (`git diff --stat <base> HEAD -- src/TheST.Machine` empty): this is an
  analysis-layer ticket; the 250 kHz block and the PSG chip code are not edited.
- The three existing clips' claimed durations (59.33 / 16.30 / 8.05 s) re-measured with `ffprobe` if
  the book's wording is quoted.

## 4. Traps

1. **Pass the raw driver to `assets sndh decode`, not the SNDH file** (measured error: "command
   34816"). The SNDH wrapper adds a header; the decoder reads the 8 070-byte region from its base.
2. **`Play` command 1 does not continue an effect on its own.** `Tick()` after it runs
   `SoundMixUpdate` and returns in mode 0; the continuing writes are the Timer A ISR's. Read
   `sound_timer_isr` in the body `statements.c` (now named, with its `uses(...)` list) before
   deciding the rendering path.
3. **The effect table is 20 records but only 17 are booked** (params 2, 11, 19 unreferenced) and the
   music bookings are not in song order (`song 4 → booking 5`, `song 7 → booking 4`,
   `song 8 → booking 27`). Build every table from the decode output, never from the guide's prose.
4. **One `Tick` is one VBL = 20 ms = 882 samples at 44.1 kHz**; a song rendered 814 ticks is
   16.28 s. Do not render at 1 kHz or at 50 Hz samples.
5. **`Ym2149Volume`'s table is the measured scale** of the chip's three outputs; an envelope table
   (`sound_volume_envelopes`, 6 entries at `0x38752`) is the chip's hardware envelope, not a mixer
   gain — keep them distinct.
6. **`RenderSong` forces replay flag 1** (`engine.Play(booking, 1)`); a mission tune must be rendered
   with the caller's flag 0 (it stops and resets the PSG). Check whether you need a `RenderBooking`
   that takes the flag, and say in the record what changed in the analysis layer.
7. **No new dependency**: `Wav.cs` and the PNG writer are in the tree; ffmpeg is a host tool used for
   MP3 encoding only (the existing clips were produced with it). Do not add a NuGet package.
8. **`gh`/git writes**: worktree only, explicit staging, commit messages through `-F`, push retried
   after fetch/rebase.
9. **`dotnet build TheST.sln` does not rebuild the harness**: build
   `tools/validation-harness/validation-harness.csproj` explicitly before quoting any `check-*`
   count, and re-take it after the last edit to the check file.
10. **`cp -a /opt/data/the-st/roms/. roms/` can overwrite the tracked EmuTOS artifact**: follow it
    with `git checkout -- roms/emutos-1.4/etos256uk-reversec/` (the shared clone may sit on an older
    branch).
11. **`the-st-software` receives hourly `SNAPSHOT` commits**: cut the worktree from `origin/main`,
    fetch and rebase before pushing, and check `git log` for a sibling's commit before a non-ff push.
12. **The body project and the guide live in `the-st-software`** (`$SW/project/body/`,
    `$SW/guide/`): `the-st` has no `revivals/`. The clips are a `the-st-software` commit; the
    renderer, its check and its record are a `the-st` commit.
13. **The counts move**: `check-assets` is 113 on this tip (111 in the filed brief), the guide has 17
    markdown files (11 at S6); quote the run's own numbers, never an older brief's.

## 5. Reading list

- Ticket **#561**; map **#549** Notes; sibling #562 (what the book will do with the clips).
- `src/TheST.Emulator/Analysis/Assets/SoundTracker.cs` (tables, `TrackerEngine`, `SoundApplyChannel`, `RenderSong`), `SoundTrackerPlayer.cs` (SNDH wrap).
- `src/TheST.Emulator/Analysis/Sound/SoundRecord.cs`, `Wav.cs`; `Assets/AssetsCli.cs` `AssetSndhDecode`.
- `src/TheST.Machine/Chips/Ym2149Volume.cs`, `Sound.cs` (the chip's blocks and register writes).
- `$SW/project/body/src/statements.c` (the named sound routines above) and `decl/declarations.c` (`PsgVoice`, `SoundChannel`, `SoundEffect`, `SoundTimer`).
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` §6 (the sound engine and its tables as measured in S3); the store `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` (the sound rows' evidence).
- The toolchain skill's `references/assets-and-inputs.md` (the sound tables, the PSG facts) and `the-st-game-revival/references/guide-writing.md` (the existing clips and how they were cut).
- The book's chapter 13 (`$SW/guide/13-sound.md`) for what the reader has already been told (three clips, 2 963 and 814 frames, silence under a tune) — #562 rewrites it with the players.
