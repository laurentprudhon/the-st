# Handing the page to the owner, and grading what he reports

Depth for the campaign's last mile: the owner opens the page in his own browser and reports what he sees. The
loop runs several rounds, and each round's output is tickets, not prose. The always-on rules are in SKILL.md;
this file is the procedure and the traps.

## 1. Prove the URL from *his* side before handing it over

The agent runs in a container with a private address (`172.x`), so "it listens on 0.0.0.0:8080" says nothing
about his Windows. From the agent, through `device="user"`:

```
powershell.exe -NoProfile -Command "try { (Invoke-WebRequest -UseBasicParsing http://localhost:8080/ -TimeoutSec 6).StatusCode } catch { 'ERR ' + \$_.Exception.Message }"
```

- the bare address must answer **403** (the host's own token line, `the-st: this address needs the token the
  server printed.`) — a timeout or a refused connection means the port is not published to his machine, and the
  URL you were about to give him is a lie;
- the token URL must answer **200**, checked the same way.

Then hand over `http://localhost:<port>/?token=<token>`, point `--store` at a real directory (`<clone>/store`)
so his uploads survive a restart, and say in the same message that the token is minted at every start (a restart
makes his URL the 403 line).

## 2. Keep his host on 8080 and probe on another port

His page is his session: pressing verbs on the same machine moves *his* picture and may wedge a demo into his
screen. Start a second shell for every experiment — `--port 8081 --store /tmp/<probe>` — and kill only that one by
pid (`ps -p <pid>`); the wrapper shell's command line contains the same string, so `pgrep -f` names it too.
`SIGTERM` does not stop the host (no shutdown line, port still held): `kill -9`.

## 3. Measure the machine and the page separately before filing

When he says a verb "has no effect", read four things before and after the click:

| read | where | what it says |
|---|---|---|
| `#status-disk` | the status bar | `off` / `running · N dropped` / `paused` — the state word |
| `#status-track` | the status bar | `frame N · M instructions` — a frozen count is a stopped CPU, a frozen picture is everything stopped |
| `#status-frame` | the frame cell | the picture number and the frame time |
| the canvas | `getImageData`, a per-colour tally | the picture is still the old one → the page never repainted |

The verbs usually work and the page is mute. Measured shape of it: `power off` stops the machine and zeroes the
instructions while the page keeps the **last picture** (`setWaiting` is only ever called with `false`); `pause`
stops the picture and says one small word in a cell. The ticket is then the page's feedback, not the seam.

**When the picture itself lies — a doubled, smeared or offset redraw — the wire names the half.** The frame's
rect payload *is* the machine's own bytes for the changed region, so a recorder that keeps the payload of the
rect covering the suspect area answers it in one reading: **two ink bands there** (one glyph pitch apart) mean
the machine's raster holds the second copy and the page is innocent; **one band in the payload and two on the
canvas** mean the page painted twice or at a second x. Two traps that look like proofs: a freshly connected page
receives a `full`-raster rect, so "it survives a reload" says nothing about the page — and a rect diff
*correctly* carries both copies, because the second draw and the first copy's erase are both changes
(`check-frame-rect` stays green through the whole defect). The baseline that makes the split trustworthy is the
boot's own paint: the desktop's face is single (three colours, fixed counts) while the dialog drawn after it is
doubled, so the bug is in whatever moved after the boot, not in the raster's geometry.

## 4. Every state needs its own screen

Off is the "waiting for the machine…" line and no picture; paused is a word the eye finds without reading a
cell; running is the picture. A page that keeps the last frame for a stopped machine reads as a hang, and the
owner spends a round of tests on a machine that is fine.

## 5. The page draws no cursor of its own over the display

While the machine has the pointer, the host's CSS cursor is a *second* pointer beside the machine's arrow —
`cursor: crosshair` on `body.capturing` is exactly that defect. `cursor: none` while captured, `default`
otherwise: the raster's arrow is the cursor the guest sees, and two pointers moving "in the same direction but
not at the same position" is what the owner reports.

**Hiding the cursor is cosmetic; *locking* the pointer is the mechanism.** Two failures arrive in the same
breath and both are the page's: capture that begins only on `pointerenter` never happens for a page that loads
with the host cursor already over the canvas (a reload, a refresh, a power cycle he never moved away from) — so
begin it on the first `pointerdown` *or* `pointermove` over the canvas as well; and without the **Pointer Lock
API** the physical cursor leaves the 750 × 556 canvas after half a diagonal, where `pointerleave` ends capture,
so the guest's arrow can never reach the bottom half ("starts at the centre and only moves in the top-left
quarter"). `screen.requestPointerLock()` on the first click, `Escape` releases it (the page already announces
that), and `pointerlockchange` to `null` ends capture exactly as `pointerleave` does. The machine's `$10` path
never learns any of it — it still receives `dx/dy`.

