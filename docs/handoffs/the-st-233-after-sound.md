# `#233` — the page's ring: the sound rides with its picture, and a minute holds its pitch

**Branch `233-sound`, five commits besides this record, off `a0ee474`** (the merge of `#239` plus the
brief): the Emulator's sound seam, the host's wire and pump, the page, the harness row, the design's rows.
Gate `scripts/validate.sh` on `0258cc2`, which only this record and its brief follow — stamp
**`runs/20261212T113730Z`** — **green on every row the ticket owns**: 22 assertions of `check-audio`, and 9 / 24 / 13 / 11 / 11 / 90 / 45 / 33 / 112 / 25 / 16
unmoved beside it (§7). **Its one red is G8**, which is a reading of this box and not of the ticket (§4.4).
**The machine did not move — and on the merged tree it is `main`'s machine, to the byte.** On this branch's
own base (`a0ee474`) `boot --frames 1400` read `a61f107a…` / `17fb76c0…`, desktop 786, 37 646.5 — that
tree's pair. `#234` (disks) and `#238` (the IKBD's reset window, whose bless moved both folds) landed while
this ticket was in flight, so the branch was merged with `origin/main` before landing
(`7c76a4a`): the **merged tree reads `a92b5f47…` / `53ce4ce5…`, desktop 789, `pops_per_frame` 37 648.3,
26 427 560 batches — byte-identical to `origin/main` alone on the same command**, which is `#238`'s
movement and none of this ticket's (§4.6).

## 1. The commits, and what each was allowed

