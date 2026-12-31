---
name: the-st-boot-instruments
description: "Use when measuring or debugging a the-st boot run."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, boot, harness, instruments, debugging, vdi, aes, desktop]
    related_skills: [the-st-handoffs, the-st-perf-measurement, the-st-68000-core]
---

# Measuring a `the-st` boot: the window, the dump, the guest's own calls

A `boot` run is the tree's window on the machine: it boots EmuTOS to the GEM desktop, samples the
guest's sysvars, and can hand out the screen, the picture and a log of the VDI's and the AES's own
calls. Every defect that looks like "the guest does not do X" is a question about *that window* before
it is a question about the emulator, and this skill is the order in which to ask it.

Boundary with the neighbours: frame time and the G8 host rules are `the-st-perf-measurement`; the
core, the corpus and the bench are `the-st-68000-core`; briefs and records that quote these readings
are `the-st-handoffs`.

## When to Use

- A ticket whose symptom is a picture or a drawing: "no glyph reaches the screen", "the icons are
  missing", "the menu does not drop".
- A ticket whose symptom is a call that does not happen: "the VDI's text path bails out", "the blitter
  is never woken".
- Any reading of the gold boot that will be quoted in a brief, a record, a PR or a gate row.
- Grading the machine on an operating system **other than EmuTOS** — a user-supplied TOS 1.62 image,
  its accept-list and the readings that need addresses without a `.sym`: §8.

## 1. First: does the window cover the state the artefact describes

**Anchor a measurement on the state it is a measurement of, never on the earliest milestone that
mentions the subject.** The boot's settle window runs a fixed number of frames after a mark; when that
mark is a start-up hand-over, the run ends mid-start-up and every artefact taken there is the program
*before* the thing you are looking for.

- `run.state` carries `frames_run`, `frames_to_desktop` (the frame the guest first executes the
  desktop's text — the AES handing the screen over), `paint_frame` (the desktop's own first
  `_evnt_multi`: the paint is finished and the app waits on the keyboard) and `face_bar`/`face_desktop`
  (pixels of the screen that are neither the palette's 0 nor the desktop pattern's 2).
- The gap between the two marks is real and large: on an empty drive TOS spends three floppy probes at
  its own 1.2–1.5 s timeout each before the desktop draws, so the paint lands a few hundred frames after
  the hand-over. That cost is the NoDisk ruling (`design/disk-path.md` §5), not a defect.
- The window counts from the paint and falls back to the hand-over only when the image carries no
  `_evnt_multi` symbol. A run that never paints runs to `--frames` and says `paint_frame=never`.
- **A dump is only as valid as its window.** Before reading a screen, check `frames_run` against the
  frame the state exists at; a screen that holds the AES's shell tree and the pattern is not evidence
  about the desktop at all.
- `--keep-frames` cancels the settle cut entirely and runs exactly `--frames`: use it when the frame you
  need is past the desktop, or to prove the desktop is static (the same screen dump at two later frames
  is byte-identical).

## 2. The instruments, and the question each answers

```bash
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H boot --frames 1400 --screen-out /tmp/s.bin --out /tmp/run      # the guest's screen + palette
```