## 6. An upload's extension is not its format

The loader identifies by magic (`DiskImageLoader.Identify`), so triage "the upload failed" against the real
bytes:

- a `.st` renamed `.stx` uploads fine and the page reports it as `bogus.stx — st, 737280 bytes` — the spool is
  named by format and content hash, never by the picked suffix;
- a file that is neither is refused with the loader's own sentence (`upload: no container: 14632 bytes is not a
  multiple of 512, so it is not a sector image either`), which the page shows in the upload line;
- when his message quotes a path instead of a sentence, ask for the exact line *and* the file. Find out where the
  bytes can meet you before promising it: **the agent's container need not carry the Windows mounts** —
  `ls /mnt/c` from the agent and `device="user"` `Get-ChildItem` on his side answer in one call each. With the
  mount absent, list and stage his files through `device="user"` (PowerShell) and move the ones you need into the
  agent through a port that is already published to his machine (a few-line HTTP receiver on e.g. 8099, posted to
  with `Invoke-WebRequest -Method Post -InFile`); with the mount present, the file is a path away.

## 7. A repair that scales the chrome must not scale the canvas

The page's chrome is fixed `px` and unreadable on a 2560-wide display; the fix is **one** scale (a custom
property on `:root`, read by every panel's type and spacing), while the canvas keeps `window × zoom` CSS pixels.
A fractional canvas scale softens the machine's pixels, and `putImageData`/`drawImage` must stay in device
pixels or the picture lands offset by the scale's rounding. 16 px is eight low-res words, so a report of "the
rectangles land 16 px off" is measured in words before it is called a paint bug — and the census that failed to
reproduce it (three colours, fixed counts, unchanged over twenty pointer moves at device scale 1) belongs in the
ticket beside the one question that would let a fix be attempted: his browser zoom, his display scale, one
screenshot.

**The *picture's* scale is per mode, not per window.** One integer `Z` chosen from the drawing area serves every
mode, so the SM124's 640 × 400 — a mono pixel being Z × Z against low res's 2Z × 2Z — comes out a postage stamp
beside the colour picture (672 × 416 at Z 1 against 750 × 556). Mono wants the next integer up (Z 2 =
1344 × 832), still integer, still `imageSmoothingEnabled = false`, and the pointer's own table (`PointerScale`:
mono Z × Z) moves with it — one rule read twice. A tube change re-asks the geometry, which the page already does.

## 8. The bar is a state, and a control's side effect is part of its spec

A command bar that lists verbs (`power on` + `power off` + `pause` + `resume`) makes the owner click and watch for
a difference; a bar that *is a state* — one badge (`off` / `running` / `paused`), one toggle whose label and
argument flip, one overlay per state — answers without a second click. Drive every part of it from the one
`status` answer (the badge, the toggles' labels and arguments, the monitor's enabled-ness, the picture's overlay,
the bar's own state word), and let a command's answer re-ask the projection, so a click and the projection cannot
disagree for longer than one poll.

**A control enabled only in one state must not have a side effect that leaves that state.** The monitor is a
start-up input, so the page offers it only while the machine is off — and the verb behind it power-on'd the
machine ("a restart into the new tube"), so choosing a tube started a machine the owner had just switched off.
When a control's enabled-ness is a promise (*this only chooses*), the verb records the choice and leaves the
machine alone; that is a seam-side fix, not a page one.

## 9. One ticket per finding, filed before the fix

His report arrives as observations, not as work items. Each finding becomes **its own ticket in the same turn**,
carrying: his sentence, the measurement the session took (the numbers, the state before and after), the scope (the
file, the row, the verb the fix lands in), and the witness that will grade it. Then the fixes group by area —
four page findings can land as one PR whose body carries a one-row-per-ticket table and `Closes #a, #b, #c, #d`,
which makes the merge the record. A finding kept as prose, or held back until "the fix is ready", is the round he
has to ask about twice.

