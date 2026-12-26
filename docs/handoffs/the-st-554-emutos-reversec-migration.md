# #554 — EmuTOS reversed C migrated to the v2 notation

> **Brief written 2026-12-26 on the #553 branch tip `8ca10a7e`** (host `7aecd6e9d21c`); the #553
> merge lands above it. Ticket **#554** (map #549) migrates the shipped EmuTOS project first; the
> design is `design/analysis-toolchain.md` §5.5 (5.5.1–5.5.14). #553 is closed; #555 (Rick
> Dangerous) and #556 (shared structures and tables) follow.

## Next ticket

**#554 — migrate the shipped EmuTOS reversible C artifact to the v2 notation**: flip
`scripts/build-emutos-reversec.sh` to the default v2 emitter (no `--notation old`), regenerate
`roms/emutos-1.4/etos256uk-reversec/project.json` and its deterministic gzip, update the shipping
row, the README table and `EmutosShipped` expectations to the new bytes/hashes/line counts, and
prove `compile --verify` equal on the regenerated artifact and all gates green. The other frontier
doors are #555, #556 and #595.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-554; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 554-emutos-reversec-migration \
    /opt/data/the-st-wt/554-emutos-reversec-migration origin/main
cd /opt/data/the-st-wt/554-emutos-reversec-migration
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
$H check-reversec | grep -cE '^ *ok '                                   # 137 ok, 0 FAIL
$H check-lowering-table | grep -cE '^ *ok '                             # 17 ok, 0 FAIL
$H check-citations | grep -cE '^ *ok '                                  # 15 ok, 0 FAIL
$H check-emutos-reversible | grep -cE '^ *ok '                          # 18 ok, 0 FAIL (40 s)
$CLI compile --verify /opt/data/the-st-software/revivals/rick-dangerous/project/body | head -c 160
#   {"ok":true,"verb":"compile","verify":true,"equal":true,"segments":[{"segment":"image","equal":true,
#    "originalBytes":226120,...}
```

Expected on the #553 merge: all green. The default emitter already writes v2; the shipped EmuTOS
artifact is still old notation because the build script and shipping row pass `--notation old`.

## 1. What the tree hands you (taken on `8ca10a7e`)

| mechanism | where | state today |
|---|---|---|
| the emitter | `ReverseC/{Decompiler,Decompiler.V2}.cs`, `Cli.cs`, `Kit.cs` | v2 is the **default** for `Decompile`/`DecompileRom` and `decompile`/`init`; `--notation old` keeps `Notation.Old`. The v2 text of the EmuTOS ROM already compiles equal: `decompile roms/emutos-1.4/etos256uk.img --base 0x00e00000 --symbols roms/emutos-1.4/etos256uk.sym --src roms/emutos-1.4/etos256uk.src --out <scratch>` then `compile --verify` → `equal: true`, rebuilt image 262 144 bytes (sha256 `3bfdc561…`). Census on that v2 decompile: **54 528 instructions** (tier 1 25 538, tier 2 28 505, tier 3 485: 90 OS-call sugars over 440 instructions, 45 machine idioms over 45), **54 178 statements**, **1 287 functions**, 84 198 data bytes, 1 019 of 1 199 image symbols resolved, 177 946 code bytes, 82 934 unknown bytes. |
| the shipped artifact | `roms/emutos-1.4/etos256uk-reversec/{project.json,project.json.gz,LICENSE.txt,README.md,verify}`, `scripts/build-emutos-reversec.sh` | old notation: `project.json` sha256 `2917bb8772ce0123fddd0a471e18eb57c8bf30362534273b8e1c2f2c9e93cf34`, 4 382 721 B; gzip sha256 `4f363ae35f2b883b355e152b8f4838beaaaa5a80d4887ff35bcf1eeee8bfec63`, 868 038 B. The script passes `--notation old`; its regenerated document is byte-identical to the shipped file and `compile --verify` equals the image. |
| the shipping check | `tools/validation-harness/CheckEmutosReversible.cs` (`Shipping`, ~:316) | asserts the four files, exact `projectBytes == 4382721` and `gzipBytes == 868038`, both sha256s, the gzip/README notice, regeneration byte-identical (`--notation old`), `compile --verify` equal (rebuilt sha = image sha), `EmutosShipped.ShippedProject` not null with `SourceSha256 == romSha`, `shipped.Statements.Length == 54178 && shipped.IsBijection`; the other rows assert the plain and symbol-named decompiles equal, census 54 528 / 54 178 / 1 287 / 84 198 / 1 019 of 1 199 / 485 tier-3, two decompiles byte-identical, the init directory — 18 `  ok  ` in ~40 s. |
| the embedded resource | `TheST.Emulator.emutos-1.4-reversec.json.gz` (csproj embedded gzip → `EmutosProject.cs` `EmutosShipped`) | built from the shipped `.gz`; `FromProject` derives the address↔line bijection from the project's statements. The v2 statements keep 54 178 statements but add local-declaration lines, so line numbers in the v2 file differ from the old ones — the bijection is computed, not pinned to old line numbers; verify it. |
| the guide vocabulary | `GuideCitations.cs` | reads v2 declarations through `Parser.ParseProject`; typed scalars, structs, enums, `[until S]` views are covered (15 `  ok  ` in `check-citations`). |
| gates | `check-reversec` 137 ok; `check-lowering-table` 17 ok (1 839 rows: 726 operator, 1 113 intrinsic); `check-citations` 15 ok; `check-emutos-reversible` 18 ok; `check-emutos-step` 18 ok (v2 spelling asserted); RD body equal 226 120 B; `src/TheST.Machine` diff empty | green on `75a5a9c5` |
| must not move | `src/TheST.Machine`; the Rick Dangerous projects (that is #555) | — |

## 2. The asks, in order

### A1 — regenerate the shipped artifact in v2

1. In `scripts/build-emutos-reversec.sh` drop `--notation old` (default v2) and update its comment:
   the shipped project is now the v2 decompile. Run the script and inspect
   `roms/emutos-1.4/etos256uk-reversec/project.json` and `project.json.gz`: the gzip stays
   deterministic (mtime 0, compresslevel 9), `project.json` is the v2 project document (typed
   declarations/views, v2 statements, typed heads, locals), and `compile --verify project.json`
   exits 0 `equal: true` with the rebuilt image sha256 `3bfdc561…`.
2. Keep `--notation old` accepted in the CLI and compiler (do not delete the legacy emitter; #555
   still needs it for the RD projects). Only the EmuTOS artifact flips.
3. Do **not** hand-edit the generated `project.json`/`.gz`; regenerate through the script and
   record the new sizes and sha256s.

### A2 — update the shipping row, README and embedded resource

1. `CheckEmutosReversible.cs` `Shipping`: update `projectBytes`, `gzipBytes` and both sha256s to the
   regenerated values; the regeneration row now compares against the default (no `--notation
   old`); keep the `compile --verify` equal assertion (rebuilt sha = image sha), the GPL/README/
   verify row, and `EmutosShipped.ShippedProject` (`SourceSha256 == romSha`, `Statements.Length ==
   54178`, `IsBijection`). If the statement count is still 54 178 (it is: v2 emits one statement
   per instruction and locals are not statements), the bijection must still hold over the new
   lines; assert it and quote the count.
2. `roms/emutos-1.4/etos256uk-reversec/README.md`: update the file table (bytes + sha256s for
   `project.json` and `.gz`), the census bullet (v2 tier split 25 538 / 28 505 / 485, 54 528
   instructions, 54 178 statements, 1 287 functions, 84 198 data bytes, 1 019 of 1 199 symbols,
   82 934 unknown), and the rebuild note (default v2; `--notation old` still available for the
   other projects). Keep the provenance/licence wording.
3. If the embedded resource is a checked-in copy or built from the file, rebuild it so
   `debug-emutos`/`check-emutos-step` see the v2 project; run `check-emutos-reversible` and
   `check-emutos-step` and quote their counts.
4. Grep every doc that cites the old EmuTOS artifact hashes, sizes or counts (`2917bb87`, `4f363ae3`,
   `4382721`, `868038`, `4 382 721`, `868 038`) — at least `design/analysis-toolchain.md` §9 and the
   shipped README — and update them in one docs commit.

### A3 — witnesses and guards

- `scripts/build-emutos-reversec.sh` then `git diff --exit-code roms/emutos-1.4/etos256uk-reversec/`
  (byte-identical second build; the script's own `REBUILD-IDENTICAL` proof).
- `analysis-cli compile --verify roms/emutos-1.4/etos256uk-reversec/project.json` →
  `equal: true`, rebuilt image sha256 `3bfdc561…`.
- Old gates after the last edit: `check-reversec` 137 ok, `check-lowering-table` 17 ok,
  `check-citations` 15 ok, `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, RD body
  `compile --verify` equal 226 120 B, `git diff --stat <base> HEAD -- src/TheST.Machine` empty,
  RD body project untouched.