| commit | what moved |
|---|---|
| `c099e3c` | `Audio/PcmRing.cs` (the ring's rule), `BlockResampler`'s `Gain` and `Take`, and the boundary sample its `Push` now interpolates |
| `5ed93a7` | the mailbox's second half (`FrameSurface.BlockEntries`, `StageBlock`, `TryTake` for both), `Tick`'s `NamesSameFrame` gate, the frame message's version 2 (`pcmCount` at 38), one `SeamSession` per connection, and the pump's resampler and gain |
| `339e806` | the page: `ui/audio-worklet.js`, the PCM off the wire before the blit, the gesture's `AudioContext`, the re-hello, the status bar's field |
| `4813802` | `check-audio` (22 assertions, seven groups), its `Program.cs` row and its `validate.sh` step, and the two call sites the mailbox's new half moved |
| `0258cc2` | `design/host-layer.md` §3.1 (version 2), §4 (the mailbox's block, the session per connection), §7 (the five rules), §8 (the status field) |

## 2. The brief's asks, each with the witness that grades it

| the ask | what landed | the witness |
|---|---|---|
| §2.1 the ring's depth and the underrun policy | `PcmRing`: `Depth(rate) = rate/50 + 128` — **1 088** at 48 000, **1 010** at 44 100 — in output samples; a starved quantum is zeros plus one underrun; a full ring drops its oldest and counts the overrun | `check-audio` groups 1–3: both depths and the 126-sample margin a 20.032 ms frame leaves; three starved quanta are 3 underruns and 768 zeros; 3 000 pushes never pass 1 088, and pushed = played + pending + dropped |
| §2.2 the PCM on the frame message | version 2: `pcmCount` (u32, output samples) at 38, `HeaderBytes` 42, `2 × pcmCount` 16-bit words after the rectangles and the payload; `pcmCount = 0` a real state; a still screen is **no rectangle and a full PCM** | `check-audio` group 4: both states round-trip (306 B and 3 890 B), a v1 header is refused naming its version; the live page's own socket carried `version 2, rects 0, pcm 961, bytes 3 886` on an idle desktop (§3) |
| §2.3 one resampler per connection, at that connection's rate | one `SeamSession` per connection, the pump builds its `BlockResampler` at `session.AudioRate` and re-creates it when the rate changes; §4 of the design carries the decision and what stays the process's | `check-audio` group 7: two resamplers, one block, 5.6689 and 5.2083 entries a sample, 884 and 962 samples; and the live page: 48 000 → 962/961 a frame, then the gesture's 44 100 → 884/883, the server printing `the page is at 44100 Hz — the resampler is this connection's` |
| §2.4 the master gain on the sample path | `BlockResampler.Gain` (0…1, identity by default, clamped), applied in `Write` as a sample enters the ring, fed from `CommandSet.Volume` a frame by the pump | `check-audio` group 5: 100 is the block's own 8 000s, 50 is 4 000 ± 1, 0 is silence; `check-sound`'s 112 rows unmoved |
| §2.5 the page's ring | `ui/audio-worklet.js` (depth from its own `sampleRate`, zeros and a count on starvation, oldest dropped on overflow, its reading posted every 32 quanta); the PCM posted as a transferable `Int16Array` before the blit; the context at the first gesture at its own rate, re-helloing; `audio N underrun(s) · ring N/1 088` in the status bar | the live page (§3): the worklet received 199 frames and played 170 352 samples, its counts closing exactly (`pushed = played + ring + dropped`), the status bar drawing `N/1010` at its own 44 100 Hz |
| §2.6 the rows | `check-audio`, 22 assertions in seven groups, beside `check-resampler` in `validate.sh` | the gate's own line (§7) |

## 3. The proofs, quoted

```
layers: 16 assertions, no edge up     view: 90      input-view: 45     geometry: 28
host-loop: 24    seam: 13    frame-rgba: 11    frame-rect: 11
resampler: 9     audio: 22   ← the added row
sound: 112       reset: 25   input-post: 33    resolver: 78    controllers: 61
boot --frames 1400 (Debug): digest a61f107a… / stream 17fb76c0…, desktop 786, pops_per_frame 37 646.5
```

**The ticket's sharpest witness is the minute.** `check-audio`'s last group pushes 3 000 colour blocks
through the resampler at the machine's own period and reads the *device's* count against what was
produced: **2 884 608 samples produced and 2 884 608 consumed at 48 000 Hz** (the worst disagreement over
the whole minute: 1 sample), and **2 650 234 / 2 650 233 at 44 100**; a 1 kHz square (a 125-entry half
period on the block's 250 kHz grid) comes out at **48.0004 and 44.1004 samples a period** — 999.99 Hz
after sixty seconds of machine time. That is the drift half of the gate; the pitch half is the owner's
ears (§8).

**The page, driven against the Release shell** (`etos256uk.img`, port 8095, a headless Chrome whose
context ran at 44 100 Hz). The wire, read from the page's own socket: `{"bytes":958138,"version":2,
"rects":1,"pcm":962}` for a full frame, then `{"bytes":3886,"rects":0,"payload":0,"pcm":961}` for every
idle desktop frame — **42 + 961 × 4 = 3 886 bytes of sound and no picture**. The gesture created the
context at 44 100, the page re-helloed, the server answered with 884/883 a frame, and the worklet reported
`received 199, rejected 0, played 170 352, pushed 175 799, ring 741, dropped 4 706, depth 1 010` — the
three terms closing on the fourth exactly. A warm `reset` from the command bar then rebooted the guest
(`EmuTOS Version 1.4` on the screen) while the frames kept arriving with their PCM and the ring kept
playing: **the sound survives a reset**, which is `#239`'s warm reset seen from the page.

The desktop is silent, so those words are zeros: **this is not a tone.** The machine has no key click
(`git grep -i click src/TheST.Machine` answers nothing), and a guest that plays sound is a machine ticket.
The transport of non-zero samples is `check-audio`'s arithmetic (§2's fourth and fifth groups) and the
listening row is the owner's.

## 4. The deviations, and where the brief was wrong about the tree

### 4.1 The PCM's rows live in `check-audio`, not in H1/H2
The brief's §2.2 says "`check-frame-wire`'s rows gain two"; its §2.6 and §3 say "`check-frame-rgba`/
`-rect` 11 each, all unmoved". Both cannot hold. The bar won: the two message rows (a v2 with 0 and with
N samples round-tripping, and a v1 refused by version) are **`check-audio`'s fourth group**, H1 and H2 stay
at 11 each, and the message's field is graded where §2.6 puts it ("the message's field").

