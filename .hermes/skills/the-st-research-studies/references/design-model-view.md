# A study that must be drawn: design contract and synthetic view

Use when the study's subject is a physical subsystem the emulator must expose — a drive, a tape, a scanner, a
mechanical actuator — and the user asks to *see* it, not only read it. The study settles the evidence; this file is
the companion artifact and its acceptance test.

## The split

- The **machine** owns the mechanism and the bytes; it has no UI dependency.
- The **host** owns the window and the renderer; it pulls an immutable snapshot at frame boundaries.
- The **design contract** (`design/<subsystem>-model.md`) is the interface between them: state, snapshot, media map,
  write path, units, edge cases. It is not a second study and not an implementation.
- **The policy choices are the owner's, not the draft's**: the read/write capability split, the write-back policy
  (sector in place vs a raw write to a new file), the write-protect tab's semantics **and its persistence**, and the
  `MaxTrack` default versus a compatibility profile. State each in the plan with its effect on the read path, the
  write path and the view; a silent pick is rewritten.

## The state

Write the state as the mechanism, not as the image:

- the actuators and their limits (`Track`, `Side`, `HeadLoaded`, `MaxTrack`);
- the time state (`LastIndexTick`, `LastStepTick`, `MotorOnTick`, `SettlingUntil`);
- the gates (`WriteGate`, `EraseGate`, `WriteProtected`, `Present`); the **tab** is a media property the host can
  set or clear (`SetWriteProtected`), not the source file's read-only bit;
