# #597 — closing state: R1 — the typed-literal suffix spelling stands (`0x6b` is 0x06, width 1)

> **Executed and closed 2026-12-28** on `origin/main` **`074f49ea`** (the merge of PR **#670**,
> code commit `b21d4b6c`; parent `beccbe21`), host `7aecd6e9d21c`. Every count below was re-taken
> on `074f49ea` (sources identical to `b21d4b6c`). This file was the ruling brief and is now the
> closing state; the record is `the-st-597-after-typed-literal-suffix.md`, and both land in the
> docs merge above `074f49ea`. **#597 is done.**

**In one paragraph.** The owner ruled **R1** on 2026-12-28 — *"i choose R1 for #597 because i want
to maximise readability of decompilation, not new code writing"*: a hex literal ending in a
lowercase `b` is a **typed byte literal** (`0x6b` = value 0x06, width 1; `$6b` = 0x06; `0x1b` =
0x01), and a plain hex byte ending in `b` is written uppercase (`0x6B`), as a decimal, or as a view.
R2 and R3 are closed. The sitting landed the §5.5.1 sentence (`design/analysis-toolchain.md`), the
EmuTOS book's notation bullet (`roms/emutos-1.4/etos256uk-reversec/guide/00-first-steps.md`,
"hex digits are written uppercase; a trailing lowercase `b` is the width suffix — `0x6b` is 0x06"),
8 new `check-reversec` rows in section 12 (the spellings and the ticket's witness row) — **165 ->
173 `ok`**, 0 FAIL — and the ruling in the `the-st-analysis-toolchain` skill. No source moved:
`src/TheST.Machine` untouched, the-st-software untouched (`b9c0509`), EmuTOS artifact unmoved
(`project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`, two rebuilds identical). The
contraction (§5.5.13 — old spellings refused, `--notation old` retired) is **not ruled** by R1 and
is filed as **#669** for the owner's decision.

## Next ticket

**The contraction question is #669** (open, decision ticket — the owner's schedule, not a sitting
until he rules): `design/analysis-toolchain.md` §5.5.13's "expand, then contract" window still
accepts the old spellings beside the v2 ones, and `--notation old` still exists; no shipped project
uses either (all four Rick Dangerous projects and EmuTOS are v2 and verify `equal: true`).

The takeable work stays with the sibling sessions' briefs: **#595**
(`the-st-595-register-alias-locals.md`, the v2 emitter's register-alias locals, its worktree
`/opt/data/the-st-wt/595-register-alias-locals` was active while this sitting ran) and the map batch
`the-st-567-577-closing-the-map.md` (#567 the map overlays, #576 the book's excerpts in v2, #577
the closing sweep that closes map #549). Docs-only parallel alternative: **#475** (this repo's
`book/`, 5 stale bus sentences, no gate). The owner picks.

## 1. what the tree hands you (re-taken on `074f49ea` / `the-st-software` `b9c0509`)

