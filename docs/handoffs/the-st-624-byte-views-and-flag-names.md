# #624 — Reverse C: byte views of a parameter, and the flag spelling `sr.<bit>`

> **Closing brief** — executed and closed 2026-12-27 on host `7aecd6e9d21c`; merged as **`a956edd1`**
> (PR #632) on top of #623's artifact. Branch `624-byte-views-flag-names`: `9f278f52` (reversec, with
> the regenerated artifact), `041cc3d4` (harness), `4a4fe86f` (docs), `a3dd4757` (the docs-only merge
> of `origin/main`), `35fe4dc9` (this brief). Numbers re-taken on `a3dd4757`: artifact `project.json` **3 954 524 B** sha256
> `2b32d3643e526fc5f929decd01314cf807684fcd489e0b876b0d0cd44b15bc04`, `project.json.gz`
> **830 272 B** sha256 `042ad3377ffa9f5e726f281d8338c6a08932ee0288e5f351cd4b244fff2581e9`,
> `compile --verify` `equal: true`; census unchanged: 54 521
> instructions / 54 171 statements / 1 283 functions, 1 428 heads, 84 226 data bytes (82 962
> unknown), 19 enums / 311 enumerators. Ticket **#624** closed.

## 1. what landed

Both owner rulings of 2026-12-27 are on `main`.

1. **Flag spelling `sr.<bit>`.** `Parser.ParsePlacement` takes `sr` `.` `<bit>` after `@` (a bare
   flag letter is a parse error naming the spelling) and builds the same `RPlacementKind.Flag`.
   `MachineObjects.TryParseRegister` lost the `n`/`z`/`v`/`c`/`x` pseudo-register branch and the
   machine block no longer declares `u8 n; … u8 x;`. The `IsFlag` operand/target refusals in
   `Lowerer.ResolveOperand`/`ClassifyTarget` now sit after the binding lookup, so a declared `x`
   resolves as an ordinary variable (an undeclared bare letter keeps the named refusal, pointing
   at `sr.x`); `NameResolvable` dropped `IsFlag`. `MachineObjects.IsFlag` stays as the validator
   of the `sr.<bit>` field name.
2. **Byte views `<param>_b<k>`.** `scripts/derive-emutos-source.py` emits
   `EmutosSourceNames.TryParameterView(function, offset, out parameter)` (the source parameter
   whose slot strictly contains `offset`; a width-1 parameter's slot is 2 bytes). In the v2
   emitter, a slot strictly inside a source parameter's range whose parameter is not accessed at
   its own width declares the parameter in the head (`in u32 addr @ sp + 4`) and names the byte
   slot `<param>_b<k>` at its own offset and width (`u8 addr_b1 @ sp + 5;` …), once per parameter
   (`viewedParameters`); the derived name passes `IsSafeSlotName`. `Lowerer.ValidateByteView`
   accepts a name of the `<param>_b<k>` shape only at `parameter.Offset + k` with
   `offset + width <= ParameterSlotBytes(parameter)` and refuses it elsewhere (`does not fit its
   bytes`); a local with another name may still reuse the parameter's storage (the tail-call slot
   of #614) and a slot inside a parameter named at its own width stays raw.
3. **The sweep.** The Rick Dangerous `body` project reads `out bool blocked @ sr.c` and all four
   projects' `decl/declarations.c` drop the flag declaration line (`the-st-software` `68a920d` on
   `main`); `draw_text_at`'s `u16 x @ d0` stays `x` (now a legal variable; the body still reads the
   raw `d0w`/`d0l`). `CheckReverseC`'s `v2_flag` fixture reads `@ sr.c`; `design/analysis-toolchain.md`,
   the guide ch07/ch12, schemas 19/20, README, csproj comment, the repo skills and the profile
   skills carry the two rules.