| flag | what it answers |
|---|---|
| `--floppy PATH` | mounts an image in drive 0 (`DiskImageLoader.Open`, the five readers): the boot then runs the **guest's** program, so §6 applies before any reading is trusted |
| `--screen-out PATH` | the 32 000 bytes at `_v_bas_ad` plus the sixteen palette words (big-endian): what the **guest** wrote |
| `--frame-out PATH` | `Video.Frame` and its sha256: what the **paint** made of it (the two together localise a missing glyph) |
| `--vdi-log PATH` | one line per entry at the VDI's own doors: the caller's `CONTRL`/`INTIN`/`PTSIN` (through `_local_pb`), the workstation's font and clip words, `ptsout`/`intout`, and sixteen words of the stack |
| `--watch SYM[,SYM]` | any `.sym` names, at their entry, with the return address and the stack — the guest's call ladder |
| `--peek ADDR:LEN` | guest memory at the end of the run, words beside their ASCII: a tree, a TEDINFO, a workstation |
| `--click X Y` | a pointer walk and a press pair (down +6, up +10) posted at `paint + 20` frames, then the second press of a double click at +16/+20: a single press only *selects* (the AES redraws the icon in its selected state and draws nothing else), the drive — and its `I/O error number 35` dialog — opens on the double click. **The presses are 10 frames apart because the AES's `gl_dclick` (450 ms over the VDI tick, `aes/gemevlib.c:305`, `aes/geminput.c:120`) is ~22 frames — the old +6/+46 pair (40 frames) was past it and only selected; verified 2026-12-28 (#698)** |
| `--click FRAME:X:Y[:d]` | #698: the same option repeated is a **script** — a click at the run's absolute frame FRAME (`--peek-at`'s clock), a single press pair unless `:d` asks for the double press (+6, +10, +16, +20). Launch a desktop app as a list (Disk A `470:33:44:d`, the `WORDPLUS.PRG` icon `700:225:237:d`, the dialogs' OK `1650:252:362` / `1950:271:229`), then `--type abc --type-frame 2250` and `--scancode 0x1C:2300:2301` for Return. The run's settle counts from the script's last action, not the desktop's paint; `run.state` carries `clicks=`, `click_frames=`, `pointer_events=`. A launch's frames are deterministic on one image/disk: measure them by booting with `--keep-frames --frames F --screen-out` at candidate F values (EmuTOS 1.4 UK + the 1st Word Plus disk: desktop 381, paint 426, window by 620, item selector by 1550, editor 2150) |
| `--probe-every N`, `--ring` | the once-N-frames probe line, and the last forty instructions in `probes.log` |
| `--pexec FRAME:PROGRAM` | #719: start a GEMDOS program from the host with **no desktop click** — at the frame boundary the stub (`clr.l slot.l`; `move.w #$2300,sr`; `Pexec(0, PROGRAM, "", NULL)`) is poked at `(SSP - 0x400) & ~1` below the supervisor stack and posted into the first free `_vblqueue` slot (TOS's VBL handler jsr's every non-null slot in supervisor mode, `bios/vectors.S:436-447`): the guest itself calls Pexec on the next VBL, no CPU state is touched. `PROGRAM` is the GEMDOS path after the first colon (`A:\MONKEY.PRG`); `run.state` carries `pexec=FRAME PROGRAM (stub at $…, N bytes; vblqueue slot S at $…), slot_after=00000000` (the stub's own `clr.l` clears the slot — one call, not every VBL). A pexec run leaves the program owning the machine: the boot exits 1 when the child masks the desktop's interrupts or sits stopped (grade the run by `frames_to_desktop`, the peeks and `stuck_frames`), and exits 0 when the child runs at the desktop's own GEMDOS mask as `check-pexec`'s does (#734). Verified 2026-12-29 (#719): `monkey.st` (9331) reaches the Medway Boys cracktro at frame 1500 from a pexec at 1000 under TOS 1.62 UK, and guest code at 1500 from a pexec at 800 under EmuTOS 1.4 UK. **#734:** the stub's mask is `#$2300`, not `#$2700` — EmuTOS's GEMDOS entry passes the caller's IPL to the child (`sp->sr = get_sr() & 0x0700`, `bdos/proc.c:549`), so a `#$2700` stub starts the child at IPL 7 and a GEMDOS `Crawcin` in it executes `stop #$2700` for ever (`pc $00E13CC2`, `stuck_frames` climbs); `check-pexec` now grades the child's SR (`0300`), a Crawcin over a `--scancode 0x39` Space and `stuck_frames=0` — 13 ok — and Gods `9309` `--pexec '1200:A:\ALTAIR.PRG'` reaches the trainer prompts (picture `e16bf3de…` under both ROMs at frame 3000) and the dungeon playfield at frame 30000 under EmuTOS too |

Report `face_bar`/`face_desktop` before believing a picture ticket: they are two counts, red at zero
and green at a few hundred, and they cost nothing beyond the boot the gate already runs.

## 3. Reading the guest's own state

