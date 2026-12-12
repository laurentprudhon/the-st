# `#233` — V1 sound: the page's ring, and what it costs

**Executed and closed.** Branch `233-sound`, five commits off `a0ee474`: the Emulator's sound seam, the
host's wire and pump, the page, the harness row and the design's rows — then the record
(`the-st-233-after-sound.md`). This file is the brief rewritten as the closing state; its readings were
re-taken on `0258cc2` and again on the merged tree `7c76a4a`, and the gate below is that commit's.

```
scripts/validate.sh — PASS but G8 — stamp runs/20261212T113730Z (the branch before the merge)
   build      Debug 0 warnings 0 errors, Release 0 warnings 0 errors
   audio      22    resampler  9    host-loop 24    seam 13    frame-rgba 11    frame-rect 11
   view       90    input-view 45   input-post 33   sound 112  reset 25         layers 16
   spool      29    disk 57        host-reset 21   controllers 61   resolver 78
   the merged tree (7c76a4a, origin/main's #234 and #238 in): every row above re-read green
   boot --frames 1400 (Debug), merged: digest a92b5f47… / stream 53ce4ce5…, desktop 789, pops 37 648.3
        — byte-identical to origin/main alone on the same command (#238 moved the folds, blessed)
   G8         on this box's bar: 6.86 / 7.04 / 7.07 ms of a 7.00 ms budget — the owner's to read
```

## 1. What the tree hands you

| mechanism | where it lives | what grades it |
|---|---|---|
| the frame message, **version 2** | `Host/FrameWire.cs`: `pcmCount` (u32, output samples) at byte 38, `HeaderBytes` 42, the PCM after the rectangles and the payload; `pcmCount = 0` is a real state, and a still screen is a message with no rectangle and a full PCM | `check-audio` group 4; `check-seam`'s recorded frame now carries the PCM (13 rows) |
| the ring's rule | `Audio/PcmRing.cs`: `Depth(rate) = rate/50 + 128` (1 088 / 1 010 output samples), a starved quantum is zeros plus one underrun, a full ring drops its oldest and counts the overrun | `check-audio` groups 1–3 |
| the resampler | `Audio/BlockResampler.cs`: `Gain` (0…1, applied where a sample enters the ring), `Take` (the bulk read), and the **boundary sample** `Push` interpolates between two blocks | `check-audio` groups 5–7; `check-resampler`'s 9 rows |
| the block rides with its picture | `Host/FrameMailbox.cs` (`FrameSurface.BlockEntries`, `StageBlock`, a second pair of buffers, one `TryTake` for both halves), `MachineHost.Tick`'s `NamesSameFrame` gate | `check-host-loop`'s 24 rows, unmoved |
| one session and one resampler per connection | `SeamSession` built in `Program.cs`'s `/seam` handler; the pump builds `BlockResampler` at `session.AudioRate` and re-creates it when the page re-hellos | `check-audio` group 7; `check-seam` 13 |
| the page's sound | `ui/audio-worklet.js` (the ring, its own counters, its stats every 32 quanta), `ui/main.js` (§the sound: the gesture, the re-hello, `feedAudio` before the blit), `ui/index.html`'s `#status-audio` | the design's §7; the browser witness in the record |
| the design's rows | `design/host-layer.md` §3.1 (version 2), §4 (the mailbox's block, the session per connection), §7 (the five rules), §8 (the status field) | — |

## 2. The residue that is not this ticket's

- **the owner's ears** — `#235` (M1): a tone in pitch for a minute, and the slider scaling it, on his
  machine. Everything headless is green; this is the half of the gate no session can take.
- **the IKBD's key click** — a machine ticket, unfiled: `git grep -i click src/TheST.Machine` answers
  nothing, so an idle desktop's PCM is zeros and the PSG's *audible* path needs a guest that plays sound.
- **a per-connection mailbox** — V2, if pages are ever plural: the frame hand-off is one slot for the
  process, so a second page sees a fraction of the frames (record §4.5). V1 is one page per process.
- **the disks landed** — `#234` (the spool, the upload, the two selectors) was merged into `origin/main`
  while this ticket was in flight and is in this branch's merge (`7c76a4a`); `disk-insert`/`disk-eject` no
  longer refuse, and `check-spool` 29 / `check-disk` 57 grade them on the merged tree.

## 3. The traps this ticket paid for

1. **`BlockResampler.Take` returns samples, not words.** A span built with the sample count carried half a
   frame — the live page read `pcm 442` where 44 100 Hz means 884 — and no harness row could see it,
   because the pump is the shell's. Multiply by `ChannelCount`; the browser's first message is the witness.
2. **The phase clamp at a block boundary costs a half-sample a frame** — 108 samples a minute at 48 000 Hz,
   which starves the page's ring while every arithmetic row stays green. `check-audio`'s minute is the row
   that sees it; the boundary sample is the fix.
3. **A still screen with sound must still send a message.** The encoder answers `null` only when both
   halves are empty; otherwise an idle desktop would stop the sound.
4. **The page posts its PCM before the blit.** The ring is the page's one deadline, and `putImageData` of
   a full raster is milliseconds it would spend starving.
5. **The gate's `TMPDIR` must exist before it starts, and a failed MSBuild leaves a server pointed at the
   old one.** Two gate runs read `Debug build failed … 0.00 s` for that reason alone; `dotnet build-server
   shutdown` before the re-run, or the build rows red on a tree that compiles.

**Next: the sound of the drives** (the ticket the owner asked for on 2026-12-12: samples played at insert,
eject, motor on and a head step — the record's §9 names the shape), with `#235` (M1 — the owner's look) the
row only he can grade. **The owner picks.**
