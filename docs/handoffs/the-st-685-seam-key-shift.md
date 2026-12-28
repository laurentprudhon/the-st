# #685 — the seam's keystroke carries only a character: a modifier change mid-stroke sticks a key and a shifted host digit latches Shift

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `7aee8325`; sources unchanged since
> `bb719785` (where the sitting's measurements were taken): `git ls-tree -r HEAD -- src tools tests '*.sln' |
> sha256sum` = `ab6334d7…` on both, `src/TheST.Machine` = `1cfd9ee2…`. Ticket: #685 (`bug`, filed from the
> sitting #412). Branch: `685-seam-key-shift`. The sitting's probe scripts and dumps:
> `/opt/data/cache/the-st-wordplus-sitting/` (its README names each file).
> `faadfc2f` above it is docs-only (#690's brief): sources byte-identical, `ab6334d7…` both sides.

## Next ticket

**#685** — first of the sitting's three findings (one brief each, parallel frontier): #685 here, #686 (the
mangled line tail), #687 (the TOS 1.62 halt). #685 first because it hits ordinary typing on the owner's AZERTY
keyboard (`1977` then any letter); #686 and #687 do not touch the seam.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 685-seam-key-shift /opt/data/the-st-wt/685-seam-key-shift origin/main
cd /opt/data/the-st-wt/685-seam-key-shift
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-685; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-input-post   | grep -c '   ok '    # 38 ok, 0 FAIL
$H check-resolver     | grep -c '   ok '    # 78 ok, 0 FAIL
$H check-input-map    | grep -c '^  ok '    # 26 ok, 0 FAIL — two-space indent, ~2–3 min
$H check-seam         | grep -c '   ok '    # 23 ok, 0 FAIL
$H check-seam-debug   | grep -c '   ok '    # 39 ok, 0 FAIL
$H check-host-loop    | grep -c '   ok '    # 27 ok, 0 FAIL
```

Taken on `7aee8325` in a throwaway worktree (`/opt/data/the-st-wt/briefs-685-687`); the three docs-only
landings above it leave the sources byte-identical.

## 1. What the tree hands you

| the ticket's claim | the tree today |
|---|---|
| a held key is identified by its character | `KeyResolver.PendingKey(int Host, int Make, bool ShiftSent, bool ShiftCut)` (`src/TheST.Emulator/Input/KeyResolver.cs:392`); `Remember` (:270) replaces a pending entry whose `Host` equals; `Release` (:217) matches `_pending[i].Host != stroke.Position` and returns 0 bytes when none matches; `ReleaseAll` (:250) breaks every entry for the blur. `SeamSession.Key` (:213–246) builds `KeyStroke(Character: character, Block: …, Position: character, Held: …)` — `Position` is documented as "the machine's position of that key for the position rule" (:22) and is handed the **code point**. |
| the page sends a character and a `held` bit, no key identity, no modifier keys | `ui/main.js`: `characterOf` (:1501) returns null for any `event.key` longer than one code point (Shift/Control/Alt never post), `modifiersOf` (:1514) packs Shift/Ctrl/Alt into `held`, `keyEvent` (:1537) drops `event.repeat` and posts `key-down`/`key-up`; `CONTROL_KEYS` (:1491); `blur` (:1726) → `SeamSession.Blur` (:325). |
| the wire has no position | `SeamEvent` (`src/TheST.Emulator/Seam/Messages.cs:57–67`): `Kind, Character, Block, At, Button, Held, Dx, Dy, Levels, Port`; `DecodePost` (:475) reads those only. An absent field takes a default (`Port = 1` is the precedent), so a new optional field keeps old recordings replaying. |
| the Shift wrapper is compared with the host's `held`, not the machine's state | `KeyResolver.Press` (:175): `shiftSent = needs && !held; shiftCut = !needs && held;`, emits `$2A`/`$AA` before the make; `Release` (:217) emits the break then `ShiftBreak` if `ShiftSent`, `ShiftMake` if `ShiftCut` — the latch. The `HeldModifiers` remark (:3–11) says the host's Shift "has already been sent as a key by position (ADR 0017 §3.3)", `SeamSession.Key`'s remark (:205–210) says the opposite ("a page that sent Shift as its own key event would double-wrap it"), and the ADR (`docs/adr/0017-how-the-host-becomes-the-machine.md:135–158`) says the modifiers "are keys with their own scancodes and are sent as such": **the ADR is the contract**. |
| a position sent today via the fallback would be the code point | `KeyResolver.PositionTarget` (:285) accepts any `stroke.Position < KeyboardLayout.Columns` (128), so an unmapped character `< 128` would become scancode N — a latent second defect beside the ticket. |
| design pointers | `design/host-layer.md` §6 (:284, "the keyboard is per character, not per key"; :316, blur sends a break); `design/input-path.md` §6 step 5 (:522). |
| the checks that grade the path | `CheckInputPost.cs` (38 rows; the Shift-wrapper rows ~:635–663), `CheckResolver.cs` (78 rows; the bijection and the Caps row), `CheckInputMap.cs` (26 rows, TOS's ring and the injection), `CheckSeam.cs` (23), `CheckSeamDebug.cs` (39). |

What the tree does **not** have: a position on `SeamEvent`; any path for a no-character key (modifier, arrow,
F-key, Help) to reach the machine; a key identity stable across a modifier change.

## 2. The asks, in the order to take them

1. **A1 — a release always breaks the make it paired with.** Pair pending by the host key's own identity (a new
   optional `position` on the `post` event: the page's `event.code` through the keyboard-table position it
   already draws, or a host key id), not by the character code point: a key-down `a` followed by a key-up `A`
   (Shift pressed mid-stroke; ordinary AZERTY typing releases Shift first) must emit the break for the position
   the press made. *Witness:* `check-input-post` rows — `key-down {character:'a', held:0}` +
   `key-up {character:'A', held:1}` leaves no make on the machine (the break lands on the ACIA ring, the IKBD
   cells clear, and the PCM stays silent); red first (today `Release` answers 0 bytes and the machine repeats
   the character at the key-click cadence — 103 of 156 frames at peak 15 458 in the sitting's probe).
2. **A2 — the modifiers travel as keys by position** (ADR 0017 §3.3's closing paragraph). The page posts
   Shift/Ctrl/Alt as key-down/key-up with their position (character 0, position from the table); the seam routes
   a no-character stroke through `PositionTarget` with `Held`'s Shift untouched, so the machine's Shift tracks
   the host's. With that in place compare `KeyResolver.Press`/`Release`'s wrapper against the machine's latched
   Shift (or drop the restore path), so a shifted host digit (`held: 1`; `'7'` unshifted in the UK table:
   press `AA 08`, release `88 2A`) no longer leaves `$2A` latched with no owner. *Witness:* `check-resolver` and
   `check-input-post` rows: Shift down (`2A`), `7` (`AA 08`), release (`88 2A`), Shift up (`AA`) → machine Shift up
   and the next `a` is `a`; on the French table (`7` is a shifted entry) the digit arrives with the Shift it
   needs under `held: 1` — red today (no `2A` sent, the guest reads `è`).
3. **A3 — one rule written down.** Whichever shape lands, the ADR's paragraph, `SeamSession.Key`'s remark and
   `KeyResolver.HeldModifiers`'s remark must agree: rewrite the two comments in the code commit; touch ADR 0017
   only with a dated blockquote after the owner's ruling below.

**Design question to put to the owner before A2** (the tree holds both readings): does the host's Shift go to
the machine as its own key event (ADR 0017 §3.3: the machine's Shift tracks the host by construction, and a
program may read it), or does the resolver keep the wrapper and derive the machine's Shift from each stroke's
`held` (the seam comment's sentence, simpler wire)? Recommendation: the ADR's shape — `held` cannot express a
release, and `design/input-path.md` §6 already sends the modifiers by position.

## 3. The bar to reproduce

- `check-input-post` 38, `check-resolver` 78, `check-input-map` 26, `check-seam` 23, `check-seam-debug` 39,
  `check-host-loop` 27 — 0 FAIL, with the new rows counted; `scripts/validate.sh` as the tree leaves it (G8 is
  the box's — quote it with the host and `loadavg`).
- `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` = `1cfd9ee2f836…`: a seam/input/page ticket that moves a
  fold is wrong.
- The record `docs/handoffs/the-st-685-after-seam-key-shift.md`: the before/after of A1's and A2's rows, and the
  browser check (the harness has no browser: type `1977` with Shift held on an AZERTY page then `a` and read the
  editor `a`; a Shift released mid-stroke leaves no repeat).

## 4. Traps

1. **`KeyStroke.Position` is a code point today** — `SeamSession.Key` passes `character`. Do not read it as a
   position when you key the pairing, and close `PositionTarget`'s acceptance of a code point (`< 128`).
2. **`event.repeat` is dropped by the page and the machine's own repeat is the machine's** (ADR 0017 §3.3):
   the beep and the repeated character are TOS's repeat of a make the release failed to break — do not post
   repeats to "fix" it.
3. **Blur must still break everything**: `SeamSession.Blur` (:325) → `ReleaseAll` (:250) must emit each pending
   make's break and the wrapper's restore, whatever the pending is keyed by.
4. **The wire stays backward-compatible**: an old `post` without `position` must replay (default the character's
   code point, as today) — the `Port = 1` default in `DecodePost` is the precedent.
5. **Two image tables in the rows**: the UK image prints `7` unshifted (the latch path) and the French image
   prints `7` shifted (the missing-`$2A` path under `held: 1`). Both are the same assumption; write both.
6. **`check-input-map` prints `  ok ` (two spaces) and takes ~2–3 min** — a `grep -c '   ok '` on it reads 0.
7. **The owner's host on port 8080 is his session**: probe on another port with a copy of the store
   (`/opt/data/cache/the-st-wordplus-sitting/README.md`).

## 5. Reading list

- **#685** (body; the owner's confirmation comment: "yes, i held shift"); **#412** (the sitting); **#330–#335**
  (the earlier look's round — the shape a finding is filed in).
- `docs/adr/0017-how-the-host-becomes-the-machine.md` §3.1–§3.3 (:135–158); `design/host-layer.md` §6
  (:284–316); `design/input-path.md` §6 (:498–540, step 5 at :522).
- `src/TheST.Emulator/Seam/SeamSession.cs` (:205–246 `Key`, :325 `Blur`); `Seam/Messages.cs` (:57 `SeamEvent`,
  :475 `DecodePost`); `Input/KeyResolver.cs` (:3–11, :22, :175, :217, :250, :270, :285, :392);
  `ui/main.js` (:1491, :1501, :1514, :1537, :1726).
- `tools/validation-harness/CheckInputPost.cs`, `CheckResolver.cs`, `CheckInputMap.cs`, `CheckSeam.cs`.
- `/opt/data/cache/the-st-wordplus-sitting/README.md` and its scripts.