| bullet | the tree today |
|---|---|
| the ruled rule | `design/analysis-toolchain.md` §5.5.1: typed literal `<number><b\|w\|l>`, suffix lowercase, `0x80b` = 0x80 width b, `$1234w`; the suffix states width, not signedness; a value that does not fit the width is a compile error; and the new sentence: "Because the suffix is lowercase and `b` is also a hex digit, a hex literal whose last character is a lowercase `b` is a typed byte literal (`0x6b` is the value 0x06, width 1; `$6b` is 0x06; `0x1b` is 0x01); a plain hex byte ending in `b` is written uppercase (`0x6B`), as a decimal literal, or as a view (owner's ruling, 2026-12-28, #597)." `§5.5.14` ruling 3 (2026-12-26, "Typed literals — ok") is unchanged |
| the guide's notation line | `roms/emutos-1.4/etos256uk-reversec/guide/00-first-steps.md` ("A few more pieces of the notation"): "A **typed literal** carries its width as a lowercase suffix: `5b`, `0x80b` are 8 bits, `5w`, `$1234w` 16, `5l` 32. Hex digits are written uppercase; a trailing lowercase `b` is the width suffix — `0x6b` is 0x06, width 1 — and a plain hex byte ending in `b` is written `0x6B`, as a decimal, or as a view." (This is the-st's EmuTOS guide; the-st-software's Rick Dangerous guide has no notation chapter) |
| where the parser splits it | `Parser.cs` `TrySplitSuffix` (`:535`): a trailing lowercase `b`/`w`/`l` on a token whose prefix is all decimal digits, `$`+hex or `0x`+hex is stripped as the suffix (decimal `5b`, `$80b`, `0x80b`) — unchanged in `b21d4b6c`. The lexer's hex loops (`:443`/`:466`/`:480`) deliberately leave `b` with the digits and append only `w`/`l`, so `0x6b` is one number token and the split happens at parse |
| what the ruled literal means | any hex token ending in lowercase `b` is a typed byte literal: `0x6b` = value 0x06 width 1, `0x1b` = 0x01, `$6b` = 0x06, `$fab` = 0xfa. `0x6B` (uppercase) is the plain value 0x6B, no width; `0x6c` is plain. A typed literal is always the sized immediate move (`d0 = 0x6b` is `move.b #$06,d0`), while an untyped `0x6B` on a bare `d0` is `moveq #$6B,d0` (rule 4); decimal `5b` is `move.b #$05,d0` and unchanged |
| the witness rows (`check-reversec` 173 `ok`) | section 12: the round-trip row; five per-spelling rows (`0x6b` -> `move.b #$06,d0` (103C 0006); `0x6B` -> `moveq #$6B,d0` (706B); `0x1b` -> `move.b #$01,d0` (103C 0001); `$6b` -> `move.b #$06,d0` (103C 0006); `5b` -> `move.b #$05,d0` (103C 0005)); the witness row `u8 typed_bytes[2] @ … = { 0x6b, 0x4b };` -> bytes `0x06, 0x04`; and its plain-spelling row `u8 plain_bytes[2] @ … = { 0x6B, 0x4B };` -> bytes `0x6B, 0x4B` |
| what carries the old spelling | **nothing shipped.** #555 migrated all four projects (`2908a432`; the-st-software `63ce9e8`), all four `./verify` `"equal":true` on `b9c0509`; the old-notation emitter still writes uppercase hex (`0x6B`, `0x4B`), so the collision bites hand-written or pre-#555 old text only. The §0 reproduction still stands: the rickprg PRG rebuilt from `manifest.original` (198 B), `decompile --notation old` -> 23 273 B JSON, `compile --verify` `"equal":true`; changing the first `0x6B` to `0x6b` -> `round trip differs: text at 0001C071 (line 312): expected 636B, actual 6306`, exit 1 |
| the window | §5.5.13 "expand, then contract": old spellings stay accepted until the contraction; **#669** now carries the question (filed 2026-12-28), no ticket before it |
| the rest of the bar | `check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; EmuTOS artifact `project.json` 3 973 004 B `623711c656066ff42a0a8c471295b44b53fc8d32e5425ec3eb926b49ab158d09` / `.gz` 836 701 B `48c9918ddbede64fd59c7f80569f88c1c246d09dd27b819f8bf1f36514124a20`, two rebuilds identical; `src/TheST.Machine` untouched (`git diff --stat origin/main -- src/TheST.Machine` empty, and `-- src/` empty); Debug builds 0 errors; `scripts/validate.sh` not run end to end (tooling-only) |

**What #597 settles for the next sittings.** In the post-contraction notation a hex literal ending
in a lowercase `b` is byte-typed (`0x6b` is 0x06, width 1); write `0x6B`, a decimal, or a view for
the plain byte value 0x6B. The before/after table stands (`0x6b` -> `0x06`, `0x4b` -> `0x04`,
`0x6B` ok, `0x6c` ok). A migrated v2 project spells such bytes uppercase or as v2 typed literals.
The contraction is the only thing that closes the old-spelling class; that decision is #669.

## 2. residue (not #597's)

- **#669** — whether to schedule the contraction (§5.5.13: old spellings refused, `--notation old`
  retired). Open, unassigned; the owner decides the schedule.
- **#595** — the v2 emitter's register-alias locals (`@ dN`); brief `the-st-595-register-alias-locals.md`
  (a sibling sitting was active in `/opt/data/the-st-wt/595-register-alias-locals`).
- **#567, #576, #577** — the map batch `the-st-567-577-closing-the-map.md`; #577 closes map #549.
- **#475** — `book/` 5 stale bus sentences, docs-only, no gate.
- **#441** — candidate: the reversible assembly project; not scheduled.

## 3. reading list

- Ticket **#597**, PR **#670** (merge `074f49ea`, code commit `b21d4b6c`); the record
  `the-st-597-after-typed-literal-suffix.md`; ticket **#669**.
- `design/analysis-toolchain.md` §5.5.1 (the ruled sentence and the width rule), §5.5.13
  (compatibility and the order), §5.5.14 ruling 3, `design/reverse-c-notation.md` (the generated
  table — regenerate with `scripts/derive-reverse-c-notation.sh` if a spelling moves).
- `roms/emutos-1.4/etos256uk-reversec/guide/00-first-steps.md` (the EmuTOS book's notation
  chapter), `roms/emutos-1.4/etos256uk-reversec/project.json` (the 333 hex byte-typed literals).
- `src/TheST.Emulator/Analysis/ReverseC/Parser.cs`: the number lexer (`:430`–`:500`; the `w`/`l`
  appends at `:443`/`:466`, the decimal `b`/`w`/`l` append at `:480`) and `TrySplitSuffix` (`:535`)
  / `ParseNumberToken` (`:586`).
- `tools/validation-harness/CheckReverseC.cs` section 12 (the eight #597 rows; the section 12
  fixture's `5b`/`5w`/`0xFFb` spellings).
- `.hermes/skills/the-st-analysis-toolchain/SKILL.md` (the collision bullet recording R1 and #669;
  the installed profile copy matches).
- `the-st-software/revivals/rick-dangerous/project/rickprg/project.json` (the migrated v2 view, no
  spelled bytes) and its `./verify`.
