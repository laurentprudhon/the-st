# #618 — EmuTOS third pass: compare with the C source, explain and shrink the residue, diagrams (closed)

> **Closed 2026-12-27 on host `7aecd6e9d21c`**: the third pass landed in `the-st`; the record is
> `docs/handoffs/the-st-618-after-emutos-third-pass.md`. Base `3a03696f` (main after #559).
> Worktree `/opt/data/the-st-wt/618-emutos-third-pass`, branch `618-emutos-third-pass`.
> Landed as **MERGE_SHA** (PR PR_NUMBER).

## What the ticket asked

Third pass over the shipped EmuTOS reversible C against the original C source: compare the two,
understand why only 1 200 of 1 910 stack slots were named and what the 710 `arg_XX` slots and
414 generated names are, tackle what is left open, and generate many schemas explaining the data
structures and code logic in the guide.

## The rules

- **A source parameter owns its slot by offset and width.** When the same offset also sees another
  width (a tail call writing the callee's argument frame over the caller's parameters), the width
  matching the source parameter is named and the other access stays raw; an access strictly
  inside a named parameter's byte range is not declared as a second parameter.
- **A source signature is read as the compiler saw it:** brace on the next line, typedefs from
  the source tree, variadic `...` (fixed parameters kept), implicit `int`, function-pointer
  return types. Function names come from the source only when the evidence is explicit: `_aestrap`
  from its label, and the 25 static C functions in `STATIC_C_FUNCTIONS` matched uniquely by stack
  signature and the set of named functions their body calls.
- **Names for constants are enums used at exact instruction sites** — `MCH_*`/`VDO_*` only where
  the source comparison says so (20 references), never a global value rewrite (`0x20000` is also
  a memory size and a division constant).
- **Schemas are derived from the project's own structures**: one SVG per data structure or code
  path, embedded beside the chapter it explains, captioned with a figure number; the guide's
  citation check still grades every name/address in the prose.

## Result

Signature reader: 914 C functions (854 symbol-named + 25 static matches), 1 577 parameter rows.
Emitter: 93 heads / 153 head parameters; 1 909 body slot locals = 1 359 named + 550 `arg_XX`
(364 `sub_` / 62 assembly / 53 `run_` / 28 flag-named / 17 sub-word / 13 beyond-parameter / 13
other); 244 `sub_` + 145 `run_` generated names left; 552 raw sp accesses; 20 `MCH_`/`VDO_`
references. Census unchanged (54 521 instructions, 54 171 statements, 1 283 functions, tiers
25 594 / 28 442 / 485, 84 226 data, 82 962 unknown), 19 enums / 311 enumerators. Artifact
3 953 900 B (`e55a3852…`) / gzip 829 469 B (`963f80b0…`), `compile --verify` `equal: true`,
`REBUILD-IDENTICAL`. Guide: `guide/schemas/` with 22 SVG diagrams embedded + indexed; citations
clean (14 files, 221 address tokens, 25 mentions). Gates: `check-reversec` 147,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 13,
`check-lowering-table` 17, `check-citations` 15, `check-st-calls` 48, four Rick Dangerous
`./verify` equal, `check-layers.sh` PASS, Release build succeeded, `src/TheST.Machine` diff
empty (machine gates not run: tooling only).

## Not settled

- 244 unnamed `sub_` functions and 145 `run_` continuations (the latter could be merged into
  their owner by a CFG change); 550 body `arg_XX` slots (split in the record); KeyTbl field
  accesses through `_get_keytbl`'s pointer; low-memory variables; 82 962 unknown bytes and 5 298
  generated labels.
