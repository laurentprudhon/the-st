# #612 — after: a declared object's address as a value, a cmpa bound and a lea destination

> **Executed and closed 2026-12-27** on `origin/main` **`24036935`** (the merge of PR **#657**;
> parents `5f1696d5` + `3abeb438`), host `7aecd6e9d21c`. Ticket **#612**, one sitting, tooling-only.
> Base `5f1696d5` (the #620 closing brief and #612's brief); branch `612-data-symbol-operand`,
> worktree `/opt/data/the-st-wt/612-data-symbol-operand`; code commit **`3abeb438`** and the merge
> `24036935` (`git diff --stat 3abeb438 24036935` empty — the merge brought no other file). The
> `the-st-software` half is its own PR **#35**, merged as **`b9c0509`** (commit `3666dbd`, branch
> `612-data-symbol-operand` in `/opt/data/the-st-wt/612-data-symbol-operand-software`). This record,
> the closing brief and #616's brief land in the docs commit above the merge.

**Verdict: met.** Three spellings that name a declared object now lower to the original instruction
instead of refusing or silently mis-lowering:

- **form 1** — an array or struct binding (a binding that is not a scalar operand: `IsArray`, or
  element bytes not 1/2/4) at an absolute placement names its own address as a long immediate in a
  value position: `map_tiles_ptr = tiles_level_a;` lowers to `move.l #$0000EC0A,$0003B1BC`
  (`23FC` + imm.l + abs.l), and `(u32)tiles_level_a` takes the same path; the manifest's
  relocation-slot set alone decides relocatable vs absolute (the body's ROM manifest has none, so
  stored absolute). A stack-slot object is refused by name (`'buf' has no address value: it lives at
  a6 + 8, not at an absolute address`), and a scalar binding keeps its memory read (`a4 =
  map_tiles_ptr;` is still `movea.l $0003B1BC,a4`).
- **form 2** — an address comparison's bound is an address: `sr = a1 >= entity_array[9].type;` and
  `sr = a1 >= entity_array[9];` lower to `cmpa.l #$0003C59A,a1` (`B3FC 0003 C59A`) instead of the
  word memory compare (`B2F9 0003 C59A`) the member's field width picked; a placed array/struct, a
  member or element folding to an absolute address, and a declared label/symbol all qualify. A
  data-register compare of the field still reads memory (`cmp.w abs.l,d0` = `B079`), and an object
  address there routes to `cmpi`.
- **form 3** — an address-register binding names its register in a register argument (the rule
  `enter_frame`/`leave_frame` already carried): `lea(screen_row + 0x500, screen_row);` lowers to
  `lea 1280(a1),a1` (`43E9 0500`).

The nine body sites in `the-st-software` spell the objects and `./verify` is `equal: true`. The
emitter is untouched and the EmuTOS artifact is unmoved.

## Commits