**One root, several symptoms: file the root, and name the others without offering them as work.** A report of ten
observations is rarely ten defects — a disk that is "not found", a game that "does not boot", a screen that smears
"after Cancel" and a machine that "seems stuck" were one fault, and the session that files four tickets sends
two later sessions chasing three ghosts. Measure first (one changed input, one pair of readings — §3), then file
the root with the other sentences quoted **inside** its body as the same defect seen later, and file the
co-sufferers separately only to say they are *probably* the root's: their bodies get the confirmation that would
close them as symptoms, and the brief names them as *not* asks. A lamp or a sound fixed over a guest that still
STOPs is a green cell on a dead machine.

**When his sentence can be read two ways, quote it back with your reading in one line, in the same reply as the
tickets.** "*a disk insert is refused when the machine is off — this is perfectly fine and standard practice*" is
either a bug report or a note that the behaviour is right, and the two readings lead to opposite work; he corrects
it in one word, and that word is a **ruling** — record it verbatim in the brief and make it a rule in the page's
SKILL.md, because the next session will otherwise implement the opposite. The same reply carries the findings
that need one action from him (press a button on the pad, try the second joystick) rather than a ticket: a
finding whose answer only exists in his hands is a question, not work.

**A finding that is *about the picture* keeps its picture.** The canvas he sends goes into the tree beside the
brief — `docs/handoffs/figures/<ticket>-<what>.png`, and binaries are no novelty there (the repo already tracks
121 images) — and the brief commits with it in one docs-only PR, proved by the source tree hash being identical
before and after. A brief that describes a doubled dialog without the canvas is one the next session re-derives
from scratch, and a screenshot that lives only in a chat cache is gone by the next round.

**An ask he drops mid-sitting is filed in the same turn**, before the current work resumes — "it would be nice
if the page showed X" is a ticket, not a note. Its body names what the seam **already** carries (so the next
session does not re-derive it), what is missing on the wire, and the one design question the ask hides — for a
live drive readout that question was the cadence: `drive-views` is polled at a human's rate, so an instantaneous
`activity` reads `idle` on a working disk and the latch belongs in the sample, not in a faster page poll.

## 10. The look's own checklist — M1 has numbers, not an eyeball

The look is the one row no harness can run, so it is graded by readings the session takes in a browser and
writes down, the same way a row is. Serve a **Release** shell on the owner's port with the real `--store` (Debug
only when the defect being reproduced is rate-bound), prove the URL from his side (§1), then read, per state:

