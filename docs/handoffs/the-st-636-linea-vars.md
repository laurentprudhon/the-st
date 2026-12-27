# #636 — EmuTOS Line-A block: name the `lineavars.S` statements from the block base (the second table)

> **Brief written 2026-12-27 on `origin/main` `cc5f8908`** (host `7aecd6e9d21c`), the residue that
> #625 left open (`docs/handoffs/the-st-625-after-lowmem-sysvars.md`; merged `de42e444`, docs
> `b51235ef`). Every number below was taken on that tree; re-take them on the tip you cut from.
> Ticket **#636**, open, unassigned. Tooling-only: `src/TheST.Machine` does not move.
>
> The mechanism is #625's (`enum TosSysvar`, `EmutosSourceNames.Sysvars`, `TrySysvar`,
> `TryRewriteSysvarAddresses`, the lowering proof); only the new table's source rule is new —
> the addresses are **not** `name = 0x…;` in the file but offsets accumulated from the block base.

## Next ticket

**#636 — the Line-A block, from the block base.** Small alternative: the open Reverse-C tickets
without briefs (**#620**, **#616**, **#612**, **#597**, **#595**) or the frontier's book briefs
(**#564** after `Merge #565`, **#572–#575**). The owner picks; #636 is one tooling-only sitting in
`the-st` with one ruling to ask before the table is cut (below).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 MSBUILDDISABLENODEREUSE=1
export TMPDIR=/opt/data/cache/scratch-636; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 636-linea-vars /opt/data/the-st-wt/636-linea-vars origin/main
cd /opt/data/the-st-wt/636-linea-vars
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo                                       # Build succeeded
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo   # Build succeeded
dotnet build TheST.sln -c Release -v q -nologo                                     # Build succeeded
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-reversec | tail -1             # check-reversec PASS (154 ok)
$H check-machine-vocabulary | tail -1   # machine-vocabulary PASS (18 ok)
$H check-emutos-reversible | tail -1    # emutos-reversible PASS (18 ok)
$H check-citations | tail -1            # check-citations PASS (15 ok)
$H check-emutos-step | tail -1          # emutos-step PASS (18 ok)
$H check-lowering-table | tail -1       # check-lowering-table PASS (17 ok)
$H check-st-calls | tail -1             # check-st-calls PASS (48 ok)
bash scripts/check-layers.sh | tail -1  # layers PASS — Host → Emulator → Machine
```

`roms/` is **tracked** in this tree (`roms/emutos-1.4/etos256uk*.src/.sym/.img` and the shipped
`etos256uk-reversec/` are in the commit): do **not** `cp -a /opt/data/the-st/roms/. roms/` — the
shared clone lags and the copy overwrites the tracked artifact (24 files dirty in one call, #625's
first mistake). The worktree is cut from `origin/main`, which carries the ROMs.

On `cc5f8908`: artifact `project.json` 3 959 375 B sha256
`3b6e7943d2390757e6fee1def8fafe47270cee868cb2a26158570a90fc17bf7b`, `project.json.gz` 832 464 B
sha256 `a8c3b35ea7c9c2f27b04953b3e2be99816075dc9609d44cb5a644911bfa14353`; census 54 521
instructions / 54 171 statements / 1 283 functions (tiers 25 594 / 28 442 / 485), declarations
20 enums / 393 enumerators.

## 1. What the tree hands you

**#625 is in the tree.** The declarations carry `enum TosSysvar : u32` (82 names from
`tosvars.ld`, `_memvalid` → `MEMVALID`; `0x400` has two symbols and keeps its raw number). The
emitter spells an absolute low address by name in the address positions the notation has through
`Decompiler.TryRewriteSysvarAddresses` (`Decompiler.V2.cs` `:2178`, called from
`TryRewriteLiterals` `:2127`), looked up by `EmutosSourceNames.TrySysvar(uint, out string)`
(generated) and registered into the verification env by `ApplyConstants`; every candidate is
re-parsed (`Parser.ParseSingleStatement`) and kept only when `LowerMatchesV2` with
`ApplyConstants` reproduces the instruction's exact words. `check-reversec` section 13
(`CheckReverseC.cs` `:2790-2871`) is the five-row fixture; `check-machine-vocabulary` carries the
two #625 rows.

**The Line-A block, measured on `cc5f8908`:**

| what | the tree today |
|---|---|
| statements carrying a `lineavars` annotation | **715**: 714 `lineavars` only + 1 that is also `tosvars` — `0x00E0C2CC  move.l $0000044E,$000020A4` (`V_BAS_AD` → `_v_cur_ad`, the screen-base mirror inside the block) |
| references to Line-A addresses | **720**, every one `abs_l(0x…)` — 0 casts, 0 `pea(…)`, 0 `lea(…)` |
| distinct addresses used | **108**, `0x1D3C`–`0x213C` (the block's own span in this build) |
| unique-label addresses | **104** → **104 candidate names** (symbol without `_`, upper-cased: `_V_REZ_HZ` → `V_REZ_HZ`, `_COLBIT0` → `COLBIT0`, `_v_lin_wr` → `V_LIN_WR`); **0 collisions** with the 393 enumerators of the declarations |
| two-label addresses **used** | **4** → **73 references in 73 statements**: `0x20C6` `_v_planes` / `line_a_vars` (34), `0x20CA` `_CONTRL` / `_local_pb` (31), `0x1E6C` `_GCURX` / `_mdata` (6), `0x1D6E` `_m_pos_hx` / `_mouse_cdb` (2) |
| the source file | `roms/emutos-1.4/src/bios/lineavars.S`, 357 lines: labels on `.ds.b/.w/.l <n>` rows (size 1/2/4 × n) plus unnamed gaps (`.ds.b 52`, `.ds.w 720`, `.ds.b 8`), the base `_v_planes` = `line_a_vars` = **`0x20C6`**; in this build **117 addresses / 122 labels** over `0x1D3C`–`0x213C` (5 two-label), the `#if EXTENDED_PALETTE` block (`0x2140`–`0x272C`, `_req_col2`, `_COLBIT4`…`7`, `_ext_*`) is **not** in the 256 KB UK build (absent from `etos256uk.sym`, unreferenced) |
| the build's own addresses | `etos256uk.sym` B rows in `[0x1D3C, 0x213C]`: **116 symbols over 112 addresses** — the `.globl` labels only; every one of the 108 used addresses is in the `.sym` and agrees with the accumulated offset; the file adds **5 local** (non-global) labels in range — `_m_planes` `0x1D72`, `_save_addr` `0x1F7E`, `_save_stat` `0x1F82`, `_save_area` `0x1F84`, `_TEXTBG` `0x2138` — and `_save_len` beside `_mouse_cursor_save` at `0x1F7C`; none referenced by a statement |
| the offsets in the file | the negative block (64 rows, `_V_REZ_HZ` `-12` … `_CUR_FONT` `-906`) carries `// -N` comments that agree with the sizes; the positive block carries `+N` on its first rows (`_v_planes` `+0`, `_v_lin_wr` `+2`, `_CONTRL` `+4` …) and nothing after — accumulate, do not read |
| unreferenced in-range addresses | 9 = the 5 local + the 4 `.globl` ones never touched (`0x1F74`, `0x1F76`, `0x1F78`, `0x1F7C`) |

Examples of the spelling the table buys (`address | symbol | name | refs`):

| address | symbol | name | refs | example statement today |
|---|---|---|---|---|
| `0x20BA` | `_V_REZ_HZ` | `V_REZ_HZ` | 7 | `d4 = *(u16*)abs_l(0x20BA);` |
| `0x20C2` | `_V_REZ_VT` | `V_REZ_VT` | 10 | `d3 = *(u16*)abs_l(0x20C2);` |
| `0x20A4` | `_v_cur_ad` | `V_CUR_AD` | 9 | `*(u32*)abs_l(0x20A4) = d0;` |
| `0x20C8` | `_v_lin_wr` | `V_LIN_WR` | 21 | `movea_w(*(u16*)abs_l(0x20C8), a1);` |
| `0x20CE` / `0x20D2` / `0x20D6` | `_INTIN` / `_PTSIN` / `_INTOUT` | `INTIN` / `PTSIN` / `INTOUT` | 42 / 30 / 41 | `a1 = *(u32*)abs_l(0x20CE);` |
| `0x20AE` / `0x20AF` | `_v_period` / `_v_cur_tim` | `V_PERIOD` / `V_CUR_TIM` | 5 / 7 | `move_b(*(u8*)abs_l(0x20AE), *(u8*)abs_l(0x20AF));` |
| `0x213C` | `_SEEDABORT` | `SEEDABORT` | 2 | `a0 = *(u32*)abs_l(0x213C);` |

**The one ruling to ask before cutting the table.** The 4 two-label addresses are the #625
situation again (`0x20C6` `_v_planes` vs the base marker `line_a_vars`, `0x20CA` `_CONTRL` vs its
block marker `_local_pb`, `0x1E6C` `_GCURX` vs the block `_mdata`, `0x1D6E` `_m_pos_hx` vs the block
`_mouse_cdb`): #625's rule was *a name that would be ambiguous at one address keeps the raw
number* — applied here it names **104** addresses (642 statements, 647 references) and leaves the
4 raw (73 statements, 73 references). The alternative — a block/marker label yields to the field
label — names all 108 (the field wins: `V_PLANES`? no — the owner would say which of the two is
the name). **Default to the #625 rule**, put the question in the PR body, and land the default if
he does not rule; the alternative is one predicate in the generator (`prefer the non-marker
label`), not a rewrite.

## 2. The asks

### A1 — `parse_lineavars()` in `scripts/derive-emutos-source.py`

Read `roms/emutos-1.4/src/bios/lineavars.S`: `strip_comments`, then walk the lines in order; a
`label:` is attached to the next `.ds.b|.w|.l <n>` (size 1/2/4 × n) or to the following line when it
stands alone (a marker/alias label, size 0); accumulate from the base `_v_planes` (`0x20C6`) forward
for the positive block and backward for the negative one; refuse collisions against the other
enums and the `HW_`/`VEC_` prefixes the way `parse_tosvars` does. **Cross-check against the ROM's
own `.sym`**: every B row in the range must equal the accumulated address of its label (116 symbols
/ 112 addresses today; fail loudly otherwise) — the local labels the `.sym` does not carry come
from the file. The `#if EXTENDED_PALETTE` block is not in this build: keep rows only for addresses
in the built block (or gate on the `.sym` range). Emit `EmutosSourceNames.LineAVars` (address, name,
104 rows under the default ruling) and a seventh EmuTOS enum beside `TosSysvar` — proposed
`enum LineAVar : u32` in `VocabularyText`, 104 enumerators, the source line in the comment
(`// bios/lineavars.S:192 _V_REZ_HZ -12`), the way `TosSysvar` names `tosvars.ld:<line> <symbol>`.

Witness: the generator prints 994 functions / 1 757 rows / 19 cookie tags / 82 sysvars / 104
lineavars; `validate.sh`'s `emutos-source` step diffs `EmutosSourceNames.cs` clean; every one of
the 108 used addresses resolves in the table.

### A2 — the lookup and the verification env

Register `LineAVars` in `ApplyConstants` (width 4) and let `TrySysvar` (or a second
`TryLineAVar` the rewrite calls) answer them; the compiled project gets the enum from
`VocabularyText`. No emitter change beyond the lookup if the same `TryRewriteSysvarAddresses` path
is used — all 720 references are `abs_l(0x…)`, which its first pattern already matches.
`abs_l(NAME)` lowers to `AbsLong` (the original is the 6-byte `2839 0000 20BA` form for `move.l`
etc. — the `abs_l` wrapper is what keeps the width, the proof refuses a bare name the way
section 13's `DSKBUFP` row says).

Witness: `compile --verify project.json` `equal: true`; `scripts/build-emutos-reversec.sh` twice
`REBUILD-IDENTICAL`; the census unmoved (54 521 / 54 171 / 1 283); 715 statements carry a Line-A
name (642 under the default ruling), e.g. `d4 = *(u16*)abs_l(V_REZ_HZ);`, and the 4 ambiguous
addresses keep `0x20C6` / `0x20CA` / `0x1E6C` / `0x1D6E`.

### A3 — the checks, the pins and the docs (one commit per slice, as #625)

- `CheckMachineVocabulary.cs`: two rows — the table read back from `lineavars.S` (117 in-range
  addresses / 122 labels, 104 names, 0 collisions, the 4 ambiguous addresses refused) and the
  shipped project's `enum LineAVar` + spelled statements; row 2 moves to **21 enums / 497
  enumerators**.
- `CheckReverseC.cs` section 13: one row for the lineavar form (`d4 = *(u16*)abs_l(0x20BA);` →
  `d4 = *(u16*)abs_l(V_REZ_HZ);`, lowering to the original words `3839 0000 20BA` of `move.w
  $000020BA,d4`, and the ambiguous `0x20C6` left raw by the rewrite).
- `CheckEmutosReversible.cs`: the new artifact bytes and both sha256.
- Docs: `design/analysis-toolchain.md` (a #636 paragraph beside #625's, the check rows),
  `roms/emutos-1.4/etos256uk-reversec/README.md` (sizes/sha, the enum count, the vocabulary
  bullet), guide `11-memory-map.md` (the low-memory section: the Line-A block now named),
  `12-open-questions.md` (the low-memory bullet: the Line-A sentence leaves), schemas 21/22 counts
  (enums, enumerators, sysvars/lineavars), `TheST.Emulator.csproj` comment, both skill copies
  (repo `.hermes/` and `/opt/data/skills/`).
- `check-citations` must stay 0 unresolved; any guide excerpt quoting a Line-A statement is
  re-taken from the regenerated project (`check-emutos-step`/`check-emutos-reversible` re-run).

## 3. The bar to reproduce

Tooling-only: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty; `scripts/validate.sh` is not run end to end (say so in the record).

| witness | expected on the branch |
|---|---|
| `dotnet build TheST.sln -c Debug` and `-c Release` | `Build succeeded` |
| `check-reversec` | 154 ok + the new row(s) |
| `check-emutos-reversible` | 18 ok, pins moved together (new bytes, sha256) |
| `check-emutos-step` | 18 ok (54 171 statements) |
| `check-machine-vocabulary` | 18 ok + the new rows (row 2: 21 enums / 497 enumerators) |
| `check-lowering-table` | 17 ok |
| `check-citations` | 15 ok (14 files, 0 unresolved) |
| `check-st-calls` | 48 ok |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<…> && ANALYSIS_CLI=… ./verify` | `"equal":true` (the rewrite is EmuTOS-only) |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` |
| `compile --verify project.json` | `equal: true` |

## 4. Traps

1. **The addresses are not values in the file.** `lineavars.S` has no `name = 0x…;`: only the
   negative block carries `// -N` offsets, the positive block is pure `.ds` sizes plus unnamed gaps
   (`.ds.b 52`, `.ds.w 720`, `.ds.b 8`). Accumulate sizes from the base `_v_planes` `0x20C6`
   (`line_a_vars` is the same address) in both directions; the 64 negative offset comments are the
   check that the rule is right. The `.sym` B rows (`etos256uk.sym`, 116 symbols / 112 addresses in
   range) are the build's own confirmation of the `.globl` labels — cross-check, do not hand-copy.
2. **The ambiguity ruling.** Same shape as #625's `0x400`: 4 used addresses carry two labels each
   (73 references in 73 statements). #625's precedent is *raw stays*; do not pick a name silently
   (a first cut that picks one is the re-do #625 paid for). Default raw; ask in the PR.
3. **`abs_l(NAME)` keeps the width, a bare `NAME` does not.** All 720 references are
   `abs_l(0x…)` because the instructions encode the long absolute (`move.l $000020BA,d0`). A bare
   `NAME` lowers to `AbsWord` (4 bytes vs 6) and the proof refuses it — the section 13 `DSKBUFP`
   row is the precedent. No new rewrite pattern is needed; keep the proof.
4. **The one both-table statement.** `0x00E0C2CC  move.l $0000044E,$000020A4` touches `V_BAS_AD`
   (already spelled) and `_v_cur_ad` (Line-A). The rewrite is per token; the tosvars half must not
   change. `V_BAS_AD` and `V_CUR_AD` are distinct names — no collision, but check.
5. **The `.sym` carries only `.globl` labels.** 5 local labels in range (`_m_planes`, `_save_addr`,
   `_save_stat`, `_save_area`, `_TEXTBG`) are in the file and not the `.sym`; an annotation can
   never quote them, so they are unreferenced. If you take the table from the `.sym` alone you
   miss nothing used, but if you take it from the file include them or restrict to the `.sym`'s
   range — say which rule landed.
6. **The extended-palette block is not in this build.** `#if EXTENDED_PALETTE` (`0x2140`–`0x272C`,
   `_req_col2`, `_COLBIT4`…`7`, `_ext_*`) is absent from `etos256uk.sym`; a naive size walk of the
   file includes it and invents addresses nothing uses. Gate on the built block / the `.sym`.
7. **Do not `cp -a /opt/data/the-st/roms/. roms/`.** `roms/` is tracked in this tree; the shared
   clone lags and the copy overwrites the shipped artifact and its guides (24 files dirty).
   #625's §0 step is stale on this tree.
8. **Siblings land mid-session and move the generated file.** `#623`/`#624` both landed during
   #625. Fetch before cutting the branch; if `origin/main` moves, merge it (`--no-ff`, message
   from a file), take the merged `scripts/derive-emutos-source.py`, rerun the generator, rebuild
   the CLI, rerun `build-emutos-reversec.sh`, and re-take every pin, count and doc number from the
   merged tree. Never hand-merge `EmutosSourceNames.cs` or `project.json`.
9. **The counts in the docs move with the artifact:** README sizes/sha, csproj comment, design
   check table, schema 21 ("20 enums / 393 enumerators" → 21 / 497) and schema 22 ("82 sysvars" →
   "82 sysvars, 104 lineavars"), guide ch11/ch12. Re-take them from the regenerated tree in the
   same commit; a name count that disagrees with the generator's own output is the tell.

## 5. Reading list

- Issue **#636**; `docs/handoffs/the-st-625-after-lowmem-sysvars.md` (the mechanism's record and
  the traps); ticket **#625** closed (its close comment).
- `roms/emutos-1.4/src/bios/lineavars.S` (labels, `.ds` sizes, the `// -N` comments, the
  `line_a_vars` base); `roms/emutos-1.4/src/tosvars.ld`; `roms/emutos-1.4/etos256uk.sym` (B rows
  `0x1D3C`–`0x213C`: 112 addresses / 116 symbols).
- `scripts/derive-emutos-source.py` `parse_tosvars` `:296`, `build` `:442`, `VocabularyText`
  `:606`; `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs` (`Sysvars`, `TrySysvar`,
  `ApplyConstants`); `Decompiler.V2.cs` `TryRewriteLiterals` `:2127`,
  `TryRewriteSysvarAddresses` `:2178`, `SysvarName` `:2219`, `LowerMatchesV2`.
- `tools/validation-harness/CheckReverseC.cs` section 13 `:2790-2871`,
  `CheckMachineVocabulary.cs` (#625 rows after the #622/#623 rows), `CheckEmutosReversible.cs`
  (pins at `:335-346`).
- `design/analysis-toolchain.md` "The TOS low-memory sysvars take their names (#625)" `:1621`;
  guide `11-memory-map.md` `:31`, `12-open-questions.md` `:107`; schemas 21/22.
