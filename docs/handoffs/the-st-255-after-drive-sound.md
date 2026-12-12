# `#255` — the drives' own noise: four samples, played when the mechanics move

**Branch `255-drive-sound`, one commit off `935c092`** (the merge of `#233`), for the owner's ask of
2026-12-12 in that session's chat: *"play drive sound samples … disk insert, disk eject, motor on, head
movement"*. Gate `scripts/validate.sh` — stamp **`runs/<STAMP>`** — every row green but G8, which is this
box's reading (§5). **The machine did not move**: the branch is off the merge of `#233`, whose own boot read
`a92b5f47…` / `53ce4ce5…`, desktop 789, `pops_per_frame` 37 648.3 — `main`'s blessed pair, and this slice
adds no source under `src/TheST.Machine`.

## 1. The commit, and what it was allowed

| commit | what moved |
|---|---|
| `590929c` | `Host/DriveMotion.cs`; `FrameSurface.Drive0/1` and `MachineHost.Tick`'s two snapshots; `Audio/DriveSoundDetector.cs`; the seam's `drive-sound` message; the pump's detector and send; `ui/drive-sound.js`, `ui/main.js`'s case and the volume hook; `ui/drive/`'s four WAVs; `check-drive-sound` and its `validate.sh` step; `NOTICE`; `design/host-layer.md` §7.1 |

## 2. The ask, and the witness that grades it

| the ask | what landed | the witness |
|---|---|---|
| a disk going in and coming out | `present`'s two edges → `insert` / `eject` | `check-drive-sound` row 2; and live: `disk-insert` → the page started the **0.204 s** click, `disk-eject` → the same click at **rate 0.85** |
| the motor | `MotorOn`'s two edges → `motor-on` / `motor-off`; the page plays the 0.493 s startup and loops the 0.228 s spin while it turns | `check-drive-sound` row 2; and live: a `reset` with a disk in → `motor-on`, the page starting **0.493 s** then **0.228 s looped**; TOS's own motor timeout → `motor-off`, the loop stopped |
| the head's movement | a track change → `step` for one, `seek(tracks)` for more — the reference's `STEP`/`SEEK` split | `check-drive-sound` rows 2–3: a step of one, a seek of fourteen, and a track change with the motor off silent |
| the seam's shape | text `drive-sound` after the frame, `{drive, kind, tracks}` | `check-drive-sound` row 5: round-tripped, and re-encoded to the bytes it came from |
| one slider | the page's drive gain follows `volume`, a 0.6 ceiling; the machine's gain stays the Emulator's | the page's `setVolume` on the slider; `volume 0` is silence for both |

## 3. The licence, which code could not settle

The four WAVs are Steem SSE's (`3rdparty/DriveSound`, sampled by "Stefan jL"). Steem SSE is GPLv3, this
repo is Apache-2.0, so they are shipped **as they are, under the GPLv3**, in their own directory with a
`NOTICE` entry that says which licence governs them — the same arrangement the repo already has with
EmuTOS's GPL images (aggregated, not relicensed). **The owner approved it on 2026-12-12, in the session's
own words: "ok with your call for steem's sound samples. and ok for the single source slider."** So the
GPLv3 samples stay and the drives keep following the machine's one volume; the alternative — synthesizing
the four sounds in the Emulator, no third-party audio — is one file and no API change, and it is a
*decision to make*, not a defect to fix.

## 4. What was found beside it

- **Each connection gets its own events, and the transcript shows it twice.** Two sockets in one page (the
  page's and a witness) each carry a `drive-sound` message for the same insert, because the detector is per
  connection like the resampler — the page plays its own copy once; a second page would play its own.
- **TOS keeps the spindle turning while it is polling**, so a disk inserted into a running desktop makes
  `insert` and later `motor-off` (its timeout), and a `reset` is what produces a fresh `motor-on`. That is
  the guest's behaviour, not the host's: the events follow the drive's own state fields.
- **A blank disk never leaves track 0**, so `seek` has no live witness here; the model, its distance and the
  page's handler are the harness's, and a guest that seeks is a machine ticket.
- **The samples are served from `ui/drive/`** and the build copies the directory beside the binary (the same
  glob as `ui/`), which is what let the page decode them in the live run.

## 5. The bar

```
scripts/validate.sh — stamp runs/<STAMP>
   drive-sound 7    audio 22    resampler 9    host-loop 24   seam 13
   frame-rgba 11    frame-rect 11  view 90     input-view 45  input-post 33
   sound 112        reset 25    spool 29    disk 57    layers 16
   G8: this box's reading — see the stamped run
```

`check-audio`'s 22, `check-resampler`'s 9 and every host count are unmoved: this slice adds one row and no
machine source. The page's audio path is unchanged (`check-audio` still grades the ring) and the new gain
node is the page's own, at 0.6 of the slider.

## 6. Not here

- **A `seek` heard live** (§4): needs a guest that moves the head more than one track.
- **A dedicated insert/eject sample**: Steem has none, so both are the click (the eject at 0.85); one file
  and one line if the owner wants a clunk.
- **A separate drive volume**: today the drives follow the machine's slider; a second control is a page
  change and a design row.