| read | expected | what a miss means |
|---|---|---|
| `window.theStCanvas()` (the page's own door) | a frame number, an FNV digest of the offscreen, painted/skipped counts | the digest at one instant is the only fault witness; three agreeing digests (the page, a reload, a reload) on a **static** machine (`status.cpu` = `stopped`) say page = machine |
| the delivered rate: two reads of `drawn` and `frameCount` ten seconds apart | both deltas ~50/s in Release, one message per frame | a `dropped` figure says nothing — the shell's counter is for its lifetime and includes the minutes with no page attached |
| `screen-geometry`'s `device` against the window, and `document.documentElement.scrollWidth/scrollHeight` | the document fits the viewport | a device wider than the window plus a column layout that keeps the panels beside the canvas = the page scrolls sideways and clips its own panels. The mono Z floor of 2 makes the device *legitimately* bigger than the claimed area, so the **layout** must wrap under the picture — never the geometry |
| the bar's `getBoundingClientRect().height`, and each cell's `y`, at four and at eight digits of `instructions` | identical | a bar that grows and drops its last cell to a second row moves everything under it while the machine runs; the bar's height is a constant of the page |
| an overlay word (`paused`, `waiting…`) over a live picture | `getComputedStyle(...).backgroundColor` not transparent | 12 px `var(--dim)` on the dither is unreadable, and the off state hides it (`blank()` clears the canvas first). Hide `#screen` (`style.visibility = 'hidden'`) to prove the text exists — a missing overlay and an illegible one look the same in a screenshot |
| `projection('status')` while `power: off` | no `cpu` | the projection answered `cpu: "running"` with no machine, and the bar printed it under an `OFF` badge. Ask a projection the way the page does: a short-lived second socket is fine for text (`new URLSearchParams(location.search).get('token')` — the module's `token` is not a global), never for frames |

Two more readings are **not** findings and must not become tickets: the shell's lifetime `dropped` counter (see
above), and `audio —` in a headless browser (an `AudioContext` stays `suspended` without a gesture, so the worklet
never runs and no figure arrives).

Every finding above is a ticket with its numbers (§9), and the **taste half** is named as his question in the
same reply, never decided by the session: shrink the picture (and break the integer zoom) or wrap the page under
it; abbreviate the instruction count or let the cell scroll; which of the small findings is worth a sitting.

## 11. Driving a probe shell over the raw seam (Python websockets)

A probe for machine-state questions that needs a disk or a key press does not need a browser: the seam is a
plain WebSocket and the agent's `python3` has `websockets`. Start a second Release host on
`--port 8081 --store <copy of the store>` (copy `spool.json` + the image so the probe never touches his store),
then connect to `ws://127.0.0.1:8081/seam?token=<token>` and speak the text protocol:

```
{"type":"hello","id":1,"audioRate":48000,"width":1400,"height":1000,"extensions":""}  # welcome has no id
{"type":"projection","id":2,"kind":"store"}      # -> projection-answer {value:{entries:[{handle,name,...}]}}
{"type":"command","id":3,"name":"power","arg":"off"}
{"type":"command","id":4,"name":"disk-insert","arg":"0:<handle>"}
{"type":"command","id":5,"name":"power","arg":"on"}
{"type":"post","id":6,"events":[{"kind":"key-down","character":" ","block":0,"at":1.0,"button":0}]}
```

Traps that cost a retry each: **`welcome` carries no `id`** (match on `type` or continue without waiting); the
command's argument field is **`arg`**, not `argument` (the server ignores `argument` and the command answers
not-ok), and **a projection's argument is `arg` too** — a `debug-mem` asked with `argument` answers the default
64-byte window at the PC and reads like the address was ignored; **post events' numbers are decoded with
`GetInt32`**, so a JSON float (`"dx": -287.0`) throws and the whole message is dropped with **no `post-ack`** at
all (send ints; a missing ack is a malformed post, not a refusal); **the Host starts with the machine powered
on**, so a floppy boot is `power off` → `disk-insert` while off → `power on` (a disk inserted into a running
machine needs `reset` or is simply read when the guest polls); and read the fields the projection already has
(`drive-views` carries `side`, `track`, `latchedActivity`) before inventing the wire. `scripts/seam-probe.py`
wraps all of this (commands, projections, posts, frame compose, PCM peak, screen fetch).

**Reading the frame on the probe socket.** Binary frame messages arrive on the same socket: after `TSTF` the
header is `<HBBHHIddHII` — `u16 version, u8 raster, u8 flags, u16 cols, u16 rows, u32 frame, i64 firstTick,
f64 frameMs, u16 rectCount, u32 payloadLength, u32 pcmCount` = **42 bytes** (frameMs is 8 bytes, not 4: a `<…f…`
struct mis-parses every field after it), then `rectCount × (u16 x,y,w,h)`, then the RGBA payload, then the PCM
tail as `2 × pcmCount` little-endian int16. The first message after connect is a full-raster rect; thereafter
rects are deltas, so paste them into your own buffer — and `PIL.Image.size` is `(w, h)`, never compare it with a
3-tuple or the buffer is rebuilt black on every frame.