- **The C build passes its arguments on the stack, not in registers.** A watch line's `d0 d1 a0 a1` are
  leftovers; the arguments are at `A7+4` onwards (a `WORD` pair packs into one long, so `just`/`font`
  share a slot). Reading `d0` as the first argument invents an argument that is not there — the first
  version of this instrument did exactly that and produced a "garbage font".
- **A `.sym` range is not an entry.** Counting instructions whose pc falls between a symbol and the next
  includes whatever the linker put next door; 282 instructions "inside `_v_gtext`" can mean the routine
  was never entered. Watch the entry address (`--watch`) or count entries, not addresses in a range.
- **The VDI's block is read through `_local_pb`**: `_GSX_ENTRY` copies the caller's five array pointers
  there (CONTRL, INTIN, the *local* PTSIN copy, INTOUT, PTSOUT), so a dump taken *inside* a `_vdi_v_*`
  routine is the caller's block. Read the fields the VDI actually reads, not the count fields a GEM
  manual describes: `CONTRL[1]` is the PTSIN entry count (`vdi_asm.S` reads `2(a0)`), the source and
  destination MFDB pointers sit in `CONTRL[7..8]` and `CONTRL[9..10]` (`vdi_raster.c` `setup_info()`)
  with `fd_addr == 0` meaning the screen, and the first argument is `INTIN[0]` (for `vro_cpyfm`, the
  writing mode) — a live `vro_cpyfm` block read `CONTRL[2] = 0` while `INTIN[0] = 3` was in use.
- **The AES's own arrays are `_contrl`/`_intin`** and they hold the *previous* VDI call's values between
  calls: an `_ob_draw` entry sees `contrl` from whatever ran last, so never read a call's opcode from a
  function that does not dispatch on it.
- **The low-res screen layout** for any decode: `base + line*160 + (x/16)*8 + plane*2`, bit
  `15 - (x % 16)`, and a palette word's nibbles are rotated (`nibble * 17` to a byte). A decoded
  320 × 200 dump is the fastest way to see whether a title, an icon or a label is *there*.

## 4. What the desk's own start-up looks like

`references/desktop-start-up.md` carries the ladder with its `.sym` names — hand-over, resource copy,
`EMUDESK.INF` probe, icon blits, the menu bar, the event loop — and the AES/VDI doors (`_GSX_ENTRY`,
`_screen`, `_vdi_v_*`, `_gsx_tblt`/`_gsx_blt`, `_gr_gtext`, `_ob_draw`, `_mn_bar`). Load it before
watching a boot, so a name in a log line is a station rather than a surprise.

## 5. Traps that cost sessions

1. **The AES's `v_string` poll is not a drawing call.** Six a frame, `CONTRL[3] = 2` with
   `INTIN = 0xFFFF, 0`, is `gsx_char()`'s non-blocking key read. A histogram of VDI opcodes that ignores
   the arguments reads the event loop as text.
2. **A pointer that is on the screen proves the blit core, not the path.** The desk's icons arrive as
   `vrt_cpyfm` (opcode 121, transparent) and the menu's save/restore as the `vro_cpyfm` family; counting
   one and concluding the other reads green while the screen is empty.
3. **A Python disassembler's m68k decode drifts on this ROM.** A decoder returned `$aaaaaaaa` for an
   absolute-long `$0000909a` and `-$5556(a7)` where the bytes were `$10(a7)`, on instructions it had
   decoded correctly a minute earlier. Cross-check every quoted instruction against the raw bytes
   (ROM file offset = address − `$E00000`) or the vendored decode in `research/vendor/m68000`.
4. **An empty or held screen is a timing claim.** Dump *while* the button is held (`--keep-frames` with
   `--frames` short of the release) and prove the desktop is static by dumping twice, or the artefact
   says more about the frame than about the machine.
5. **A guest call mid-boot has a cheap door**: `_vblqueue`'s eight slots take a code address that the
   ROM `jsr`s every VBL in supervisor mode, no filesystem needed. `make-disk` writes a formula, not a
   FAT12 filesystem, so an AUTO-folder PRG is a separate instrument.