### 4.2 The resampler's clamp was losing 108 samples a minute, and the boundary sample is the fix
`BlockResampler.Push` clamped the carried phase at zero, because a negative remainder names an output sample
that lies *before* the next block's first entry and the loop cannot index it. The cost was a half-sample a
frame in one direction: at 48 000 Hz the count alternated 962/961 — 961.5 against the device's 961.536 — so
**3 000 frames produced 2 884 500 samples where the device asked for 2 884 608** and the page's ring starves
by 108 samples a minute (2.2 ms; one underrun every seventy seconds). The type now keeps the previous
block's last entry and interpolates the sample that straddles the boundary: 2 884 608 exact. The clamp's
own comment said "it does not accumulate" — it did. `check-resampler`'s five-frame row reads **4 808**
samples instead of 4 810 (5 × 961.536 = 4 807.68, the arithmetic's own answer); its assertion
(|produced − 5 × 962| ≤ 5) is unchanged and only the sentence under it was corrected, because that sentence
explained the old alternation.

### 4.3 The live witness found a samples-versus-words bug no harness row could
The pump first passed `resampler.Take(pcm)`'s return — a count of *samples*, two words each — as the span's
length in words, so the wire carried **442 samples a frame instead of 884** and the worklet played half of
every frame. Every row stayed green: `check-audio` grades the ring and the message, and the pump is the
shell's. **The browser's first frame message reported it** (`pcm 442` where 44 100 Hz means 884); the fix is
one multiplication.

### 4.4 G8 is this box's reading, and the boot's path is not the ticket's
Six Release boots of `--frames 1400`, `pops_per_frame` 37 646.5 in every one:

| run | mean ms | on the desktop | the box |
|---|---|---|---|
| three boots while the session was building | 7.50 / 7.37 / 7.75 | 7.00 / 6.63 / 7.38 | working (a browser and a build in flight) |
| the first gate | 7.22 | 7.10 | loaded by the session |
| the second gate | **6.86** | 6.47 | quiet (load average ~1) |
| the third gate (before the merge) | 7.07 | 6.53 | quiet (~1) |
| the merged tree, after `origin/main` | 7.04 | 6.55 | quiet (~1) |

The budget is 7.00 ms and this box sits *at* it: the same command read 7.17 / 7.09 / 6.97 on the parent
before, three pairs of one commit flip sign at this bar, and the ticket adds no line to the boot's path —
the harness's `boot` command drives the machine, not the host. **A marginal row is the owner's question,
not a verdict** (`the-st-perf-measurement`).

### 4.5 Two pages in one process still share the machine's one mailbox slot
One `SeamSession` per connection makes each page's rate its own, but the *frame* hand-off is the process's
one slot: a second page wakes on every publish and finds the slot already taken, so it sees a fraction of
the frames (a witness socket opened beside the page received none at all while the page took them all). V1
is one page per process — the drawing area the geometry answers for is shared for the same reason, and
`design/host-layer.md` §4 now says so — so this is recorded rather than fixed: a second page is a
diagnostic, not a supported state, and a per-connection mailbox is the shape a multi-page V2 would need.

### 4.6 The merge with `origin/main`: the disks, and one conflict
`origin/main` gained `#234` (the spool and the two selectors — 2 685 lines over 33 files) and `#238` (the
IKBD's reset window, whose bless moved both folds) while this ticket was in flight. The merge is one
conflict: `Program.cs`'s `CommandSet`/`SeamSession` construction — theirs adds the spool to both, mine
builds the session **per connection**, so the resolution is `new CommandSet(host, projections, rom, spool)`
once and `new SeamSession(host, projections, commands, spool)` inside `/seam`. Everything else merged
textually and was checked by hand: the page's `applyCommand` keeps the disks' branch and the sockets' branch
above my audio, `ui/main.js` reads `HEADER 42` / version 2 with the disks' selectors intact, and
`validate.sh` and the harness's `Program.cs` carry both tickets' rows. On the merged tree: `check-spool` 29,
`check-disk` 57, `check-audio` 22, `check-seam` 13, `check-view` 90, `check-input-view` 45, `check-host-loop`
24, `layers` 16 — and the boot pair equals `main`'s alone, quoted in the header.

## 5. What the session found beside the ticket

- **The mailbox carrying both halves is what makes the brief's trap 3 unrepresentable.** The pump cannot
  resample a block its picture does not name, because it never reads the machine's block: `Tick` stages the
  block only when `NamesSameFrame`, and one take fills both.
- **A still screen used to send nothing; with sound it must send something.** The encoder answers `null`
  only when *both* halves are empty, so an idle desktop costs the 42-byte header plus the PCM — 3 886 bytes
  a frame at 44 100 Hz against 954 240 for a full picture. Without that, the sound would stop whenever the
  picture stopped, which is most of a working session.
- **The page's PCM is posted before the blit.** The ring is the page's one real deadline, and a full-raster
  `putImageData` is milliseconds it would spend starving: parse → post the PCM → draw.
- **This container's audio clock is not a device's.** In the headless Chrome the worklet's ring drifted
  against the machine's rate and the overrun counter moved (31 overruns, 4 706 samples in 4 s) while the
  underruns stopped once the worklet was warm; on a page whose device runs at the context's rate the two
  counters are the two ends of one lost frame. The counters are the honest instrument either way, which is
  why the status bar shows both.

## 6. The traps that were real

1. **The block's count is not a sample count** (the brief's trap 1): 5 008 entries at 250 kHz are 962 output
   samples at 48 000, and a ring sized from the entries is 5.2 frames and 104 ms of latency. The depth row
   computes both rather than quoting them.
2. **The mailbox's latest-wins drops a picture and its PCM together** (trap 2), and the two counters are its
   two ends: `BlockResampler.Drops` on the server (printed when a connection ends), `PcmRing.Underruns` on
   the page (in the status bar).
3. **`NamesSameFrame` is a real test** (trap 3) — resolved by construction, not by a check inside the pump.
4. **The rate is a guess until a gesture** (trap 4), and the re-hello *rebuilds* the resampler: the pump
   compares `session.AudioRate` with `resampler.HostRate` every frame.
5. **The gain is applied once** (trap 5) — in `Write`, the one place a sample enters a ring.
6. **Audio never stalls the engine** (trap 6): the resampler lives on the pump's thread, the worklet on the
   device's, and neither the machine nor the socket waits for either. `check-host-loop`'s 24 rows are the
   precedent and stayed unmoved.
7. **`check-sound` did not move** (trap 7): 112 rows, the machine's own arithmetic.

## 7. The bar as it stands

```
scripts/validate.sh — stamp runs/20261212T113730Z (before the merge) — every row green but G8 (§4.4)
   the merged tree (7c76a4a) re-ran the rows it touches: see §4.6; the boot pair is main's alone
   build      Debug 0 warnings 0 errors, Release 0 warnings 0 errors
   audio      22    resampler  9    host-loop 24    seam 13    frame-rgba 11    frame-rect 11
   view       90    input-view 45   input-post 33   geometry 28
   sound      112   reset 25        host-reset 21   controllers 61   resolver 78
   blitter    103   loader 91       disk 57         acia 40          arbitration 29
   boot (G5, G6, G3): the desktop at 786; the pair a61f107a… / 17fb76c0…; pops 37 646.5
   G8: 6.86 / 7.07 ms of a 7.00 ms budget — §4.4
```

Every count the brief pinned is unmoved — 25, 90, 45, 33, 24, 13, 9, 112, 11, 11, 16 — and the ticket adds
one row (22). No source under `src/TheST.Machine` moved.

## 8. Done, and what is not

**Done** is the page's sound as the brief's §6 defines it: the block resampled at the page's own rate, the
master gain in the Emulator, the PCM on the frame message, a ring of one frame plus a quantum that holds
its pitch for a minute without drift, a slider that scales it, and a starved ring that is silence plus a
counter — with the machine's pair, `pops_per_frame`, `check-sound` and the four host counts unmoved.

**Not here, and whose it is**:

- **The listening row is the owner's** (`#235`, M1): does a minute of tone hold its pitch, and does the
  slider scale it, in his ears. Everything headless is green; the ears are the half of the ticket's gate no
  session can take.
- **The IKBD's key click** *(a machine ticket, unfiled)*: `git grep -i click src/TheST.Machine` answers
  nothing, so a typed key makes no sound on an idle desktop however right this path is. The PSG itself is
  modelled (`check-sound`'s 112 rows).
- **A per-connection mailbox** *(V2, if pages are ever plural)*: §4.5.
- **The disks** (`#234`, whose brief a sibling filed as `the-st-234-disks-v1.md`): the spool, the upload and
  the two selectors — and the next ticket the brief names.

## 9. What the owner asked for next: the drives' own noise

Asked in this session, beside the ticket: **the drive's mechanical sounds played at the right moments** —
disk insert, disk eject, motor on, a head step. The shape, so the next session does not re-derive it:

- **It is the host's, not the machine's.** The block is the PSG/DMA mix (ADR 0018 §1); a drive's motor and
  head are *mechanics*, and a real ST's speaker never carried them. So the machine stays untouched: the
  Emulator derives **events** from the drives' own state (motor on/off, a track change, a multi-track seek,
  a disk appearing or disappearing) and the **page** plays sampled audio for them.
- **The samples exist in the tree's reference checkout**, `steemsse-V4.2.0_R10/3rdparty/DriveSound/`
  (`drive_startup.wav`, `drive_spin.wav`, `drive_click.wav`, `drive_seek.wav`, plus an `Epson SMD-480L` set
  sampled by "Stefan jL"). `steem/floppy_drive.cpp` is the reference for the moments: `START` one-shot when
  the motor comes on, `MOTOR` looped while it runs, `STEP` one-shot per track step (its volume scaled by the
  step's size), `SEEK` looped through a multi-track seek.
- **The licence is a decision, not a detail.** Steem SSE is GPLv3 and the-st is Apache-2.0; the samples
  would sit in their own directory under the GPLv3 with a `NOTICE` entry, which is the arrangement the repo
  already has with EmuTOS's images (a GPL asset shipped beside Apache code). The alternative is to
  synthesize the four sounds in the Emulator — no third-party audio, deterministic, gradeable, and it would
  sound like a drive rather than like an Epson SMD-480L. **The owner picks**; the session that lands it
  records the choice here.
- **The seam carries it as text, not as a third frame version**: a `drive-sound` message with the frame's
  events (usually none), so the binary message keeps its one job.

