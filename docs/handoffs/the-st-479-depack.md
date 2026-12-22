# #479 — analysis-cli depack: the Medway packer decoder and its harness check (Rick Dangerous S1 residue — #477)

**Brief written 2026-12-22 on `origin/main` `31c86a3a`** (sources identical to `df9abb78`, the #501
merge; readings taken on that tree). Ticket #479, filed by S1
(`docs/handoffs/the-st-477-after-s1-the-unpack.md`, base `0d98cd1e`). **This file is the whole
program for #479** — the owner asked for it directly on 2026-12-22. Sibling briefs filed the same
day: `the-st-490-input-inject.md`, `the-st-485-487-asset-decoders.md`,
`the-st-450-451-sound-records.md`.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-479; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 479-depack /opt/data/the-st-wt/479-depack origin/main
cd /opt/data/the-st-wt/479-depack
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-assets check-reversec check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^\s+ok\s')"
done
bash scripts/check-layers.sh | tail -1
```

Expected readings (re-taken on `df9abb78`, 2026-12-22; both builds and the harness project's own
build print `0 Warning(s), 0 Error(s)`):

```
check-volume       PASS — 64 ok
check-assets       PASS — 54 ok
check-reversec     PASS — 102 ok
check-probe        PASS — 42 ok
check-trace-diff   PASS — 18 ok
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host — 16 ok
```

## 1. What the tree hands you (on `df9abb78`)

| the ticket's claim | the tree today |
|---|---|
| no in-tree decoder, CLI verb or harness check | `grep -rn 'Depack\|depack\|Medway' src tools --include='*.cs'` returns nothing on `df9abb78`; `Cli.Run`'s verb switch (`Analysis/Cli.cs:44-63`; its "no verb given" message at `:28`) lists survey, files, extract, prg, disasm, cfg, decompile, compile, assets, keys, run, session, init, library, probe, trace-diff, rebuild — no `depack`; `Program.cs` has no `check-depack` case; `validate.sh` has no such row |
| format written and re-implemented outside the tree | `.hermes/skills/the-st-game-revival/references/formats.md` §1 (1.1 stream layout, 1.2 bit machine, 1.3 token table, 1.4 loader placement, 1.5 two stages, 1.7 loader variables); `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py` (122 lines, pure file) |
| the measured witness | `RICK.DAT` → 227 278 B, sha256 `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`; decoded text equals RAM at `0x0157F0` on frames 1200 and 1600, 0 diffs; standard GEMDOS PRG (`601A`, tlen 227 246, dlen/blen/slen 0, empty relocation stream `00000000`); `PrgFile.Parse` (`Analysis/PrgFile.cs:84`) / `analysis-cli prg` (`Cli.cs:403`) print the decoded header |
| the file-tool pattern to copy | decoders are plain classes in `src/TheST.Emulator/Analysis/` (`Volume.cs`, `PrgFile.cs`, `VolumeWriter.cs`, `Rebuild.cs`); `Cli` verbs are `static JsonOut X(List<string> arguments)` methods in `Cli.cs` (envelope, exit 0/1, `--out` file + small reply — `Cli.cs:28-110`); the newest literal-fixture file check is `tools/validation-harness/CheckRebuild.cs`, wired at `Program.cs:138` and `validate.sh:571-576` (38 → now 39 `ok`, counted `'^  ok  '`) |
| boundary | analysis layer only (`src/TheST.Machine` untouched), no new packages, `net11.0`, CLI references the Emulator only |

Not in the ticket: re-packing (a packer is not built — `tooling-gaps.md` says so under the workarounds).

## 2. The ticket's asks, in the order to take them

**A1 — the decoder in `TheST.Emulator.Analysis`.** One class for the Medway format (e.g. `MedwayPack`),
a pure function of the file bytes (no machine, no clock): parse the packed GEMDOS PRG (`601A`), take
`outlen` at `text_end - 4` (two seed words below it — the second's XOR accumulator is dead, as
`formats.md` §1.1/§1.2 says), walk the stream backwards with the 32-bit big-endian words and the
LSB-first bit machine, the refill sentinel (`X=1; roxr.l #1`), the six token forms (`formats.md`
§1.3), and answer the decoded GEMDOS PRG bytes (227 278 B for `RICK.DAT`). Named refusals
(`InvalidDataException` with the reason) for a stream that is not the format, is truncated, reads
past the buffer start, copies from an offset that reaches beyond the written output, or would pass
`outlen`; never write past `outlen`, never read past the text buffer.

**A2 — `analysis-cli depack <file> [--out <prg>]`.** One JSON object: `ok`, `verb` `depack`,
`outlen`, the output `sha256`, the decoded header's `magic` and `tlen` (and the other segment sizes
if you like), the `words` consumed, and the refusal envelope on a malformed stream with exit 1.
`--out <prg>` writes the decoded PRG (see trap 5 about the generic `--out` pre-parse).

**A3 — `check-depack`.** Literal C# fixtures built in the check: a hand-written tiny packed PRG
whose tokens cover each form (literal runs short/long, copies 2/3/4/longer, the refill sentinel
crossed), plus a stream that must refuse; assert the output bytes and sha256, the decoded header
(`magic`, `tlen`, …), and for the refusal the named error. Prove the rows can fail (mutate one
expected byte, observe red, restore). Add the `Program.cs` case (beside `check-rebuild`, `:138`) and
a `validate.sh` row after the volume/rebuild rows with the check's own printed prefix — use the
two-space `  ok  ` style (`validate.sh` counts `grep -c '^  ok  '`, as at `:471`/`:573`) and the
count from the run. Also take the external witness when the owner's `RICK.DAT` is available:
`analysis-cli depack RICK.DAT --out out.prg` gives sha256 `3401459f…` and
`analysis-cli prg out.prg` parses it (`601A`, text 227 246, 0 fixups) — recorded in the
after-record, the file stays outside the-st.