6. **A reading is only as good as the host it was taken on.** This box is a Windows host with a WSL VM
   inside it, and other sessions boot `validation-harness` from their own worktrees — each boot pins a
   whole core — while `loadavg`, `cpu=` and `cores=` in `run.state` describe the VM only, never the
   contention. A row that lands just over budget, or a boot that runs long, is a host artefact until
   proven otherwise: list the live harness runs on the Linux side, sample the Windows side
   (`host-resource-triage`), and re-run on a quiet host before quoting the number in a brief, a record or
   a gate row.
7. **A highlight is a drawing and its count points the wrong way.** `face_desktop` counts pixels that are
   neither palette 0 nor the pattern, so an *inverted* cell lowers it while the cell's changed pixels rise
   (a selected icon read 1307 → 1291 with the cell 622 → 480 changed). Quote the changed-pixel count
   against the pristine desktop's `--screen-out` when the subject is a drawing, and the face count only
   beside it.
8. **The guest's own path is the reference for a device's drawing.** When a picture the *device* draws
   (an icon redraw through the blitter, a window through the DMA) is wrong, draw the same input twice: on
   the branch, and on a detached worktree at the commit before the device is reachable to the guest (its
   decode still faults, so the guest takes its CPU path). Same ROM, same `--click`, same frame count — the
   two `--screen-out` dumps must agree, and the delta is the device's, never the page's. Do not be
   surprised that the boot's own desktop is right while the redraw is not: the AES paints the first
   screen with the CPU and reaches for the device only on later redraws.
9. **When no reference exists, the candidates are the experiment.** A disputed device semantics — what a
   suppressed read leaves in a shifter, what an overflow writes — has nothing to diff against, so implement
   each candidate behind **one** environment switch in the model, run the same boot
   (`--frames N --click X Y --screen-out`) once per mode, and decode every dump the same way against the
   pristine one. Judge by the **changed pixels read row by row**, never by eye and never by the face count
   alone: the wrong modes show as a phase shift (a one-pixel checkerboard down a band of rows) at a diff
   count as good as, or better than, the right one — the count does not choose, the rows do. Then delete the
   switch before the commit, land the winner with a check row whose expectation is written out as
   arithmetic in its own comment, and keep the losing modes' dumps outside the checkout.
   Two traps inside the trace that feeds this: the guest drives a register file in **mixed sizes**, so a byte
   write to a word field arrives duplicated in both lanes and a word-oriented trace reads `7` as `$0707` —
   print the size and both lanes; and a chip's skew/remainder **persists across transfers**, so a check row
   must prime it deliberately instead of inheriting whatever the last boot left there.
10. **A disk inserted *after* boot is `--insert-at FRAME:PATH` on `boot`** (a probe does the same with
    `machine.Disk.Drive(0).Insert(media, instant)`; the swap fires on that frame boundary). Pick a frame
    after the first disk's own reads have finished and before the guest polls for the second: a loader
    polls by re-reading a sector and comparing its last word (a pair of alternating PCs in a tight loop),
    and with the wrong media in the drive it never leaves that loop; inserting during the first disk's
    read loses bytes instead. `_drvbits` (`$4c2`) and `_nflops` (`$4a6`) are the drive list rather than the
    medium, so a peek of them proves nothing about an insert — grade with the run's insert line (the
    frame and machine time it reports) and what the guest goes on to read. **The guest's own semantics are in the vendored EmuTOS source**
    (`roms/emutos-1.4/emutos-src-1.4.tar.gz` → `src/bios/floppy.c`), whose "Handling of media change" comment
    outranks any reading of the model: it is where a status bit's *second* meaning (write-protect high also
    meaning "no diskette") and the latch that turns it into `MEDIACHANGE` are written down, and it is the
    sentence that decides whether a status composition is wrong or merely unexpected.
