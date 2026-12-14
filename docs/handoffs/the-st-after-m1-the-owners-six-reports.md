# The owner's six reports after M1's look — the brief

**Session** 2026-12-14, written the evening the owner looked at the page in his own browser (after #325's
record). Host the laptop (12th Gen Intel i7-12700H × 20). State taken on `origin/main` at **`e927666`**; the
shell is a **Release** build of `main` on **8080** with the owner's own store (`/opt/data/the-st/store`).

**In it:** six reports the owner made from his own look — quote them as he wrote them, in §1. **Named, not in
it:** **#319** and **#321–#324** (brief `docs/handoffs/the-st-319-324-page-after-m1.md`), and **#235** (the look's
record `docs/handoffs/the-st-235-m1-the-look.md`; his word on the two taste questions and the closure are still
owed — the six reports below are *not* that word).

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b after-m1-reports /opt/data/the-st-wt/after-m1-reports origin/main
cd /opt/data/the-st-wt/after-m1-reports
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-r
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug          # Build succeeded
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll

dotnet $H check-frame-rect | tail -1    # frame-rect PASS — no change is no rect, a full change is one, and a failed send is carried again
dotnet $H check-seam | tail -1          # seam PASS — the four members' messages, one binary frame, and a session that decodes without a socket
dotnet $H check-loader | tail -1        # (the STX loader's rows — read before touching report 6)
dotnet $H check-disk-mediach | tail -1  # (the disk mounted while the machine runs — report 2's neighbour)
dotnet $H boot --frames 1400 | grep -E "digest_sha256|stream_sha256|frames_to_desktop|pops_per_frame"
#   digest 6619156c… · stream c1df1cda… · desktop 864 · pops_per_frame 38 152.6 — the folds, unmoved
```

A report about the page is proved in a **browser**, and the browser session is shared (`session=` isolates it):

```bash
dotnet build src/TheST.Host -c Release
dotnet src/TheST.Host/bin/Release/net11.0/TheST.Host.dll --port 8080 --store /opt/data/the-st/store \
    --tos-dir /opt/data/cache/tos162-owner          # report 5: without --tos-dir TOS 1.62 is listed unavailable