**A4 — the docs.** `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`: the `depack`
row open → **landed** (name the class, verb and check); `design/analysis-toolchain.md` §7.1 (verb
row) and §9 (check row); the after-record
`docs/handoffs/the-st-479-after-depack.md`.

## 3. The bar to reproduce

- **Analysis layer only**: `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; no new
  package; `net11.0`; CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS (`16 ok`);
  `TheST.sln` Debug/Release `0 Warning(s), 0 Error(s)`, harness project's own build `0 Error(s)`.
- `check-depack` green with its printed count; `check-volume` **64 ok**, `check-assets` **54 ok**,
  `check-reversec` **102 ok**, `check-probe` **42 ok**, `check-trace-diff` **18 ok** unchanged.
- `scripts/validate.sh` **PASS** with a stamp on the clean committed tree, its own
  `TMPDIR=/opt/data/cache/scratch-479`, no sibling harness; the machine's folds, wake chains and
  corpus unmoved, **no bless owed** (no machine change); quote G8 with its series if it is read.
- The witness in §A3: `check-depack` green with a row count; one mutated expected byte observed red
  before restoring; the external `RICK.DAT` run gives `3401459f…`.

## 4. Traps

1. **The input is the packed PRG file, not a bare stream.** `text_end = 28 + tlen` from the GEMDOS
   header; `outlen` is the u32 at `text_end - 4`, seed 0 at `-12`, seed 1 (dead) at `-8`, and the
   words are consumed at `a0 -= 4`; the stream and the output overlap in the loaded program, but the
   file-only decoder reads the file bytes and writes a fresh output — never in place.
2. **The bit machine is LSB-first with a sentinel.** Shift right by one per bit; refill when `d0`
   becomes 0 after the shift: read `w`, set `X=1`, `roxr.l #1` gives `0x80000000 | (w >> 1)` and the
   consumed bit is `w & 1`; the 32nd shift clears `d0` and refills. Multi-bit fields (3, 8, 9, 10, 12
   bits) are assembled MSB-first (the loader's `roxl`). A refill condition tested for `== 0` before
   the shift desyncs after the first word.
3. **The output is built backwards.** `a2` starts at `a1 + outlen` and decrements; a copy is
   `a2 -= 1; out[a2] = out[a2 + offset]` with `offset` a word distance toward higher addresses;
   overlap is legal and must be copied byte-by-byte in that order, not via a forward `memmove`.
4. **Refusals are named and bounded.** Bound the output at `outlen` and the input at the text
   start; a stream that runs out of words, an offset that points before the written output, a
   truncated last literal, or a decoded header that is not a GEMDOS PRG (`601A`, sizes fitting the
   output) are named refusals returned through the standard `{ok:false,error,where}` envelope with
   exit 1 — not exceptions escaping the CLI.
5. **`--out` collides with the CLI's generic payload flag.** `Cli.Run` strips `--out` for every
   verb except `extract` (`Analysis/Cli.cs:28-43`) and writes the JSON payload to that file. For
   `depack`, `--out` is the decoded PRG (the ticket's contract): follow `extract`'s exemption and
   carry the verb's own `--out` handling so the PRG goes to the file and the stdout still carries
   the one JSON object.
6. **Harness count prefix.** `check-volume`/`check-rebuild`/`check-assets` print `  ok  ` (two
   spaces) and their `validate.sh` rows count `'^  ok  '`; a row copied from the three-space checks
   (`check-sound`, `check-stx`) prints `0 assertions` beside a green `PASS`. Run the check after the
   last edit to its rows and quote that count in the brief's docs.
7. **Fixtures are literals; the title's files stay outside.** Build the packed fixture PRG in C# with
   big-endian helpers (the header fields are big-endian: `601A`, tlen…), covering each token and a
   malformed stream; never commit `RICK.DAT` or the unpacked PRG. The external witness goes in the
   record with its sha256 only.
8. **The dead seed and the seed wording.** The second seed word's XOR accumulator is dead — an
   implementation that ignores it matches RAM byte-for-byte (`formats.md` §1.2, issue #479); but the
   word still occupies its place at `text_end - 8`, so the layout read must not treat the words
   below it as shifted.

## 5. Reading list

- Ticket **#479** (scope, ask, witness, boundaries).
- `docs/handoffs/the-st-477-after-s1-the-unpack.md` (S1's measurement; the unpack's two stages).
- `.hermes/skills/the-st-game-revival/references/formats.md` §1 (the Medway Boys / Zippy packer) and
  `references/tooling-gaps.md` (`depack` row, workarounds); `design/game-revival.md` §4.2.
- `design/analysis-toolchain.md` §7.1 (verbs), §9 (checks); `the-st-analysis-toolchain` skill
  (envelopes, boundaries, check rows, literal fixtures).
- `src/TheST.Emulator/Analysis/{Cli.cs,PrgFile.cs,Rebuild.cs}`; `tools/validation-harness/{CheckRebuild.cs,Program.cs}`;
  `scripts/validate.sh` around the volume/rebuild rows.
- The reference implementation outside the tree:
  `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`.
