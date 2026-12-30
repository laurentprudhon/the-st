# #699 — closing state: `move.b #imm,abs.W` prints its own target — the debugger's reader is one reference

> **Executed and closed 2026-12-29 through PR #726, merged as `1c89dd58`** (first parent `7bdc53b8`, second
> `352174b7`; merged-tree source hash `840c101e605ea64000969185f287a8f67f895831df68fface9f39c59be3897c4`).
> Branch `699-move-imm-absw`, code commit **`8116e75e`**, host
> wslc; `origin/main` was `82a5b19c` at the cut. The record is
> `the-st-699-after-move-imm-absw.md`; this file was the brief (written in the same session at the close)
> and is now the closing state. **#699 is done.**

**In one paragraph.** `src/TheST.Emulator/Debugger/InstructionText.cs` passed its `Reader` to `Ea(...)` by
value as a `struct`, so the second operand of `Family.Move` re-read the first operand's extension word:
`11FC 0002 8A3A` printed `move.b #$02,$000002`. `Reader` is now a `sealed class` — one reference, one read
cursor shared by both operands, no mnemonic special case. `check-debugger` gained §7 (4 rows, 38 → 42 ok).
The machine is untouched: `scripts/cpu-shape-check.sh 82a5b19c` PASS (corpus 317 500 / 317 500 both
columns, colour and mono folds equal `EXPECT_*`, G8 inside the parent, interface green), and
`scripts/validate.sh`'s 4 212 rows are green apart from one G8 taken under a sibling gate, re-taken green on
the same commit.

## 1. what the tree hands you

- **The fix**: `InstructionText.cs` line 527, `sealed class Reader` (with the comment naming #699); `Ea`
  takes it by reference so `_index`/`Words` advance once per extension word through both operands.
- **The rows**: `tools/validation-harness/CheckDebugger.cs` §7 `TheFormatterExtensionWords` (line 558) —
  `11FC 0002 8A3A` → `move.b #$02,$FFFF8A3A`, `11FC FF80 8A3C` → `move.b #$80,$FFFF8A3C`, `11C0 8A3D` →
  `move.b d0,$FFFF8A3D`, `33E8 0002 0001 E3FC` → `move.w 2(a0),$01E3FC`. `check-debugger` **42 ok, 0 FAIL**
  (parent 38); row 1 reads `11FC 0002 0002` on a `struct` reader.
- **The #686 record** `the-st-686-after-wordplus-line-tail.md` §7 trap 6 now says the misprint is fixed in
  #699; it never quoted a disassembly text, so no quote moved.
- **The bar** (stamp on the clean code commit `8116e75e`): shape check `runs/20261229T234452Z/shape` PASS
  (folds colour `82335cea…`/`8c4f675e…` desktop 1121, 68 251.5 pops; mono `12c25539…`/`7ab87ff8…` desktop
  1191, 73 460.0 pops; G8 parent 11.69/11.40/10.91 vs child 11.16/11.08/10.99 ms, median delta −0.09 ms on
  the desktop, 68 251.5 pops both; interface green). `validate.sh` `runs/20261229T230015Z`: 4 212 ok,
  1 FAIL — G8 11.60 ms under the sibling gate `707-page-key-positions` (`runs/20261229T232949Z`); G8
  re-taken on the same commit with the host quiet (`runs/g8-retake/g8/run.state`): `g8=green`, 10.81 ms
  mean, 9.91 on the desktop, 68 251.5 pops. `src tools tests '*.sln'` hash
  `55cee8a7379c6b38544041c404dbd496e445faa63876f3b677511d31b5f88438` on `8116e75e` and on the docs commit
  above it.
- **Merged tree** (inbound #690 landed above the cut): merge `2722e7c4` = `8116e75e` + `dc5bce4a` + #690.
  Re-graded on it: `validate.sh` `runs/20261229T235612Z` 4 223 ok, 1 FAIL — G8 only (12.20 ms under the
  sibling gate), re-taken quiet green (10.95 ms mean, 10.00 desktop, 68 251.5 pops); shape check
  `runs/20261230T004006Z/shape` PASS with the same folds and G8 median delta −0.42 ms on the desktop;
  `src tools tests '*.sln'` hash `840c101e605ea64000969185f287a8f67f895831df68fface9f39c59be3897c4`.
- **The record**: `the-st-699-after-move-imm-absw.md` — cause, rows table, 686 correction, the bar,
  residue, reading list. Logs: `/opt/data/cache/scratch-699/{gate-699.log,shape-699.log}`; the standalone
  probe that reproduced the bad words before the fix is `/opt/data/cache/scratch-699/probe/`.

## 2. residue that is not #699's

- G8's absolute budget in `validate.sh` is noisy when two full gates share the host; the alternating
  parent/child pairs in `scripts/cpu-shape-check.sh` are the row that separates a change from the box.
- Nothing else changed in the debugger's views or in `src/TheST.Machine`.

## 3. the next ticket

**#707** (`the-st-707-page-key-positions.md`, open) was being executed in a sibling worktree
(`707-page-key-positions`, its gate stamp `20261229T232949Z`) while this landed — do not duplicate it.
The next free brief on `main` is **#690** (`the-st-690-emutos-names-residue.md`: the EmuTOS names residue
after the fifth sitting, worktree `690-emutos-names-residue` already exists); #695 (the incompatibility
register) holds the per-image patch plan the #693 dossier feeds.