#   prints the token; open http://localhost:8080/?token=<token> from Windows (localhost answers, 172.18.0.2 does not)
#   the page's door: window.theStCanvas() → {frame, drawn, skipped, asked, digest}
#   the seam answers status/drive-views/store on one websocket: {type:'projection', id, kind}
```

**The owner's own images for report 5** (all three exist; the shell reads none of them unless `--tos-dir` is
given): `/opt/data/attachments/tos162uk.rom` and `tos162fr.img`, `/opt/data/cache/tos162/` (`tos162uk.rom`,
`tos162fr.img`, `tos162fr-262145.img`), `/opt/data/cache/tos162-owner/` (`tos162uk.rom`, `tos162fr.img`).

## 1. The six, as he said them

> 1. the machine hangs when i click on anything after booting with emutos in color mode, see attached screenshot.
> 2. it is impossible to select a disk in any drive while the machine is off : again the disk insert / eject
>    should be independent of the status of the machine.
> 3. if i upload rick dangerous again, the disk image appears twice in the dropdown list.
> 4. drive B is tested before drive A during the boot, i don't know if it is normal.
> 5. tos 1.62 is not selectable event if i gave it to you before, it should still be in the cache.
> 6. if i try to boot on rick dangerous, nothing happens, the game doesn't load.

The screenshot shows the colour desktop with the menu bar, `DISK A`, `DISK B`, `TRASH`, `PRINTER`, both drives
empty, and the status bar saying `running` — i.e. it was taken **before** the click, or the page still drawing.

## 2. What was measured here, tonight — reproduced, not reproduced, partial

The instruments were the page's own digest (`window.theStCanvas()`), the `status` projection (`frames`,
`instructions`, `cpu`, `published`, `dropped`) and `drive-views`. The shell: Release, 50 fps, 840 × 284 colour.

| # | what was done | reading | verdict |
|---|---|---|---|
| 1 | **not reproduced here**: clean boot to the desktop (`a2adec95` at frame 1062, 7 219 518 instructions), one `pointerdown` + `pointerup` on the menu bar at `clientX 300, clientY 8` | desktop stayed `a2adec95`; instructions climbed 7.86 → 9.44 M with `cpu` alternating `running`/`stopped` (the guest's own STOP, normal idle) | **one synthetic click does not hang it**. The real click differs in at least one way: `lockPointer()` (Pointer Lock is granted from a trusted gesture; the harness' CDP cannot grant it), and down/up as separate events with the lock held |
| 1 | a shell process that **failed to boot three times in a row** after the first click-at-reset (`68335645` = the boot logo, frame stuck / instructions past **19 M**, `drawn` 49/s, `skipped 0`), then a **restarted shell** booted to the desktop first try | after the restart: desktop at frame 1 175 | **the trigger was not isolated** — one long-lived shell process got into a state where every boot stayed at the logo; do not build on it until it reproduces in a fresh process |
| 2 | machine **off** (after a boot), drive A's `select.insert` set to the disk + `change` dispatched | `cell` → `disk · in the drive, read at power on`, `select.value` = `79c2d1d15e908ed2.stx`, select **not disabled**, option enabled | **the seam accepts it** (it is #310's rule); the page was not blocking it either in this harness. What a real browser adds is in §3.2 |
| 3 | the store on disk | one entry: `79c2d1d15e908ed2.stx` (943 464 B), `spool.json` one name; `SpoolStore.Commit` is content-addressed — identical bytes → the same `<id>.stx`, `RecordName` renames rather than adds | **identical bytes cannot duplicate**; two entries mean two ids (see §3.3) |
| 4 | `Disk.cs:413` `ApplyBoard` | `port & 0x02 == 0 → 0` (DS0, drive A), `port & 0x04 == 0 → 1` (DS1, drive B), both active low, `_fdc.SelectDrive(selected >= 0)` — the ST's own wiring | **the machine's decode is right**; the probe order is the guest's (`drive-views`' `activity`/`motorOn` per drive during boot is the trace to take) |
| 5 | shell started without `--tos-dir` | options list `TOS 1.62 · United Kingdom` / `France` **disabled** with the title `no --tos-dir was given, so the owner's TOS 1.62 images are not on this start-up`; the images exist (paths in §0) | **the shell has no remembered path** — the flag is per start-up only (`BootImageCatalogue.Describe(image, tosDirectory)`), and no cache/default is consulted |
| 6 | **disk in drive A at power on** (clean: no disk → desktop at frame 1 062; with the disk → power off, insert, power on) | picture stayed `68335645` (the boot logo) at frame 3 855 / **16 385 062 instructions**, `cpu running`, `drive A: disk · track 0`, lamp dark; ejecting the disk and a power cycle → desktop again at frame 1 204 | **reproduced twice: a boot with a disk in A never reaches the desktop** (the guest retires instructions in a loop, the picture is the logo). The same disk in the *store* does not matter — only being in the socket at power on |

## 3. The suspects, in the order to test them

### 3.1 Report 1 — the hang on a click

- **S1 — the click is a mouse button held by the lock.** `lockPointer()` on `pointerdown` takes the Pointer Lock;
  the page posts `{kind:'pointer', dx, dy, button}` on every move while `capturing`, and `button: 0x02` on
  `pointerdown` / `0` on `pointerup`. If the machine keeps reading the button pressed (a released packet lost, or
  the seam's `button` bits swapped relative to `Controllers.Move`'s `leftButton`), the AES sits in its
  button-down wait loop: it redraws nothing, the CPU runs, the picture is frozen — exactly the shape seen. Check
  the seam's pointer path (`SeamSession.Post` → `PointerAccumulator` → `Controllers.Move`) for the two button
  bits and the **release** packet, and compare with `check-input-post`.
- **S2 — the AES's own menu loop.** A click on the menu bar opens a GEM menu (a drag-track loop). If the
  emulated mouse's motion packets during a drag are dropped (the pointer lock giving large `movementX` in one
  packet?), the guest could be spinning. Instrument: harness `boot` with the menu open? Cheaper: a manual trace
  of the IKBD packets at the door (the seam's `post-ack` / the IKBD model's record) for a scripted press-release.
- **S3 — a machine-side fault, not input at all**: the same freeze showed up in one shell process *without* a
  click reaching the machine (the boot-logo freeze above) — so before blaming the input path, run
  `boot --frames 1400` twice in the same process and once per process: if the guest reaches the desktop every
  time in the harness, the freeze needs the shell's loop and not the input.

### 3.2 Report 2 — "impossible to select a disk in any drive while the machine is off"