**Listening to the machine without audio.** Take the peak absolute sample of each frame's PCM tail: a TOS key
click is 4–5 frames of peak ~15 000 and silence between; a key held on the machine (a make with no break) makes
TOS's own repeat tick, ~4 loud frames every 4 frames (one burst ≈ 14 a second) — that cadence is the "constantly
beeping as if a key were pressed" report, and the editor also receives the repeated character.

**Driving the GEM desktop from the seam (launching an app that has no boot sector).** Many program disks boot to
the desktop with the disk in A:; the pointer starts at the centre of the picture (320, 200 in 640 × 400).
`screen-geometry` gives the scale: one count is `Display.Width / pictureColumns × zoom` host pixels in X and
`Display.Height / pictureRows × zoom` in Y (mono Z 1: 1 × 1.108; colour low-res Z 1: 2 × 2.4215). Face pixels
are `display.x + picture_x × scaleX`, so to move the machine's pointer to a face pixel:
`dx_counts = (face_x − display.x) / scaleX`, `dy_counts = (face_y − display.y) / scaleY`, and post
`dx_host = counts × scale` (i.e. the face delta itself at zoom 1). A GEM double click is two
`button: 2` / `button: 0` pointer posts 70–90 ms apart (the pointer event carries no motion); a single click is
one pair. The sequence for a PRG on disk A: double-click the `DISK A` icon (top-left of the picture), the
`A:\*.*` window opens with an icon grid and scroll arrows, scroll to the file, double-click the `.PRG`, then
click OK in the app's own dialogs (an OPEN FILE selector, then a "file does not exist — create it?" alert). Every
step is cheap to verify with one `frame` save.

**Split "the guest wrote it" from "the paint wrote it" in one reading.** `_v_bas_ad` is the sysvar at **$00044E**
(the long; not `$04F2`, which reads `$00E00000` in EmuTOS) and on a mono 640 × 400 screen it is 32 000 bytes,
80 bytes a line, **bit 1 = ink / bit 0 = white**. Read it through `debug-mem` (bytes are `PeekByte` RAM), decode
and compare with the face sampled one point per picture row over the display rect (`face_y = display.y +
(row + 0.5) × display.height / rows`, `face_x = display.x + col` at mono Z 1). Zero differing pixels says the
paint is faithful and the defect is in the guest's own bytes; a difference confined to the changed region says
the wire/encoder.

**A/B the VDI's blitter path by poking EmuTOS's flag.** EmuTOS 1.4 keeps `_blitter_is_enabled` and
`_has_blitter` at `$00359A` / `$00359C` (symbols in `roms/emutos-1.4/etos256*.src`; the VDI reads the flag on
every blit). `pause` → `debug-poke 359a:0000` → `resume` switches the VDI to its CPU path; if the guest's output
is unchanged, the VDI's blitter is not implicated (the app may still poke the blitter directly — do not read
`debug-mem` at `$FF8A00` as a register file through `SystemByte`, it answers a bus-latch pattern that does not
move with guest activity).

**The keystroke seam's two diagnostic signatures (both are the wire, not the guest).** `SeamSession.Key` passes
`Position: character`, and `KeyResolver` keys its pending list by that code point: a `key-up` whose character
differs from its `key-down` (a modifier pressed or released mid-stroke — on AZERTY releasing Shift before the
key turns `7` into `è` or `a` into `A`) matches no pending entry and emits **no break**, so the make sticks on
the machine and TOS repeats it (beeps + repeated char). And the page drops modifier keys (`ui/main.js`'s
`characterOf` returns null for anything but one code point) although ADR 0017 §3.3 says the host's Shift, Ctrl
and Alt are sent as keys by position: a shifted host digit (AZERTY digits are Shift+key, the page posts `held: 1`)
for a character the image table prints unshifted resolves to `$AA <make>` / `<break> $2A`, leaving `ShiftMake`
latched in the machine — the next unshifted letter prints uppercase and the shifted twin of a digit (`&` for `7`
in the UK table) appears. Reproduce each with two posts: `key-down 'x' held 0` + `key-up 'X' held 1` (stuck make,
PCM shows the repeat) and a `held: 1` digit then `key-down/up 'a' held 0` (prints `A`).

