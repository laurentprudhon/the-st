# EmuTOS source names for the reversible C

The v2 EmuTOS project gets its function and stack-slot names from the tracked EmuTOS source tree,
not from body reading. `scripts/derive-emutos-source.py` reads `roms/emutos-1.4/src/` plus the
image's `.sym`/`.src` and writes `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs`
(`Parameters`, `FunctionRenames`, domain `Enums`, `Literals`/`AddressLiterals`). The file is
**generated**; `scripts/validate.sh` reruns the generator and diffs the table, so never hand-edit
it. Change the generator, regenerate, then commit the table.

## What the table carries

- **`Parameters` rows** are entry-relative stack slots: `(function address, entry offset, width,
source name)`. Widths follow the C declaration: 16-bit `int`/WORD is 2 bytes, 32-bit LONG and
pointers are 4 bytes, `char`/`UBYTE` is promoted to a 2-byte stack slot. Register names and C
keywords (`sp`, `sr`, `d0`–`d7`, `a0`–`a6`) are reserved; since #624 the bare flag letters
`x`, `n`, `c`, `v`, `z` are ordinary identifiers (a flag is `sr.<bit>`)
and skipped.
- **`FunctionRenames`** maps a generated name (`sub_XXXXXXXX`) to a source function. Global
symbols come from `.sym`; unnamed static C functions come from the matcher below.
- **Domain enums** are EmuTOS's own (`CookieTag`, `MachineId`, `VideoId`,
  `MemoryValidityMagic`, `Trap2Opcode`); hardware enums come from the repo catalogue
  (`MachineVocabulary.cs`), never from a source header.
- **`Literals` / `AddressLiterals`** are applied by `ApplyConstants(env)` only after the emitter
  re-parses the rewritten statement and the compiler's lowering reproduces the exact words.
  `AddressLiterals` exist for address-specific comparisons (the `_MCH`/`_VDO` calls); a bare
  numeric value is not globally substituted because values such as `0x20000` are also memory
  sizes and division constants.

## Read the source signatures

- Parse prototypes from the source tree, not from the `.sym` names: blank `#` lines, balance
  parentheses across lines, follow function-pointer returns
  (`LONG (*lookup_builtin(...))(...)`), resolve the source tree's typedefs (`RECNO`, `CLNO`,
  `AESPD`, function-pointer typedefs), accept variadic `...` (fixed parameters only) and
  implicit `int`. A signature the reader cannot parse simply has no parameter rows; fix the
  reader before accepting `arg_XX` as final for that function.
- A source parameter owns a slot by **offset and width**. When one entry offset appears with two
  widths — a tail call writing a callee's argument frame over the function's own parameters, as
  in `_disk_rw` — name the width that matches the source parameter and leave the other access
  raw. An access strictly inside a named parameter's byte range is not a second parameter; it
  stays a raw `(sp + …)` access, or — when the parameter is not itself accessed at its own width
  — becomes a byte view `<param>_b<k>` with the parameter declared in the head (#624, below).

## Match an unnamed static C function

Do not map unnamed entries to source functions by address order: compiler output is not source
order within a translation unit, and `.sym` object markers can share a function's address.

1. Candidate set: C functions in `src/` that are not global `.sym` entries.
2. Match on the **stack parameter layout** (entry offsets and widths) **and** the set of named
   functions the body calls. Before comparing call sets, normalise source macro aliases (e.g.
   `bzero` against a `bzero_nobuiltin` implementation; drop debug-only macros) and compare call
   order plus distinctive immediate/string constants when the set alone leaves more than one
   candidate.
3. Accept only a **unique** candidate across the tree, and record it explicitly in
   `STATIC_C_FUNCTIONS` in the generator (address, source file, line, evidence) so the generator
   fails loudly if the source signature later disappears. Never rename on name similarity or on
   address order alone.
4. Assembly `.S` functions have no C prototype: their stack slots stay `arg_XX` unless the
   source labels and stack layout give an unambiguous name — do not invent one from the calling
   convention.
5. `run_XXXXXXXX` heads are reachable runs whose head is not a function entry (a run split at a
   non-contiguous gap or table target) — they are not static C candidates. Resolve ownership of
   a `run_` separately (owner branch or merge); renaming `run_` to `sub_` is wrong.

## What stays positional, and why

The residual `arg_XX` slots fall into classes that must be counted apart, never quoted as one
number: unnamed `sub_` bodies (no matched source function), assembly `.S` functions, `run_`
bodies, accesses beyond the C prototype's parameters, and compiler helpers with no C signature.
Count head parameters and body slot locals separately (see the skill's pitfall on the two
streams) and quote both with their denominators.

- A byte inside a word/pointer parameter is named after the parameter since #624: `<param>_b<k>`
  at its own offset and width (k the byte index inside the parameter), the parameter declared in
  the head at its own offset and width (`TryParameterView` in the generated table; a 1-byte
  parameter's slot is 2 bytes, so `u8 b @ sp + 4` views its high byte as `b_b1 @ sp + 5`). An
  access strictly inside a parameter named at its own width stays raw (the mixed-width rule).
- A flag-named source parameter (`x`, `n`, `c`, `v`, `z`) takes that name since #624: the bare
  letters are ordinary identifiers and the flag is spelled `sr.<bit>`.

## Emitter rules and data declarations

- The v2 emitter accepts a source slot name only when `TryParameter` matches offset and width,
  the name is not a global/flag/register and is not repeated in the function.
- Source-named ROM data lives in `EmutosRomData` (typed views, arrays such as the vector tables,
  `struct KeyTbl _keytbl_uk` and its tables); `EmutosRomData.Structs` feeds the lowering env. A
  data symbol the old emitter decoded as a function (the font heads, offset tables, `_version`)
  becomes a typed declaration, not a renamed function.

## Regenerate and grade in one pass

Run the generator, then rebuild with `scripts/build-emutos-reversec.sh` twice and compare
`sha256sum` of `project.json` and `project.json.gz` (`REBUILD-IDENTICAL`), and run
`compile --verify` for `equal: true`. When counts or names move, update every pin together:
`CheckEmutosReversible.cs`, `CheckEmutosStep.cs`, `CheckMachineVocabulary.cs`'s expected strings
(it reads source files itself), the project README, `design/analysis-toolchain.md`, the guide
chapters/schemas that quote the counts, and the csproj comment naming the embedded artifact.
