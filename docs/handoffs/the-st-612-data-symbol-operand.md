# #612 — closing state: a declared object's address as a value, a cmpa bound and a lea destination

> **Executed and closed 2026-12-27** on `the-st` `origin/main` **`24036935`** (the merge of PR **#657**,
> commit `3abeb438`; parents `5f1696d5` + `3abeb438`). The `the-st-software` half is PR **#35**, merged
> as **`b9c0509`** (commit `3666dbd`). Every count below was re-taken on `24036935` (sources identical
> to `3abeb438`), host `7aecd6e9d21c`. This file was the brief for #612 and is now the closing state;
> the record is `the-st-612-after-data-symbol-operand.md`. **#612 is done.**

**In one paragraph.** Three spellings that name a declared object in a value or address position now
lower to the original instruction. An array or struct binding (`IsArray`, or element bytes not
1/2/4) at an absolute placement names its own address as a long immediate in a value position:
`map_tiles_ptr = tiles_level_a;` (and `(u32)tiles_level_a`) is `move.l #$0000EC0A,$0003B1BC`
(`23FC` + imm.l + abs.l). An address comparison's bound is an address: `sr = a1 >= entity_array[9].type;`
and `sr = a1 >= entity_array[9];` are `cmpa.l #$0003C59A,a1` (`B3FC 0003 C59A`), never the word
memory compare `B2F9`; a data-register compare of the field still reads memory (`cmp.w abs.l,d0` =
`B079`). An address-register binding names its register in a register argument:
`lea(screen_row + 0x500, screen_row);` is `lea 1280(a1),a1` (`43E9 0500`). The nine body sites in
`the-st-software` spell the objects and `./verify` is `equal: true`. The emitter is untouched and
the EmuTOS artifact is unmoved (`src/TheST.Machine` untouched).

## Next ticket

**The newest brief on `main` is a sibling's batch** — `the-st-562-570-the-books-media.md` (landed at
`b02706c0`; #562, #566, #568, #570, the book's media and pictures, four doors in `the-st-software`).
**The compiler track's next ticket is #616 — a function's second label cannot carry a store row.**
Its brief is `the-st-616-second-label-row.md` (written by this sitting), re-measured on
`the-st-software` `b9c0509` and the store document `05a43357dff2f9ab.json`
(`/opt/data/the-st-analysis/store`):

- `analysis-cli rename <copy of rickdat> unpack_read_bits unpack_read_bits_probe --scope
  rick_dat_unpack --store <copy> --evidence probe` → `{"ok":false,"error":"store: the store already
  names 00015956 'unpack_refill_word'","where":"rename"}` exit 1, with the C already rewritten
  (`unpack_read_bits_probe` at lines 132, 153, 159, 169, 184) and no row added;
- the store's two label rows were `rick_message` @ `0001C078` (a global label at its own address) and
  `unpack_refill_word` @ `00015956` (a local label anchored at its function's address, no location,
  scope `rick_dat_unpack`); #616 fixes the anchor to the label's own address and records
  `unpack_read_bits` @ `00015A16`;
- the lint on a document carrying both local labels at `00015956`/`""`/`rick_dat_unpack` flags
  `address already named 'unpack_refill_word'` (`clean: false`).

Parallel alternatives: **#595** (the v2 emitter does not emit register-alias locals `@ dN`) and
**#475** (this repo's `book/`, 5 stale bus sentences, docs-only); the book's media batch is the
sibling's brief above. **#597** needs the owner's ruling on the typed-literal suffix (its witness no
longer reproduces: all four `the-st-software` projects verify `equal: true`).

## 1. what the tree hands you (re-taken on `24036935` / `the-st-software` `b9c0509`)