**The harness's `boot --type` only fires once a GEM desktop frame exists** — a game booted from a floppy never
reaches the desktop, so `run.state` reads `type_frame=never`, `type_bytes=0`. To press a key inside a game use
the seam `post` above (characters resolve through the image's keyboard table, the same path the page uses).
**Measuring the committed tube face without a browser:** `boot --frames N --floppy <img.stx|.st> --frame-out
file.ppm` writes a P6 PPM of the face — 1024 × 758 colour or 896 × 555 mono — and Pillow reads PPM directly; a
bounding box in that picture (desktop, display, border) is in face cells, so a crop question is arithmetic:
canvas px ÷ CSS scale + the window's source offset = face columns/rows.

**A pointer move posted while the machine is booting is lost, and a click on an unfocused GEM window only focuses
it.** TOS's desktop init re-centres the mouse when the desktop appears, overwriting any move posted during the
boot (on a loaded box TOS 1.62 took ~2 000 frames to show its desktop; poll `status.frames` and read a screenshot
before moving). Aim the arrow's tip at the icon's centre — a move that lands on the icon's edge selects nothing
and the double-click reads as a silent miss. The first click inside a window that is not the front one activates
it without passing the click to the icon: click once, then double-click. TOS 1.62's desktop differs from EmuTOS's:
seven disk icons, and its `A:\*.*` window lists all the files with no scrolling (EmuTOS's needs the scroll arrow).

**A guest crash is triaged from the panic screen's own numbers.** An EmuTOS panic prints `Panic: <class>`,
`misc`/`opcode`/`addr`/`sr`/`pc`, the data and address registers, `USP`, `basepage=`, `text= data= bss=` and
`Crash at text+<offset>`: an address-error frame's saved `pc` is the faulting instruction's address + 2 (the 68000
pushes the opcode's position, not the next instruction's), and `opcode` is the word at `pc - 2` — so the faulting
instruction starts at `pc - 2` (`text+offset - 2` when the offset names the pc). Disassemble from there: an 8-byte
instruction read at the pc shows only the tail of its extension words. `pause` first — `debug-disasm` is a
**command**, not a projection, and is refused while the machine runs; `debug-mem <addr>:<len>` gives the words
with each cell's `setAt`, and the bytes are the authority — check that `debug-disasm`'s words equal `debug-mem`'s
at that address before copying either into a record or a patch's `original`. Resolve a pointer the guest dereferenced against the image's own symbols (`roms/emutos-1.4/etos256*.sym`
names an address's routine — `_kbdvecs` at `$002588` in EmuTOS 1.4; its `vkbderr` is a two-byte `rts` at
`$00E00DA6`). An app that walks a TOS 1.x vector's code with a fixed offset (XBIOS 34 `Kbdvbase` → `vkbderr` →
the word at `+$1C` taken as an offset → an odd address inside `_ascii_out`) is reading EmuTOS's own bytes, not a
chip's wrong answer — an OS-compatibility limit, not a machine defect. **The split is the same read under the
other OS** (`boot-image tos162-uk`, launched with `--tos-dir`): TOS 1.62's `Kbdvbase` answers `$00000E6E`, its
nine vector longs are `$E0412E, $E03D08, $E03D08, $E03814, $E10C32, $E03336, $E03814, $E03CC6, $E03CD4`,
`vkbderr` is `$E03D08` (`4E 75` then TOS keyboard-error code), the word at `+$1C` is `$0100` → the app's `lea`
computes `$E03E24` (even) and the read at `+2` answers `$0EBD` with no fault — same code, two OS answers. TOS
1.62 ships no `.sym`: follow a trap vector into the ROM's dispatch table (trap #14 is vector 46, the long
at address `$B8`; its dispatcher's `lea N(pc)` names a table of a max-function word then longs indexed
by function × 4 — read the entry with `debug-mem`). The register of measured OS differences and the hash-keyed per-image patch plan
live in `design/os-incompatibilities.md` — a new difference extends that register, never a chip branch or an OS
ROM. `debug-break pc:<addr>` / `mem:<addr>` / `chip:<i>:<n>` / `time:<t>` / `record:<wire>`
arms a pause at that event; `mem:` fires on any RAM write to the byte, the instrument for naming a writer.
