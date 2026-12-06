> **EXECUTED — #161 is CLOSED** (2026-12-06)
>
> Landed by **`361d507`** (the snapshot) and **`c433f65`** (the raster half), rebased three times while
> `main` moved — onto `1c4c95c` (#163's bus wires), `87867b1` (#154's owner-blessed pair) and `906da9b`
> (#172/#164's CPU scripts), no conflict on any of them: `src/TheST.Emulator/View/FrameSnapshot.cs`
> (the picture and the block as one value, each half a copy of the chip's committed state with its own first
> tick and count), the two committed copies in the chips (`Video.Frame` at the last group of the last active
> line, `Sound.Block` at the frame boundary), the requester's date made `Math.Min(_nextSample, _blockStart +
> Ticks.Frame)` — a *sounding* chip had never armed the frame boundary and published up to a sample late —
> and `check-view`'s new rows (**66 → 76**: the frame's nine, and the raster mirror). `check-sound` keeps its **107**, now reading the published
> block; the decode, the port-A drives and D2 were already green and are quoted, not re-wired.
>
> **Gate `runs/20261206T140151Z`, exit 0**, 0 `FAIL` lines, on the tree pushed to `main` — every row green,
> `sound: 107`, `view: 76`, `bus: 17` (#163's row, green in this tree too), the boot to the desktop at 787,
> G8 `frame_mean_ms=6.23` of `frame_budget_ms=6.66` (`frame_mean_on_desktop_ms=6.60`, `frame_n=936`, 39 077.2
> pops a frame, 2.49 a bus cycle). **The pair is main's own**: `digest_sha256=abaa6970…`,
> `stream_sha256=781ad6cc…`, instructions 6 203 508, bus 14 730 751 — `scripts/cpu-shape-check.sh`'s bar after
> #154's 2026-12-06 bless, not a re-cut by this landing. Two points prove the landing moved nothing: on the
> pre-#154 `main` (`1c4c95c`) this same tree read `0eb8eb6f…` / `39b7a60b…` with 6 203 510 / 14 730 748 — the
> bless of the day — and on the pushed tree it reads #154's pair with #154's counts. Both are `main`'s numbers.
> The gate's stdout is saved in the run directory (`validate.log`) so its rows can be re-read, not retyped.
> (Runs `20261206T081623Z`, `20261206T132008Z`, `20261206T133000Z` and `20261206T135209Z` are the same
> measurement on earlier `main`s — the host rebooted mid-run of one attempt, `main` moved three times, and the
> raster row arrived after the third; this stamp is the tree `main` carries.)
>
> **The brief's premise 2 was half wrong, and it is the session's finding**: the design's "one frame
> snapshot" holds for 148 frames and then the grids part. A frame is the GSTMCU's vertical-sync period in the
> silicon — 313 lines = 641 024 ticks = 20.032 ms, 49.92 Hz (`research/gstmcu-silicon-implementation.md`
> §5.3) — and ADR 0001's 640 000-tick block frame is the idealisation, so the picture trails one frame per 626
> (128.2 s) and only **227 of those 626** host boundaries meet a whole raster. Measured in `check-view`'s last row, filed
> as **#173** with the three routes (the two that fix it move every line payload and the boot pair — the
> owner's re-bless), and dated in `design/sound-path.md` §2.3 and `design/video.md` §9. The witness decision
> the brief asked for is stated there too: the `check-sound` rows are the mix's witness; no Sound trace, no
> second producer, no per-entry record.
>
> The record is #161's closure comment; the map's closing line and closure are on #156; #12 carries what the
> host layer inherits. Successor: none — this was the map's last ticket.

# the-st — next: #161, the wiring and the gate (the sound map's last ticket)

**Repo**: `/opt/data/the-st-wt/161-wiring` — branch from `origin/main` **after #160 merged**; `git
worktree list` first (a `161-*` tree may already exist). The ticket is **#161**, `wayfinder:task` on map
**#156**, and it is the map's last one: closing it closes the map.
**Session type**: a build (autonomous), one sitting — one projection, one check, one gate run.

## 0. Paste-ready kickoff prompt

```
#161 —
Work the-st's sound build, the map's last ticket: the wiring and the gate,
https://github.com/laurentprudhon/the-st/issues/161, on map #156.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 161 --add-assignee @me
git worktree add /opt/data/the-st-wt/161-wiring -b 161-wiring origin/main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: design/sound-path.md §2 and §6 (the frame contract and the run grain), §6.4 and §8.3 (the
block as built and the pair its frame wake moves), docs/adr/0018-sound-commits-a-stereo-block.md,
src/TheST.Emulator/View/ (DriveViewProjection is the pattern), src/TheST.Machine/Chips/Sound.cs (the
block's six accessors), and the #160 records.

Deliverable: the Emulator's frame snapshot — the screen and the block as one value with the block's
first tick and its count — plus the rows that hold it (the seam's alignment row), the witness decision
stated, and scripts/validate.sh PASS on the pushed tree. The fold pair was blessed in 87ba3f1 (#171,
closed) — do not re-cut it.
```

## 1. What #160 landed, and what #161 inherits

- **The block is Sound's state**: `Sound.Block` (`ReadOnlySpan<short>`, 16-bit signed stereo interleaved
  L/R), `BlockFirstTick` (the last *completed* frame's first machine tick, −1 before the first frame
  ends), `BlockCount` (5 000 at 50 Hz, 0 before the first), `BlockCompletions`, `BlockEntriesFilled`
  (the frame under construction) and `ChannelGain(channel)` (the Q16 volume×fader the mix applied).
  5 000 entries, 20 000 bytes, one entry a 128-tick step; filled inside `AdvanceTo`, published when the
  frame's last entry lands; the frame boundary is the coroutine's fourth event, so a silent, stopped
  chip still turns the block over.
- **The mix's numbers** (design §6.4, limitations P10/P11): one PSG level 512, one DAC byte 256, the
  DMA at 3/4 and negated (Hatari's T3 — a model choice, F4); master + fader in dB with the −1.0 dB
  absolute; the tone as Hatari's two first-order shelves at the 6.8 nF inflection corners (142.6 Hz,
  10 176.1 Hz) in Q16, bypassed at code 6.
- **`check-sound` holds 107 rows** (78 → 107 in #160). Two defects fell out of the mix and are fixed in
  `Sound.cs`: `ChannelHigh`'s polarity (`ToneEnabled || high` held every enabled channel high) and the
  left/right fader pairing (the block's left channel read the *right* fader).
- **The pair**: `run.stream` is byte-identical (`39b7a60b…`), `run.digest` moved `d96821e9…` →
  39b7a60b…`, every count identical (instructions 6 203 510, desktop 787, bus 14 730 748, pops
  39 077.2). The cause is isolated: only the chip's frame wake, one empty batch a frame. **The owner
  blessed it and the bar is re-cut** (`87ba3f1`, #171 closed): `EXPECT_DIGEST` / `EXPECT_STREAM` are
  `0eb8eb6f…` / `39b7a60b…`, and the shape check's `folds` row is green on that tip — do not re-cut it
  again unless a row moves.

## 2. The ticket's own premises, measured (2026-12-05)

| the body says | the tree says |
|---|---|
| the decode: `$FF8800`/`$FF8802`, `$FF8920`/`$FF8921`, `$FF8922`/`$FF8924` reach Sound | **already done** (#157/#158/#159, `SystemControlUnit.Sound.cs`); nothing to build, and `check-sound` already reads each — assert it once more if you like, do not re-wire |
| the PSG port A bits drive the disk selects | **already done** (#157): `Disk` reads `Sound.PortA`; `check-sound`'s port rows assert `IOA1`/`IOA0` selecting drive 0 |
| the Emulator publishes screen + block as one frame snapshot | **not built**: there is no frame-snapshot type anywhere; `Video.ColourScreen` is read only by the harness's `check-video`. This is the ticket's real work |
| D2 and every `check-sound` row green in Debug and Release | D2 and the 107 rows are green in Debug; the chip rows are `#if DEBUG` by design, so Release carries none of them |
| the witness is on `main` with the re-bless protocol | the SCU's and MFP's witnesses exist (#132); a per-wake **Sound** trace is not built, and the block's own rows recompute every number — decide which you keep and say so |
| G8 within the 11 ms budget | **stale twice over**: the bar is **6.66 ms** (#167, 3 × realtime), and #160's gate read 6.04 ms mean (6.39 on the desktop) |

## 3. Sliced by instrument

1. **The frame snapshot** — one value carrying the screen, the block, the block's first tick and its
   count, in `src/TheST.Emulator/View/` on `DriveViewProjection`'s pattern: the host reads the
   Emulator's types and no `TheST.Machine` type crosses that surface (ADR 0016 §2). A projection that
   *copies* (the block is overwritten next frame) or that hands out the machine's span is the decision
   to write down.
2. **The alignment row** — the design's own seam test: the block's stamp is the frame's first tick and
   the screen's `FrameCompletions` names the same frames; one row, two instruments, in `check-view`'s
   file (or its successor).
3. **The witness** — state the decision: the block's `check-sound` rows *are* the mix's witness (each
   recomputes its number from the design), or add a scripted Sound trace under #132's protocol. Do not
   add a second producer of the mix, and do not add a per-entry record.
4. **The gate** — `scripts/validate.sh` on the tree you push; quote `run.state`'s fields
   (`frame_mean_ms`, `frame_n`, `digest_sha256`, `pops_per_frame`); the fold row is #171's, blessed.

## 4. Traps this ticket inherits

- **The block fills at wakes, not continuously.** A silent chip fills its 5 000 entries in one run at
  the frame boundary (`BlockEntriesFilled` is 0 just past it); a sounding one fills as the sample clock
  wakes it. A snapshot taken "between frames" reads the last **published** block, and a view that reads
  the buffer mid-fill publishes half a frame.
- **`BlockFirstTick` is −1 and `BlockCount` 0 until the first frame ends**: a view built before a frame
  has run must say "no frame yet", never publish a zero-length block.
- **The host's resampling is #12's.** The block stops at the digital boundary — no device, no
  sample-and-hold, no resampler inside the Emulator's view (ADR 0018).
- **The digest movement is the frame wake and it was blessed (#171, `87ba3f1`).** If a later change
  moves it, quote both shas and every count and ask — the re-cut is the owner's alone.
- **A check that reads `Sound.Block` mid-run reads the frame under construction** — read it after
  `Engine.Run` has passed a boundary.
- **`check-sound` is Debug-only**; a row added to it is invisible to Release, so anything the Release
  path must hold belongs in the Emulator's own check.

## 5. Definition of done

1. The Emulator's frame snapshot exists with its rows green (`check-view`'s count stated: 66 → N).
2. The alignment row: the block's stamp and the screen's frame agree.
3. `scripts/validate.sh` PASS on the pushed tree (or every row green except G8, with the parent series
   and the `loadavg` posted).
4. The record as #157–#160 did it: the check's lines from `runs/<stamp>/`, the comment, close, the
   map's closing line on #156 (and the map closed), and this brief stamped.
