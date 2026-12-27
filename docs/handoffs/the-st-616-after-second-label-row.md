# #616 — after: a local label's store row anchors at the label's own address

> **Executed and closed 2026-12-27** on `origin/main` **`a4381279`** (the merge of PR **#661**;
> parents `cba2dd5e` + `a6e0751f`), host `7aecd6e9d21c`. Ticket **#616**, one sitting, tooling-only.
> Base `cba2dd5e` (the #612 closing brief and #616's brief); branch `616-second-label-row`,
> worktree `/opt/data/the-st-wt/616-second-label-row`; code commit **`a6e0751f`**. This record, the
> closing brief and the corrected docs land in the docs commit above the merge.

**Verdict: met.** The reading chosen is **a local-label row carries the label's own address**
(reading 1 of the brief): `RenamePass.Rename`'s `TargetKind.LocalLabel` outcome anchors at the
binding the compiler's layout gives the label — the address of the next statement that emits bytes —
with the function as its `scope`. Global labels already carried their own address; the place key
`(address, location, scope)` and the lint rule are **unchanged**, so one function's two labels are
two places (`00015A0A||rick_dat_unpack`, `00015A16||rick_dat_unpack`) and two names at one place are
still flagged. Reading 2 (keep the function anchor and widen the key for `kind == "label"`) was not
taken: its rows would lose the label's own address and still cannot say where the label sits.

The CLI order defect is **fixed here**, in both verbs: `RenameVerb` and `RetypeVerb` record the
store row before `WriteProject`, so a refused store (or a missing `--evidence`) leaves the project C
untouched.

## Commits

- **`a6e0751f` — reverse-c: a local label's store row anchors at the label's own address; the CLI
  records the store row before writing the C (#616).**
  - `src/TheST.Emulator/Analysis/ReverseC/Compiler.cs`: `LabelBinding` record (`Function`,
    `FunctionEntry`, `Name`, `Address`), `CompileResult.LocalLabels`, populated in layout pass 1
    where every label is bound (`localLabels.TryAdd(label.Name, pc)`).
  - `src/TheST.Emulator/Analysis/ReverseC/RenamePass.cs`: the LocalLabel outcome reads
    `report.Compiled.LocalLabels` for `(function.Name, newName)` — the rewritten project's binding —
    and anchors there; `storeScope = function.Name`, `storeKind = "label"`, `storeLocation` empty.
  - `src/TheST.Emulator/Analysis/RenameCli.cs`: `RenameVerb` and `RetypeVerb` build and record the
    `SessionName` before `WriteProject`.
  - `tools/validation-harness/CheckReverseC.cs`: six new rows in section 12b.
- **`a4381279` — Merge #616** (PR #661).
- **docs (this commit)**: this record, the closing brief `the-st-616-second-label-row.md`, the rule
  in `design/analysis-toolchain.md` §4.3, the corrected sentences in the #559, #560 and #612
  handoff files, and the corrected trap in `.hermes/skills/the-st-analysis-toolchain/references/naming-passes.md`
  (mirrored to the installed profile copy).

## Witnesses

| witness | before | after |
|---|---|---|
| `check-reversec` | 159 `ok` | **165 `ok`** (+6 rows in section 12b) |
| local label anchor row | — | `loop_top` -> `0x000200D2`, `px_on` -> `0x000200CC` (scope `v2_branch`), each the label's own binding from the layout (never the function entry), equal round trip |
| two-label lint row | — | `scan_loop` and `px_loop` at their own addresses, scope `v2_branch`: `clean: true` |
| place-key control row | — | a second name at `scan_loop`'s place is still flagged `address already named 'scan_loop'` |
| CLI second `--store` rename | refused `the store already names 00015956 'unpack_refill_word'` | `ok:true`, address `0x000200D2` / `0x000200CC`, scope `v2_branch`, `store:"saved"` twice; the store document holds both rows; `session --store --lint` `clean:true` |
| CLI refused store | C rewritten, then refused | exit 1 `ok:false`, `statements.c` byte-identical before/after |
| CLI missing `--evidence` | C rewritten, then throws | exit 1 `needs its evidence`, `statements.c` byte-identical |
| red proof: revert the anchor to `function!.Address` | — | `check-reversec` FAIL (4 failing, **161 ok**) |
| red proof: revert the CLI order to `WriteProject` first | — | `check-reversec` FAIL (2 failing, **163 ok**) |
| premise repro on a rickdat copy with a scratch store | `{"ok":false,"error":"store: the store already names 00015956 'unpack_refill_word'","where":"rename"}` exit 1, 5 `unpack_read_bits_probe` in the C | `{"ok":true,...,"name":"unpack_read_bits_probe","kind":"label","address":"0x00015A16","scope":"rick_dat_unpack","equal":true,"written":true,"store":"saved"}` exit 0; store 679 names; `compile --verify` `equal:true` |
| the live store document | 204 594 B `5a25d38d…`, 678 names, 2 `label` rows | 204 893 B `39d789aa…`, **679 names**, 3 `label` rows (`rick_message` `0001C078`; `unpack_refill_word` `00015A0A`; `unpack_read_bits` `00015A16`, both scope `rick_dat_unpack`); lint `clean:true`, 679 accepted |
| `the-st-software` (`b9c0509`) | `./verify` `equal: true` x4 | `equal: true` on body, unpacked, rickdat, rickprg (no C file moved; the clone untouched) |
| `check-lowering-table` / `check-citations` | 17 / 15 `ok` | 17 / 15 `ok` |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 `ok` | 18 / 18 `ok` |
| `check-machine-vocabulary` / `check-st-calls` | 21 / 48 `ok` | 21 / 48 `ok` |
| `scripts/census-emutos-unknown.py` / `check-emutos-continuations.py` / `check-layers.sh` | PASS / PASS / PASS | PASS / PASS / PASS |
| EmuTOS artifact | `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…` | unmoved |
| `src/TheST.Machine` | — | `git diff --stat origin/main -- src/TheST.Machine` empty |
| builds | — | Debug and Release, solution + harness project + CLI project: 0 errors |

**The sharpest proof** is the anchor red proof together with the CLI `--store` row: reverting only
the LocalLabel outcome to `function!.Address` turns four rows red (the anchor row, the two-label
lint row, the CLI second-label row, the CLI refused-store row — 161 `ok`); reverting only the CLI
order turns the two untouched-project rows red while the anchor rows stay green (163 `ok`). The two
mechanisms therefore carry their own witnesses separately.

No bless is owed: tooling-only, `src/TheST.Machine` untouched, the EmuTOS artifact regenerated
unmoved. `scripts/validate.sh` was not run end to end (owner's ruling for tooling-only changes); the
affected `check-*` rows, `scripts/check-layers.sh` and both builds were run.

## Beside the ticket

- **Store migration (live, outside the repo)**: `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`
  — `unpack_refill_word` moved `00015956` -> `00015A0A` with its evidence rewritten (the "cannot
  carry a row" sentence deleted) and `unpack_read_bits` added at `00015A16`, kind `label`, scope
  `rick_dat_unpack`; name count 678 -> 679, label rows 2 -> 3; lint clean on a scratch copy holding
  only the analysis documents (`documents 1, names 679, accepted 679, flagged []`). The file was
  pretty-printed (`json.dumps(indent=2)`), so the edit preserved that format; the sha256 above is
  the whole document's.
- **Docs corrected in the same docs commit**: `design/analysis-toolchain.md` §4.3 (the label-anchor
  rule and the row-before-write order); `the-st-559-after-naming-pass-n3.md` finding 5 and trap 5;
  `the-st-560-naming-pass-n4.md` trap 9; `the-st-612-data-symbol-operand.md` (the label rows are
  past tense, #616 fixes the anchor); the `the-st-analysis-toolchain` skill reference
  `naming-passes.md` (repo copy and `/opt/data/skills` copy, identical).
- **Not touched**: `SessionStore.cs` (`PlaceKey`, the lint and `Merge` are unchanged — the rule
  lands in the row's address, not the key), `RenamePass.Retype`, the emitter, the
  `the-st-software` clone, `scripts/validate.sh`, `the-st-616`'s ticket body (its filing-day
  measurement stays).

## Traps that turned out to be real

1. **A label emits no bytes, so `CompileResult.Statements` cannot place it.** Bind it in layout
   pass 1 (the compiler already has `localLabels` there) and expose those bindings —
   `CompileResult.LocalLabels`; inferring a label's address from the statement layout by line is
   a second derivation that can drift.
2. **The rewrite runs before the outcome switch; look the label up by its NEW name.** The
   LocalLabel outcome runs after `RoundTrip.Verify(rewritten)`, so `report.Compiled.LocalLabels`
   carries the renamed label (`newName`), not `labelName`/`oldName`.
3. **The first `case TargetKind.LocalLabel:` in `RenamePass.cs` is in `RewriteDeclaration`, not the
   outcome switch.** A naive revert of the anchor replaced the wrong block, broke the build
   (`RewriteDeclaration: not all code paths return a value`) and the harness then ran the previous
   binary and printed the old green count — check the build's `error CS` before trusting a revert's
   reading, and anchor the revert on the outcome switch's own block (`case TargetKind.LocalLabel:`
   followed by `{`).
4. **The CLI order defect had three faces, not one**: the store refusal, the missing `--evidence`
   error, and (on retype) the same shape; all sit between verify and `WriteProject` and all three
   are fixed by moving the store block above the write.
5. **The live store is pretty-printed by hand, the CLI writes compact JSON.** Editing the live
   document must preserve the pretty format (`json.dumps(..., indent=2, ensure_ascii=False)` round-trips
   the existing bytes exactly); the next CLI `--store` write will re-serialise it compact anyway.

## Bar as it now stands

`check-reversec` **165** `ok`, `check-lowering-table` 17, `check-citations` 15,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21,
`check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS,
`scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; Debug and Release
build 0 errors; `src/TheST.Machine` untouched; EmuTOS artifact `project.json` 3 973 004 B
`623711c6…` / `.gz` 836 701 B `48c9918d…`, unmoved; `scripts/validate.sh` not run end to end
(tooling-only). Live store document `39d789aa…` (679 names, 3 label rows, lint clean).

## Files

- `src/TheST.Emulator/Analysis/ReverseC/Compiler.cs` (`LabelBinding`, `CompileResult.LocalLabels`,
  layout pass 1 binding)
- `src/TheST.Emulator/Analysis/ReverseC/RenamePass.cs` (LocalLabel outcome reads the binding)
- `src/TheST.Emulator/Analysis/RenameCli.cs` (`RenameVerb`, `RetypeVerb`: row before `WriteProject`)
- `tools/validation-harness/CheckReverseC.cs` (section 12b: three label/store rows, three CLI rows)
- `design/analysis-toolchain.md` (§4.3), `docs/handoffs/the-st-559-after-naming-pass-n3.md`,
  `docs/handoffs/the-st-560-naming-pass-n4.md`, `docs/handoffs/the-st-612-data-symbol-operand.md`,
  `.hermes/skills/the-st-analysis-toolchain/references/naming-passes.md`
- this record, `docs/handoffs/the-st-616-second-label-row.md` (closing state)
- live store (outside the repo): `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`
