# #707 — after: the page's no-character keys travel by their grid position

**Verdict: met.** `ui/main.js` posts every no-character key the keyboard grid names — the arrows,
F1–F10, Help, Undo, Delete, Insert, Home (`Clr Home`) and Caps Lock — by its grid position with no
character, beside the three modifiers #685 landed. The seam already routed such a stroke
(`KeyResolver.PositionTarget`); the page was the only thing dropping them. One file of page code
plus the `KEY_SLOTS` map, a five-row harness leg in `check-input-post` and one sentence in
`design/host-layer.md` §6; `src/TheST.Machine` untouched.

Base `82a5b19c` (origin/main when the sitting opened); branch `707-page-key-positions`; code
`95d69361` (page + design), `1eca7e6b` (harness); inbound landed during the sitting — #690's fifth
sitting (`7bdc53b8`) merged in `3f9a9b05`, then #693 and #699 (`b4d6b792`) merged in `54a82fd9`;
PR #728 merged it into `main` as `7376c897` (first parent `b4d6b792`, second `face2be2`). The gate
was run on the merged tree `54a82fd9`; `git diff 54a82fd9 7376c897 --stat` is the two
`docs/handoffs/the-st-707-*` files only and `src tools tests '*.sln'` is `da429de8…` on both.

## Commits

1. **`95d69361`** — `page(#707)`: `ui/main.js` `MODIFIER_SLOTS` → `KEY_SLOTS` (browser `event.key` →
   the grid's cap label: `ArrowUp`→`↑`, `Home`→`Clr Home`, `CapsLock`→`Caps Lock`, F1–F10, Help, Undo,
   Delete, Insert; the three modifiers unchanged); `positionOf` looks the label up in the grid for
   every entry; `keyEvent`'s `character === null` branch still posts `{kind, position, block, held, at}`
   and drops a key the map does not name. `design/host-layer.md` §6: a key with no character is posted
   by its position, not only the modifiers.
2. **`1eca7e6b`** — `harness(#707)`: `check-input-post` leg 5c — `↑` ($48), `F1` ($3B) and
   `Caps Lock` ($3A) posted as `key-down`/`key-up` with a position and no character are the IKBD's
   make/break pairs (`$48`/`$C8`, `$3B`/`$BB`, `$3A`/`$BA`) in the keyboard ACIA's debug ledger with
   no cell left closed; a no-character stroke with no position is refused by the seam (acted 0); the
   grid carries all 24 name/position pairs the page's `KEY_SLOTS` maps.