- **S1 — the pointer is still captured/ locked.** `setCapture(false)` runs on `Escape`, `blur`, a lost lock and
  `pointerlockchange` — **not on a power-off**. With the lock held the cursor is hidden and every click lands on
  the canvas, so the `<select>` cannot be opened from a real browser (the harness' CDP click cannot test this: it
  cannot grant a lock — the same limit #309's record names). Check in a real browser: power off → is
  `document.body.className` still `capturing` and `document.pointerLockElement === canvas`? If yes, a power-off
  (and a pause) should drop capture, or the page should say so.
- **S2 — the select's option is disabled** because the store says the disk is in *another* drive
  (`insertedIn` from the spool, `showStore` disables `elsewhere`). With the machine off after a mount in A, drive
  B's copy of the option is disabled by design — reproduce the owner's exact sequence (was the disk in A? B?).
- **S3 — the projection's `insertedIn` with the machine off.** `store`'s `insertedIn` is the *socket's* since
  #310; check `StoreJson` for the machine-off branch and the page's `showStore` signature — a value that never
  flips leaves the select holding an option that is not in its list (trap 4 of `the-st-304-310-page-doors.md`).

### 3.3 Report 3 — the same image twice in the dropdown

Two entries means **two ids**, because `Commit` is content-addressed (`<hash>.stx`; `if (!File.Exists(path))`
write it, then `RecordName`). So:

- **S1 — a write-back**: the guest wrote to the disk (the spool flushes on eject / power-off), `Refile` (or
  `Adopt`) renames to the new bytes' hash and `RecordName` keeps the display name — the *old* `<id>.stx` would
  have to survive beside the new one, and both list under the same name. Print `store.entries` ids before and
  after a boot-with-disk + eject, and `ls` the spool directory after each step.
- **S2 — the uploaded file is not byte-identical** (a trailing byte, a `.stx` vs a `.st` of the same game): two
  ids, same display name. Compare the upload's hash with the listed ids.
- **S3 — the page's `showStore` rebuild**: `storeSignature` is `JSON.stringify(entries.map(handle, name,
  insertedIn, error))` — an entry that changes `insertedIn` rebuilds the options from `entries`; a duplicate in
  the listing *is* a duplicate in `entries`, so it is a spool question, not a DOM one.

### 3.4 Report 4 — drive B before drive A at boot

The decode is right (§2), so the order is what the **guest** does. Take the trace: `drive-views` polled at 50 ms
through a boot (or `probe-disk`/`check-disk-mediach`'s rows if they already log the selects) and print
`drives[0].activity/motorOn` and `drives[1].activity/motorOn` per sample. Two possible answers to hand the owner:
EmuTOS probes both (its boot code checks A then B, or B then A — read `roms/emutos-1.4/src/bios/boot.c` /
`floppy.c`), or the **lamp's** meaning misleads (the lens follows `motorOn` = *selected*, not *reading*, and the
AES/TOS re-selects B for its own check). Either way it is a sentence for the owner, not a rule.

### 3.5 Report 5 — TOS 1.62 should still be in the cache

The shell lists TOS 1.62 only with `--tos-dir DIR` at start-up (`Program.cs:831`, `BootImages.cs:299`); the
images the owner gave are in three caches (§0) and none is consulted by default. Decide with the owner's taste:
a **default directory** (a well-known cache path, tried when `--tos-dir` is absent), or the shell **remembering**
the last `--tos-dir` (a small `the-st/shell/1` state file beside the store), or a line in the page telling him
the flag. The option titles already say why it is unavailable — keep that sentence whatever the default is.
Also check: `tos162fr.img` in `/opt/data/attachments` is **262 145** bytes (the extra byte is the French dump's
header); `scripts/tos162-check.sh` and the accept-list decide what is a legal image — make the default point at
the directory whose images verify.

### 3.6 Report 6 — booting Rick Dangerous "nothing happens"

Reproduced: with the disk in A the boot stays on the **boot logo** (digest `68335645`) while instructions climb
past 16 M; the drive reads `disk · track 0` and the lens is dark; no desktop, so the game never starts.
Suspects, cheapest first:

1. **the guest is looping on the boot-sector read** — EmuTOS reads track 0 sector 1 side 0 and its CRC never
   passes (the side-select trap's sibling, #127's cousin), so it retries for ever. `check-loader` /
   `probe-disk` on `79c2d1d15e908ed2.stx`: can the loader deliver the boot sector? Then a harness `boot` with the
   image in A (the harness's own boot with a disk: check `BootCommand`'s disk flags — if it has none, adding the
   same mount the shell does is the row to write).
2. **the STX container's protection is on the boot sector** (weak/fuzzy bits, a different sector layout): the
   same image in a `.st` form should boot; if the `.st` boots and the `.stx` does not, the loader's answer for
   this image is the ticket (find the loader's refusal sentence — it is supposed to be reported, not hung on).
3. **the FDC's Type-II read on the image's track 0**: `check-fdc`/`check-disk` are green, so this is the
   per-image path — take the FDC trace for the first track-0 read and see what the controller answers and what
   the guest does with it (RNF? CRC error → retry loop?).

## 4. What to do with this

1. **File the six as tickets** (one per report, `bug`, each carrying its §2 row and its witness): #1 the click
   hang, #2 the off-select, #3 the duplicate, #4 the probe order (a question — `question`/`wayfinder:research`
   if it is the guest's own behaviour), #5 the TOS cache, #6 the boot from the image. Name them here, in the
   record of the sitting that files them.
2. **#6 and #1 are the ones that stop the owner using the emulator** — take them first, in the harness where
   they can be measured (`boot` with the image in A; the pointer packets at the seam), then in a browser.
3. #2 and #3 are the page's and the spool's; #5 is a start-up decision; #4 is a sentence for the owner.
4. **#235 stays open on his word**, not on these: the look happened and the record is #325's — the four taste
   answers in `docs/handoffs/the-st-319-324-page-after-m1.md` §8 are still what closes it.

## 5. Traps

1. **`browser_exec` has one shared browser per session name.** Another session's shell on **8081** navigated
   this sitting's tab mid-run (`goto_url` on a new URL replaced the page). Use `session="a-name"` for a probe
   that must not be stolen, and re-read `location.href` before trusting a reading.
2. **The picture's digest is the offscreen buffer's** — a page that is stale and a machine whose guest stopped
   drawing look the same from `window.theStCanvas()`; `status.frames`/`instructions` tell them apart (frozen
   frame + climbing instructions = the guest is running, the picture is not changing).
3. **`cpu stopped` is the guest's own STOP** (the desktop idle), toggling `running`/`stopped` every VBL is
   normal — do not read it as a fault.
4. **The lamp is the motor line, not a read** (`motorOn` = selected, #268/#274) — report 4's observation is
   about the *order of selection*, and the `drive-views` `activity` is the sound detector's so it flickers.
5. **A Pointer Lock cannot be granted by the harness' CDP** (a trusted gesture is required): anything that
   depends on the lock — the click hang's real shape, report 2's S1 — is the owner's browser or a manual check.
6. **The store's `Commit` is content-addressed**: identical bytes cannot make a second entry. Before chasing a
   duplicate, print the ids.
7. **`--tos-dir` is per start-up** and the TOS 1.62 images are the owner's (never committed): the accept-list
   hashes decide, and a default path is a design choice to ask about.
8. **Do not run `git checkout` in `/opt/data/the-st`** — it is a shared tree with other sessions' work on it;
   every sitting works in its own worktree on its own branch.

## 6. Reading list

- The six reports' quote (§1) and this file's §2 rows.
- `docs/handoffs/the-st-235-m1-the-look.md` and #235's comment — the look these six came after;
  `docs/handoffs/the-st-315-after-canvas-base.md` — `window.theStCanvas()`, the resync.
- `ui/main.js`: the pointer handlers (1370-1510: `setCapture`, `lockPointer`, `pointerdown`/`pointerup`,
  `post`), `showStore` (914-960), the 500 ms beat (`setInterval`, 1521), `theStCanvas` (602-626).
- `src/TheST.Emulator/Seam/SeamSession.cs` (Post → pointer), `Projections.cs` (`StatusJson` ~250, `DriveViewsJson`
  268-320, `StoreJson` ~330), `src/TheST.Emulator/Media/SpoolStore.cs` (`Commit` 433, `Refile`, `Adopt` 479,
  `RecordName`, `DisplayName` 683), `Seam/BootImages.cs` (231-320, `--tos-dir`), `TheST.Host/Program.cs`
  (`--tos-dir` 831).
- `src/TheST.Machine/Chips/Disk.cs` (405-435: `ApplyBoard`, the select decode and the side polarity),
  `Chips/Floppy.cs` (315: `SelectDrive`), `Chips/DiskDrive.cs` (196: `DriveSelect`).
- `tools/validation-harness`: `CheckLoader.cs`, `CheckDisk.cs`, `CheckDiskMediach.cs`, `ProbeDisk.cs`,
  `BootCommand.cs` (its disk flags), `CheckFrameWire.cs` (the page model, #315), `ProbeFrame.cs`.
