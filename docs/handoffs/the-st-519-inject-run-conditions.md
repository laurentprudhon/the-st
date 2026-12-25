# #519 — inject runs: the schedule's conditions, the peek diff and the reached report — closed

> **Executed and landed 2026-12-25.** Branch `519-inject-conditions`, cut from `origin/main`
> `c38b550b` (#490's landing — the brief was written 2026-12-23 on `2c51417c`; the clauses were
> first written against #490's branch before it merged). One code commit (`RunConditions.cs`,
> `KeysCli.cs`, `Cli.cs`, `CheckInputInject.cs` sections 4–8) and the docs commit; PR #543. The
> record is `docs/handoffs/the-st-517-519-after-verification-instruments.md` (§2–§8). Quick
> readings on the merged tree: `check-input-inject` **44 `  ok  `** (23 of #490's + 21 of #519's,
> 58.8 s of the stated 120 s budget), `check-input-map` 26, `check-citations` 15, `check-reversec`
> 102, `check-probe` 49, `check-st-calls` 48, `check-assets` 109, `check-rebuild` 39,
> `check-volume` 64, `check-trace-diff` 34 `ok`; `check-layers.sh` PASS (16 `ok`); `TheST.sln`
> Debug and Release `0 Warning(s), 0 Error(s)`; `src/TheST.Machine` diff empty. **No bless owed**
> (analysis only) and **`scripts/validate.sh` was not run** — tooling only, the machine untouched
> (owner's ruling, recorded in the `the-st-analysis-toolchain` SKILL): the evidence is the affected
> checks, the layers script, the two builds and the empty machine diff.
>
> **Do not re-execute #519.** The record carries the whole state. The residue beside it is **#531**
> (probe/keys read the CPU's PC as `000008`/`000006` at frame boundaries while a level-4 VBL
> handler runs — filed from this sitting). Sibling briefs on `main` name the next sittings.

## What the tree now hands you

- **`analysis-cli keys <rom> [--floppy <image>] [--frames N] [--type …] [--scancode MAKE:DOWN:UP]…
  [--stick PORT:LEVELS:DOWN:UP]… [--expect ADDR:MASK:VALUE]… [--stop-when ADDR:MASK:VALUE]…
  [--stop-when-pc LO:HI]… [--peek FRAME:ADDR:LEN]… [--peek-diff <file>]`**
  (`src/TheST.Emulator/Analysis/Inputs/KeysCli.cs`, `Analysis/Inputs/RunConditions.cs`):
  - a word test is 16 bits, `(PeekWord(ADDR) & MASK) == (VALUE & MASK)` at an even `ADDR` through
    the RAM window `$000000–$0FFFFF`; `LO <= HI`; `--peek` frames inside `[1, frames]`; every
    refusal names its field (the grammar, the window, the width, an odd address, a `LEN` of 0, `LO
    > HI`, the peek's frames and window, `--peek-diff` with no `--peek`).
  - frames run `1..--frames`, frame `f` = instant `f x Ticks.Frame` (the schedule's frame-0 events
    are posted before the first boundary); at each boundary the events due there are posted first,
    then the peeks read, then the conditions evaluated — the run stops at the first boundary any
    condition holds (the first in option order named).
  - the envelope adds `peeks[]` (`{frame, address, bytes}`, option order then frame order) and
    **`stop` always present**: `{reached, frame, kind, condition}` — `kind`
    `expect`|`stop-when`|`stop-when-pc`, `null`s when the run reached `--frames`, `condition` in
    the payload's own spelling (`expect 0003C33E:FFFF:000A`, `stop-when-pc 0003F968:0003F990`);
    `reached` (the number) stays the reached instant; **`ok:false` and exit 1 iff an `--expect`
    was given and no `--expect` held** (a `--stop-when` that holds is success; an `--expect` cut
    short is a failure); the `--out` small envelope carries the same `ok`.
  - `--peek-diff <file>`: a text file beside the JSON, in frame order — `<frame> <addr:x6> -- ->
    <value>` for each watched word's first reading, then `<frame> <addr:x6> <old> -> <new>` per
    change, ending with `\n`, two runs byte-identical.
- **`check-input-inject` sections 4–8** (`tools/validation-harness/CheckInputInject.cs`, 44
  `  ok  ` with #490's): the parser's refusals; two literal 256 KiB ROMs (a level-4 VBL counter
  guest at `$400` up to six, `bra.s *` spin) — a peek sweep giving the fixture's own boundary map,
  `--expect` stopping at the counter's own boundary, the mask ANDing the value, a never-held
  expect `ok:false`/exit 1/`--out`, `--stop-when`/`--stop-when-pc`, an expect cut short,
  `--peek-diff`'s change lines.
- **External acceptance** (not committed): the S4 start schedule (`--frames 2400`, scancode
  0x14@1300, 0x39@1600, stick 0x80@1700/2100, stick 0x08@2200–2225, 0x19@2240/2280, 0x01@2320) —
  `--expect 03C33E:FFFF:000A` stopped at **frame 2201** (`reached` 1 410 893 824);
  `--expect 03C33E:FFFF:0008` at frame 1701; a never-held expect `ok:false`, exit 1; the
  `--peek-diff` 114 lines `0008 → 000A` at 2201 … `008B → 0008` at 2353.
- **Docs**: `design/analysis-toolchain.md` §7.1 (`keys` row) and §9 (`check-input-inject` row);
  `the-st-analysis-toolchain` → `references/assets-and-inputs.md` (the conditions bullet) and SKILL
  (the tooling-only gate rule); `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`
  (#519 landed) and `design/game-revival.md` §5.

## What is left

- **#531** — the boundary PC reading (`000008`/`000006` with a running level-4 VBL handler) that
  `probe --frames-csv` and `--stop-when-pc` report; filed, unfixed.
- The sibling briefs on `main` (`the-st-450-451-sound-records.md`, the `the-st-492-*` sittings, …)
  are their own sessions. A note for the next reader: this brief's A4 recipe omitted the
  `0x39:1600:1601` press; without it the run never leaves the title (`0x3C33E` stays `0000`).
