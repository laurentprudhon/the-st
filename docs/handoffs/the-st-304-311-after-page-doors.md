# #304–#311 — the page's seven doors, and #311's second socket: the record

**Session 2026-12-13**, host the laptop (12th Gen Intel i7-12700H × 20). Base `0cc7ba1` (`origin/main`, the
merge that landed the briefs); branch `304-310-page-doors`, worktree `/opt/data/the-st-wt/304-310-page-doors`.
The brief is `docs/handoffs/the-st-304-310-page-doors.md`; this file is what taking it produced.

**One file for all of them**, and one more ticket than the brief asked for: the owner asked to take **#311** too
("and fix #311 too"), so A6 — the machine ticket the brief said to keep for its own session — is in this one,
with its own rows and its own dated corrections.

## 1. The seven, and what each one was

| ticket | the door | what was wrong (measured, not guessed) | the fix |
|---|---|---|---|
| [#304](https://github.com/laurentprudhon/the-st/issues/304) | the store's display name | the spool held `76599b6b7eb11d88.stx` whose **bytes** hash to `79c2d1d15e908ed2`: a write-back from a build whose `Refile` was not armed left a content-addressed file named after content it no longer holds, so `DisplayName` filed the picked name under an id nothing answers to and the option printed the leaf — a hash | the listing **repairs the name** (`SpoolStore.Adopt`): a spool-owned file whose stem is a hash but not *its* hash is renamed to the hash it holds and the picked name follows it |
| [#310](https://github.com/laurentprudhon/the-st/issues/310) | `disk-insert` while off | two refusals (`Commands.cs:224`, `:270`) and `MachineHost.Insert`/`Eject` requiring a machine | the medium is the **socket's**, not the machine's (`MachineHost._mounted`); insert/eject work in either state, `PowerOn` mounts what is in the sockets, `PowerOff` flushes and keeps them |
| [#309](https://github.com/laurentprudhon/the-st/issues/309) | the pointer's capture | after a lock ends the next `pointermove` is **targeted at the document**, and the page armed only from the canvas' own listener — so a release left it un-armed with no event to arm it | the arming is the page's and is decided by **where the pointer is** (`overCanvas`), not by the event's target; `arm()` is one function, called from the entry, a movement and the click |
| [#307](https://github.com/laurentprudhon/the-st/issues/307) | the gamepad's list | the list is faithful; the **silence** was not — an empty list reads as "no pad" | the panel says the browser's rule in words (`#pad-note`), and the list re-reads on `gamepadconnected` |
| [#308](https://github.com/laurentprudhon/the-st/issues/308) | the keyboard panel | three defects: the host legend was compared against the plain column only (so `a / A` printed a grey `A`), the control keys said their own name twice (`⌫` + `backspace`, wider than the key), and the table was picked once at start-up so a French image drew a QWERTY panel | one legend when they agree (against the cap's **own printing**), `saysItself` for control keys, `.host` clipped to its key, the keypad's tall column put back on the pad's grid, and the shell re-picks the table when `boot-image` fires `CommandSet.BootImageChanged` |
| [#305](https://github.com/laurentprudhon/the-st/issues/305) | `motorOn` | not this file's — #303's | **left open**, as the brief says |
| [#306](https://github.com/laurentprudhon/the-st/issues/306) | `drive-sound` on TOS 1.62's boot | not this file's — #303's | **left open** |
| [#311](https://github.com/laurentprudhon/the-st/issues/311) | the number of pads | `CommandSet.Pad` was one value and `Port()` cleared the other socket; the chip had one stick path (`$FF`), `$16`'s port-0 byte and `$17`'s high nibble were zeros | the chip reads both sticks: `Stick(port, …)`, `$FE`'s record, port 0's four lines on DR4's low nibble (while the port is not a mouse), its trigger on DR2's bit 1, its level in `$16` and `$17`; the seam holds two independent sockets and routes a stick event by its `port`; the page polls and posts both |

## 2. The witnesses, as they were read

**#304** — the owner's own store (`store/76599b6b7eb11d88.stx`, 943 464 B, copied to a probe spool). Before:
`{"id":"79c2d1d15e908ed2", "handle":"79c2d1d15e908ed2.stx", "name":"76599b6b7eb11d88.stx"}`. After one listing:
`"name":"Rick Dangerous - Firebird (UK) (France).stx"`, the file renamed to `79c2d1d15e908ed2.stx`, and
`spool.json` re-keyed to the content's id. On the page: the option's **text** is the picked name and its
**value** is the handle, and the select's value is one of its own option values (trap 4 of the brief).
Harness row: `check-spool` → *"The drifted name (#304)"*, three assertions (adopt, rename, idempotent).

**#310** — seam: `power off` → `disk-insert 0:79c2d1d15e908ed2.stx` **accepted**, `drive-views` answers
`present true, pending true`, `store` answers `insertedIn 0`; `power on` → `present true, pending false,
mediaVersion 1`, motor on, track 0 — the guest reads the disk it never saw. Page: with the machine off the
drive's cell reads `disk · in the drive, read at power on`, and after `power on` `disk · track 0` with lamp A
lit. Harness row: `check-spool` → *"The mechanical insert (#310)"*, four assertions.

**#309** — the browser, before the fix: armed (`body.className = capturing`) → the lock's own report
(`pointerlockchange`) clears it → the next movement, targeted at the document, left it **cleared** and posted
nothing. After: `armed → '' → capturing`, with four pointer events on the wire. **A real pointer lock is not
grantable in this harness' headless browser** (`requestPointerLock` refuses a trusted CDP click), so the
lock's own half — that Escape gives the cursor back — is the owner's to confirm; the arming half is the row.

**#307 / #311 page** — two pads faked on `navigator.getGamepads` (`new GamepadEvent` throws for a plain object;
the page's handler only re-enumerates): both lists offer both pads, choosing one for port 0 leaves port 1's
list with the other only, and the posts carry their socket: `{kind:'stick', port:0, levels:2}` and
`{kind:'stick', port:1, levels:4}`, then both released to 0. The sentence is in the DOM
(`press a button on a pad first, then choose it here`).

**#311 machine** — `check-controllers` row 22b, five assertions: `$FE $02` for port 0 with port 1's counter at
0; DR4 `$FD` (port 0's nibble closed on `down`, port 1's open); `$FE $80` and DR2's bit 1 for its trigger;
`$FD $81 $04` for `$16`'s two data bytes; `$01 $28` for `$17`'s pair (both triggers, both nibbles).
Seam: `check-input-post` leg 4 — two sockets hold pads at once, each event lands on its own port, an emptied
socket's events are counted not misrouted, and a port-0 pad still displaces the mouse.

**#308** — before: 6 host legends on a UK image, `esc`/`backspace`/`tab`/`enter`/`enter`/`space` — every one of
them a key the cap already printed, and `backspace` wider than its key. After: **0** on a UK host and a UK
image (nothing differs, so nothing is printed), and the letters that differ appear on a host whose layout
disagrees. The French image: `boot-image emutos-fr` → the panel's row 3 reads `a z e r t y u i o p` and the
status bar `EmuTOS 1.4 · French` — the shell re-picked the table with the machine off, no restart.
Geometry: the keypad's tall `-`/`+`/`Enter` column sat at **22.5** while the number row's `-` sat at **22.0** —
measured against the reference photograph (`neost/pic/Black_Keyboard_AtariST.jpeg`): key faces
2 143 / 2 252 / 2 360 / 2 469 px, pitch 108.7 px against the main block's 108.4 px a unit, i.e. **four equal
columns**, so the half-key slip was the grid's. `check-keyboard-rows` grew rule 6 (the keypad's place) and now
fails a lean.

## 3. The machine's pair — unmoved, and this time it is the evidence

`boot --frames 1400` on the branch: **desktop 789**, `digest 2eb7e7e2…`, `stream 5c84df90…`,
**37 641.0 pops a frame** — the pair the brief quotes from `abc16fa`, identical. That matters twice: for
#304/#310/#308 it is the price (none of them is a machine ticket), and for **#311** it is the proof the second
stick path is the machine's own — a disk-less, pad-less boot never reads those lines, so the trace cannot move.
`check-controllers`, `check-input-post`, `check-input-view`, `check-spool`, `check-seam`, `check-host-loop`,
`check-drive-sound` and `check-view` are green.

## 3b. The gate: one red row, and it is the box

`scripts/validate.sh` on this branch (stamp `runs/20261213T153857Z`, teed to
`/opt/data/cache/scratch-304/gate.log`): **one FAIL, and it is G8** —

```
FAIL  G8: 7.63 ms a frame of 20.03 (budget 7.00, 7.00 on the desktop) — n 1179,
      12th Gen Intel(R) Core(TM) i7-12700H × 20, 37641.0 pops a frame
```

The red is not the branch's: six Release boots, **interleaved**, one detached worktree at the branch's base
(`0cc7ba1`) against this one, with the box's own load beside each run —

| run | branch | load | parent | load |
|---|---|---|---|---|
| 1 | 7.89 ms | 2.55 | 7.98 ms | 2.69 |
| 2 | 8.60 ms | 2.82 | 7.99 ms | 3.00 |
| 3 | 7.94 ms | 3.00 | 7.90 ms | 3.00 |

All six at **37 641.0 pops a frame**, and the parent is over the 7.00 ms bar too: the workload did not move and
neither tree is the other's better half. The bar's verdict is the owner's on a quiet box, as the gate's own
header says (its history is three runs of one tree 1 ms apart on a loaded box). Everything else the gate grades
— G1/G2 (byte-identical digests, perturbed too), G3's silence, G5/G6, G9's two images, L1, the layers, the host
rows and TOS 1.62's skip — is green.


## 4. What this session did not do

- **#305 and #306 are #303's** (A7/A8): the lamp and the drives' voice want #303's S3 (the motor field at the
  guest's `STOP`) before either can be called a defect rather than a symptom. Nothing here touches them.
- **The lock's own half of #309** is the owner's look (a headless browser grants no pointer lock).
- **#308's spacing** has one measured half (the keypad column) and one that needs his eye: the panel's words on
  named keys are small (`Alternate`, `Caps Lock` at 6 px) and the keys are 26 px to the unit; a reference
  drawing per row would settle whether the remaining gaps are the keyboard's or the page's.
- **A second player's *game*** is not this ticket: both pads reach the machine, and what a title does with two
  sticks is the title's.

## 5. Traps this session added to the skill

1. **The shell serves `bin/Release/net11.0/ui/`, not `ui/`.** A page edit after the build is not the page the
   browser loads — rebuild `src/TheST.Host` (the copy happens at build time) and restart the shell, or you will
   read the old script and report a fix that never ran. `curl …/main.js` and grep for the new symbol.
2. **A hidden tab runs no `requestAnimationFrame`.** The page's stick poller lives on rAF, so a background tab
   posts nothing and reads exactly like a broken poller; `Page.bringToFront` (or `document.hidden`) is the
   first thing to check before touching the page.
3. **`option.selected = true` is not how the page's selectors bind a pad.** The change handler reads
   `selectedOptions[0]` and its `data-index`; setting `select.value` to `joystick` (two pads share the value)
   then flipping `selected` lands on the wrong option. Set `selectedIndex` and dispatch `change`.
4. **An event's target is the browser's to choose.** After a pointer lock ends, the next `pointermove` targets
   the document, not the canvas — a page that arms only from its own element's listener cannot re-arm. Ask
   where the pointer *is*.
5. **A store whose file name is not the hash of its bytes is a store with two ids.** `DisplayName` is keyed by
   the content's id, so the drifted file's picked name is unreachable and the page prints a hash as a label;
   the repair belongs at the one place that re-hashes (the listing), not in the projection's fallback.