- **`3abeb438` — reverse-c: a declared object's address as a value, a cmpa bound and a lea
  destination (#612).** `Lowerer.cs`: `IsAddressObject` (`IsArray` or element bytes not 1/2/4),
  `WidthOf` reports 4 for it, `ResolveOperand` returns the address as a long `Immediate` (refusing a
  non-absolute placement by name); `TryNamedAddress` resolves a constant absolute address (placed
  non-scalar binding, `ResolveAddress` over a member/element, or a declared label/symbol — registers
  and flags excluded) and `LowerCompare`'s address-register branch emits `cmpa.l #imm`; the
  data-register branch routes an immediate to `cmpi`; `LowerAssign` accepts an immediate source for
  move/movea/memory; `LowerOpAssign` routes an immediate to `addi/subi/andi/ori/eori`;
  `AddressRegisterArgument` accepts a binding at an address register; `neg/negx/not/clr/tst` and
  `move_from_sr` refuse an immediate by name. `CheckReverseC.cs` section 12: three fixture rows and
  two refusal rows.
- **`24036935` — Merge #612** (PR #657); `git diff --stat 3abeb438 24036935` empty.
- **`3666dbd` / `b9c0509` — `the-st-software`** (PR #35): `revivals/rick-dangerous/project/body/src/statements.c`
  lines 1290, 1299, 1345, 1528, 1529, 1532, 1533, 1821, 5026 rewritten to
  `entity_array[9].type` / `entity_array[12].type` / `tiles_level_a` / `tile_collision_masks` /
  `tiles_level_b` / `tile_collision_masks_b` / `lea(screen_row + 0x500, screen_row)` /
  `entity_array[9].type`; `level_setup`'s `uses(...)` names the four tables it now spells. The
  second `lea(a1 + 0x0500, a1)` at 2922 (`level_briefing`) has no bound destination on `a1` and
  stays raw.

## Witnesses

| witness | before | after |
|---|---|---|
| `check-reversec` | 156 `ok` | **159 `ok`**, PASS: `objectAddressReport` (`23FC` store, bare and `(u32)` cast), `namedBoundReport` (`B3FC` member/element cmpa bound + `B079` memory-compare control), `leaDestinationReport` (`43E9 0500`); two refusal rows (stack-slot object; `lea` destination a memory variable) |
| red proof: revert form 1's branch, rebuild, `check-reversec` | — | FAIL `a declared object's address is a value (#612)` with `array 'tiles_level_a' needs an index`; the stack refusal row also red (`array 'buf' needs an index`); restore → 159 `ok` |
| red proof: revert form 2's `TryNamedAddress` call | — | FAIL `a named address in a cmpa bound is the long immediate (#612)` with `text at 00020022: expected B3FC 0002 0042, actual B2F9 0002 0042`; restore → 159 `ok` |
| red proof: revert form 3's binding lookup | — | FAIL `a bound pointer as lea's destination names its address register (#612)` with `lea needs an address register (a0..a6 or sp)`; restore → 159 `ok` |
| the body's nine sites | literals (`0x0003C59Al`, `0x0000EC0Al`, `0x0003BB0Al`, `0x00010C0Al`, `0x0003BC0Al`, `0x0003C67El`, `lea(a1 + 0x0500, a1)`) | the spellings above; `./verify` `equal: true` |
| `the-st-software` other projects with the #612 CLI | — | body, unpacked, rickdat, rickprg all `./verify` `equal: true` |
| `check-lowering-table` / `check-citations` | 17 / 15 `ok` | 17 / 15 `ok` |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 `ok` | 18 / 18 `ok` |
| `check-machine-vocabulary` / `check-st-calls` | 21 / 48 `ok` | 21 / 48 `ok` |
| `scripts/census-emutos-unknown.py` / `check-emutos-continuations.py` / `check-layers.sh` | PASS / PASS / PASS | PASS / PASS / PASS |
| EmuTOS artifact | `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…` | unmoved: `git diff --exit-code roms/emutos-1.4/etos256uk-reversec` empty (check-emutos-reversible regenerated it byte-identical) |
| `src/TheST.Machine` | — | `git diff --exit-code --stat 5f1696d5 24036935 -- src/TheST.Machine` empty |
| builds | — | Debug and Release, solution + harness project: 0 errors |

**The sharpest proof** is `namedBoundReport`'s encoded words: the same statement that the old
lowerer compiled to `B2F9 0002 0042` (`cmpa.w abs.l,a1`) now lowers to `B3FC 0002 0042`
(`cmpa.l #imm,a1`), verified by `RoundTrip.Verify` byte for byte, with the `B079` control row
proving a data-register compare of the same field still reads memory. The revert shows the old
words; the restored branch shows the new ones.

No bless is owed: the pair does not move — this is a compiler-only change (`src/TheST.Machine`
untouched, the EmuTOS artifact regenerated byte-identical). Tooling-only, so `scripts/validate.sh`
was not run end to end (owner's ruling: work that only adds tooling does not re-execute the
machine's gates).

## Beside the ticket

- **Fixed in `3abeb438`**: the decoder's family table is the authority on immediate effective
  addresses, so the lowerer must not refuse what it decodes. `Add`/`Sub`/`And`/`Or`/`Cmp`/
  `Mulu`/`Muls`/`Divu`/`Divs`/`Chk`/`Btst` and `Adda`/`Suba`/`Cmpa` accept an immediate EA
  (`D0BC`, `B0BC`, `C0FC`, `41BC`, `013C`, `DFFC`, `B3FC` …); `Neg`/`Negx`/`Not`/`Clr`/`Tst` and
  `MoveFromSr` do not — those refuse an immediate by name. A first pass rejected immediates in
  `ValidateSourceForAlu` and in the bit-op / multiply branches and the sweep's 144 refusals
  (`btst(d0l, 0)`, `chk_w(0, d0w)`) named the mistake.
- **Fixed in `3abeb438`**: `TryNamedAddress` skips register names and flags before consulting
  `env.Symbols` — pass 1's `Symbols` returns a placeholder for any unknown name and pass 2's throws,
  so a raw `a1` / `d0` in a `cmpa` bound became a bogus immediate in pass 1 and `unknown label or
  symbol 'a1'` in pass 2.
- **Recorded, not a code change**: a scalar binding's bare name stays its memory read (only a
  non-scalar object names its address); an address immediate follows the manifest's relocation-slot
  set, never a value range; the `the-st-software` `uses(...)` list of `level_setup` names the four
  tables it now spells.
- **Not touched**: `Decompiler*.cs` (no emitter change), `design/analysis-toolchain.md`,
  `scripts/validate.sh`, `the-st-software`'s other three projects.
- **Next**: the newest brief on `main` is a sibling's batch `the-st-562-570-the-books-media.md`
  (#562, #566, #568, #570, landed at `b02706c0`); the compiler track's next ticket is #616 — the
  second label of one function cannot carry a store row; brief in `the-st-616-second-label-row.md`
  (premise re-measured this sitting on `b9c0509`). Nothing else filed.

## Traps that turned out to be real

1. **The sweep is the authority on which families accept an immediate EA.** `ValidateSourceForAlu`
   refusing immediates broke the decompiler for `adda_w(12, sp)` (`0xDEFC 0x000C`, a sugar) and the
   sweep reported 144 refusals (`btst(d0l, 0)` etc.) while every build stayed green. Align with
   `M68000.Decode`'s `DataSource`/`DataOrAddressSource` (`mode 7 reg <= 4` is legal), not with the
   manual's table in your head.
2. **`env.Symbols` is not a probe.** In layout pass 1 it answers `env.Address + 4` for any unknown
   name and in pass 2 it throws `unknown label or symbol 'a1'`; a helper that tries a symbol before
   ruling out registers turns every raw `a1` in a `cmpa` bound into a bogus immediate.
3. **A member/element in a value position is a memory read everywhere except an address
   comparison.** `sr = d0w >= entity_array[3].type;` must stay `cmp.w abs.l,d0` (`B079`); the
   address rule is scoped to the `cmpa` bound (and to non-scalar bindings elsewhere), which is why
   the fixture carries the `B079` control row.
4. **Revert each grammar change separately to prove its own row.** Restoring the three branches in
   one revert hides which row each branch carries; each revert left the other two rows green.

## Bar as it now stands

`check-reversec` **159** `ok`, `check-lowering-table` 17, `check-citations` 15,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21,
`check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS,
`scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; Debug and Release
build 0 errors; `src/TheST.Machine` untouched; EmuTOS artifact `project.json` 3 973 004 B
`623711c6…` / `.gz` 836 701 B `48c9918d…`, unmoved; `scripts/validate.sh` not run end to end
(tooling-only).

## Files

- `src/TheST.Emulator/Analysis/ReverseC/Lowerer.cs` (`IsAddressObject`, `WidthOf`, `TryNamedAddress`,
  `ResolveOperand`, `LowerAssign`, `LowerCompare`, `LowerOpAssign`, `AddressRegisterArgument`,
  `ValidateSourceForAlu` unchanged)
- `tools/validation-harness/CheckReverseC.cs` (section 12: `objectAddressReport`, `namedBoundReport`,
  `leaDestinationReport`, two refusal rows)
- `the-st-software`: `revivals/rick-dangerous/project/body/src/statements.c` (nine sites + the
  `uses` line)
- this record, `docs/handoffs/the-st-612-data-symbol-operand.md` (rewritten as the closing state),
  `docs/handoffs/the-st-616-second-label-row.md` (#616's brief)