On the shipped project (after #623): body slot locals **1 909 = 1 577 named + 332 `arg_XX`** (was
1 524 + 385). Named by #624: 32 flag-named locals (`x` 18, `n` 10, `c` 4), two head parameters
renamed (`inout u32 n @ sp + 4` in `_xlseek`, `inout u32 c @ sp + 4` in `_post_keybd`), one new
`inout u16 x @ sp + 4` in `_invert_cell` (the mixed-width branch), and 21 byte-view slots (17
distinct names; 17 heads carry 19 read-only `in` parameters). Heads: 94 carry 155 `out`/`inout`
parameters, 50 of them positional.

## 2. what the tree hands you

| rule | where it lives | witness |
|---|---|---|
| a flag is `sr.<bit>` (`sr.c`, `sr.v`, `sr.z`, `sr.n`, `sr.x`); the bare letters are ordinary identifiers | `Parser.ParsePlacement`, `Model.TryParseRegister`/`Header()`, `Lowerer` flag validation; `design/analysis-toolchain.md` §5.5.3/§5.5.5 | `check-reversec` `v2_flag(out bool inside @ sr.c)` round-trips; `_move_cursor` has `u16 x @ sp + 4;` beside `u16 y @ sp + 6;`; the refusal rows name a bare flag placement and a bare flag operand |
| a byte inside a stack parameter is `<param>_b<k>` at its own offset/width, the parameter declared in the head at its own width; 1-byte parameters occupy 2-byte slots | `Decompiler.V2.cs` (`TryParameterView` branch), `Lowerer.ValidateByteView`, `EmutosSourceNames.TryParameterView`; design §5.5.3/§5.5.6 | `check-reversec` lowers `addr_b1 @ sp + 5` to `move.b 5(sp),d0` and `b_b1 @ sp + 5` for `u8 b @ sp + 4`; refusals for a wrong offset and past the parameter; `_set_dma_addr(in u32 addr @ sp + 4)` with `addr_b1`..`addr_b3` |
| tail-call reuse of a parameter area and the mixed-width rules of #614/#618 are unchanged | `sourceSlotRanges`, the mixed-width branch | `_disk_rw` still 3 head params + 2 locals; the v2 fixture's `popped @ a6 + 14` still compiles inside `buffer` |
| the machine block declares only `d0l…d7l`, `d0w…d7w`, `d0b…d7b`, `a0…a6`, `sp`, `sr`, `ccr` | `MachineObjects.Header()` | `check-machine-vocabulary` #624 row asserts no `u8 n; … u8 x;` in `declarations` |

Counts to quote: 1 909 body slot locals = 1 577 named + 332 positional; 94 heads / 155
`out`/`inout`; 17 heads / 19 `in` byte-view parameters; 21 byte views in 17 distinct names; 32
flag-named locals; census 54 521 / 54 171 / 1 283; artifact 3 954 524 B /
`2b32d3643e526fc5f929decd01314cf807684fcd489e0b876b0d0cd44b15bc04`, gzip 830 272 B /
`042ad3377ffa9f5e726f281d8338c6a08932ee0288e5f351cd4b244fff2581e9`.

## 3. residue (not this ticket's)

- **332 `arg_XX` body slots** remain: 196 in the 165 unnamed `sub_` heads (the-st-623-after's
  record), 62 in assembly `.S` functions, 53 in continuation bodies, 13 beyond the parameters, 8
  runtime helpers / header inlines / width mismatches / residual slots. Reading them is #623's
  residue, not a notation question.
- **50 positional `out`/`inout` head parameters** remain (of 155): source parameters whose C
  signature is unknown or whose slot is mixed-width.
- **#625 (the low-memory sysvars)** has its brief on `main`
  (`the-st-625-lowmem-sysvars.md`) and a sibling worktree in flight; **#564 (the stitched maps,
  C2)** is the next map brief after `Merge #565` lands (`the-st-564-stitched-maps.md`). The guide's
  ch12 low-memory paragraph is #625's; #624 changed only the slot/flag paragraphs it names.

