# #561 — render all the game's sound: the 29 bookings (9 songs, 17 effects, 3 timer lanes) to clips and a catalogue

> **Brief written 2026-12-26 on `origin/main` `445e52e8`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 block was run end to end; the readings it printed are quoted below. Ticket
> **#561** (map #549), open, unassigned — one sitting: the renderer and the catalogue, in `the-st`;
> the book integration is #562. The other frontier doors are #550, #551, #563, #565, #569.
>
> **Correction to the filing-day numbers (measured 2026-12-26, quoted from `assets sndh decode`):**
> the channel table holds **29 bookings = 9 music + 17 effect bookings + 3 timer lanes**; the effect
> *table* has 20 records of 13 bytes, of which the 17 effect bookings reference params
> `0,1,3..10,12..18` (2, 11, 19 unreferenced). Render all 29 bookings and list the 20 records in the
> catalogue — "20 effects" is the table's size, not the count of playable ids.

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
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
DRV=/opt/data/the-st-software/revivals/rick-dangerous/project/body/assets/sound/sound_engine.bin
$H check-assets | grep -cE '^ *ok '                 # 111 ok, 0 FAIL
$H check-sound-record | grep -cE '^ *ok '           # 33 ok, 0 FAIL
$CLI assets sndh decode $DRV | python3 -c "import json,sys; d=json.load(sys.stdin); print(d['tables'], d['bookings'])"
#   {'channels': 29, 'songs': 9, 'periods': 84, 'instruments': 9, 'effects': 20, 'noteStreams': 1032,
#    'noteOffsets': 51, 'envelopes': 6} [{'song': 0, 'booking': 0}, …, {'song': 4, 'booking': 5}, …]
ffmpeg -version | head -1                           # ffmpeg present, libmp3lame
```

Expected on `445e52e8` (2026-12-26): `check-assets` **111**, `check-sound-record` **33**, the decode
answers `ok: true` with the tables and bookings above.

**`assets sndh decode` refuses the 8 118-byte SNDH wrapper** — measured: `{"ok":false,"error":
"channel-table entry 0 carries command 34816, not 0 (music), 1 (effect) or 2 (timer effect)"}`. Pass
the raw 8 070-byte driver `sound_engine.bin` (sha256 `a2fec3450d6197f9c28cfdff5fefe72014156ed1933c00796eb3643531b62acc`,
region `0x367FC..0x38782`, base `0x00CB04`), not `guide/audio/rick_dangerous.sndh`.

## 1. What the tree hands you (taken on `445e52e8`)

| fact | value |
|---|---|
| the ported tracker | `src/TheST.Emulator/Analysis/Assets/SoundTracker.cs`: `SoundTrackerDriver.Read(bytes)` (tables, 29 channels, 9 songs, 20 effect records, 1 032-byte note streams, 6 envelopes), `TrackerEngine(driver)` with `Play(booking, replayFlag)` (`sound_play`, `0x000368BA`), `Tick()` (`sound_tick`, `0x000369F8`, one VBL = 20 ms), `RenderSong(driver, song, ticks)` (booking → `Play(_,1)` + N ticks, returns per-tick `TrackerRegisterWrite`s) |
| the bookings | music: channel entries 0–7 (params 0–3, 7, 4, 5, 6) and 27 (param 8); song→booking: `0→0, 1→1, 2→2, 3→3, 4→5, 5→6, 6→7, 7→4, 8→27`; **booking 5 is the title (song 4)**; effects: entries 9, 11–18, 20–26, 28 (params 1, 3–10, 12–18, 0); timer lanes: entries 8, 10, 19 (command 2, param 0, stream pointers `0x3FB72`, `0x418DE`, `0x42994`) |
| what `Tick()` does **not** port | the effect path's continuation. `Play` command 1 writes the effect record's initial channel (`SoundApplyChannel`, effect record = 13 bytes at `TrackerLayout.Effects`, `0x38012`) and sets mode 0; the re-stream of an effect is the **Timer A ISR** `sound_timer_isr` (`0x00036C0E`, 28 statements) stepping its stream through `sound_timer_psg_table` (`0x373B8`) — read `src/statements.c` of the body project for it and for `sound_apply_channel 0x37076`, `psg_mute 0x37114` |
| silence rule | `Play` command 1 returns no writes when `EngineMode == 1` or its high bit is set: an effect asked for while a song plays is silent (measured in the guide: shots were silent during the 16 s mission tune). Each clip rendered from a fresh engine keeps the game's own behaviour |
| the machine's PSG table | `src/TheST.Machine/Chips/Ym2149Volume.cs`: the measured 16-level × 3-voice table (Paulo Simoes) — use it for the sample scale instead of an invented amplitude |
| the WAV writer | `src/TheST.Emulator/Analysis/Sound/Wav.cs`: 16-bit signed PCM, canonical 44-byte header, stereo; `SoundRecord` (`sound-record` verb) boots the machine (`--rom roms/emutos-1.4/etos256uk.img --floppy <image> --frames N --from-frame F --rate 44100 --wav out.wav [--log f.json]`) and resamples the PSG blocks |
| the three clips already in the book | `guide/audio/`: `title-tune.mp3` 59.33 s / 475 262 B (song 5 = booking 5, 2 963 frames per the guide), `level-1-tune.mp3` 16.30 s / 131 073 B (song 0, 814 frames), `sound-effects.mp3` 8.05 s / 65 035 B (a montage of four effects cut from emulator recordings, `/opt/data/cache/scratch-guide/cut_audio.py`) — mono 64 kb/s MP3 |
| an emulator recording to compare against | `/opt/data/the-st-analysis/rick-dangerous/work/sound-record/boot-1200-1400.wav` (+ `boot-1200-1400.json`), 44.1 kHz stereo, 710 308 B |

## 2. The asks, in order

### A1 — render the songs, the effects and the timer lanes

Extend the tracker engine (or add a verb beside it) so every booking renders to register writes over
time:

1. **songs (9)** — `RenderSong` at 50 Hz ticks until the song ends; detect the end from the engine's
   state (streams end → replay flag 0 calls `psg_reset`, replay flag 1 restarts) and set the clip
   length from that measurement, not from a guessed number; title (booking 5, replay 1) renders one
   full loop.
2. **effects (17 effect bookings)** — port `sound_timer_isr` and its stream table so the effect's
   continuation is generated as the game does it, ticked at the Timer A rate the effect record sets;
   start from a fresh engine each time. If a faithful ISR port turns out to be out of reach, record
   the alternative tried and why, and still deliver the initial segment — but do not invent an
   envelope.
3. **timer lanes (3)** — the command-2 bookings (streams `0x3FB72`, `0x418DE`, `0x42994`): render
   what the game's Timer A ISR replays. Name them by their stream address and the call sites that
   ask for them (`sound_play` with id 8, 10, 19 in the body's `statements.c`).
4. **PSG synthesis** — a small YM2149 renderer in the analysis toolchain: per tick apply the tick's
   register writes, generate 882 samples at 44.1 kHz (20 ms) using `Ym2149Volume`'s table; mono
   output (the two channels of the chip are one speaker on this machine's mono output — state what
   was summed); write through `Wav.Write`. Deterministic: two renders of a booking byte-identical.

### A2 — the catalogue and the clips

A catalogue JSON committed beside the tooling or in the body project (say where): per booking —
id, kind (`song` / `effect` / `timer`), parameter, name from the code and the guide, loop or
one-shot, duration in ticks and seconds, call sites of `sound_play` with that constant id (function
name + address from `src/statements.c`); plus the 20 effect records with the 3 unreferenced noted.
Clips: one WAV (kept out of commit or kept small) and one MP3 mono 64 kb/s per booking, named
`audio/song-04-title.mp3`, `audio/effect-10-explosion.mp3`, `audio/timer-08.mp3` or similar (the
naming goes in the catalogue so #562 can place them).

**Order of landing:** tooling + catalogue first (this ticket, `the-st`); the clips are generated
into `guide/audio/` by #562's session or here if the guide worktree is free — say which in the
record.

### A3 — the witness

- 29 clips, one per booking; each non-silent (peak/RMS above zero, duration from the render).
- Song durations equal the engine's own end-of-song frame count; the title clip against the guide's
  measured 2 963 frames (59.3 s) and mission 1 against 814 frames (16.3 s) — a mismatch is the
  engine port's finding, report it.
- Cross-check two clips against `sound-record` captures of the machine playing the same song (the
  recording in `work/sound-record/`), comparing **duration, note onsets and the PSG register state**,
  not sample-exact identity: the machine's 250 kHz block and the renderer's 44.1 kHz grid differ.
- `check-assets` 111 and `check-sound-record` 33 stay green; a new harness row for the rendered
  booking count (9 + 17 + 3) and the non-silence check, with a negative proof (a booking with no
  writes makes the row red).

## 3. The bar to reproduce

- On `445e52e8`: `check-assets` **111**, `check-sound-record` **33** (measured 2026-12-26), 0 FAIL;
  the decode tables above.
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
   `sound_timer_isr` in the body `statements.c` before deciding the rendering path.
3. **The effect table is 20 records but only 17 are booked** (params 2, 11, 19 unreferenced) and
   the music bookings are not in song order (`song 4 → booking 5`, `song 7 → booking 4`,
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

## 5. Reading list

- Ticket **#561**; map **#549** Notes; sibling #562 (what the book will do with the clips).
- `src/TheST.Emulator/Analysis/Assets/SoundTracker.cs` (tables, `TrackerEngine`, `SoundApplyChannel`, `RenderSong`), `SoundTrackerPlayer.cs` (SNDH wrap).
- `src/TheST.Emulator/Analysis/Sound/SoundRecord.cs`, `Wav.cs`; `Assets/AssetsCli.cs` `AssetSndhDecode`.
- `src/TheST.Machine/Chips/Ym2149Volume.cs`, `Sound.cs` (the chip's blocks and register writes).
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` §6 (the sound engine and its tables as measured in S3).
- The book's chapter 13 (`guide/13-sound.md`) for what the reader has already been told (three clips, 2 963 and 814 frames, silence under a tune).
