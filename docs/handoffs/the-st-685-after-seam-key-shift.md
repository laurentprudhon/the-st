# #685 — the seam's keystroke pairs by the host key's position: a mid-stroke modifier change no longer sticks a key, and the host's Shift is its own key

**Record, 2026-12-28** (host wslc), branch `685-seam-key-shift` off `origin/main` `7ddb7bff`
(the three sitting briefs), rebased onto `origin/main` `8059c8ad` (the #687 machine fix and #65
measures landed during the sitting) before the gate; code commit **`6b571a9a`** (8 files, 764
insertions, 88 deletions), PR **#712** (its merge sha is named in the trailing docs commit after
the merge). Sources: the machine
did not move by this branch — `git diff 8059c8ad..6b571a9a -- src/TheST.Machine` is empty, and its
ls-tree sha256 is `fd0764ab95c9…` on both 8059c8ad and 6b571a9a (on the branch's first base
`7ddb7bff` it was `1cfd9ee2f836…`; the move is #687's own landing, not this ticket's). #711's
Blitter landing and #686's correction appeared on `origin/main` after this branch's gate; neither
is this PR's (`src/TheST.Machine` on the merged tree carries them, not this branch).
The design question the brief put to the owner (ADR 0017 §3.3's own keys vs the resolver owning
the machine's Shift from `held`) was put; no contrary ruling came back, so the brief's
recommendation — **the ADR's shape** — landed: the page posts Shift/Ctrl/Alt as key-down/key-up
by position, and the resolver supplies only the difference a character entry asks for. The ADR's
decision text already says this; it is not a correction, so ADR 0017 was not touched.

**Verdict: met.** A1 (a release always breaks the make it paired with), A2 (the modifiers travel as
keys by position) and A3 (the two code remarks, the design sentences and the ADR agree) landed in
`6b571a9a`.

## The asks, as landed

| ask | what the tree does now | witness |
|---|---|---|
| A1 — pair by the host key's own identity | `SeamEvent` carries an optional `position` (#685; absent = a V1 `post`, decoded as `-1`); `ui/main.js` computes it from the keyboard table it draws (`positionOf`/`tablePosition`: the host key's unshifted character where `getLayoutMap` names it, else the resolved character; unshifted before shifted, the event's block before main); `SeamSession.Key` builds the stroke with it and `KeyResolver` keys pending entries by `HostId` — the position when the wire carried one, else the character's code point as a V1 recording did. `KeyStroke.Position` is a real position or `-1`; `PositionTarget` no longer accepts a code point (an unmapped V1 character sends nothing instead of scancode N). | `check-resolver` row 8: key-down `a` at `$1E` → `1E`, key-up `A` at `$1E` → `9E`, 0 pending; V1 row (no position) `1E`/`9E`; unmapped `€` at `-1` → 0 bytes. `check-input-post` leg 5b: wire `1E 9E`, 0 cells closed, one `a` record in TOS's ring over 90 frames. Base: `Acted 1/0`, wire `1E` only, 40 repeated `a` records. |
| A2 — the modifiers travel as keys by position | `ui/main.js` posts Shift/Ctrl/Alt key-down/key-up with no character and the grid's own slot position (`positionOf` matches the slot's cap name; the two Shifts picked by `event.location`, left first); `SeamSession.Key` routes a no-character stroke through `PositionTarget` with Shift untouched. `KeyResolver.Press/Release` now supplies only the difference: it makes `$2A` when an entry needs Shift and the host holds none; when the host holds Shift and the entry is unshifted it cuts the host's own held Shift key(s) — left `$AA`, right `$B6` — and restores each with its own make only while that key is still held on the release; a made `$2A` is retired only while the host's Shift key is not down. `ReleaseAll` still breaks every pending make and retires the wrapper's made/cut state on blur. | `check-resolver` row 8: Shift↓ `2A`, 7↓ `AA08`, 7↑ `882A`, Shift↑ `AA`, next `a` `1E`/`9E`; Shift released mid-stroke: 7↑ `88` (no restore); right Shift: `36`, `B608`, `8836`, `B6`; French table `7`: Shift↓ `2A`, 7↓ `08`, 7↑ `88`, Shift↑ `AA`. `check-input-post` leg 5b: UK wire `2A` / `AA 08` / `88 2A` / `AA`, ring `08→37` then `1e→61`, 0 cells closed; French wire `2A` / `08` / `88` / `AA`. Base: 6 FAIL of 6 new rows — Shift↓/Shift↑ empty, 7↑ `2A 88`, 2 cells closed, French has no `$2A`. |
| A3 — one rule written down | `SeamSession.Key`'s remark and `KeyResolver.HeldModifiers`'s remark rewritten to say the ADR's rule; `design/host-layer.md` §6 and `design/input-path.md` §6/§7 carry the position field and the seam's per-stroke ordering; ADR 0017 §3.3's text already is the contract and stays as written. | the two comments and the design lines read in `6b571a9a`; `check-resolver`'s A2 rows and `check-input-post` leg 5b grade the behaviour they describe. |

**The new rule, in the design's words:** the host key's position is the stroke's identity, and a
modifier is a key with a position of its own, so the machine's Shift tracks the host's own key and
the resolver only supplies a character entry's difference (`design/host-layer.md` §6;
`design/input-path.md` §6 step 1).

