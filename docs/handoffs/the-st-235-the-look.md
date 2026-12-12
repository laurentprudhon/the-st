# `#235` — M1: the look, taken

**Verdict: M1 is not met** — five of its six regions pass on `main`'s machine, and the sixth cannot be graded
until a guest that plays a tone exists (#252).

**Executed; the ticket does not close.** A session took M1's look region by region on `main` at `935c092`,
with the browser as the owner's eyes. **Five of the six regions pass; the sixth — the sound — has no witness in
the tree**, and the row that remains is named in §4 with the ticket that gives it one. This file is the brief
rewritten as the record; §4 is the program for what is left.

## 0. The tree, the host, the browser

| | |
|---|---|
| `main` | **`935c092`** — *Merge #233: V1: sound — the page's ring, and what it costs* — landed at **12:10, while this look was running**; #233 is closed and PR #250 is merged |
| the tree looked at | `5c7a624` (main at 12:01) + `origin/233-sound` at `8939919`, merged as `c181e16`. Its only difference from the landed tip is one argument — `new SeamSession(host, projections, commands, spool)` at `Program.cs:190` against the look's `(…, commands)`, the same session either way (`SeamSession` falls back to `commands.Spool`) — plus a paragraph of `design/host-layer.md`. **A confirmation pass on `935c092` re-took the picture rows and read them the same**: `waiting` `display: none`, the canvas 750 × 556 in CSS, the keyboard's 78 / 54 / 24, the same three colours with the **same counts** (298 128 / 110 808 / 8 064), `frame 5.54 ms / 20.032 ms (28 %) · picture 1743`, the same wire line — `page-main-935c092.png` and `canvas-main-935c092.png` in the pictures' directory |
| the shell | `TheST.Host` Release, built in a look worktree and rebuilt on `935c092` (`0 Warning(s) 0 Error(s)`), `--port 8080 --store /tmp/the-st-look`, restarted on `8081` on the same store for the reload-across-a-shell row, and once more on `8082` for the confirmation |
| the host | Linux 6.18.58.1-microsoft-standard-WSL2 (the container; `image roms/emutos-1.4/etos256uk.img`, `monitor colour (641024 ticks, 20.032 ms a frame)`) |
| the browser | **HeadlessChrome 158.0.0.0** (X11, Linux x86_64), device scale factor **1**, viewport **1920 × 1080** (`Emulation.setDeviceMetricsOverride`) |
| the instruments | the page's DOM; a frame recorder injected before the page's script (`WebSocket.prototype.addEventListener` wrapped, every `ArrayBuffer` parsed); a `WebSocket.prototype.send` stash for the page's own posts; `Page.captureScreenshot` clips for the pixels; the harness `boot` for the face rows |

The look's pictures, kept beside the main checkout: `/opt/data/the-st/runs/235-look/` —
`page-1920x1080.png` (the whole page at the look's window), `canvas.png` (the canvas, 1:1), `canvas-pad.png`
(the pad in port 1), `canvas-after-reset.png` (the demo's black screen) and `canvas-recovered.png` (the desktop
after eject + reset), with the harness boot's `run.report` and `run.state` beside them.

## 1. The look, region by region

Read each row as the comparison §2 asked for: what was on screen, the number the instrument answered, the
number the seam or the gate says it should carry.

| region | what was on screen | the number, and where it was read | expected | verdict |
|---|---|---|---|---|
| **the desktop** | the GEM desktop, painted by the machine: the menu bar with **Desk · File · View · Options**, the drive icons **A:** and **B:** with their `DISK A`/`DISK B` labels, **Trash**, **Printer**, and the machine's own arrow | the canvas holds **3 colours** — white 298 128 px, green 110 808, black 8 064 of 417 000; the harness `boot` on the same tree reads `face_bar=389`, `face_desktop=1307`, `frames_to_desktop=789`, `paint_frame=1030` | 389 / 1 307 at frame 789 (#182) | **pass** |
| **the window** | the desktop inside the crop, its border white on all four sides (the overscan the projection keeps) | the `<canvas>` is **750 × 556** both as an attribute and in CSS at `getBoundingClientRect()` — **Z 1**, no CSS scaling | `zoom` 1, `window` 750 × 556, `source` 750 × 278, `rowRepeat` 2 | **pass** (the projection's own JSON was not re-read: the page's use of it is the measurement) |
| **the frame cell** | `frame 4.60 ms / 20.032 ms (23 %) · picture 18550` | period **20.032** ms; the ms read **1.29 – 8.62** over the session (4.3–5.8 at the desk, 8.6 in the 2 s after a reset, 1.3 on the black screen); never ≥ 60 %, so the cell never left its `good` class | `framePeriodMs` 20.032; G8's 7.0–7.2 budget is the *backend's* reading, not this one | **pass** (a reading, not a mark) |
| **the keyboard panel** | one column per position, shifted characters above the plain one, the space bar wide | **78** spans: **54** with a shifted alternative, **24** plain | 78 positions, 54 pairs, 24 singles, 54 alternatives | **pass**; every tooltip reads `position 1 (main) — undefined: ␛` — the `layout` name missing from the answer, **#251**, filed, not this record's finding |
| **typing** | letters typed at the desktop change nothing on screen — the GEM desktop has no window open and TOS ignores them | the page posted six `post` messages: `key-down`/`key-up` carrying `character: "a"`, `"b"`, `"c"`, `block: 0`, `held: 0`, `at` in ms | the ring read at `$1E/$61`, `$30/$62`, `$2E/$63` is `check-input-post`'s row (33 ok) — headless, not the page | **pass** for the page's half; the machine's echo is a row, and the desktop has no text field to show it |
| **the drives, before a disk** | both selects `— empty —`, both captions `empty` | `drive-views.drives[i].present` false | present false | **pass** |
| **the drives, uploading** | `diskA.st — st, 737280 bytes`, then `cuddly_demos.msa — msa, 838160 bytes` | **15** chunks for 737 280 B and **18** for 838 160 B at `chunkBytes` 49 152 (`SpoolStore.ChunkBytes = 48 × 1024`); the page's line appears when the last ack lands (~0.6 s for the 720 KiB image) | 49 152 a chunk, `maxBytes` the loader's size-table bound; 720 KiB is 15 acks | **pass** |
| **the drives, mounted** | drive A's select holds `diskA.st`, its caption `disk · track 0`; drive B's option reads `diskA.st — in A` and cannot take it | the entry's value is `aacabef42939d221.st` (the id), its label `diskA.st`; `mediaVersion` ≥ 1, `track` 0 | present true, `track` 0, one entry held by one drive | **pass** |
| **the drives, after a reload** | the same listing, drive A still holding the disk, the picture still climbing from 8 400 | the machine is the server's: `store.entries[i].insertedIn` 0, the pictures never restarted | `insertedIn` 0 | **pass** |
| **the drives, after a shell restart** | on a second shell (`:8081`) and the same `--store`: `2 entries`, drive A `— empty —`, both drives offering the two files | `diskA.st` by name; **`cuddly_demos.msa` came back as `71856c62c983548b.msa`** — finding §2.1 | the listing survives the session, names included | **fail** (§2.1) |
| **the drives, ejected** | `empty` under both selects, the entry offered to both | `present` false, `insertedIn` null | the entry free for both drives | **pass** |
| **the ports** | `port 0 mouse`, `port 1 none`, caption `pad unplugged`; after choosing the pad in port 1, caption `pad in port 1` | the pointer moved the machine's own arrow: two `post` events (`dx 60 dy 40`, `dx 20 dy 10`) and the arrow moved with them in the raster; capture is announced as `pointer captured — Escape releases it` and Escape restores the wire line | mouse in port 0, the pad in port 1 only | **pass** |
| **the wire line** | `wire permessage-deflate; client_max_window_bits=15` in the status bar, and the shell's own line at hello: `wire permessage-deflate negotiated ('permessage-deflate; client_max_window_bits=15'), audio 48000 Hz` | a still desktop sends **3 574–3 890 B** a frame, `rects 0`, `payload 0`, `pcm 961/962` — not the 954 240 B of a full raster | negotiation at hello, no picture traffic while still | **pass** |
| **the token** | a bare `http://127.0.0.1:8080/` answers one line: `the-st: this address needs the token the server printed.`; a restarted shell minted a different token and the old URL answered nothing | status 403, `document.title` `🐴` | 403 with one line | **pass** |
| **the sound** | `audio —`: no AudioContext ran. After a gesture the context was created at **44 100 Hz** and the page re-helloed (`{"type":"hello","audioRate":44100,…}`); its state stayed `suspended` — **this container has no audio device** | the wire followed the rate exactly: `pcmCount` **962/961 → 884/883** at the re-hello; the shell logged `sound the page is at 48000 Hz`, then `44100 Hz`, then `the page's resampler: 4 787 488 sample(s) sent, 0 drop(s), 0 sample(s) dropped`; **every frame's peak was 0** (an idle guest is silence) and the worklet posted no stats | tones from a title, the slider's gain, no clicks | **not gradeable** — §2.2 |

## 2. What was wrong

### 2.1 A guest's write costs the spooled disk its name and its id — **#253**

`cuddly_demos.msa` (838 160 B) uploaded as `71856c62c983548b.msa`, mounted in A, the machine reset into it, the
guest wrote sectors, the disk ejected. `Flush` re-encodes an MSA whole (`MediaStore.Sync`: *an RLE stream has
no site to patch*), so the file became **840 018 B** and its sha256 **`1a1fb702…`** — 823 116 of its bytes
differ — while its name stayed `71856c62c983548b.msa`. A shell restarted on that store lists it as
**`71856c62c983548b.msa`, value `1a1fb702d73bbd94.msa`**: the id is no longer the hash of the bytes, the
picked name is gone (the sidecar is keyed by the old id). A clean mount/eject keeps both — `diskA.st` is still
737 280 B, still `aacabef42939d221…`, still named — so the defect is the write-back's, not the upload's.

### 2.2 The sound row has no witness — **#252**

Nothing in the tree makes a tone: `make-tos-disk.py` writes a formula payload (no FAT12 filesystem), the neost
etalons are video torture tests, and EmuTOS's only audible path is the IKBD's key click, which the machine does
not model (#233 names it, unfiled). The transport is proven (see the table's sound row); the audible half is not
gradeable by a session, and the container has no audio device at all. #252 asks for a bootable tone.

### 2.3 A stopped CPU reads as a live machine — **#254**

`cuddly_demos.msa` booted from A after a reset: the screen goes to palette 0 (417 000 of 417 000 pixels black)
and the instruction count **freezes at 39 255 532** while `picture` goes 14 379 → 14 979 over 18 s. Nothing
anywhere says the guest stopped; the status bar's own word is `running`. Eject + reset brings the desktop back
and the count advances. Whether the demo *should* run is a fidelity question and not this record's; that the
page cannot say "the CPU is not executing" is the reporting gap, filed.

### 2.4 Beside the ticket, one word

The `volume` verb still answers `{"volume":50,"applied":"#233"}` on a tree where the gain **is** applied
(`Program.cs:434`, `resampler.Gain = commands.Volume / 100f`). The marker is #233's to drop in its landing
(PR #250), not a new ticket; the slider works (the sent command carries `arg "50"`, the cell reads 50, the
machine's gain follows the verb every frame).

## 3. Traps that were real

1. **The token is per start** — the second shell minted `db160494…` and the first shell's URL answered the 403
   line. Read the console of the shell in front of you.
2. **`Input.dispatchMouseEvent` times out at ~5 s on a page streaming a raster** — the call raised the harness's
   IPC timeout while the event *did* land (the machine's arrow moved). Move the pointer with the page's own
   `pointerenter`/`pointermove` path, or read the stash after the timeout instead of re-sending.
3. **The `waiting for the machine…` line is `display: none`, not empty** — `innerText` still returns it, so
   read `getComputedStyle(...).display`.
4. **A container has no audio device**: `new AudioContext()` works, `sampleRate` is real, and the state stays
   `suspended` for ever — the worklet never runs and posts no counters. The wire's `pcmCount` is the witness
   that survives.
5. **The drive selects' option *value* is the store's id**, the label is the name: setting `select.value` to the
   file's name does nothing at all (no error, no mount). Find the option by its text.
6. **`pgrep -f` matches the command line you just typed** — it named the `tee`ing shell, not the host; `ps -p
   <pid>` is the check that the machine died. `SIGTERM` did not stop the host (it prints no shutdown line and
   keeps its port); `kill -9` did.
7. **`main` moves under a look** — #233 landed at 12:10, four minutes into this one, and a session that
   quoted `5c7a624` as "the tree" would have written a record about a tree that no longer exists. Fetch,
   diff the look's own merge against the landed tip (`git diff c181e16 935c092 --stat` named one argument and
   one paragraph), and re-take the picture rows on the tip before the record claims it.

## 4. What is left — the program for the sixth row

#233 landed while the look ran (`935c092`), so the ring, the resampler per connection and the rate handshake
are `main`'s now. One thing is still missing, and it is an instrument rather than code:

1. **Land #252** — a bootable disk that plays a tone: a boot sector at A4 through the PSG, no filesystem
   needed. Its acceptance is the frame recorder this look used: `peak > 0` on every frame for a minute,
   `peak 0` at slider 0, the worklet's underruns stopping once warm.
2. **Re-take this look's sound row on `main`** with that disk in A: mount it, reset, and read `peak`, the
   `audio … underrun(s) · ring n/depth` cell and the shell's resampler summary. Then the row is a number, and
   the owner's ears confirm pitch rather than being the only instrument.
3. Only then does M1 close: six regions, each a number beside the one the seam or the gate says, `sound`
   included.

§2.1's and §2.3's tickets (#253, #254) are the look's other residue and belong to the store and the status bar,
not to M1.

## 5. What was not taken

- **The gate.** This ticket changes no source: the record is a document. `scripts/validate.sh` was not re-run;
  the cheap witness that the tree is what it was is §0's build plus the harness `boot` quoted in §1, which is
  this tree's own (`frames_to_desktop 789`, `face_bar 389`, `face_desktop 1307`).
- **The audible half.** No ears, no device, no tone — §2.2.
- **The geometry's JSON.** The canvas is 750 × 556 at Z 1; the `source`/`rowRepeat` fields were not read back
  off the wire (the page's own use of them is what the picture shows).