11. **A silent chip can be a muted mixer.** A guest can program a sound chip perfectly and still produce
    nothing, because the PSG reaches the machine's mix only through the LMC1992, whose power-up is -80 dB
    with its input selector closed — and the ROM only opens it if its own hardware probe says this is a
    machine that has one. Before filing "the chip makes no sound", read the mixer's state off the model
    (volume, input selector, the channel's gain) beside the chip's registers: a healthy register file and a
    zero gain is the *mixer*, and a guest that must be heard has to open it itself. The same shape recurs:
    a probe that answers where real hardware bus-errors makes a guest take a fallback path, and the
    symptom is a feature that is silently never used. **Two mechanisms produce it and each is graded at
    the decode, not at the model's state:** a page that *answers its whole window* — a decode claiming a
    256-byte block and answering every byte means the guest's probe never faults, so its "does this
    machine have the feature" question answers *no*; and a shift frame placed **one bit low** — the
    command sits in the register's top bits and bit 0 is the stop bit the mask clears, so reading the
    low bits as the frame decodes every message as device 0 and the part ignores it. Grade both by
    driving the bus and counting faults, and always afterwards by the guest's own path (the ROM opened
    the part by itself; the tone reaches the mix without the fixture's help).
    `references/boot-sector-guests.md` §4 carries the registers and the frame's shape.
    **The reverse shape is the same defect with the sign flipped, and it is the one a second OS catches:**
    a rule that makes every read of a device window a bus error breaks a shipped guest that *clears a word
    in that window*, because `clr.w`/`clr.l` is a read-modify-write on the 68000 — the guest reads the
    register before it writes it. Exempt an access whose own bytes lie inside a register's span, keep the
    single byte of a gap faulting (the Falcon-vs-STE probe depends on that half), and treat an exception
    storm ending in `HALT` at a low PC with garbage sysvars as the signature of a device answering wrongly
    a few frames into the boot: read the **first faulting access** (address, size, PC) before anything else.

## 6. A real title on the drive — the compatibility rung

With `--floppy` the run stops being a measurement of the desktop and becomes a measurement of some
other program. Four things change, and each has cost a report.

- **The window's marks may never arrive.** A TOS-formatted volume mounts, and a volume with an `AUTO`
  folder autoboots its program, so the run never reaches the desktop: `frames_to_desktop` and
  `paint_frame` read `never`, and that is the *guest*, not a defect. Run with `--keep-frames` and a
  frame count chosen for the title, and quote `disk_reads`, `disk_commands` and `disk_bursts` from
  `run.state` as the evidence that the drive served it — never the absence of the desktop.
- **A frame dump is a buffer, not a picture.** `--frame-out` writes `frameColumns × frameRows` 16-bit
  `0RGB` words plus a sha256; the owner's eyes need a converter to PNG before a picture can be judged.
  Read `--screen-out` beside it: the guest's own bytes at `_v_bas_ad` and the paint of them are
  different instruments, and only the pair says whether a wrong pixel is the guest's or the paint's.
- **Compare against a reference emulator by shape, not by bytes.** The model diverges by ruling: a
  313-line frame is 641 024 ticks (20.032 ms) against the reference's 20.000, a video group is four
  fetched words delivered at one instant, the sound clock is 0.133 % off the board's. A byte-diff reds
  on titles that are modelled correctly, so the reading is a **named divergence per title**: what drew,
  what did not, and which class explains it. And a title that **halts or glitches** where the reference
  runs on is not judged by shape: run it on the vendored Hatari first (headless, realtime, control-socket
  recipe in the `the-st-handoffs` skill's own `reference-emulator-oracle.md` reference); if the reference
  passes the frame where the guest faults, the halt is the model's timing phase, not the guest's fault
  path — do not patch the guest.
- **Images are copyrighted and never enter the tree** — a scratch cache outside the checkout, like the
  corpus. And a compatibility claim is not a gate row (the acceptance test is "boots to the desktop"),
  so this rung's product is a disposition per title — works / diverges in class X / format not
  supported — never a pass or a failure, and never a reason to soften a gate.
- **A title that hangs mid-load is measured with an Observer probe, and the probe's `pc` never comes
  from `Cpu.PC`.** `machine.Cpu.PC` is the address unit's output (`_au`), which mid-instruction is an
  operand address — per-frame sampling prints plausible low-RAM values that look like code. Use
  `Emulator.Observer = (instant, opcode, pc) => …` (works in Release; `CycleObserver` is Debug only),
  and a scratch console app driving `new Machine` + `Engine.Run(f * 641_024)` per frame for anything
  between the frame boundary and `--ring`'s last forty instructions. A repeating 14-byte (7-word)
  pattern in low RAM is a group-0 exception frame storm, not code; `HALTED … sp=ffffffee` is the
  double bus fault after those frames overwrite the vector table. Trace-mode self-decrypting loaders
  (SR T=1, trace handler at vector 9 using the exception vectors as rolling XOR key) are a known
  shape: check that every executed opcode equals the handler's decrypted plaintext before suspecting
  the CPU. **Depth:** `references/stalled-title-diagnosis.md` — the probe recipe, the frame format,
  the handler's instruction pattern, the LCG arithmetic check and the disposition (ticket with what
  is ruled out). §5 covers reading the machine's own phase from a probe — raster line through
  `SystemControlUnit.LineGeometryAt`, timer-B/DE counters at a hit, the 2-byte stack-frame decode, the
  shared-stack re-entrancy shape that makes a guest crash look like a machine bug, and the half-disk
  `.st` trap.

## 7. When no shipped guest reaches the chip: a boot sector

Some subjects have no guest at all — a tone, a video mode, a device the desktop never touches — and the
cheapest witness is 512 bytes of boot sector: no filesystem, no linker, no AUTO-folder PRG. The recipe is
`references/boot-sector-guests.md`: the `$1234` checksum that is the *only* door TOS opens, the sector's
shape, the two instants (`_dskbufp`, then the jump) that prove the guest ran, the PSG/LMC arithmetic a
tone needs, and the trap that catches a wrong guest. Read it before writing one — the door is not the
signature, and a sector TOS skips is silent for the wrong reason. §7 of the reference adds the literal
FAT12 fixture disk, the WD1772/DMA loader a boot-sector guest can drive directly, and the GEMDOS
base-page witness through `_run` and the desktop's `_ui_start`.

## 8. A second operating system: the boot the EmuTOS rows cannot grade

Every section above boots the open replacement. The machine's own OS is a *different guest*, and it takes
paths EmuTOS never takes — a shipped BIOS's write-read-verify loops, its own timer setup, its own probes
of the sound block. Grading it is the same instrument (`boot --tos PATH`) with a different identity.

- **The identity is an accept-list, not a manifest.** The policy file (`roms/tos-hashes.json`) holds the
  accepted dumps with their provenance, the refused NTSC entry, a structural pre-filter and the country
  code table; the image is the owner's, lives in a scratch cache, and never enters the tree. The verifier
  applies, in this order: size (262 144, or 262 145 with one trailing `0xFF` that is stripped *before*
  hashing), header (`60 2E 01 62`), country byte at `$1D` (0 = NTSC = refused), then the hash. An unknown
  hash is refused, never booted.
- **A refusal row grades the sentence, not the exit code.** Build the fixtures from the owner's own image
  (flip one byte, zero the country byte, append a non-`0xFF` byte, truncate) and match each message: a typo
  in the arguments also exits non-zero, so an exit code alone grades nothing. The boot instrument's three
  exits are 0 (all green), 1 (a gate red) and 2 (no desktop) — an identity probe run (`--frames 1`) exits
  **2**, which is "verified and ran", never a refusal.
- **The readings need addresses and TOS ships no `.sym`.** Derive them from the pinned source tree's own
  linker map and keep them as *facts* in the tree, keyed by the image's SHA-256: an address plus the map
  and commit it came from is a citation; a symbol table is not something you may vendor. Sysvars are ABI
  (`_frclock $466`, `_hz_200 $4BA`, `_nvbls $454`); the IKBD ring is not (`ikbdiorec $CD2` in TOS against
  `$2564` in EmuTOS) — per image, always.
- **G6's application clause has a second owner.** `_gl_apid` is the AES's id for the *client* it started,
  and EmuTOS's desktop is one; TOS's desktop **is** the AES's own application inside the ROM, so it stays 0
  by construction and the witness is the desktop's own object tree (`_thedesk`) non-zero. Print which
  clause the row used, so the two systems' rows can never be read as each other's.
- **The two desktops land at different frames** (759 against 789 at 1 400 frames on the same tree): a moved
  desktop frame is itself the witness that the image which booted is the one that was asked for, and each
  image's digest pair is blessed separately.
- **A mono boot of either OS reds the rate rows**: the catalogue is the colour machine's, so quote a mono
  reading and gate nothing on it.

`references/second-os-gate.md` carries the acceptance recipe with the three refusals, the anchor
symbols the rows ask for, and the two chip defects a second OS found first.

## 9. Catching the write in a running guest — the seam's debug doors

When the symptom is "this byte of screen RAM is garbage after an action", the question is *which
routine wrote it*, and the seam answers it with no harness flag: drive the guest to the state through a
probe shell, arm `debug-break mem:<addr>`, trigger the action, and read the CPU and the VDI block at the
pause. The probe loop, the EmuTOS 1.4 UK address table (VDI entries, `_local_pb`, `vdi_info`, the blitter
register block and the `blit_frame` offsets) are in `references/seam-debug-and-vdi-probes.md`.

- **Pick a cell the action actually rewrites.** A `mem:` break on a byte the action leaves alone (a
  static title-bar cell) never fires; find the cell by diffing two 32 000-byte dumps at `_v_bas_ad`.
- **`debug-break mem:` fires at the batch boundary after the store**: the reported PC can sit a few
  instructions past the writing instruction. Name the writer from the cell's `setAt` plus a
  `debug-disasm` window, and confirm it against the code's own register writes (the blitter registers
  `$FFFF8A20…$FFFF8A3D` appear as `move.b/w #…` stores right before the `tas $FFFF8A3C` wait loop).