| bullet | the tree today |
|---|---|
| the value rule | `Lowerer.ResolveOperand` + `IsAddressObject` (`IsArray` or element bytes not 1/2/4) + `WidthOf` (4 for an address object): a non-scalar binding at an absolute placement is a long `Immediate` = its `Place.Address`; `(u32)obj` takes the same path; a stack-slot object refuses `'<name>' has no address value: it lives at <loc>, not at an absolute address`; a scalar binding keeps its memory read (`a4 = map_tiles_ptr;` is still `movea.l $0003B1BC,a4`); the relocation-slot set decides relocatable vs absolute |
| the cmpa bound | `LowerCompare` address-register branch → `TryNamedAddress` (placed non-scalar binding; `ResolveAddress` over a member/element; a declared label/symbol — registers and flags excluded) → `cmpa.l #$addr,aN` (`B3FC`); a data-register compare of a field still reads memory (`B079`), an object address there routes to `cmpi`; the literal spellings `sr = a1 >= 0x0003C59Al;` still compile (`B3FC` too) |
| the lea destination | `AddressRegisterArgument` accepts a binding at an address register → `lea(screen_row + 0x500, screen_row)` = `43E9 0500`; a memory variable destination refuses `lea needs an address register (a0..a6 or sp)`; `lea`'s source still uses #620's `ResolveAddress` (`aN + const`) |
| the immediate EA rule | the decoder's family table is the authority: `Add`/`Sub`/`And`/`Or`/`Cmp`/`Mulu`/`Muls`/`Divu`/`Divs`/`Chk`/`Btst` and `Adda`/`Suba`/`Cmpa` accept an immediate effective address; `Neg`/`Negx`/`Not`/`Clr`/`Tst` and `MoveFromSr` refuse it by name in the lowerer |
| the witness | `check-reversec` **159** `ok` (was 156): section 12's `objectAddressReport` (23FC bare and `(u32)` cast), `namedBoundReport` (B3FC member/element bound + B079 memory-compare control), `leaDestinationReport` (43E9 0500), and two refusal rows (stack-slot object; `lea` destination a memory variable); each fixture row proven red by reverting its grammar change |
| the nine body sites | `the-st-software/revivals/rick-dangerous/project/body/src/statements.c` lines 1290, 1299, 1345, 1528, 1529, 1532, 1533, 1821, 5026 spell `entity_array[9].type`, `entity_array[12].type`, `tiles_level_a`, `tile_collision_masks`, `tiles_level_b`, `tile_collision_masks_b`, `lea(screen_row + 0x500, screen_row)`; `level_setup`'s `uses(...)` names the four tables; `./verify` `equal: true` on body, unpacked, rickdat and rickprg; line 2922's `lea` (`level_briefing`) has no bound destination and stays raw |
| the rest of the bar | `check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; EmuTOS artifact `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`, unmoved; Debug and Release 0 errors; `src/TheST.Machine` untouched; `scripts/validate.sh` not run end to end (tooling-only) |

**What #612 settles for the next sittings.** A non-scalar binding at an absolute address names its
address as a long immediate in a value position; an address comparison's bound is an address
(`cmpa.l #imm`, long) while a data-register compare of a field stays a memory read; an
address-register binding names its register wherever a register argument is expected. A new
spelling is proved through `RoundTrip.Verify`'s exact words, and the lowerer must never refuse an
effective address the decoder's table accepts (the sweep grades all 45 815 non-illegal first words).

## 2. residue (not #612's)

- **#616** — a function's second label cannot carry a store row; the brief is
  `the-st-616-second-label-row.md`.
- **#595** — the v2 emitter does not emit register-alias locals (`@ dN`).
- **#597** — a hex literal ending in a lowercase `b` is read as a typed byte literal; the witness no
  longer reproduces; the suffix spelling is the owner's ruling.
- **#475** — this repo's `book/`: 5 stale bus sentences (docs-only).
- The book's media batch — **#562**, #566, #568, #570 (the sibling's brief
  `the-st-562-570-the-books-media.md`, `b02706c0`); then #567, #576, #577.
- The residue #622 item 5 named and no source names: the generated `.rsc` blocks, the unreached
  code, the 196 unmatched printable runs and the 1 751 in-image longwords in unknown ranges.

## 3. reading list

- Ticket **#612**, PR **#657** (merge `24036935`); `the-st-612-after-data-symbol-operand.md` (the
  record); PR **#35** / `b9c0509` (`the-st-software`).
- Ticket **#616** and `the-st-616-second-label-row.md` (its brief).
- `src/TheST.Emulator/Analysis/ReverseC/Lowerer.cs`: `IsAddressObject`, `WidthOf`, `TryNamedAddress`,
  `ResolveOperand`, `LowerAssign`, `LowerCompare`, `LowerOpAssign`, `AddressRegisterArgument`.
- `tools/validation-harness/CheckReverseC.cs` section 12 (`objectAddressReport`, `namedBoundReport`,
  `leaDestinationReport`, the refusal rows).
- `the-st-software/revivals/rick-dangerous/project/body/src/statements.c` lines 1290, 1299, 1345,
  1528–1533, 1821, 5026.
- `the-st-analysis-toolchain`: the reversible-C lowering contract and the harness fixture rules.
