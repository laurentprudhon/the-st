# #707 — closing state: the page's no-character keys travel by their grid position

> **Closing state, 2026-12-30** (host wslc). Merged on `main` in `7376c897` (PR #728; first parent
> `b4d6b792`, second `face2be2`): page `95d69361`, harness `1eca7e6b`, inbound #690's fifth sitting
> merged in `3f9a9b05`, then #693 and #699 merged in `54a82fd9` (base `82a5b19c`); record
> `docs/handoffs/the-st-707-after-page-key-positions.md`. Merged-main proof: `git diff 54a82fd9
> 7376c897 --stat` is the two `docs/handoffs/the-st-707-*` files only; `src tools tests '*.sln'`
> `da429de8…` on both; `src/TheST.Machine` `41e8c90b…` unchanged. Gate on `54a82fd9`: stamp
> `runs/20261230T012024Z`, **3 210 `ok` rows (4 228 with every indent), 0 FAIL**, G8 10.76 ms
> (budget 11.50, 9.63 on the desktop, 68 251.5 pops a frame, n 1399). Fold pairs on `54a82fd9`:
> colour `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops; mono `12c25539…` / `7ab87ff8…`,
> desktop 1191, 73 460.0 pops — byte-identical to the inbound `b4d6b792`'s own boot. No bless owed.

## Next ticket

**#690** — its brief is already on `main`: `docs/handoffs/the-st-690-emutos-names-residue.md`
(re-taken after the fifth sitting on `7bdc53b8`): **0 `sub_` heads + 2 shared `run_` tails**, 127
`arg_XX` slots, 428 `d_` views (73 533 B), 551 raw `(sp + 0x…)` accesses; the worktree
`/opt/data/the-st-wt/690-emutos-names-residue` exists; **the owner picks the slice** (the 127
slots, the `d_` views' printable/zero classes, or the small alternative in its §1). **#724** (the
emitter's stack-delta simulation; open, its own ticket) is #690's dependency for `_fm_keybd` and the
29 positional slots. #693 (Spectrum 512 — C1 compatibility limit, no code) and #699 (`debug-disasm`
immediate as abs.W destination) have both landed today; nothing in #707 blocks #690 or #724.

## 1. What the tree hands you

- `ui/main.js`: `KEY_SLOTS` (was `MODIFIER_SLOTS`) maps every no-character browser key name to the
  grid's cap label — `Shift`/`Control`/`Alt` (the modifiers' path unchanged), `ArrowUp`/`ArrowDown`/
  `ArrowLeft`/`ArrowRight` → `↑ ↓ ← →`, `F1`–`F10`, `Help`, `Undo`, `Delete`, `Insert`, `Home` →
  `Clr Home`, `CapsLock` → `Caps Lock` — and `positionOf` looks the label up in the grid for all of
  them; `keyEvent`'s `character === null` branch posts `{kind, position, block, held, at}` for a
  `KEY_SLOTS` key and drops anything else (a key the grid does not name posts nothing; the seam
  refuses `position −1`). Caps Lock travels as its own make/break pair, not as a `held` bit.
- `tools/validation-harness/CheckInputPost.cs` leg 5c (5 rows): `↑`/`F1`/`Caps Lock` make/break pairs
  in the ACIA's debug ledger, the no-position refusal (acted 0), and the grid's 24 name/position
  pairs. `check-input-post` **49 ok, 0 FAIL** (was 44); `check-resolver` 92, `check-seam` 23,
  `check-host-loop` 27, `check-boot-image` 27 — 0 FAIL each.
- `design/host-layer.md` §6: a key with no character travels by its grid position, not only the
  three modifiers.

## 2. Residue that is not this ticket's

- Nothing of #707's. #690's remainder (its standing brief, owner picks the slice) and #724 (its own
  ticket) are the frontier.
