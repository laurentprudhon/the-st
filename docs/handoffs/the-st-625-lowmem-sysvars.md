# #625 — EmuTOS low-memory sysvars: names from `tosvars.ld`, spelled in the statements

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`. Numbers re-taken on
> `origin/main` **`e5dce9c0`** (#608's merge; the EmuTOS analysis files are unchanged since
> `57a855d6`). Ticket **#625**, assigned.

## 1. the ticket and the ruling

The EmuTOS low-memory system variables (`_memvalid` `0x420`, `resvalid` `0x426`, `resvector`
`0x42a`, `_savptr`, `_frclock`, `_vblsem`, `_p_cookies` …) live in RAM, not in the ROM image. In
the reversible C they are raw absolute addresses with the name only in the annotation comment
(`sr = *(u32*)0x0426 != RESVALID_MAGIC; // resvalid (~tosvars.ld:40 …)`).

The owner ruled (2026-12-27) **option (a)**: generate the sysvar names from the tracked
`tosvars.ld` into the EmuTOS vocabulary the emitter already carries, and spell an absolute low
address with its name **only when the compiler's own lowering reproduces the exact words** — the
rule the cookie tags and `MCH_STE` already follow through `EmutosSourceNames.Literals` /
`ApplyConstants`. No image byte is added; `compile --verify` stays `equal: true`.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st
git fetch -q origin
git worktree add -b 625-lowmem-sysvars /opt/data/the-st-wt/625-lowmem-sysvars origin/main
cd /opt/data/the-st-wt/625-lowmem-sysvars
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 15 ok
$H check-citations 2>&1 | tail -1             # PASS — 15 ok
scripts/check-layers.sh                       # PASS — Host -> Emulator -> Machine, no edge up
```

Tooling-only ticket: `src/TheST.Machine` does not move, no `scripts/validate.sh` end to end.

## 3. what the tree hands you

Artifact on `d83ae00b` (after #623's landing moved it): `project.json` **3 954 509 B** sha256
`4d977b4b7d51bd09bae857f92e15940eb72695a0e0dc7936d38cab7943aff796`; `project.json.gz` **830 084 B**
sha256 `fc05467da2a78fb0707f0d68a9f940cf56dbc384a796c77bebd9d79c0d04e6b7`; `compile --verify`
`equal: true`. Census: 54 521 instructions / 54 171 statements / 1 283 functions, 19 enums /
311 enumerators.

| what | on `e5dce9c0` |
|---|---|
| annotated low-memory statements | **986** statements carry a `tosvars.ld` or `lineavars` annotation on an absolute low address (218 distinct addresses, 186 names): 271 `tosvars.ld` only (94 distinct addresses), 714 `lineavars` only, 1 both |
| `tosvars.ld` itself | **84** symbols over **83** addresses (`_proc_lives 0x380` … `_p_cookies 0x5A0`; 76 names carry a leading `_`, 8 do not); one address has two names (`0x400`: `sysvars_start`, `_etv_timer`); **70** of the 94 addresses the `tosvars.ld`-annotated statements touch are carried by the `tosvars.ld` symbol table — the target set of step 1 |
| the Line-A block | `bios/lineavars.S` carries **126** labels (sizes only, offsets from the block base; the 714 `lineavars` statements) — a second step with its own base, see §4 step 4 |
| a placed declaration cannot name them | measured: `u32 _resvalid @ 0x0426;` in the declarations → `declaration '_resvalid' at 0x00000426 is outside TEXT+DATA (0x00E00000..0x00E40000)`; the compiler treats every placed declaration as image bytes |
| the spelling mechanism | `EmutosSourceNames.Literals` / `AddressLiterals` + `ApplyConstants(env)` (`Decompiler.V2.cs` ~1487–1490), then the statement rewrite `TryRewriteLiterals` (~2102): it rewrites a **typed** literal `0x…b/w/l` by value + width and keeps the result only after `Parser.ParseSingleStatement` + `LowerMatchesV2` reproduces the instruction. **A cast address `*(u32*)0x042A` has no width suffix, so the rewrite skips it today** — this ticket's one emitter change |
| the precedent | `HW_*` enumerators are absolute addresses spelled in casts (`*(u8*)HW_FDC_DMA_…`); `RESVALID_MAGIC` and `MCH_STE` are constants verified through lowering |
| the encoding | `0x0426`/`0x042A` are `abs.w` (`20 38 04 2A` = `move.l $042A.w,d0`; `0C B8 31 41 59 26 04 26` = `cmpi.l #imm,$0426.w`) — a name for the address must lower to the same `abs.w` form |

## 4. the work, in order, with witnesses

### 1. The name table (generator)

`scripts/derive-emutos-source.py` reads `roms/emutos-1.4/src/tosvars.ld` (strip `/* … */`, take
`name = 0x…;`), and emits the sysvar names into the EmuTOS vocabulary the way `CookieTag` /
`MachineId` are emitted (`VocabularyText` + a `Literals`-style table with `(value, width, name)` —
here value = the address, width 4). Naming rule to settle and write down: strip the leading `_`
and upper-case (`_memvalid` → `MEMVALID`, `resvalid` → `RESVALID`, `_vblsem` → `VBLSEM`); check the
set is collision-free with the enumerators already in the declarations (`HW_*`, `VEC_*`, `MCH_*`,
`COOKIE_*`, `RESVALID_MAGIC` …); at `0x400` (two names) pick one or keep the raw address; names
that would collide with a C keyword are skipped.

