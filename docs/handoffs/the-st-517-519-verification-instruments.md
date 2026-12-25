# #517–#519 — the verification instruments — #517's closing state; #519 has its own brief

> **Closing state written 2026-12-23 on `origin/main` `2c51417c`** (readings re-taken on that tree
> in a throwaway worktree). **#517 executed and merged as `e99e731f`** (branch cut from `ec4ea3c4`,
> code `c3062985`: `check-citations` and `excerpt`). **#519 is open and its whole program is now
> `docs/handoffs/the-st-519-inject-run-conditions.md`** — this file no longer programs it; it keeps
> only #517's landed state and names the residue. `check-citations` **15 `  ok  `** on `2c51417c`;
> `check-input-map` 26, `check-reversec` 102, `check-probe` 42, `check-st-calls` 48, `check-assets`
> 92, `check-sound-record` 33, `layers` PASS (16 ok). The machine was never touched (analysis only).

## 1. What the tree hands you (#517, landed)

| mechanism | where | what it answers |
|---|---|---|
| `check-citations` verb | `src/TheST.Emulator/Analysis/Guide/{GuideCitations.cs,GuideCli.cs}`, `Cli.cs` (`:69-70`, the envelope/exit at `:85-87`) | `analysis-cli check-citations <guide-dir> [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]… [--out <file>]`: the three classes kept apart (address token `0x` + 5+ hex digits resolving to a project text, a declared array's range, a ledger-measured PC or a project base; a `` `name` 0xADDR `` pair whose address agrees; a backticked lowercase symbol mention existing in a vocabulary); prints the four counts and the unresolved lines, `clean:true`/exit 0 or exit 1; `--out` stays the CLI payload file, stdout the small `{ok, verb, outBytes}` envelope |
| `excerpt` verb | same files, `Cli.cs:70` | `analysis-cli excerpt <project-dir> <function>`: the function's block from `Statements` verbatim (from `name(...) @ 0xADDR {` to the closing brace at column 0), fenced; an unknown or ambiguous name is refused by name |
| `check-citations` harness row | `tools/validation-harness/CheckCitations.cs`, `Program.cs:138`, `scripts/validate.sh:574-577` | Debug check, prefix `^  ok  `, **15 `  ok  `**; literal markdown + project text fixtures, clean file counts, unresolved rows and exit 1, `excerpt` block lines, one mutated expectation red and restored, byte-stable two runs |
| docs | `design/analysis-toolchain.md` §7.1/§9; `.hermes/skills/the-st-analysis-toolchain/SKILL.md`; `.hermes/skills/the-st-game-revival/references/tooling-gaps.md` (#517 landed); `design/game-revival.md` §5 | the verb rows, the check row, the reversible-C skill paragraph |

External acceptance (not committed, quoted in `e99e731f`'s merge message): the S8 guide — 17 markdown
files, 201 address tokens, 0 name+address pairs, 289 symbol mentions, **0 unresolved**, exit 0.

## 2. Residue that is not #517's — and the next sitting

- **#519 — inject runs: run conditions, peek-diff and a reached-play report — landed 2026-12-25**
  (PR #543, cut from `origin/main` `c38b550b` after #490 landed there as `c38b550b`/PR #533). Its
  closing state is `docs/handoffs/the-st-519-inject-run-conditions.md`; the record of both tickets
  is `docs/handoffs/the-st-517-519-after-verification-instruments.md`. The collision the batch
  text could not see — `keys`' envelope already carries `reached` as a number — landed as the
  brief fixed: a `stop` object always present `{reached, frame, kind, condition}` and the numeric
  `reached` untouched. `check-input-inject` now carries #519's sections 4–8 (44 `  ok  ` with
  #490's).
- **Open beside these tickets**: **#531** (probe/keys read the CPU's PC as `000008`/`000006` at
  frame boundaries while a level-4 VBL handler runs — filed from the #519 witness work).
- **Next sittings** are the sibling briefs on `main` (`the-st-450-451-sound-records.md`, the
  `the-st-492-*` sittings, …); #517 and #519 owe nothing further.
