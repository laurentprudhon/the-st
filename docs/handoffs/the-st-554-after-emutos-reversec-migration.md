# #554 — after: the EmuTOS reversed C shipped in the v2 notation

**Verdict: met.** The shipped EmuTOS artifact is the v2 decompile (`project.json`
3 907 561 B sha256 `b9d35e1b…`, `project.json.gz` 811 222 B sha256 `72088e9e…`), regenerated
byte-identically by the script, `compile --verify` equal, embedded gzip rebuilt and the
`debug-emutos` projection still a 54 178-statement bijection. Every gate green on `c20f6430`;
`src/TheST.Machine` untouched.

Host `7aecd6e9d21c`, 2026-12-26. Base `fd7c1551` (the #553 merge). Merged as
`96149416ea82d2a2fef7c1a76621559da4806261` (PR #598, no inbound range since the gate). Three
commits on the branch:

1. **`c20f6430`** `feat(#554): ship the EmuTOS reversible C project in the v2 notation` —
   `scripts/build-emutos-reversec.sh` (drop `--notation old`, v2 comment), the regenerated
   `roms/emutos-1.4/etos256uk-reversec/project.json` + `project.json.gz`, that directory's
   `README.md`, the `Shipping` row of `CheckEmutosReversible.cs`, the embedded-resource comment in
   `TheST.Emulator.csproj`.
2. **`4896be84`** `docs(#554): the design doc and the skill name the v2 shipped artifact` —
   `design/analysis-toolchain.md` §5.5, §7.1 (`decompile` row), §9 (the check row, the artifact
   paragraph, the tier split); `.hermes/skills/the-st-analysis-toolchain/SKILL.md` (two sentences;
   copied to `/opt/data/skills/the-st-analysis-toolchain/SKILL.md`).
3. **`c2a7dbf4`** `docs(#554): the after-record, the closing brief and #555's brief` — this file,
   the closing-state `the-st-554-emutos-reversec-migration.md`, and
   `the-st-555-rick-dangerous-v2.md`.

## The witnesses

| witness | before (`fd7c1551`, old notation) | after (`c20f6430`, v2) |
|---|---|---|
| `project.json` | 4 382 721 B, sha256 `2917bb87…` | **3 907 561 B, sha256 `b9d35e1b…`** |
| `project.json.gz` | 868 038 B, sha256 `4f363ae3…` | **811 222 B, sha256 `72088e9e…`** |
| decompile census | 54 528 instr (tier 1 25 690 / 2 28 353 / 3 485), 54 178 statements, 1 287 functions, 84 198 data B, 1 019/1 199 symbols, 82 934 unknown | 54 528 instr (tier 1 **25 538** / 2 **28 505** / 3 485; 90 OS-call sugars over 440 instr, 45 idioms over 45), 54 178 statements, 1 287 functions, 84 198 data B, 1 019/1 199, 177 946 code B, 82 934 unknown |
| `compile --verify` of the shipped project | equal, rebuilt sha256 `3bfdc561…` | **equal**, 262 144 B, rebuilt sha256 `3bfdc561…` |
| script run twice | byte-identical | **byte-identical** (`REBUILD-IDENTICAL`, sha256 compared between runs) |
| `check-emutos-reversible` | 18 ok, 0 FAIL (40.5 s) | **18 ok, 0 FAIL (40.2 s)** |
| `check-emutos-step` | 18 ok | **18 ok** |
| `check-reversec` | 137 ok | **137 ok** |
| `check-lowering-table` | 17 ok | **17 ok** |
| `check-citations` | 15 ok | **15 ok** |
| RD body `compile --verify` | equal, 226 120 B | **equal, 226 120 B** (project untouched) |
| `src/TheST.Machine` diff | — | **empty** |

The sharpest proof is the round trip rather than the hashes: the 262 144 B image rebuilt from the
v2 document is the image's sha256 (`3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0`),
and the `Shipping` row regenerates that same document in-process from the default emitter.

`check-emutos-reversible`'s other rows (plain decompile, symbol-named census, the `move_to_sr`
tamper) still run `--notation old` and assert the old tier split (25 690 / 28 353): the brief scoped
the flip to the shipped artifact and its regeneration row, and those rows are the old-notation
census rows. Nothing there is stale — they grade the legacy emitter, which #555 still uses.

## What the session found beside the ticket

- **`#597` filed** — a hex literal ending in a lowercase `b` is read as a v2 typed byte literal
  (§5.5.1's `<number><b|w|l>` suffix): `rickprg`'s declared data (`0x6b`, `0x4b`) rebuilds as
  `0x06`, `0x04`, so `/opt/data/the-st-software/revivals/rick-dangerous/project/rickprg/verify`
  is red today (`text at 0001C071 (line 20): expected 636B, actual 6306`). Inherited — the compiler
  is identical on `origin/main` (the only `src/` diff on this branch is the csproj comment). The
  other three RD projects are equal. The suffix spelling is the owner's ruling; #555's witness
  (`equal: true` on all four) is red on one for this alone.
- **Fixed in `c20f6430`** — the `TheST.Emulator.csproj` embedded-resource comment carried stale
  figures from #447's era (`867 992 B gzip of a 4 382 576 B project`, not even the #461-old
  4 382 721): now the regenerated 811 222 / 3 907 561 with the v2 provenance.

## The traps that turned out to be real

1. **`git diff --exit-code` is the wrong second-build proof once the first run already changed the
   files** — it prints the change against `HEAD`, which the brief's wording invites reading as a
   failed rebuild. Take the sha256 of both files, run the script, compare again.
2. **The csproj comment is a place the old numbers hide** — the `#554` grep list (hashes, sizes)
   misses it because it carries yet older figures (`867 992`, `4 382 576`); a census by number
   finds only the numbers someone believed were current.
3. **The v2 tier split moves while the statement count does not** — 54 528 and 54 178 are unmoved
   and 25 690/28 353 → 25 538/28 505 (1 839-row table's v2 spellings class some sites as tier 2).

## The bar as it now stands (on `c20f6430`)

`check-emutos-reversible` 18 ok / 0 FAIL (40.2 s of 120 s); `check-emutos-step` 18 ok;
`check-reversec` 137 ok / 0 FAIL; `check-lowering-table` 17 ok (1 839 rows); `check-citations` 15 ok;
RD body `compile --verify` equal 226 120 B; `scripts/check-layers.sh` PASS; `src/TheST.Machine` diff
empty; shipped artifact `project.json` 3 907 561 B sha256 `b9d35e1b…`, `.gz` 811 222 B sha256
`72088e9e…`. Debug harness, host `7aecd6e9d21c`.

`scripts/validate.sh` was not run: only tooling and the shipped analysis artifact moved
(`src/TheST.Machine` diff empty), the owner's standing ruling for analysis-only tickets.