### 2. The rewrite (emitter)

Extend the address rewrite so a named constant can stand in an **address cast / `abs_l(...)`**
(`*(u32*)0x042A` → `*(u32*)RESVECTOR`, `*(u8*)abs_l(0x… )` likewise), with the same discipline
as `TryRewriteLiterals`: rewrite, re-parse, `LowerMatchesV2`, keep only on exact words. The
`0x0426` value fits `abs.w`; a name whose value would change the encoding is refused by the
verification, not by a special case. `ApplyConstants` already registers `Consts[name] = value`.

### 3. Regenerate, re-pin, and move the guide

Regenerate the artifact (`scripts/build-emutos-reversec.sh`), re-pin `CheckEmutosReversible.cs`
(sizes, shas), the README, the csproj comment, `design/analysis-toolchain.md`, the guide ch11
(memory map) and ch12 (the "low memory variables" bullet, which says they are annotations only —
rewrite it), and `guide/schemas/01-memory-map.svg` if it quotes the counts. Add
`check-machine-vocabulary` rows: the sysvar table's size, one or two spelled names in the
statements, and the generated table read against `tosvars.ld`.

Witness: the statements show the names (`d0 = *(u32*)RESVECTOR;`), `compile --verify`
`equal: true`, `REBUILD-IDENTICAL` (hash both files over two runs), the new check rows,
`check-citations` clean.

### 4. The Line-A block (only if the owner asks for it in the same sitting)

The 714 `lineavars` statements name their addresses through `bios/lineavars.S` labels; those are
offsets from a block base, not absolute values — the generator can read the label sizes and
accumulate them from the block's base, but it is a second table with its own rule. Land steps 1–3
(271 statements, 70 addresses) first and stop; say in the record that the Line-A block is left.

## 5. the bar to reproduce

Tooling-only: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty, no `scripts/validate.sh` end to end (say so in the record).

| witness | expected on the branch |
|---|---|
| `dotnet build TheST.sln -c Debug` and `-c Release` | `Build succeeded` |
| `check-reversec` | 147 ok (plus any new fixture for the address rewrite) |
| `check-emutos-reversible` | 18 ok, pins moved together |
| `check-emutos-step` | 18 ok |
| `check-machine-vocabulary` | 15 ok + the new rows |
| `check-lowering-table` | 17 ok |
| `check-citations` | 15 ok (14 files, 221 address tokens, 26 mentions, 0 unresolved before new prose) |
| `check-st-calls` | 48 ok |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<…> && ANALYSIS_CLI=… ./verify` | `"equal":true` (the rewrite is EmuTOS-only, `romData`) |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` |
| `compile --verify project.json` | `equal: true` |

## 6. traps

1. **Never rewrite a literal without the lowering proof.** The rewrite is a candidate; the
   compiler's own `LowerMatchesV2` on the re-parsed statement is the oracle. A blind substitution
   can change an `abs.w` into an `abs.l` (or the reverse) and shift every later statement.
2. **The cast address has no width suffix** — the existing `TryRewriteLiterals` only matches
   `0x…b/w/l`; the new path must match the address inside the cast / `abs_l(…)` and must not
   touch the same hex number where it is a *value* (a literal `0x042A` compared or moved into a
   register is a different instruction).
3. **`tosvars.ld` has a duplicate address** (`0x400`: `sysvars_start`, `_etv_timer`) and both
   underscored and plain names; settle the enumerator spelling and check for collisions with the
   existing enums (`RESVALID_MAGIC` is not `RESVALID`).
4. **A declaration is not an option** — the compiler refuses a placed declaration outside the
   image (measured); this ticket spells constants only, never declares objects.
5. **Only the EmuTOS ROM gets the rewrite** (`romData`); the four Rick Dangerous projects must
   stay `equal: true` and are not touched.
6. **`check-machine-vocabulary` reads `tosvars.ld` itself** for its source-agreement rows if you
   add one; patch its expected strings and its `ok` count in the same commit.
7. **Guide citations**: the ch11/ch12 sentences and the memory-map schema's counts move with the
   artifact; address tokens must still resolve against `project.json`.
8. **`validate.sh` reruns the generator and diffs `EmutosSourceNames.cs`** — regenerate, commit the
   table, never hand-edit it.
9. **Do not touch `src/TheST.Machine`.**

## 7. reading list

- Issue **#625** (the ruling as a comment, 2026-12-27); `docs/handoffs/the-st-622-after-emutos-residue.md`.
- `roms/emutos-1.4/src/tosvars.ld`, `roms/emutos-1.4/src/bios/lineavars.S` (the Line-A block).
- `scripts/derive-emutos-source.py` (`parse_cookie_header`, `VocabularyText`, `Literals`,
  `AddressLiterals`, `ApplyConstants`); `EmutosSourceNames.cs`.
- `src/TheST.Emulator/Analysis/ReverseC/Decompiler.V2.cs` (`ApplyConstants` call ~1487,
  `TryRewriteLiterals` ~2102, the candidate verification ~1920), `Lowerer.cs` (`Consts` lookup
  ~1062, `ResolveOperand`).
- `roms/emutos-1.4/etos256uk-reversec/guide/11-memory-map.md`,
  `guide/12-open-questions.md` (the low-memory bullet), `guide/schemas/01-memory-map.svg`.
- `tools/validation-harness/CheckMachineVocabulary.cs`, `CheckEmutosReversible.cs`.