## 4. the bar, as it stands (on `a3dd4757`, clean tree)

| witness | result |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | `Build succeeded` |
| `check-reversec` | 149 ok, PASS (147 + the byte-view/promoted-slot fixtures) |
| `check-emutos-reversible` | 18 ok, PASS (pins moved to the artifact above) |
| `check-emutos-step` | 18 ok, PASS |
| `check-machine-vocabulary` | 16 ok, PASS (15 + the #624 row) |
| `check-lowering-table` | 17 ok, PASS |
| `check-citations` | 15 ok, PASS |
| `check-st-calls` | 48 ok, PASS |
| four Rick Dangerous `./verify` (worktree `analysis-cli`) | `"equal":true` each (`the-st-software` `68a920d`) |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (both files) |
| `compile --verify project.json` | `equal: true` |
| `git diff --stat origin/main -- src/TheST.Machine` | empty |

Tooling-only: `scripts/validate.sh` was **not** run end to end (machine untouched).

## 5. traps that were real

1. **The tail-call slot inside a parameter is not a byte view.** The v2 fixture's
   `u16 popped @ a6 + 14` sits inside `buffer @ a6 + 12`; requiring every local inside a
   parameter's bytes to carry the derived name breaks #614/#618's mixed-width/tail-call rule.
   `ValidateByteView` enforces the `<param>_b<k>` shape only on names of that shape and accepts
   other names reusing the parameter area; the emitter still leaves raw the bytes inside a
   parameter named at its own width.
2. **A viewed parameter is declared once, not per slot.** `sourceSlotNames.Add(param)` fails on the
   second byte slot (the parameter name is already in the set); track viewed parameters in their
   own `viewedParameters` set or `_set_dma_addr` names only `addr_b1`.
3. **A width-1 parameter's slot is 2 bytes.** `TryParameterView` and `ValidateByteView`
   (`ParameterSlotBytes`) treat `ElementBytes == 1` as 2; using the declared width refuses
   `b_b1 @ sp + 5` for `u8 b @ sp + 4`.
4. **#623 landed mid-session and moved every shared file.** Fetch before cutting the branch; cut
   from a tip that already carries `Merge #623` (artifact 3 954 509 B, 1 524 + 385 slots, 15
   generator functions/1 757 rows), then regenerate on the merged tree. Ours landed as a merge of
   `origin/main` after the fact (`a3dd4757`).
5. **The generator's `RESERVED_NAMES` never carried the flag letters**; the only generator edit was
   adding `TryParameterView` to the generated class (never hand-edit `EmutosSourceNames.cs`).
6. **Harness binary staleness**: rebuild `tools/validation-harness` after each check edit
   (`--no-incremental` for certainty) before quoting counts.
7. **Guide citations**: backticked lowercase identifiers with `_` must resolve; ch12's paragraph on
   the flag-named and sub-word slots is rewritten to the measured 332 / 21 / 32 figures, and the
   guide's `check-citations` row in `check-machine-vocabulary` stays green.

## 6. reading list

- `design/analysis-toolchain.md` §5.5.3 (the placement table's flag row, the flag-letter and
  byte-view rules), §5.5.5 (flag spelling), §5.5.6 (`in` parameter listing, frameless counts), and
  the #624 paragraph after #623.
- `src/TheST.Emulator/Analysis/ReverseC/{Parser.cs ParsePlacement, Model.cs TryParseRegister/Header,
  Lowerer.cs ValidateByteView/ResolveOperand/ClassifyTarget, Decompiler.V2.cs TryParameterView branch}`;
  `scripts/derive-emutos-source.py` (the generated `TryParameterView`).
- `tools/validation-harness/{CheckReverseC.cs (section 12 fixtures and refusals),
  CheckEmutosReversible.cs, CheckMachineVocabulary.cs (#624 row)}`.
- `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and `schemas/19,20`.
- `/opt/data/the-st-software` `68a920d`; the four `./verify` scripts.
