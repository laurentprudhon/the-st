# #699 — after: `InstructionText`'s reader is one reference, so `move.b #imm,abs.W` prints its own target

> **Record, 2026-12-29** (host wslc). Ticket `laurentprudhon/the-st#699`, reported from the #686 sitting
> (2026-12-28, probe shell `--port 8186`): `debug-mem e1b7f0:8` → `11fc 0002 8a3a 300e`, `debug-disasm
> e1b7f0:4` → words `11FC 0002 0002`, text `move.b #$02,$000002` (next instruction `$E1B7F6`); same at
> `$E190CC`, `$E19EEC` (`11FC 0001 0001`), `11FC FF80 8A3C` → `move.b #$80,$FFFFFF80`; `11C0 8A3D` and
> the `13FC`/`33FC` forms were right.
>
> **Verdict: fixed — `Reader` in `src/TheST.Emulator/Debugger/InstructionText.cs` was a `struct` taken by
> value, so the second `Ea(...)` of `Family.Move` re-read the first operand's extension word; it is now a
> `sealed class`, one cursor for both operands. `check-debugger` gained §7 (4 rows, 38 → 42 ok). The
> machine is untouched: `scripts/cpu-shape-check.sh 82a5b19c` green (corpus 317 500 / 317 500, both folds
> equal `EXPECT_*`, G8 within the parent, interface green) and `scripts/validate.sh` green apart from one
> G8 row taken under a sibling gate, re-taken green on the same commit. Branch `699-move-imm-absw`, code
> commit `8116e75e`, PR #726, merged as `1c89dd58` (first parent `7bdc53b8`, second `352174b7`; merged-tree
> source hash `840c101e605ea64000969185f287a8f67f895831df68fface9f39c59be3897c4`).**

## 1. the cause

`src/TheST.Emulator/Debugger/InstructionText.cs`, `Reader` (lines 524–527):

```csharp
// before
struct Reader { … }
// after — with the comment that names the failure
sealed class Reader { … }
```

`Format` builds one `var reader = new Reader(view, address, opcode);` and passes it to `Ea(reader, …)`.
`Ea` took `Reader` by value as a `struct`, so every extension word the *first* operand read advanced a copy
and the `NextWord()` calls of the *second* operand read from the same `_index` again — the immediate's word
(`0002`) was read twice, once as the immediate and once as the destination's abs.W word. `move.b
#imm,abs.W` is the shortest case that shows it (immediate `Ea(7,4)` then abs.W `Ea(7,0)`); the two-word
`11C0 8A3D` has only one extension word, which is why the ticket saw it right. A `class` makes `Ea`'s
parameter a reference; the single `_index`
(and `Words`) now advances through both operands in encoding order, which is what the ticket's "fix the
extension-word read" asks and why no special case for one mnemonic is in the diff.

## 2. the rows (`check-debugger` §7, `TheFormatterExtensionWords`)

`tools/validation-harness/CheckDebugger.cs`: bytes poked into RAM at `$001000` (the same program the ticket
quoted, plus the two-word form and a two-operand case) and formatted through `InstructionText.Format`:

| program words | text | row |
|---|---|---|
| `11FC 0002 8A3A` | `move.b #$02,$FFFF8A3A` | three words, the abs.W word is its own and sign-extended to 32 bits |
| `11FC FF80 8A3C` | `move.b #$80,$FFFF8A3C` | the negative immediate does not echo as the target |
| `11C0 8A3D` | `move.b d0,$FFFF8A3D` | the two-word form is unchanged |
| `33E8 0002 0001 E3FC` | `move.w 2(a0),$01E3FC` | one displacement per operand, one cursor |

`runs/20261229T230015Z/check-debugger.log`: **42 ok, 0 FAIL** (parent `82a5b19c`: 38 ok, 0 FAIL — the four
new rows are the delta; on a `struct` reader the first row reads the observed `11FC 0002 0002` and fails).
`check-debugger` §6's two rows (`TheNextInstruction`) are unchanged.

## 3. the #686 record's trap line

`docs/handoffs/the-st-686-after-wordplus-line-tail.md` §7 trap 6 said "`debug-disasm` misprints `move.b
#imm,abs.W` (#699); quote words from `debug-mem`." It quoted no disassembly text itself (its §6 quotes
`debug-mem` words), so no quote moved; the sentence now reads that the trap is fixed in #699 and the rule
stays "words from `debug-mem`". The ticket's "re-quote `$E1B80C` in the #686 record if text changes" is
therefore met by that correction, not by a new quote.

## 4. the bar — the machine did not move

The ticket is a tool ticket (`src/TheST.Emulator/Debugger` and the harness only);
`git diff --name-only 8116e75e^..8116e75e` is exactly those two files. The full bar, taken on the clean
commit `8116e75e`:

- **`scripts/cpu-shape-check.sh 82a5b19c`** (stamp `runs/20261229T234452Z/shape`, log
  `/opt/data/cache/scratch-699/shape-699.log`): corpus `MAME: 317 500 / 317 500 state, 317 500 exact-clock,
  127 files`; **folds** colour `digest `82335cea…` / stream `8c4f675e…`, desktop 1121, 68 251.5 pops` and mono `digest `12c25539…` / stream `7ab87ff8…`, desktop 1191, 17 802 497 instructions, 73 460.0 pops`, both `EXPECT_*` equal; **G8**
  `parent 11.69 / 11.40 / 10.91 vs child 11.16 / 11.08 / 10.99 ms over the run, deltas −0.77 / −0.09 / +0.11, median −0.09 ms on the desktop, frames median 11.08 ms · on the desktop 10.89 / 10.14 / 9.85 vs 10.12 / 10.05 / 9.96 (278 vs 278 frames a side) · pops a frame 68 251.5 vs 68 251.5`; **interface** `cpu-surface` + `comment-states.py` + `gen.py` green. Verdict: `PASS — exit 0`.
- **`scripts/validate.sh`** (stamp `runs/20261229T230015Z`, log `/opt/data/cache/scratch-699/gate-699.log`):
  **4212 ok, 1 FAIL — G8 only**: mean 11.60 ms of 20.03 (budget 11.50, 10.71 on the desktop, n 1399,
  68 251.5 pops a frame), taken while a sibling session's full gate (`707-page-key-positions`, stamp
  `20261229T232949Z`) was running on the same host; everything else green (check-debugger 42, check-probe,
  check-trace-diff, check-reversec, check-lowering-table, emutos-reversible/step, machine-vocabulary,
  check-input-post 44, G1/G2 digests identical, G5/G6, G9, L1, decode-golden, decode-vectors, cpu-surface,
  the play/TOS/PLAY_DISK rows skipped as user-supplied). **G8 re-taken on the same commit with the host
  quiet** (`runs/g8-retake/g8/run.state`, `harness Release boot --frames 1400`): `g8=green`,
  `frame_mean_ms=10.81`, `frame_mean_on_desktop_ms=9.91`, `frame_budget_ms=11.50`, `frame_n=1399`,
  `pops_per_frame=68251.5` — the same counts, both stamps quoted.
- **source tree hash** `git ls-tree -r 8116e75e -- src tools tests '*.sln' | sha256sum` =
  `55cee8a7379c6b38544041c404dbd496e445faa63876f3b677511d31b5f88438` on the code commit (and the same
  after the docs commit dc5bce4a below; the machine sources were never touched by this ticket).

**Merged-tree proof (inbound #690 landed above the cut during the session).** `origin/main` moved from
`82a5b19c` to `7bdc53b8` while the branch was graded (the fifth sitting's ReverseC names and its harness
rows; `git diff --stat 82a5b19c 7bdc53b8 -- src/TheST.Machine` empty, `validate.sh` unchanged). The inbound
was merged into the branch (`--no-ff`, merge `2722e7c4`, no conflict) and the merged tree re-graded on it:
`scripts/validate.sh` stamp `runs/20261229T235612Z`: **4223 ok** (#690's rows add 11), 1 FAIL — G8 only
(12.20 ms of 20.03, budget 11.50, 11.30 on the desktop, n 1399, 68 251.5 pops) again under the sibling
gate; G8 re-taken on `2722e7c4` with the host quiet (`runs/g8-retake-merged/try1/run.state`): `g8=green`,
`frame_mean_ms=10.95`, `frame_mean_on_desktop_ms=10.00`, `frame_budget_ms=11.50`, n 1399, 68 251.5 pops.
`scripts/cpu-shape-check.sh 7bdc53b8` stamp `runs/20261230T004006Z/shape`: **PASS** — corpus 317 500 /
317 500 both columns; folds colour `82335cea…`/`8c4f675e…` (desktop 1121, 68 251.5 pops) and mono
`12c25539…`/`7ab87ff8…` (desktop 1191, 73 460.0 pops) unchanged; G8 parent 11.91/10.85/11.24 vs child
11.33/11.09/10.96 ms, deltas −0.42/+0.33/−0.44, median −0.42 ms on the desktop, 68 251.5 pops both;
interface green. Merged-tree hash `git ls-tree -r 2722e7c4 -- src tools tests '*.sln' | sha256sum` =
`840c101e605ea64000969185f287a8f67f895831df68fface9f39c59be3897c4` (#690's files plus this ticket's two).

## 5. residue that is not #699's

- The G8 absolute budget remains noisy on this host when two gates overlap; the alternating-pair row in
  `scripts/cpu-shape-check.sh` is the one that separates a change from the box.
- `the-st-686-after-wordplus-line-tail.md` §7 trap 6 is history now (fixed); the skill's trap table was not
  corrected because it holds no #699 row.

## 6. reading list

- `src/TheST.Emulator/Debugger/InstructionText.cs` — `Reader` (line 527), `Format`'s `Family.Move` arm
  (line 57), `Ea` and the immediate/abs/abs.W words.
- `tools/validation-harness/CheckDebugger.cs` — §7 `TheFormatterExtensionWords` (line 558), `Check` helper.
- `docs/handoffs/the-st-686-after-wordplus-line-tail.md` §7 trap 6 — the report's origin.
- `/opt/data/cache/scratch-699/gate-699.log`, `/opt/data/cache/scratch-699/shape-699.log`,
  `/opt/data/cache/scratch-699/probe/` (the standalone formatter probe that reproduced the words before
  the fix: `001000: 11FC 0002 0002 move.b #$02,$000002`).