3. **`3f9a9b05`** — merge of `origin/main` (`7bdc53b8`, #690 fifth sitting): tooling-only inbound
   (ReverseC, scripts, `CheckEmutosReversible`/`CheckMachineVocabulary`), no conflict with this
   branch's files.
4. **`54a82fd9`** — merge of `origin/main` (`b4d6b792`, #693 and #699): docs, the debug-disasm
   immediate fix (`src/TheST.Emulator/Debugger/InstructionText.cs`) and `CheckDebugger` rows — no
   `src/TheST.Machine` change, no conflict. The graded tree.

## Witnesses, before → after

| witness | before (`82a5b19c`) | after (`54a82fd9`) |
|---|---|---|
| `check-input-post` | 44 ok, 0 FAIL | **49 ok, 0 FAIL** (+5 rows, leg 5c) |
| `check-seam` / `check-resolver` | 23 / 92 ok, 0 FAIL | 23 / 92 ok, 0 FAIL |
| `check-host-loop` / `check-boot-image` | 27 / 27 ok, 0 FAIL | 27 / 27 ok, 0 FAIL |
| browser probe: ArrowUp / F1 / CapsLock on the page (port 8081) | page posted nothing | posts `position` 72 / 59 / 58; ACIA ledger receives `$48 $C8`, `$3B $BB`, `$3A $BA` |
| browser probe: Home / Delete / PageUp / Shift | — | `$47 $C7`; `$53 $D3`; nothing (dropped); `$2A $AA` (modifier path unchanged) |
| folds colour (`boot --frames 1400`, Debug) | `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops, 17 103 054 instructions, 40 487 532 bus cycles, 58 633 305 batches | same on `54a82fd9`; the same run on inbound `b4d6b792` alone is byte-identical (`82335cea320b…` / `8c4f675eb487…`, 1121, 68 251.5, 58 633 305) |
| folds mono (`boot --frames 1400 --monitor mono`, Debug) | `12c25539…` / `7ab87ff8…`, desktop 1191, 73 460.0 pops, 17 802 497 instructions, 42 175 417 bus cycles, 65 016 066 batches | same on `54a82fd9` |
| `scripts/validate.sh` on `54a82fd9` | — | stamp `runs/20261230T012024Z`, **3 210 `ok` rows (4 228 with every indent), 0 FAIL**, G8 10.76 ms (budget 11.50, 9.63 on the desktop, n 1399, 68 251.5 pops) |
| `src/TheST.Machine` `ls-tree` sha256 | `41e8c90b…` | `41e8c90b…` (unchanged on `7bdc53b8`, `b4d6b792` and `54a82fd9`) |
| `src tools tests '*.sln'` sha256 | `220d6524…` | `da429de8…` = inbound `b4d6b792`'s `840c101e…` + this branch's `CheckInputPost.cs` (only file in `src tools tests` differing from `b4d6b792`) |

## The browser check (page → seam → ACIA ledger)

Release host from the branch's tree on port 8081 (`--store` a copy of the store, `--tos-dir
/opt/data/cache/tos162-owner`, colour, EmuTOS 1.4 UK), the page opened in Chromium; a probe injected
before the page's script wrapped `WebSocket` to record what the page sent and to read `debug-input`
on the page's own socket. Synthetic `KeyboardEvent` pairs dispatched to `window`:

- `ArrowUp` keydown/keyup → page post `{"kind":"key-down","position":72,"block":0,"held":0}` (and
  `key-up`), ACIA ledger `$48`, `$C8` (`bytesReceived` 22 → 24);
- `F1` → position 59 → `$3B`, `$BB` (24 → 26);
- `CapsLock` → position 58 → `$3A`, `$BA` (26 → 28);
- beside the ticket: `Home` → 71 → `$47`, `$C7`; `Delete` → 83 → `$53`, `$D3`; `PageUp` posted
  nothing (not on the grid, dropped); `Shift` → 42 → `$2A`, `$AA` (the modifier path unchanged).

`check-input-post` leg 5c is the harness witness that the same strokes reach the ACIA ledger;
`ui/main.js` is not compiled and no compiled source on the boot path moves, so the fold pairs are
the bar's own and no bless is owed.

## What was found beside the ticket

- The brief's `ui/main.js` line numbers (`:1503`/`:1514`/`:1614`) had moved ~20 lines after #701's
  page change; the mechanism they name was unchanged. No ticket.
- Nothing else; the brief's reading of the grid (`research/keyboard-rows.json` `names`) matched the
  tree.

## Traps this sitting confirmed

1. `Caps Lock` is `class: "modifier"` on the grid but not a held modifier on the wire: it travels as
   its own make/break pair (`$3A`/`$BA`) and the IKBD owns the state — `KEY_SLOTS` keeps it out of
   `modifiersOf`.
2. Grid labels are the page's, not the browser's: `ArrowUp`→`↑`, `Home`→`Clr Home`, `CapsLock`→
   `Caps Lock`; matching `event.key` against the grid needs that translation.
3. A no-character key the grid does not name (`PageUp`) has no slot: the page posts nothing and the
   seam refuses a stroke with no position (`PositionTarget` refuses −1); the refusal is row 4 of leg 5c.
4. `check-input-post` is a Debug desktop boot (~6–9 min): run it backgrounded and read its log.