- Quote the new `project.json`/`.gz` sizes and sha256s in the after-record and the closing brief;
  the old figures were `2917bb87…`/4 382 721 B and `4f363ae3…`/868 038 B.

## 3. The bar to reproduce

- On `8ca10a7e`: `check-reversec` 137 ok, 0 FAIL; `check-lowering-table` 17 ok (1 839 rows);
  `check-citations` 15 ok; `check-emutos-reversible` 18 ok (~40 s); RD body `compile --verify`
  equal 226 120 B; `src/TheST.Machine` diff empty.
- After #554: the regenerated EmuTOS project replaces the old hashes/sizes in every doc and
  check row; the script's default run reproduces it byte-identically; `compile --verify` equal
  (262 144 bytes, sha256 `3bfdc561…`); every other gate unchanged.

## 4. Traps

1. **Do not delete `--notation old`.** #555 (Rick Dangerous) still runs it; only the EmuTOS
   artifact's build script and shipping row move to the default.
2. **The gzip is deterministic** (mtime 0, level 9, no filename); rebuild through the script's
   python snippet, never by hand, or the embedded bytes move on every build.
3. **Line numbers move even though the statement count does not.** v2 adds local-declaration lines
   and typed heads; the 54 178 statements keep one address each, `EmutosShipped` derives its
   bijection from `FromProject` — assert `IsBijection` on the new project rather than comparing
   old line numbers.