- **`debug-break pc:<addr>` is unreliable on a hot entry** (a `pc:` break on `_GSX_ENTRY` did not fire
  across a keystroke); a `mem:` break on the write the routine performs (every VDI call writes
  `_local_pb` at `$20CA`) does. Use the write, not the entry address.
- **A VDI block read at the entry is one call stale in PTSIN.** `_GSX_ENTRY` writes the pointers first
  and copies PTSIN afterwards, so a break on `mem:20ca` sees the current CONTRL/INTIN pointers but the
  previous call's local PTSIN. Read the caller's own block through `debug-cpu` `d1`.
- **`debug-mem <addr>:<len>` takes the length in decimal** (`:20` is 20 bytes, not `$14`); lengths that
  look hex silently read a different number of bytes. `debug-poke` and a `pause` are host writes while
  the machine is stopped.
- **Rule out a chip's flag with a fresh run, not a mid-run poke.** Poking a VDI's blitter enable after the
  artefact is on the screen only re-copies it; power-cycle with the flag set through `debug-poke` before
  the launch and retype. With the flag off the VDI takes its CPU path, so an identical picture rules out
  the chip model — and only the chip model, since both paths share the caller's arguments.
- **`debug-disasm` misprints some `move.b #imm,abs.W` operands** (the destination repeats the immediate,
  e.g. `11FC 0002 8A3A` prints as `move.b #$02,$000002`). Quote instruction words from `debug-mem` or from
  the ROM at `address − $E00000` and decode from those.
- **A GUI drive by seam pointer posts is fragile.** Icon and button coordinates move with the window's
  geometry and scroll state, the pointer starts at the desktop's centre and resets on power-on, and a
  dialog's default selection can differ — check the title bar (or the editor's screen dump) before
  trusting a run. The post's `dx`/`dy` must be **int**s: a float fails the request's integer decode and
  the server answers a bare error with no `id`, so the request/answer client waits for a timeout that
  reads like a hung machine. On a loaded host the desktop takes longer than a fixed sleep to paint: poll
  the screen dump's non-zero byte count before the first click.
- **Read the screen through `debug-mem`, not the page's frames.** 32 000 bytes is 125 small reads; a
  client that paints from the seam's frame rectangles goes stale the first time a frame is dropped,
  while screen memory stays true.

Depth: `references/seam-debug-and-vdi-probes.md`.
