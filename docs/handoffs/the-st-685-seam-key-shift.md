# #685 — closing state: the seam's keystroke pairs by the host key's own position, and the host's Shift is its own key

> **Executed and closed 2026-12-28** on `origin/main` **`b913d644`** (the merge of PR **#712**),
> branch `685-seam-key-shift` off `7ddb7bff` (the three sitting briefs) and rebased onto
> `origin/main` `8059c8ad` (the #687 machine fix and #65 measures) before the gate; code commit
> **`6b571a9a`**, host wslc. Every count below was re-taken on `6b571a9a`; `src/TheST.Machine` is
> `8059c8ad`'s own tree (fd0764ab…, #687's landing) and this branch does not touch it. This file was
> the brief and is now the closing state; the record is `the-st-685-after-seam-key-shift.md`, the
> record and this file landed in PR #712 (docs commit `3661e250`). **#685 is done.**

**In one paragraph.** A `post` event now carries the host key's own machine **position** (optional;
the keyboard-table position the page already draws — `ui/main.js` `positionOf`/`tablePosition`), and
the seam keys each pending stroke by it: a release breaks the make of its own key even when the
browser resolved a different character because a modifier changed mid-stroke (`A` after `a`), and a
V1 `post` without a position still pairs by the character's code point (`-1`, never read as a
scancode — `PositionTarget` no longer accepts a code point). **Shift, Ctrl and Alt travel as their
own keys by position** (no character, the grid's slot; the two Shifts by `event.location`), so the
machine's Shift tracks the host's own key (ADR 0017 §3.3's closing paragraph); the resolver's
wrapper now supplies only the difference a character entry asks for — it makes `$2A` when the entry
needs Shift and the host holds none, cuts the host's held Shift key(s) (`$AA` left, `$B6` right)
when the host holds Shift and the entry is unshifted, restores a cut only while that key is still
held on the release (a Shift released mid-stroke is not re-latched), and retires a made `$2A` only
while the host's Shift key is not down. The design question the brief put to the owner (ADR's keys
vs the resolver owning Shift from `held`) was put and no contrary ruling came back; the brief's
recommendation — the ADR's shape — landed, and ADR 0017's text already says it (not touched).
**One mechanism was found beside the ask and fixed in the same commit:** a stroke's switches are
now offered one full IKBD matrix-scan pass apart (`SeamSession.PostSwitches`,
`Controllers.ColumnTicks × Columns`, monotonic cursor) because the scan reports simultaneous cell
changes in its phase order (`design/input-path.md` §7) and the guest read `&` for `7` on about one
frame in three — the owner's mixed line; the guest now reads the resolver's order.

## 1. what the tree hands you (re-taken on `6b571a9a`)

- **The wire carries the host key's position.** `SeamEvent.Position` (int, default `-1`, optional);
  `SeamCodec` writes it only when `>= 0`, so a V1 recording encodes and replays as it did
  (`Port = 1`'s precedent). `SeamSession.Key` builds `KeyStroke(character, block, position, held)`
  and accepts a no-character stroke when `position >= 0`; `KeyResolver.HostId` is the position when
  present, else the character's code point. `KeyStroke.Position` is the machine's position of the
  host key or `-1`; `PositionTarget` rejects `-1` (`(uint)(-1) > 127`).
- **The page computes the position from the tables it draws.** `positionOf`/`tablePosition` in
  `ui/main.js`: the host key's unshifted character where `getLayoutMap` names it, else the resolved
  character, searched unshifted before shifted and the event's block before main (the resolver's
  order); a modifier takes its grid slot (`MODIFIER_SLOTS`: Shift/Control/Alt; the two Shifts picked
  by `event.location`, left first). `keyEvent` posts Shift/Ctrl/Alt as key-down/key-up with no
  character and `position`; every character stroke carries `position` when the table has one.
- **The resolver's wrapper is the difference, not the owner.** `KeyResolver.Press`/`Release`:
  `ShiftSent` makes `$2A` when the entry needs Shift and the host holds none and releases it only
  while the host's Shift key is not pending; a cut names the held keys (`CutLeft` `$AA`, `CutRight`
  `$B6`, `CutLegacy` for a V1 post with no modifier strokes) and restores each only while that key
  is still held (legacy: only while the release's `Held` still has Shift). `ReleaseAll` breaks every
  pending make, releases a `ShiftSent` `$2A`, and restores only a `CutLegacy`. `MaxPressBytes` 7,
  `MaxReleaseBytes` 3, `MaxReleaseAllBytes` 4 × 95.
- **The seam orders one stroke.** `SeamSession.PostSwitches` offers each byte at `_switchAt`
  (`max(cursor, MachineTime)`, advanced `SwitchSpacing = ColumnTicks × Columns` = 21 120 ticks), the
  cursor reset when the machine's clock goes backwards (a restarted machine); `Key` and `Blur` both
  go through it. Wire of a stroke is the resolver's order: `AA 08`, `88 2A`.
- **The remarks and the design agree.** `SeamSession.Key`'s remark, `KeyResolver.HeldModifiers`'s
  remark, `design/host-layer.md` §6 and `design/input-path.md` §6 step 1 / §7 carry the rule. ADR
  0017 §3.3's decision text is the contract and stays as written (no correction, no blockquote).
- **Every supported layout is graded.** `check-resolver` row 9 runs all 22 layouts of
  `research/keyboard-layouts.json` through the new key path: each layout's clean main-block pair
  through left-Shift cut/restore, right-Shift cut/restore (`$B6`/`$36`), a Shift released mid-stroke,
  a shifted entry under held Shift, and the plain-press/shifted-release pairing — 22 of 22 on all six
  checks. Nothing in the page or the resolver names a language; the tables decide.

## 2. residue that is not #685's

- **The page still drops every no-character key but the three modifiers.** Arrows, the function
  row, Help, Undo, Delete, Insert, Clr Home and Caps Lock have grid slots and the seam routes any
  position stroke; `ui/main.js` posts only Shift/Ctrl/Alt without a character. Filed as
  **#707** (scope: `ui/main.js`; witness: the guest's scancode bytes for an arrow,
  F1 and CapsLock posted at their grid positions).
