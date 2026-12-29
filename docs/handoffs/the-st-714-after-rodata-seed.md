# #714 — after: the T rows on data seed no function (five heads removed, the GEM_MUPB record typed)

**Verdict: met.** `EmutosRomData` stops five `T` rows on data seeding code: the three the ticket
named (`0x00E08C98`, `0x00E0A580`, `0x00E3AC28`) and two of the same class found in the sitting
(`0x00E3EC2C`, the `const GEM_MUPB ui_mupb` record, and `0x00E3EC38`, the zero tail after
`__etext`). `sub_` heads **59 → 56** (+ the 2 shared `run_` tails); functions **1 282 → 1 277**;
instructions **54 519 → 53 248**; statements **54 169 → 52 898**; code **177 914 → 172 838**; data
**84 230 → 89 306**; unknown **82 966 → 88 035** (the `cfg` verb unmoved at 82 934). Tooling-only:
`src/TheST.Machine` untouched, no `scripts/validate.sh` end to end.

Base `fa9bf6a7` (origin/main when the sitting opened); branch `714-rodata-marker-seed`; code
**`bb2d3ebc`**, harness **`3b8b7761`**, docs **`159aaeef`**; `origin/main` moved during the sitting
(#705, `fd98266f`/`4f21d07a`, machine) and was merged in **`34a1af67`**; landed as **`cfdb75f7`**
(PR #722). The #690 brief
`docs/handoffs/the-st-690-emutos-names-residue.md` is re-taken in the same docs commit (56 heads).

## Commits

1. **`bb2d3ebc`** — `reversec(#714)`: `EmutosRomData.cs` gains `DataOnlyAddresses` (the four
   data-only sites, `IsDataSymbol` covers them), the `GemMupb` struct (`StructText` addition plus a
   `Structs` entry, appended by `Decompiler.V2`) and the `_ui_mupb` object; regenerated
   `project.json` and `project.json.gz`.
2. **`3b8b7761`** — `harness(#714)`: `scripts/census-emutos-unknown.py` (`STRUCT_SIZES` GemMupb 12,
   pins moved, `verify_named_data` re-reads the GEM_MUPB record and the four sites, two new named
   rows), `CheckEmutosReversible.cs` (census pins, artifact pins, the five heads absent and the
   `_ui_mupb` declaration), `CheckMachineVocabulary.cs` (sub count 56 on the four rows, the #714
   row, `dataSizes` GemMupb 12, the pieces row) — 24 ok.
3. docs — README, design §5.5, guide 1/11/12, schemas 21–22, the csproj comment, the skill
   reference (`SKILL.md`, `references/emutos-data-pieces.md`), this record and the #690 brief.

## The five heads, what the bytes are, why not a name

| head | address | bytes decoded as | what the bytes are |
|---|---|---|---|
| `sub_00E08C98` | 0x00E08C98 | `move.l d0,d0` (2 B) | the string literal `" \0"` that `bios/initinfo.c:66` passes to `cprintf` (also `:94`, `:160`) |
| `sub_00E0A580` | 0x00E0A580 | `trap #6; subq.w #7,a6` (4 B) | the NatFeat name table `NF_NAME\0NF_STDERR\0XHDI\0NF_SHUTDOWN\0BOOTSTRAP\0NF_CONFIG\0\0` (56 B, `bios/natfeats.c:37-42`) |
| `sub_00E3AC28` | 0x00E3AC28 | `ori.b #$E3,d0` (4 B) | the empty icon text word the built-in icon blocks share (`word(0x00E3AC32) = 0x00E3AC28`, `icon_rs_iconblk[0].ib_ptext`) |
| `_ui_mupb` | 0x00E3EC2C | `or.w d3,-(a5)` (2 B) | `const GEM_MUPB ui_mupb` (12 B: `0x87654321`, `0x0001007C` `__end_os_stram`, `0x00E1EAA8` `_ui_start`; `bios/endrom.c:26`, `include/biosdefs.h:36-43`) |
| `__etext` | 0x00E3EC38 | 1 266 × `ori.b #$00,d0` (5 064 B) | the zero tail after `__etext` to the 256 KB image end (`emutos.ld:127`) |

The last two were found beside the ticket (the ticket named the three markers): same mechanism, same
table, fixed in the same commit; the ticket's title and body were corrected to name all five.

**Design.** `DataOnlyAddresses` = the four sites with no source name (the bytes stay views — the
tail takes the `D` row's name at its address, `u8 __data[5064]`); `Objects` gains the 12-byte record
as `struct GemMupb _ui_mupb @ 0x00E3EC2C` (the `.sym` name kept, symbols resolved stays 1 019 of
1 199). The partition followed: `d_00E0A584[52]` → `d_00E0A580[56]`; `d_00E3AC2C[20]` merged into
`d_00E3766E[13778]`; `d_00E3EC2E[10]` gone, `struct GemMupb _ui_mupb` and `u8 __data[5064]` in its
place; the 2 bytes at 0x00E08C98 merged into `d_00E08C06[148]`.

**The filter that was rejected.** A name filter or a terminator trial on the seed's run drops real
code: 7 of the 16 object markers whose recovered run does not reach a terminator are real
(`processor.o` `_detect_cpu`, `ide.o` `sub_00E069D0`, `doprintf.o` `sub_00E134DC`, `vdi_mouse.o`,
`vdi_raster.o`, `gemrslib.o` — and the NatFeat seed's first word is a real `trap #6`). The table
that exists for T-spelled data (`EmutosRomData`) is the filter.

## Witnesses, before → after

| witness | before (`fa9bf6a7`) | after (`3b8b7761`) |
|---|---|---|
| `sub_` heads | 59 (+ 2 `run_`) | **56** (+ 2 `run_`) |
| functions | 1 282 | **1 277** |
| instructions | 54 519 (tier 1 25 794 / tier 2 28 240 / tier 3 485) | **53 248** (24 525 / 28 238 / 485) |
| statements | 54 169 | **52 898** |
| code / data / unknown bytes | 177 914 / 84 230 / 82 966 | **172 838 / 89 306 / 88 035** |
| `cfg` verb unknown | 82 934 (439 ranges) | 82 934 (439 ranges, unmoved) |
| pieces | 485 = 53 named / 10 763 B + 432 `d_` views / 73 467 B | **485 = 55 named / 15 839 B + 430 `d_` views / 73 467 B** |
| d_ view classes | other 297/69 450, printable 82/3 908, zero 53/109 | **other 295/69 446, printable 82/3 912, zero 53/109** |
| artifact `project.json` | 4 039 336 B, `4cd98835…` | **3 981 231 B**, `d707456daed8ff05a7f7965cee983839eb16fc504fbbd9e68fce83a9d42377ac` |
| artifact `project.json.gz` | 847 079 B, `7865a3eb…` | **843 107 B**, `7fb86553e64c3cc1170160a52e426a32cbd725cb0539cb5de6c4aeab5de6dedc` |
| `compile --verify project.json` | `equal: true` | `equal: true` |
| `scripts/build-emutos-reversec.sh` twice | byte-identical | **byte-identical** |
| `check-emutos-reversible` | 18 ok | 18 ok (pins moved with the artifact) |
| `check-machine-vocabulary` | 23 ok | **24 ok** (the #714 row) |
| `check-reversec` / `check-emutos-step` / `check-lowering-table` / `check-citations` / `check-st-calls` | 185 / 18 / 17 / 22 / 48 ok | 185 / 18 / 17 / 22 / 48 ok |
| `check-emutos-continuations.py` / `census-emutos-unknown.py` | PASS / PASS | PASS / PASS |
| `scripts/check-layers.sh` | PASS | PASS |
| four Rick Dangerous `./verify` | `equal:true` | `equal:true` |
| `scripts/validate.sh` | — | **not run** — tooling-only ticket, `src/TheST.Machine` diff empty |

**Mutation proof** (the rule is the shared `IsDataSymbol`): removing `0x00E08C98` from
`DataOnlyAddresses`, rebuilding and regenerating makes `census-emutos-unknown.py` print 6 FAILs
(`the string literal " " of bios/initinfo.c at 0x00E08C98 seeds a function or differs from the
source`; `project census` measured 53249/52899/1278/172840/89304/88033; `pieces` 89304; `d_ views`
73465; `class other` 69444; `named data (data-only T rows)` 3; `named data (all verified)` False),
`check-machine-vocabulary` 5 FAILs (the four sub-count rows and the #714 row, `sub 57`) and
`check-emutos-reversible` 3 FAILs (the census row, the named-statements row, the artifact row).
Restored by `git checkout -- src/TheST.Emulator/Analysis/ReverseC/EmutosRomData.cs`, rebuilt and
regenerated: the artifact hashes came back `d707456d…`/`7fb86553…` and the counts green.

## Traps the sitting confirmed

1. **Build the solution after regenerating the artifact, not before.** The Emulator embeds
   `project.json.gz`; a restore sequence `checkout → build → regenerate` embeds the *previous* gz
   and `check-emutos-reversible` reads 52 899 statements for a 52 898-statement artifact. Rebuild
   once more after the last regeneration.
2. **A `d_` view the guide quotes is a citation.** `guide/11-memory-map.md` used
   `u8 d_00E3EC2E[10] @ 0x00E3EC2E;` as its example of a view; the partition change under it
   removed it and `check-citations` went red on `0x00E3EC2E`. Replaced with `u8 d_00E0A580[56]`,
   a view this sitting created.
3. **A `T` row on data is not only an object marker.** The ticket named three `.o` markers; the
   sitting's scan of the non-terminating `T` rows of the project found the named `_ui_mupb` and
   `__etext` too (the zero tail alone was a 1 266-statement fake function).

## What is left

#714 closed. #690 stays open for the 56 remaining C-object heads (the brief re-taken), the 233
`arg_XX` slots, 430 `d_` views and 551 raw sp accesses.

## The inbound landing and the merged tree

`origin/main` moved during the sitting: #705's SCU grant-chain cursor fix (`fd98266f`, machine) and
its docs (`4f21d07a`) landed above the base `fa9bf6a7`. Merged into the branch as **`34a1af67`**
(`Merge origin/main (4f21d07a) into 714-rodata-marker-seed: #705 lands above the base`;
textual-clean — `SystemControlUnit.cs`, `CheckDisk.cs` and the #705/#707 briefs against this
branch's `EmutosRomData`, artifact, census script, two checks and EmuTOS docs). The merged tree was
rebuilt (Debug/Release solution and harness) and re-graded: `check-reversec` 185,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 24,
`check-lowering-table` 17, `check-citations` 22, `check-st-calls` 48,
`check-emutos-continuations.py` PASS, `census-emutos-unknown.py` PASS, `check-layers.sh` PASS;
`git diff --stat origin/main -- src/TheST.Machine` empty. The EmuTOS analysis does not read the SCU.