4. **The regenerated artifact is the only shipped file that moves**; do not touch the RD body
   project (`/opt/data/the-st-software/...`) — that is #555.
5. **No `src/TheST.Machine` edit**; the content-hash proof (`git diff --stat <base> HEAD --
   src/TheST.Machine` empty) belongs in the record.
6. **Check-emutos-step and the debugger projection** read the embedded project (`debug-emutos`);
   run `check-emutos-step` after the rebuild and quote its count; a stale embedded gzip would keep
   old line numbers in the payload.

## 5. Reading list

- Tickets **#554**, **#553**, **#555**, **#556**, **#595**; map **#549**.
- `design/analysis-toolchain.md` §4.3, §5.5, §7.1, §9; `design/reverse-c-notation.md` (1 839
  rows).
- `src/TheST.Emulator/Analysis/ReverseC/{Decompiler,Decompiler.V2,EmutosProject,Project,RoundTrip}.cs`;
  `src/TheST.Emulator/Analysis/{Cli,Kit}.cs`.
- `scripts/build-emutos-reversec.sh`; `tools/validation-harness/{CheckEmutosReversible,CheckEmutosStep,CheckReverseC}.cs`;
  `roms/emutos-1.4/etos256uk-reversec/{README.md,project.json,verify}`.
- `docs/handoffs/the-st-553-reverse-c-emitter-rename-excerpt.md` (closing state),
  `docs/handoffs/the-st-553-after-reverse-c-emitter-rename-excerpt.md`,
  `docs/handoffs/the-st-552-reverse-c-compiler-v2.md`.
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md`,
  `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`.