- The sitting's other two findings closed: #686 (the line tail — its after-record at `e4f37d0f`,
  brief revised, corrections #710/#711; still open for its own follow-through) and #687 (the TOS
  1.62 halt — merged #706). The other open briefs on `origin/main` are another session's:
  `the-st-702-703-disk-loads.md` and `the-st-705-bg-cursor-assert.md`.

## 3. the bar it landed on

- `scripts/validate.sh` on `6b571a9a` (base `8059c8ad`), stamp **`runs/20261228T191214Z`**:
  **3 174 ok, 1 FAIL — G8** `12.44 ms a frame of 20.03 (budget 11.50, 11.35 on the desktop) — n 1399,
  i7-12700H × 20, 68251.5 pops a frame`, loadavg 2.77 at the close (the box's own row: 12.30 ms at
  loadavg 2.87 on the pre-rebase commit, 18.67 ms at 8.56; G8 boots 1400 frames with no typing and
  the branch touches no boot path). Every other row PASS; the play row is a documented skip.
- `check-resolver` **92** ok, 0 FAIL (row 9: all 22 layouts); `check-input-post` **44** ok, 0 FAIL; `check-input-map` 26;
  `check-seam` 23; `check-seam-debug` 39; `check-host-loop` 27. On the base input path with the same harness: `check-resolver` 88 ok / 4 FAIL (mid-stroke Shift release, right Shift), `check-input-post`
  38 ok / 6 FAIL (all six new rows).
- Browser check (port 8081, a copy of the store, Release host, mono EmuTOS 1.4 UK, page from the
  branch): synthetic AZERTY events Shift-down, `1 9 7 7` (held Shift), Shift-up, `a` → TOS's ring
  held `31 39 37 37 61` (`1977a`); Shift pressed mid-stroke (key-down `a`, Shift down, key-up `A`)
  left one record and no repeat over 2 s.
