# #304–#310 — the page and the seam's own doors: seven defects the owner found with his hands on it

**Session** 2026-12-13, reference host the laptop (12th Gen Intel i7-12700H × 20). **Every number below was
taken on `abc16fa`** (`origin/main`, 2026-12-13); this brief lands in the commit after it, so the fetch is
what dates it. **One file for all of them**, as the owner asked: the class is *the page's and the seam's own
doorways* — nothing here is a 68000 or a chip law except `A7`/`A8`, which are named as such.

## The seven, and the door each one stands in

| ticket | the door | the state on `abc16fa` |
|---|---|---|
| [#304](https://github.com/laurentprudhon/the-st/issues/304) | the store's display name | the name exists in `store/spool.json` and in the `store` projection; a live option read `76599b6b7eb11d88.stx`. **a fix, small** |
| [#310](https://github.com/laurentprudhon/the-st/issues/310) | `disk-insert` while the machine is off | refused twice in `Commands.cs` (`:224`, `:270`). **a fix, seam + host** |
| [#309](https://github.com/laurentprudhon/the-st/issues/309) | the pointer's capture state | `setCapture`/`lockPointer` at `ui/main.js:1287`/`:1302`. **a fix, page** |
| [#307](https://github.com/laurentprudhon/the-st/issues/307) | the gamepad's list | `refreshPads` at `ui/main.js:1055`; the owner's round is done — see his two rulings below. **a fix, page + one sentence** |
| [#308](https://github.com/laurentprudhon/the-st/issues/308) | the keyboard panel | `drawKeyboard` at `ui/main.js:362`; the table is picked once, at `src/TheST.Host/Program.cs:109`. **a fix, page + shell** |
| [#305](https://github.com/laurentprudhon/the-st/issues/305) | `drive-views.drives[].motorOn` | `Projections.cs:294` from `view.Sample.MotorOn`; `Chips/DiskDrive.cs:231`. **a search, probably #303's** |
| [#306](https://github.com/laurentprudhon/the-st/issues/306) | `drive-sound` on TOS 1.62's boot | the detector is `Audio/DriveSoundDetector.cs:62`; `check-drive-sound` PASS, and it benches a disk in and out, no guest. **a search, probably #303's** |
| [#311](https://github.com/laurentprudhon/the-st/issues/311) | the number of pads | `CommandSet.Pad` is **one** value; `Port()` clears the other socket. **a machine ticket**, #307's second half |

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main
git worktree add -b 304-310-page-doors /opt/data/the-st-wt/304-310-page-doors origin/main
cd /opt/data/the-st-wt/304-310-page-doors
cp -a /opt/data/the-st/roms/. roms/                       # the two EmuTOS images + the .sym files
cp -a /opt/data/the-st/research/keyboard-layouts.json research/keyboard-layouts.json   # tracked, but read it
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-304
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll
dotnet $H check-spool        # spool PASS  — the store's own row (H5): hashes, chunks, the two verbs
dotnet $H check-seam         # seam PASS   — H4: a recorded session decodes without a socket
dotnet $H check-host-loop    # host-loop PASS — the run loop's four sentences
dotnet $H check-drive-sound  # drive-sound PASS — “a disk in and out, the spindle's two edges, a click a step and a rattle a seek”
dotnet $H check-boot-image   # boot-image PASS, 21 assertions without --tos-dir
dotnet $H check-keyboard-rows 2>/dev/null || true   # #264's panel row; it counts positions, not widths
```

Those six are the baseline: **every fix in this file is expected to leave the boot's pair unmoved**
(`boot --frames 1400`: desktop 789, `2eb7e7e2… / 5c84df90…`, 37 641.0 pops) because none of them is a
machine ticket except `A7`/`A8` — and if one of those moves it, the row that moved is named there.

**A page change is witnessed in a real browser, not by a DOM read alone.** Start the shell on a probe port
and drive it with CDP (`--port 8095 --store /tmp/probe-304`), never on the owner's 8080.

## 1. Each ticket's own tree, separately

### #304 — the store's display name

| claim | the tree today |
|---|---|
| the picked name is kept | `store/spool.json`: `{"names":{"76599b6b7eb11d88":"Rick Dangerous - Firebird (UK) (France).stx"}}` |
| the projection carries it | `Seam/Projections.cs:354` writes `name` beside `id` (`:343`) and `handle` — the shape is already right |
| the page uses it | `ui/main.js:849` builds the option's **text** from `entry.name`, its **value** from `entry.handle` — so the page is not the suspect |
| what a live session showed | the option read **`76599b6b7eb11d88.stx`**, i.e. `entry.name` was the spooled **file's** name |
| the reader | `SpoolStore.DisplayName(id, fallback)` (`SpoolStore.cs:616`) answers `_names[id] ?? fallback`; `ReadNames()` runs at `:85`, before `Refresh()` at `:87` |

**So the first ask of this ticket is one read, not a fix**: `curl` the `store` projection (or log
`SpoolEntry.Name` for the mounted entry) and say whether the loss is `DisplayName`'s key
(`_names` holds the bare hash, `DisplayName` is called with `held.Id`) or a second list.

Second defect, measured the same session: after a mount the select's **`value` was
`79c2d1d15e908ed2.stx`, an id in none of its own options**. Compare `StoreJson`'s `id`/`handle` against
`DriveViewsJson`'s mounted handle — one of them is not the store's.

### #310 — a disk is a mechanical action

| claim | the tree today |
|---|---|
| the verb refuses while off | `Commands.DiskInsert`, `:224` (*"disk-insert: the machine is off"*) and again at `:270` |
| the host's insert needs a machine | `MachineHost.Insert(int drive, LoadedImage image)`, `:199`; `Eject`, `:221` |
| the page does not disable the select | `ui/main.js:934`'s `change` handler sends the verb in either state |

The owner's ruling, verbatim: **“we need to able to insert / eject a disk while the machine is off or on at
any time, this is a mecanical action.”** So the mount is the *media*, and the machine learns it at the next
`power on` — the same shape #295 gave the boot image (a start-up input, chosen while off).

### #309 — a capture that cannot be re-armed

| claim | the tree today |
|---|---|
| the arming | `pointerdown`/`pointermove` over the canvas → `setCapture(true)` + `lockPointer()` (`ui/main.js:1332`, `:1368`) |
| the release | `Escape` and `pointerlockchange → null` end it (`:1347`), `pointerleave` too (`:1338`) |
| the suspicion | a `pointerleave` after a released lock clears the same flag the `pointermove` arming tests; and Chrome refuses a lock for a short window after `Escape` |

### #307 — the gamepad's list, with the owner's two rulings

Owner, verbatim:

> for #307, yes it works if i click on a button while in the page - so this must be said in the UI

> on additional bug for #307 : the browser detects properly two joysticks on the host, they both appear in
> the dropdown lists for port 0 and 1, but if a select one od the two joysticks in port 0, i correctly
> can't select the same joystick in port 1, but i incorrectly can't select the other joytick in port 2

| claim | the tree today |
|---|---|
| the list is the browser's | `refreshPads` (`ui/main.js:1055`) rebuilds from `navigator.getGamepads()`; `gamepadconnected`/`gamepaddisconnected` at `:1094`/`:1095` |
| Chrome's arming | a pad is exposed only after a button press in the document — **confirmed by the owner** |
| the one-pad rule is the seam's | `CommandSet.Pad` is one value (`Port0 == Joystick ? 0 : Port1 == Joystick ? 1 : -1`) and `Port()` clears the other socket |

**So the page's refusal is faithful and its silence is not**: the fix is (a) the sentence in the UI — *press
a button on the pad, then choose it* — and (b) an honest line where the second pad would be, naming the
machine's one-pad path. **Two-player play is #311**, not a page change: the chip has one stick path
(`Controllers.Stick`, port 1's) and the seam holds one pad.

### #308 — the keyboard panel, with the owner's ruling

Owner, verbatim:

> the keyboard layout is not perfectly aligned and spaced, and several Atari ST keys have no host
> equivalent displayed ; note that the host key should only be displayed if it is different than the
> atari st key. also the atari st keyboard layout should change when i change the TOS country (azerty vs
> qwerty)

> for #308, what i want is host key NOT printed when identical.

| claim | the tree today |
|---|---|
| the drawing | `drawKeyboard` (`ui/main.js:362`) from the `keyboard-table` projection's `rows` |
| the two legends | every printing cap draws both; the rule is now his — **one legend when they agree** |
| the positions | `research/keyboard-rows.json` (#264) — the widths the drawing uses |
| the row | `scripts/check-keyboard-rows.py` / `check-keyboard-rows`: **counts positions, not widths** — it passes while the picture is wrong |
| the table's choice | `KeyboardLayouts.LayoutOf(image)` (`Input/KeyboardLayouts.cs:70`), called **once** at `src/TheST.Host/Program.cs:109` |

So: (a) an image diff against a reference drawing for the geometry, (b) the legend rule as one row per key,
(c) the shell re-picks the table when `boot-image` changes — the seam already says which image is current
(`images.current`), and a table is the shell's to read.

### #305 — the lamp and the motor

| claim | the tree today |
|---|---|
| the field | `Projections.cs:294` writes `motorOn` from `view.Sample.MotorOn` |
| the source | `Chips/DiskDrive.cs:231` (`MotorOnTick`), `:256` (set), `:342` (the media's own condition) |
| measured | lamps `["lamp on","lamp","lamp on"]` — power on, A off, **B on** — with only A holding a disk |

### #306 — the drives' voice on TOS 1.62

| claim | the tree today |
|---|---|
| the detector | `Audio/DriveSoundDetector.cs:62`, transitions only, sent after the frame per connection |
| the bench | `check-drive-sound` PASS — *a disk in and out*, **no guest** |
| the gap | a boot's own accesses (TOS's three `A:` probes, frames ~275–750) are nobody's row |

### #311 — two pads (filed the same session as #307's second half)

| claim | the tree today |
|---|---|
| one pad, by construction | `CommandSet.Pad`, and `Port()` clearing the other socket |
| the chip | `Controllers.Stick(...)` — the machine's one stick path, port 1's (ADR 0017 §3.7) |

## 2. The asks, in the order to take them (by price, not by ticket number)

**A1 — #304, the label and the handle.** Read the `store` projection first (one curl), then fix the side it
names: the `DisplayName` key, or the projection's handle. Witness: a page row reading the option's **text**
(`Rick Dangerous - Firebird (UK) (France).stx`) and the select's `value` ∈ its own option values; plus a
seam row that `store`'s entry and `drive-views`' mounted handle name one id. Cost: **pair unmoved**.

**A2 — #310, the mechanical insert.** A mount that survives the power cycle: hold the medium in the socket
(`MachineHost` gets a pending mount, or `Insert` accepts a powered-off machine and `PowerOn` applies it),
drop the two refusals, and let the page keep its select live in both states. Witness: a seam row — power off,
`disk-insert 0:<handle>` accepted, `drive-views` names it, `power on`, the guest probes it. Cost: **pair
unmoved** (a disk-less boot never touches it).

**A3 — #309, the capture's re-arming.** One state machine: `pointerlockchange` is the authority, a refused
lock changes nothing, and the arming is `pointerdown`/`pointermove` **independent of the lock**. Witness: a
browser row — arm, `Escape`, arm again **by moving**, read `body.className` and the `post` stream. Cost:
**pair unmoved**.

**A4 — #307's sentence, and #311's line.** Say, in the panel, that Chrome exposes a pad only after a button
press; and where a second pad would be, say the machine reads one. Witness: the string is in the DOM and the
list re-reads. Cost: **pair unmoved**.

**A5 — #308, the panel.** Three slices, in this order: the legend rule (one row per key: `host == atari →
one legend`), then the geometry (an image diff against a reference drawing), then the shell's re-pick of the
table on `boot-image` (witness: the panel's `positions`/`plain` after choosing `tos162-fr` — `q`/`a` swap,
`$` moves from `4` to `1`'s shifted column). Cost: **pair unmoved**; the shell reads a file the machine
never sees.

**A6 — #311, two pads.** Machine first: a second stick path for port 0 (`Controllers`), then the seam's two
slots instead of one `Pad`, then the page's two lists. **This moves the machine**: `check-controllers` and
whatever reads `PressedCells`, and the boot's pair is not the witness — the pad rows are. Do it in its own
session and its own branch.

**A7 and A8 — #305 and #306 are #303's to confirm.** Do not fix them here: run #303's S3 (the motor field at
the stop) and, if it confirms, close them as its symptoms with the reading attached. A lamp fixed in this
file while the guest still STOPs would be a green cell over a dead machine.

## 3. Traps

1. **A page change is not witnessed by a DOM read.** Drive the page in a real browser on a probe port; the
   owner's 8080 is his session.
2. **`store`'s `name` is display, `handle`/`id` are content** (#234). Never let a handle become a label, and
   never let a label become a path (ADR 0016).
3. **The seam holds one pad** (#261, ADR 0017 §3.7). A page that offers two is promising the machine
   something it cannot do: #311 first, the page after.
4. **A `change` on a `<select>` whose `value` is not an option sends nothing useful** — #304's second
   defect is exactly that, and it is silent.
5. **`check-keyboard-rows` counts positions, not widths**: a green row is not a good picture (#308).
6. **The keyboard table is read once, at start-up** (`Program.cs:109`): a `boot-image` change needs the
   shell to re-pick it — the Emulator may not read a file, and `Layouts` is the shell's.
7. **`disk-insert`'s two refusals are both `:224`-shaped** (one on the store, one on the mount) — a fix that
   drops one of them leaves the owner with the same refusal from the other branch.

## 4. Reading list

- Bodies first: **#304**, **#310**, **#309**, **#307**, **#308**, **#305**, **#306**, **#311** — each carries
  the owner's sentence and the session's measurement.
- `design/host-layer.md` §6 (the sockets), §8 (the bar and the panel), §9 (the store);
  `design/input-path.md` §6 (the keyboard's table and grid).
- `ui/main.js`: `drawKeyboard` `:362`, the store's options `:828`, `refreshPads` `:1055`, the capture state
  `:1287`–`:1380`.
- `src/TheST.Emulator/Seam/Commands.cs` (`DiskInsert`, `Port`), `Seam/Projections.cs` (`StoreJson`,
  `DriveViewsJson`), `Media/SpoolStore.cs:616`, `Input/KeyboardLayouts.cs:70`.
- `src/TheST.Host/Program.cs:109`.
- `research/keyboard-layouts.json`, `research/keyboard-rows.json`, `scripts/check-keyboard-rows.py`.