- the media version (one counter that invalidates the host's cache after a write).

`Ready` is a derived predicate over those fields, not a stored bit software can set. A **profile** record holds the
per-drive numbers (`MaxTrack`, erase delays, index jitter, write current) **and the two capability records** (`Read`,
`Write`), so a real-drive measurement can override the defaults without changing the mechanism.

## The track range — hardware, container, or policy

- Three different things carry a track count: the **medium/standard** (80 tracks per side), the **drive's own
  specification** (one class reaches 0–81: one step per pulse, and a step-in from 81 is ignored) and the
  **container or protection corpus** (an analyzer supporting 0–83, a 7-bit track field, a protected title recorded on
  82/83). The first two are hardware; the third is a **compatibility capability**.
- Default the profile to the documented drive (`MaxTrack = 81`). Raise it to the image's highest declared track only
  when the image declares one, and set a profile/media flag (`BeyondDocumentedDrive`) so the view can mark those
  annuli; a plain image stays at 81. `TrackCount` stays the medium's 80 and the extra track maps are sparse.
- Read and write are identical at 80–83 — the controller does not inspect the track number; only the profile gates.
- Never make a global larger range the default in the name of compatibility: the owner's "is this only an emulator
  convenience?" is answered by naming which of the three sources the number comes from.

## The two capabilities

The machine's **read** and **write** capabilities are separate records, not one profile flag. The copy protections
of a soft-sectored medium live on the asymmetry: the machine can read a track whose layout it cannot write.

- `ReadCapability`: the features the loader may present — long track, fuzzy/weak bits, no-flux area, half-track,
  duplicate IDs, bad CRC, deleted DAM, overlap, long sector. The byte map carries all but the half-track and a
  mid-track density change; those need the flux layer, so flag them and do not draw them as tracks.
- `WriteCapability` has two scopes: **standard** (Format / Write Sector) and **raw** (`Write Track`, arbitrary
  bytes). The ST can format 9/10, write a correct CRC and a deleted DAM, and write a sector across the index; the raw
  path can add 11 sectors, duplicate IDs, a bad CRC, a long sector and an overlap. Neither can make a fuzzy bit, a
  no-flux gap, a half-track, a long track or a deliberate density change. A **sector write on an existing long track**
  is allowed — `LongTrack` is about creating one. Keep the **format** and **sector** sub-cases apart: the formatter
  creates the layout (9/10; no 11/12/long), while a sector write on an existing 11/12/long track is allowed and is a
  local mixed rate.
- The view shows both as badges: read, write standard, write raw, not writable. A write outside the command's set is
  refused, not silently normalised.

## The snapshot and the media map

- The **snapshot** is small, immutable and sampled at a frame boundary: tick, present, write-protected, motor, ready,
  track, side, head loaded, angle, rpm, gates, activity, byte position, track length, sector under the head, last
  index/step ticks, media version.
- The **media map** is a versioned block stream per track: gap, sync, ID, data, CRC, **splice**, **unknown**, with
  flags for fuzzy/CRC/RNF/deleted, a **`ByteTicks` per block** for a mixed-rate track, and a provenance marker
  (as-dumped vs synthesised). It is the truth; a sector list is a cache.
- The host's **media descriptor** carries `MaxTrack` and `BeyondDocumentedDrive` beside the write-protect flag, so the
  renderer can draw the optional annuli; `TrackCount` stays the medium's 80 and the snapshot stays small.
- Units are the machine's: ticks, bytes, millimetres, rpm. The host scales; the machine does not know pixels.
- Invariants: no live reads, no host callbacks, one snapshot per frame, one cache entry per `(track, side, version)`.
  A write invalidates one track, not the disk.

## Time

The angle and byte position are arithmetic on the index:

```
AngleTurns  = (now - LastIndexTick) / RevolutionTicks
BytePosition = (now - LastIndexTick) * TrackLength / RevolutionTicks
```

Use a 64-bit product or a fractional accumulator; a 32-bit product overflows on a long track. Wake at the **index**
and at the mechanical deadlines (motor ready, seek complete, write/erase edges) — never per byte for the view. The
controller's byte clock owns the byte cadence; the view is a projection.

Keep the index **nominal** unless a measured profile exists: the drive's period window moves the controller's timeout,
not the bytes (the data is self-clocked), while a `Write Track`'s tail between indexes varies with the period and the
burst. Jitter is a fidelity note, not a read-path requirement.

## The write path

The design contract must say more than "bytes are written":

- the **window** in bytes (start, end, sector, start/end tick), and that the ID is **not** rewritten;
- the **splice** at the window edges, and the bytes the model cannot know (mark `Unknown`, do not invent data);
- the **erase gate** as a trim flag with its delays, not as a zero-fill of the track;
- the **write-protect** check before any byte changes; the tab is a media property the end user can set or clear
  (`SetWriteProtected`), not the source file's read-only bit; a read-only file is a separate host failure. The tab
  persists in a tiny **`<image>.wpt` sidecar** — one line (`protected`/`writable`), read on mount, missing means
  writable, written atomically on set/clear, and session-only when the directory is read-only. A **sidecar** is a
  companion file for metadata the image format has no field for: not the image, ignored by other emulators, and the
  new `.stx` a raw write creates gets its own `<new>.wpt` while the original's is untouched;
- the **media-version** bump and the **write-back rule**: a **sector** write is in place on the source, as the disk; a
  **raw** `Write Track` (including a `Format`) is **copy-on-write** — a new `.stx`/`.stt` is created, the mount
  switches to it, and the **original source is unmodified**. A `.st`/`.msa`/`.dim` source has no track image, so the
  raw write **auto-converts** to a new `.stx`; it is not refused and the raw bytes are not dropped. The host names the
  new file (`<stem>.stx`, a numbered suffix if taken) and the model never overwrites an original. A per-format
  `IMediaStore` returns a `WriteBackResult` (`InPlace`/`NewFile`/`Refused`); `Flush` on eject/exit. A write clears the
  fuzzy mask in its range; a whole-track write normalises the **new** file's long track to the controller's
  bytes-per-revolution; a sector write on a long track is a local mixed rate.

Separate **exact** from **nominal** in a fidelity table: byte ranges, sector phases and the block map are exact; the
spin-up curve, actuator dynamics, erase current and analogue residue are nominal or absent. The visual must not draw
what the model does not have.

## The view

A view that answers *where is the head, what is under it, what is the drive doing?* has four parts:

1. **Disk face** — tracks at their real radii, the selected side, the head at its radius, the index, the sector arcs,
   the hub/shutter/tab/HD hole. Do not draw side 1 under side 0; the two heads are offset.
2. **Track strip** — the block stream across the track length, the head's byte, the write window.
3. **Sector zoom** — the current sector's gap/sync/ID/data/CRC/gap blocks, the head byte, the write window and its
   splice edges. This is the view that makes a write legible.
4. **Timeline** — index pulses, motor, seek, read/write, write gate, erase, splice, with a short rolling window.

Add a status panel with the snapshot's fields and the provenance. Colour or icon the difference between as-dumped and
synthesised blocks, from-image and recomputed status, present and absent fuzzy masks.

## The synthetic mock

- Generate the data from the same constants as the study; label it **synthetic, not the emulator** and name the
  contract it exercises.
- Use a visible slow-motion factor for rotation and a larger one for the write, and say both. If the disk keeps
  spinning during the write, the write window drifts away from the head; **freeze the timeline during the write** (or
  scale both by the same factor) and snap the head to the window's start. A mock whose write arc and zoom window
  disagree is worse than no mock.
- Show the window even when idle (dashed, labelled) and make it live when writing; show the erase band and the splice
  hatch; keep the sector under the head highlighted so the labels are secondary.
- Drive the controls that prove the contract: seek slider, side toggle, write-protect toggle, write button, pause. Test
  the write to completion and the media-version bump, then the side/track change.
- Show the two **capability badges** (read / write standard / write raw / not writable) and the **source state**: a
  sector write labels the source dirty; a raw write labels the new file and the original clean; a write-protect toggle
  refuses both. The write-back is part of the contract, not a side effect. Show the tab's sidecar name
  (`game.stx.wpt`) and a `MaxTrack`/`BeyondDocumentedDrive` note beside the checkbox; a toggle updates both the
  snapshot and the label.
- If the browser harness refuses `file://`, serve the directory over localhost (`python3 -m http.server`) and open the
  `http://127.0.0.1:<port>/...` URL; a browser `file://` refusal is a harness fact, not a reason to rewrite the mock.
- Drive the mock's clock from a `setInterval` (~50 ms), not `requestAnimationFrame`, when the review runs in a
  headless or background tab: rAF is paused there and the write never completes. Deliver it to the chat with the
  desktop preview directive on its own line (`::preview{file="..."}`); the local file is enough, the localhost
  server is only for the browser harness.
- Review the rendered frame with vision and the DOM: sector count, head position, window alignment, status values. A
  screenshot that looks right but whose DOM says the window is elsewhere is a bug.

## The code sketch

A design sketch is code the owner will review. Before writing it, **grep the tree for the seam types it names**: a
plausible `IClock`/`IMedia` pair that the engine does not have forces the implementer to invent a second time domain.
Pass the existing `long now` and the concrete media type; the write-back is a per-format `IMediaStore`, not an
`IClock` or a second time domain. Keep the snapshot a `readonly record struct` and the media an immutable map. Then
compile the sketch mentally against the namespace and the chip's existing constructor shape.

## Acceptance

1. The controller reads back what the write path wrote; the ID is unchanged.
2. The snapshot's byte position equals the controller's byte position at the same tick.
3. The block map and the image's bytes agree; a long track uses its own length.
4. The view's radius/angle match the formulas at the outer, middle and inner tracks.
5. `NoDisk` and `DiskWithoutImage` are distinguishable; a blank disk rotates and times out, an empty drive neither
   rotates nor emits an index, and TOS's timeout ends the poll — no synthetic index.
6. A write-protected disk refuses both write paths and leaves the media version unchanged; the tab is user-settable;
   a read-only source file is a separate host failure, not the tab.
7. A sector write round-trips through the source in place; a raw write creates a new file and leaves the original
   unmodified; a `.st`/`.msa`/`.dim` source auto-converts to a new `.stx`; a write clears the fuzzy mask in its range.
8. The badges name the read/write asymmetry; a write outside the command's set is refused, not silently normalised.
9. The profile starts at the documented `MaxTrack` (81); an image that declares a track 82/83 raises it to 83 with
   `BeyondDocumentedDrive` and the view marks the extra annuli, while a plain image stays at 81 and `TrackCount`
   stays 80.
10. The write-protect tab survives a remount through `<image>.wpt`; a missing sidecar means writable; a read-only
    directory falls back to the session; a raw write's new `.stx` starts with its own sidecar.
