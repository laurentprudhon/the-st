# #616 — closing state: a function's second label carries its own store row

> **Executed and closed 2026-12-27** on `the-st` `origin/main` **`a4381279`** (the merge of PR
> **#661**, commit `a6e0751f`; parents `cba2dd5e` + `a6e0751f`). Every count below was re-taken on
> `a4381279` (sources identical to `a6e0751f`), host `7aecd6e9d21c`. This file landed as docs merge
> **`74580a27`** (PR **#663**), above the concurrent #566 merge `31550001`. This file was the brief
> for #616 and is now the closing state; the record is `the-st-616-after-second-label-row.md`.
> **#616 is done.**

**In one paragraph.** A label row's store address is the label's own address: the
`TargetKind.LocalLabel` outcome of `RenamePass.Rename` anchors at the binding the compiler's layout
gives the label (the next statement's address), with the function as its `scope` — `unpack_refill_word`
at `00015A0A`, `unpack_read_bits` at `00015A16`, both scope `rick_dat_unpack` — and the place key
`(address, location, scope)` and the lint are unchanged. `Compiler.CompileResult` exposes
`LocalLabels` (`LabelBinding` rows from layout pass 1) so the pass reads the binding from the
compiler. `RenameVerb` and `RetypeVerb` record the store row before writing the C, so a refused
store or a missing `--evidence` leaves the project byte-identical. The live store document
`05a43357dff2f9ab.json` is migrated (`unpack_refill_word` `00015956` -> `00015A0A`, `unpack_read_bits`
added at `00015A16`; 678 -> 679 names, 3 label rows, lint clean, sha256 `39d789aa…`). The four
`the-st-software` C projects did not move and `check-reversec` is 165 `ok` (was 159).

## Next ticket

**The newest briefs landing while this sitting worked are a sibling's**: #595's
(`the-st-595-register-alias-locals.md`) and #597's (`the-st-597-typed-literal-suffix.md`), written
on `cba2dd5e` in `/opt/data/the-st-wt/595-616-597-briefs/docs/handoffs/` (22:35) — check the
directory at the tip (`ls docs/handoffs/the-st-595* docs/handoffs/the-st-597*`) before starting;
the #595 worktree `/opt/data/the-st-wt/595-register-alias-locals` was already cut off `cba2dd5e`.
**#597 is a ruling brief** — its first ask is the owner's word on the typed-literal suffix.

**#566 landed while this sitting worked** (merge `31550001`, commit `73be35d6`): the interactive
level maps, and with them **#660 is closed** (one data URI per asset: `GuideBuilder.DedupeAssets` +
`check-guide`'s `asset-unbound` rule). Parallel docs-only alternative: **#475** (this repo's
`book/`, 5 stale bus sentences). The book chain is the batch `the-st-562-570-the-books-media.md`
(#562, #568, #570 after #566; landed at `b02706c0`), then #567, #576, #577.

## 1. what the tree hands you (re-taken on `a4381279` / `the-st-software` `b9c0509`)

| bullet | the tree today |
|---|---|
| the label row rule | `RenamePass.cs` LocalLabel outcome reads `report.Compiled.LocalLabels` (`Compiler.cs`: `LabelBinding(Function, FunctionEntry, Name, Address)`, populated in layout pass 1; `CompileResult.LocalLabels`) for `(function.Name, newName)`, anchors at `binding.Address`, `storeScope = function.Name`, `storeLocation` empty, `storeKind = "label"`; global labels anchor at `globalLabel!.Address` as before |
| the place key and the lint | `Session/SessionStore.cs` unchanged: `PlaceKey` = `Address\|LocationKey\|Scope`; two names at one place are flagged (`address already named '<prev>'`, or `location '<loc>' already named '<prev>'`); `RecordName`'s `samePlace` unchanged — one function's two labels are two places |
| the CLI order | `RenameCli.cs`: `RenameVerb` and `RetypeVerb` build and `RecordName` the row (and require `--evidence`) **before** `WriteProject`; a refused store or a missing `--evidence` exits 1 and leaves the C byte-identical |
| the live store | `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` 679 names, **3** `label` rows: `rick_message` `0001C078` (global), `unpack_refill_word` `00015A0A` scope `rick_dat_unpack`, `unpack_read_bits` `00015A16` scope `rick_dat_unpack`; 204 893 B, sha256 `39d789aa…`; lint `clean:true` (679 accepted) on a scratch copy holding only the analysis document (the live dir's `.show.json` breaks the lint) |
| the C and the labels | rickdat `src/statements.c` unchanged: `unpack_refill_word:` at 0x00015A0A, `unpack_read_bits:` at 0x00015A16 inside `rick_dat_unpack` (@ 0x00015956); `./verify` `equal: true` on body, unpacked, rickdat, rickprg (`the-st-software` `b9c0509`, clone untouched) |
| the witness | `check-reversec` **165** `ok` (was 159): section 12b's label-anchor row (`loop_top` 0x000200D2, `px_on` 0x000200CC, scope `v2_branch`, not the function entry), two-label lint row (`scan_loop` + `px_loop` clean), place-key control row (a second name at one label place still flagged), and the CLI fixture's three rows (second `--store` rename prints `store:"saved"` at the label's own address with the store linting clean; refused store leaves `statements.c` identical; missing `--evidence` leaves it identical) |
| the rest of the bar | `check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; EmuTOS artifact `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`, unmoved; Debug and Release 0 errors; `src/TheST.Machine` untouched; `scripts/validate.sh` not run end to end (tooling-only) |

**What #616 settles for the next sittings.** A label's store row names where the label is — the
address the compiler binds it to, with the function as scope for a local label — so a function's
second label needs no place-key change and the lint's `(address, location, scope)` rule stays one
rule. A `--store` rename that refuses leaves the C untouched: read the CLI envelope's `"store"`
key (`saved` / `present`) and correct a pre-existing row by hand (`rename` without `--store`) when
the place already holds another name.

## 2. residue (not #616's)

- **#595** — the v2 emitter does not emit register-alias locals (`@ dN`); brief in flight from a
  sibling (`the-st-595-register-alias-locals.md`).
- **#597** — the owner's ruling on the typed-literal suffix (`0x6b` read as 0x06); brief in flight
  (`the-st-597-typed-literal-suffix.md`).
- **#660** — closed by the #566 landing (`31550001`): `GuideBuilder.DedupeAssets` writes a repeated
  asset's data URI once and `guide check` grades `asset-unbound`.
- **#475** — `book/` 5 stale bus sentences, docs-only.
- The book chain: `the-st-562-570-the-books-media.md` (#562, #566, #568, #570; #566 landed at
  `31550001`), then #567, #576, #577; the #622 item 5 residue (the generated `.rsc` blocks, the
  unreached code, the 196 unmatched printable runs and the 1 751 in-image longwords in unknown
  ranges).

## 3. reading list

- Ticket **#616**, PR **#661** (merge `a4381279`); the record `the-st-616-after-second-label-row.md`.
- `src/TheST.Emulator/Analysis/ReverseC/Compiler.cs` (`LabelBinding`, `CompileResult.LocalLabels`,
  layout pass 1), `RenamePass.cs` (the LocalLabel outcome), `RenameCli.cs` (`RenameVerb`,
  `RetypeVerb`, `RecordName`), `Analysis/Session/SessionStore.cs` (`PlaceKey`, `Lint`, `Merge`).
- `tools/validation-harness/CheckReverseC.cs` section 12b (the six new rows).
- `design/analysis-toolchain.md` §4.3 (the label-anchor rule and the row-before-write order).
- `the-st-analysis-toolchain`: `references/naming-passes.md` (the corrected trap).