**The mechanism found beside the ask, and fixed in the same commit:** a resolver answer with two
switches (`AA` cut then `08` make) posted at one instant is reported by the IKBD scan in its
*phase* order, not the resolver's — the measurement `design/input-path.md` §7 already records for a
simultaneous burst — and the guest then read `&` for `7` on about one frame in three (the owner's
mixed line). `SeamSession.PostSwitches` now offers a stroke's switches one full matrix-scan pass
apart (`Controllers.ColumnTicks × Columns`, the chip's own column period over its fifteen columns)
on a monotonic cursor that never runs behind the machine's drained clock nor backwards, so the
chip's queue stays in arrival order and the guest reads `AA 08` / `88 2A` in the resolver's order.
`design/input-path.md` §7 records the rule. The same spacing lifts the existing same-cell taps
(`…` → `...`) out of the scan's collapse.

## The bar, as run

- `scripts/validate.sh` on `6b571a9a` (base `8059c8ad`), stamp **`runs/20261228T191214Z`**:
  **3 174 ok, 1 FAIL — G8** `12.44 ms a frame of 20.03 (budget 11.50, 11.35 on the desktop) — n 1399,
  12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle)`, loadavg 2.77 at
  the close. G8 is the box's row: the two earlier runs on this branch read 12.30 ms at loadavg 2.87
  and 18.67 ms at 8.56; it boots 1400 frames with no typing and the branch touches no boot path
  (machine hash unchanged above). Every other row PASS — resolver 92 assertions (row 9 all 22
  layouts), input-map 26, input-post PASS (44 ok), the seams, boots, G1/G2/G9/L1; the play row is a
  documented skip (no `PLAY_DISK`).
- `check-resolver` 92 ok, 0 FAIL (was 78; 14 rows added in rows 8–9). On the base input path (the same files on `7ddb7bff`/`e4f37d0f`, before the rebase) with the
  same harness: 88 ok, **4 FAIL** — the mid-stroke Shift release (`88 2A` where the host has released
  Shift) and the right Shift (`AA 08` / `88 2A` over a held right Shift) in row 8 and again for all
  22 layouts in row 9; 10 of the 14 new rows are green on both trees.
- All 22 layouts: `check-resolver` row 9 runs each layout's clean main-block pair through the left-Shift cut/restore, the right-Shift cut/restore ($B6/$36), a Shift released mid-stroke, a shifted entry under held Shift, and the pairing across a modifier change — 22 of 22 on all six checks (base: the right-Shift and mid-stroke checks fail for every layout, first offender `0512adee7a42` at `$02`).
- `check-input-post` 44 ok, 0 FAIL (was 38; 6 rows added). On the base input path with the same harness:
  38 ok, **6 FAIL** — all six new rows.
- `check-input-map` 26 ok, 0 FAIL; `check-seam` 23; `check-seam-debug` 39; `check-host-loop` 27.
- `git diff 8059c8ad..6b571a9a -- src/TheST.Machine` empty; ls-tree sha256
  `fd0764ab95c9e07bc59ef0f4955a4434c655f564d65eae14f4f40a9187bc3ed2` on 8059c8ad and 6b571a9a
  (`1cfd9ee2f836…` on `7ddb7bff`; the move is #687's landing). The Emulator's changes are `Input/KeyResolver.cs` and
  `Seam/Messages.cs` + `Seam/SeamSession.cs` — the seam and the resolver, neither on the boot's
  record path (`boot --frames 1400` never constructs a `SeamSession`); `ui/main.js` is the page.

## The browser check (host page → seam → guest)

Release host from the branch's tree on port 8081 (the owner's 8080 untouched), `--monitor mono --
store /opt/data/cache/scratch-685/store` (a copy of the store), EmuTOS 1.4 UK; the page
(`ui/main.js`) opened in a browser, the keyboard table loaded (95 keys). Synthetic `KeyboardEvent`s
dispatched to the window as an AZERTY host would produce them: Shift down (`ShiftLeft`), then `1`,
`9`, `7`, `7` each key-down/key-up with `shiftKey` true (`Digit1`/`Digit9`/`Digit7`), Shift up, then
`a` key-down/key-up. TOS's ring (`_ikbdiorec`, the buffer the guest editor reads) then held
`31`, `39`, `37`, `37`, `61` — **`1977` and a lowercase `a`** (the digits with their `$2A`/`$AA`
ordered by the seam; the `a` unshifted). A second run with Shift pressed mid-stroke — key-down `a`,
Shift down, key-up `A`, Shift up — advanced the ring's tail by one 4-byte record (`1e → 61`) and
left it there over 2 s: no repeat, no latch. The check is read at TOS's ring, the buffer the 1st
Word Plus editor reads, not inside that program's window; the token and the URL are not recorded.

## What was found beside the ticket

- **The scan-phase ordering of a multi-byte stroke** — fixed in `6b571a9a` (`SeamSession.PostSwitches`,
  the design paragraph in `design/input-path.md` §7) and graded by `check-input-post` 5b's ordered
  wire and ring.
- **The page still drops every no-character key but the three modifiers** — arrows, the ten
  function keys, Help, Undo, Delete, Insert, Clr Home and Caps Lock have positions in the grid the
  page draws and the seam now routes any position stroke, but `ui/main.js`'s `keyEvent` posts only
  Shift/Ctrl/Alt without a character. Filed as **#707** (scope: `ui/main.js`
  `MODIFIER_SLOTS`/`positionOf`/`keyEvent`; witness: a browser/`check-input-post` row that posts an
  arrow at its grid position and sees the guest's ring/scancode).

## Traps this sitting confirmed or added

1. **One scan pass between a stroke's switches** — the IKBD reports simultaneous cell changes in
   its scan's phase order (`design/input-path.md` §7); a shift break and the make it qualifies must
   not share an instant. A check row on the ACIA ledger then asserts the resolver's order.
2. **`arg`, not `argument`, for a seam projection's argument** — `SeamCodec.Decode` reads `arg`; a
   probe sending `argument` gets `debug-mem`'s empty-argument answer (memory at the CPU's `PC`), a
   plausible-looking dump of the wrong bytes.
3. **`check-input-post` is a Debug desktop boot (~6–9 min)** — run it in the background and read its
   log; its per-tick ACIA bytes come from the `debug-input` projection (`bytesReceived` + the last
   16 bytes).
4. **V1 recordings replay by the character's code point** — an absent `position` decodes to `-1`
   and the resolver's `HostId` falls back to the character; the position rule never sees a code
   point.
