# #707 — the page's no-character keys: arrows, the function row, Help, Undo, Delete, Insert, Clr Home and Caps Lock travel by their grid position

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `origin/main` at **`7fde6f46`** (the
> merge of #713 above #705's landing `5559ddcc`; `src/TheST.Machine` = `bf7e83ec…`). Ticket: **#707**
> (`bug`, filed from #685's sitting). Branch: `707-page-key-positions`. No other brief for #707 is in
> `docs/handoffs/`. The ticket moves no compiled source (`ui/main.js` only, plus a harness row at most).

## Next ticket

**#707** — one file (`ui/main.js`), one mechanism: `keyEvent` drops every `event.key` that has no
character and is not in `MODIFIER_SLOTS`. The seam already routes a no-character stroke by its grid
position (#685), and the grid the page already draws (`research/keyboard-rows.json`) carries a slot
for every one of these keys. The witness is an ACIA-ledger row per class in `check-input-post`.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 707-page-key-positions /opt/data/the-st-wt/707-page-key-positions origin/main
cd /opt/data/the-st-wt/707-page-key-positions
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                                   # fetched, not tracked
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-707; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-input-post   | grep -c '   ok '    # 44 ok, 0 FAIL (a Debug desktop boot, ~6–9 min — run it backgrounded)
$H check-seam         | grep -c '   ok '    # 23 ok, 0 FAIL
$H check-resolver     | grep -c '   ok '    # 92 ok, 0 FAIL
$H check-host-loop    | grep -c '   ok '    # 27 ok, 0 FAIL
$H check-boot-image   | grep -c '   ok '    # 27 ok, 0 FAIL
```

Taken on `7fde6f46` by the #705 session. `check-input-post` is the check with the ACIA-ledger rows;
`check-seam` and `check-resolver` are #685's own checks.

## 1. What the tree hands you

| the ticket's claim | the tree today (`7fde6f46`) |
|---|---|
| the page drops them | `ui/main.js` `keyEvent` (`:1614`): `characterOf(event)` (`:1512`) returns null for a multi-code-point `event.key` (`ArrowUp`, `F1`, `Help`, `Delete`, `Insert`, `Home`, `CapsLock`); the `character === null` branch (`:1634`) posts only when `MODIFIER_SLOTS.has(event.key) && position !== null` (`MODIFIER_SLOTS` = Shift/Control/Alt → `Shift`/`Control`/`Alternate`, `:1503`) |
| the seam already routes a position stroke | `SeamSession.Key` — a `key-down`/`key-up` with `position >= 0` and no character builds `KeyStroke(…, position, held)` and posts the resolver's bytes; `KeyResolver.PositionTarget` (`:374`) accepts only `(uint)stroke.Position <= 127` (`KeyboardLayout.Columns` = 128), so `-1` is refused |
| the grid names the slots | `research/keyboard-rows.json` `names`: `↑` `←` `↓` `→` at `$48` `$4B` `$50` `$4D`; `Clr Home` `$47`; `Insert` `$52`, `Delete` `$53`; `Undo` `$61`, `Help` `$62`; `F1`–`F10` `$3B`–`$44`; `Caps Lock` `$3A` |
| the make codes | `Controllers.Scancode(cell)` (`Controllers.cs:167` table, `:548` accessor) — the position is the cell: `$48` (↑), `$3B` (F1), `$3A` (Caps Lock), their breaks `| 0x80` (`$C8`, `$BB`, `$BA`) |
| `positionOf` only knows three key names | `ui/main.js:1552`: `MODIFIER_SLOTS` → grid slot by `name`; every other key goes through `tablePosition` (the characters' columns) and returns `null` for a key with no character |
| what is already posted | `keyEvent`'s character branch (`:1653`) sends `{kind, character, block, held, at}` and adds `position` when the table has one (`:1661`); the modifier branch (`:1634`) sends `{kind, position, block, held, at}` |

## 2. The asks, in the order to take them

1. **A1 — post the no-character keys by position.** Extend the name → grid-slot map (or add a second
   one beside `MODIFIER_SLOTS`) so `keyEvent`'s `character === null` branch posts `{kind: down ?
   'key-down' : 'key-up', position, block, held, at}` for `ArrowUp`/`ArrowDown`/`ArrowLeft`/`ArrowRight`
   (`↑` `↓` `←` `→`), `F1`–`F10`, `Help`, `Undo`, `Delete`, `Insert`, `Home` (`Clr Home`) and `CapsLock`
   (`Caps Lock`). Keep the modifiers' path as #685 landed it; a key with a character still posts its
   character (+ `position` when the table has one). `event.preventDefault()` as for the modifiers.
2. **A2 — the witness.** `check-input-post` rows, one per class: an `ArrowUp` (`$48`), an `F1` (`$3B`)
   and a `CapsLock` (`$3A`) posted with no character reach the ACIA ledger as make/break pairs
   (`$48`/`$C8`, `$3B`/`$BB`, `$3A`/`$BA`) instead of being ignored. Move §0's `check-input-post` count
   (44 today) and put the delta in the record.
3. **A3 — the page half.** One browser check (the #685 sitting's page probe on a spare port, a copy of
   the store): synthetic `ArrowUp`, `F1`, `CapsLock` keydown/keyup on `window` post a stroke carrying
   the position and the guest's ring / ACIA ledger receives the bytes. Do not touch the modifier path
   or the pointer capture.

## 3. The bar to reproduce

- `check-input-post` (44 + the new rows), `check-seam` 23, `check-resolver` 92, `check-host-loop` 27,
  `check-boot-image` 27 — 0 FAIL each.
- `ui/main.js` is not compiled: the EmuTOS fold pairs (`82335cea…` / `8c4f675e…`, desktop 1121,
  68 251.5 pops; mono `12c25539…` / `7ab87ff8…`, desktop 1191, 73 460.0 pops) stay unmoved; a harness
  row added in A2 moves `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` and not the folds.
- `scripts/validate.sh` if a check or a script changed; the docs-only proof (the source-tree hash) for a
  page-only part.
- The record `docs/handoffs/the-st-707-after-page-key-positions.md` and this brief rewritten as its
  closing state.

## 4. Traps

1. **Grid names are the page's labels, not the DOM's `event.key`:** `ArrowUp` is `↑`, `Home` is
   `Clr Home`, `CapsLock` is `Caps Lock`; match the name the grid prints (`keyboard-rows.json` `names`),
   not the browser's spelling.
2. **Caps Lock is `class: "modifier"` on the grid but not a held modifier here:** it travels as its
   own make/break pair (`$3A`/`$BA`), not as a `held` bit — the machine's IKBD handles the state.
3. **`Escape` is the capture's way out** (`ui/main.js:1623`): a captured Escape releases the capture and
   is not posted; do not "fix" it to post.
4. **`event.repeat` is the machine's** (`:1615`): a key-down with `repeat` is ignored; the IKBD's own
   repeat is the guest's.
5. **A no-character stroke must carry `position >= 0`:** `KeyResolver.PositionTarget` refuses `-1`
   (`(uint)-1 > 127`), so a key the grid does not name must still be dropped, not posted at −1.
6. **`check-input-post` is a Debug desktop boot (~6–9 min):** background it and read its log; the
   Release binary refuses the check by design.

## 5. Reading list

- **#707** (body, filed from #685's sitting); **#685** (`docs/handoffs/the-st-685-after-seam-key-shift.md`
  §1 — the position stroke, `PositionTarget`, `PostSwitches`).
- `ui/main.js` `MODIFIER_SLOTS` / `characterOf` / `tablePosition` / `positionOf` / `keyEvent`
  (`:1503–1669`); `src/TheST.Emulator/Seam/SeamSession.cs` `Key`/`PostSwitches`;
  `src/TheST.Emulator/Input/KeyResolver.cs` `PositionTarget`/`Press`/`Release`;
  `research/keyboard-rows.json` (`names`), `src/TheST.Emulator/Input/KeyboardGrid.cs`;
  `src/TheST.Machine/Chips/Controllers.cs` `Scancodes`; `tools/validation-harness/CheckInputPost.cs`.
