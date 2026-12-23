# the-st — #479 after: the Medway packer decoder, analysis-cli depack and check-depack

> **Record written 2026-12-23; branch `479-depack`: `101e2cf3` feat, `bc6de383` docs, then
> `1fecedfa` — the merge of `origin/main` `5d1a3212` into the branch (the tree that was on `main`
> while the sitting ran: #485–#487, #516–#518, #517/#519, #492's base latches); PR #529.**
> **Merged on the owner's word (ignore G8, merge and push).** The gate on `101e2cf3` (stamp
> `runs/20261223T054005Z`) is **3 084 `   ok` rows, 1 FAIL — G8 only**, a host reading proven
> against the parent alone under the sibling sessions' gates (§5). `date -u` = 2026-12-23T07:00Z.
> The merge of `origin/main` conflicted in two places, resolved by union: the no-verb list in
> `Cli.cs` (`depack` beside `sound-record`, `check-citations`, `excerpt`) and `design/game-revival.md`
> (the opening paragraph and the §5 register rows — #479 landed beside #485–#487 landed). On the
> merged tree `TheST.sln` Debug and Release and the harness project build `0 Warning(s), 0 Error(s)`;
> `check-depack 22`, `check-volume 64`, `check-assets 92` (#485–#487/#516–#518 on `main`),
> `check-reversec 102`, `check-probe 42`, `check-trace-diff 18`; `scripts/check-layers.sh` PASS;
> `src/TheST.Machine` from the branch's base is unchanged by the branch.
>
> **Session**: analysis layer only (`src/TheST.Machine` untouched — `git diff --stat
> ec4ea3c4 101e2cf3 -- src/TheST.Machine` empty), no new package, two new files
> (`MedwayPack.cs`, `CheckDepack.cs`) and three edited (`Cli.cs`, `Program.cs`, `validate.sh`); no
> bless owed (no machine change; no fold read — `validate.sh` carries no fold rows).

## 1. What landed

**A1 — the decoder** (`src/TheST.Emulator/Analysis/MedwayPack.cs`, in `101e2cf3`).
`MedwayPack.Depack(byte[])` is a pure function of the packed GEMDOS PRG's file bytes and answers
`MedwayDepackResult(Prg, OutLen, Words, Header)`:

- the stream is anchored on the file's own header: `text_end = 28 + tlen`, `outlen` is the u32 at
  `text_end - 4`, the dead second seed at `text_end - 8`, seed 0 at `text_end - 12`, then every
  further big-endian 32-bit word is read at `a0 -= 4` — the read cursor never crosses below the
  start of TEXT;
- the bit machine is LSB-first (`d0 >>= 1`); the refill sets the sentinel `0x80000000 | (w >> 1)`
  and returns `w & 1`; multi-bit fields are assembled MSB-first;
- the output is built backwards from `a2 = outlen` with the six token forms (`0 0` short literal,
  `0 1` 2-byte copy, `1 0` 3-byte copy / `1 1` 4-byte copy / `1 2` long copy / `1 3` long literal),
  copies byte-by-byte (`a2 -= 1; out[a2] = out[a2 + offset]`) so overlap is legal, and the loop
  stops at `a2 == 0`;
- the decoded header is validated: magic `601A`, segment sizes fitting a 32-bit reader, and
  `28 + tlen + dlen + slen (+ 4 when absflag 0: the relocation stream's first longword) <= outlen`.

**A2 — `analysis-cli depack <file> [--out <prg>]`** (`Cli.DepackVerb`, in `101e2cf3`; `Cli.Run`
gains the `depack` case, the no-verb list and the `--out` exemption beside `extract`). One JSON
object, stable order: `ok`, `verb` `depack`, `outlen`, `sha256` of the decoded PRG, `words` (the
32-bit words consumed: outlen, the two seeds and every refill), `header{magic, tlen, dlen, blen,
slen, flags, absflag}`. `--out` writes the decoded PRG and stdout keeps the one depack object (not
the generic `outBytes` reply). A refusal is the standard `{ok:false,error,where:"depack"}` envelope,
exit 1, and writes nothing.

**A3 — `check-depack`** (`tools/validation-harness/CheckDepack.cs`, `Program.cs` case beside
`check-rebuild`, `validate.sh` row after the rebuild block counting `'^  ok  '`, in `101e2cf3`).
Literal fixtures only, **22 `  ok  ` rows**:

1. the decoder: a hand-built 92-byte packed PRG (TEXT 60 B: 16-byte stub + 8 stream words; header
   tlen `3C`, absflag `$FFFF`, 4-byte `00000000` trailer) whose stream covers every token —
   literal long 9 bytes, literal short 3, copy 2 (offset 4), copy 3 (offset 4), copy 4 (offset 4),
   long copy 3 (offset 4), copy 4 (offset 24), long copy 18 (offset 1, overlapping), literal short
   6 — across 259 bits (seed 0 + 8 refill words, 11 words consumed) and decodes to the literal
   52-byte PRG (`601A`, tlen 20, dlen/blen/slen 0, flags 0, absflag 0; text `4E 75 60 0C` × 5; reloc
   `00000000`), sha256 `3483f0032628cf3833ad4f2051553371be00ecba4b38fee4d1dde6c135bd4bbe`;
   `PrgFile.Parse` verdict `prg`, no errors, 0 fixups; a different value at `text_end - 8` (the
   dead seed) decodes to the same output and word count;
2. the CLI: the envelope, a byte-identical second run, no host path, `--out` writing the PRG while
   stdout keeps the depack object;
3. the refusals: eight literal fixtures — not a PRG (`$0000` magic), TEXT length not fitting the
   file, `outlen` below a header, the stream running past the start of TEXT, a copy offset reaching
   beyond the written output, a literal run passing `outlen`, decoded magic `$611A`, decoded sizes
   needing 132 of 52 bytes — each refused by `InvalidDataException` with the named reason and by
   the CLI's `ok:false` envelope (exit 1, `where` `depack`, nothing written); plus the 4-byte short
   file and an unknown `--nope` option.

**A4 — the docs** (this commit): `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`
(`depack` row open → **landed #479**, the unpack workaround now the tree's verb);
`design/analysis-toolchain.md` §7.1 (verb row) and §9 (`check-depack` row);
`design/game-revival.md`'s missing-tooling register row, §4.1 bullet and residue sentence; the
skill's `SKILL.md` pipeline step 4 and the two profile-copy hunks reconciled; this record; the
brief rewritten as the closing state.

## 2. Witnesses before / after

| witness | before (`ec4ea3c4`, 2026-12-23) | after (`101e2cf3`) |
|---|---|---|
| `git grep -n -i 'medway\|depack' 101e2cf3 -- 'src/**/*.cs' 'tools/**/*.cs'` | 0 matches | the four files `MedwayPack.cs`, `Cli.cs`, `CheckDepack.cs`, `Program.cs` (plus one unrelated case-insensitive hit: `TryDecodePackedPea` in `Decompiler.cs`) |
| `check-depack` | no case in `Program.cs`, no `validate.sh` row | **PASS — 22 `  ok  `** |
| mutated expected byte in `CheckDepack.cs` (one literal `4E` → `4F`) | — | **3 FAIL** (`decoded bytes`, `dead second seed`, `--out wrote`), `check-depack FAIL (3 failing)`, exit 1; restored → PASS 22 (logs `/opt/data/cache/scratch-479/check-depack-mutated.log`, `check-depack-green.log`) |
| external witness, S1's `RICK.DAT` (sha256 `f5d3676b…`, outside the-st) | no in-tree path (scratch `depack-rick.py`) | `analysis-cli depack RICK.DAT --out out.prg` → `outlen 227278`, sha256 **`3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`**, `words 24772`, header `601A`, tlen 227246, dlen/blen/slen 0, flags 0, absflag 0; `analysis-cli prg out.prg` → verdict `prg`, `601A`, text 227 246, 0 fixups, no errors |
| quick readings | `check-volume 64`, `check-assets 54`, `check-reversec 102`, `check-probe 42`, `check-trace-diff 18`, layers `PASS 16 ok` | unchanged: `check-volume 64`, `check-assets 54`, `check-reversec 102`, `check-probe 42`, `check-trace-diff 18`, layers `PASS 16 ok` |
| builds | — | Debug/Release `0 Warning(s), 0 Error(s)`; harness project's own build `0 Warning(s), 0 Error(s)` |

**The sharpest proof** is the external `RICK.DAT` row beside the mutation: S1 measured the format
against the machine's RAM (frames 1200 and 1600, 0 diffs) and fixed the witness sha `3401459f…`;
the in-tree decoder reproduces that sha from the file alone, with the header `601A`/tlen 227 246/0
fixups `PrgFile` parses, and the fixture's mutation shows the rows can go red.

## 3. Found beside the ticket

- **Fixed in this docs commit**: the two hunks present only in the installed profile copy of the
  `the-st-game-revival` skill (the scratch-script-as-ticket rule and the issue-body edit recipe)
  were merged into the repository copy and the profile copy re-synced (`diff -rq` clean) — the
  two-copies rule, found while editing `tooling-gaps.md`.
- **Corrected in this docs commit**: `design/game-revival.md`'s register row, §4.1 bullet and
  residue sentence still named the in-tree decoder missing; all three now name
  `MedwayPack.Depack` / `analysis-cli depack` / `check-depack` (#479).
- **No defect found in the machine or the other checks**: `src/TheST.Machine` is byte-identical,
  no bless owed.

## 4. Traps that were real

1. **The reference script's `a0` starts at `file_len - 4`, which equals `text_end` only because
   `RICK.DAT` carries a 4-byte trailer after TEXT** (the empty relocation stream). A fixture built
   without that trailer decodes the seed word as `outlen` under the reference (`0xDEADBEEF`
   allocated) — the brief's anchor `text_end = 28 + tlen` is the right one, and the literal fixture
   keeps the 4-byte `00000000` trailer so the reference agrees.
2. **The seed word is not a refill word.** Seed 0 contributes its bits until its highest set bit
   triggers the first refill (the top bit is discarded, not data), so the fixture's seed 0 carries
   the `0x80000000` sentinel to get exactly 31 bits before word 0; each refill word then gives all
   32 bits LSB-first (bit 0 at the refill, bits 1–31 over 31 shifts, the sentinel consumed by the
   next refill). Packing the fixture's bit list in 31-bit + 32-bit chunks matches the reference
   byte for byte.
3. **`--out` is the CLI's generic payload flag for every verb but `extract`.** `depack --out <prg>`
   needed the same exemption in `Cli.Run`; without it the decoded PRG's text goes to the file and
   stdout answers the small `{ok, verb, outBytes}` reply. The check asserts `outlen` in stdout and
   that `outBytes` is absent.
4. **The dead seed still occupies `text_end - 8`.** Ignoring it matches RAM, but the layout read
   must consume the word (a row flips it to `0x12345678` and asserts the same output and word
   count) or every word below shifts by four.
5. **`check-depack`'s rows print the two-space `  ok  ` prefix** so `validate.sh`'s
   `grep -c '^  ok  '` counts them (`depack: 22 assertions` in the gate log) — the three-space
   checks would read `0 assertions` beside a green PASS.
6. **The box was under four to five sibling `validate.sh` gates all session** (sibling handoff
   sessions), so the gate's G8 red is a host reading, proven below; a quiet-box re-run is the
   clean way to a green stamp.

## 5. The bar, stamped

- **`scripts/validate.sh`** on the clean committed tree `101e2cf3` (stamp
  `/opt/data/the-st-wt/479-depack/runs/20261223T054005Z`; its own `TMPDIR=/opt/data/cache/scratch-479`;
  log `/opt/data/cache/scratch-479/gate.log`): **3 084 `   ok` rows, 1 FAIL — G8 only**:
  `20.60 ms a frame of 20.03 (budget 11.50, 16.25 on the desktop) — n 1399, 12th Gen Intel(R)
  Core(TM) i7-12700H × 20, 68221.3 pops a frame (2.36 a bus cycle)` (frame max 271.33 ms —
  preempted). `depack: 22 assertions` ok; G5/G6 ok (desktop at 1 121), L1 mono desktop 891 /
  15 021 467 instructions, G9 rows ok, G1 96 153 digest words identical and 8 407 824 words on the
  boot identical, G2 identical, G3 silent, ADR 0008 §6 ok, cpu-surface 0 divergence, layers ok.
  The run executed while siblings held four to five `validate.sh` gates (loadavg 7.59 at 06:31).
- **G8 is the host's, measured on the parent alone**: alternating Release `boot --frames 1400` on
  the branch and on the parent (`ec4ea3c4`, detached worktree
  `/opt/data/cache/scratch-479/parent`, both trees' own Release harness) on the same box minutes
  later under the sibling gates (loadavg 5.4–6.2): child `14.71 / 15.89 / 15.14` ms (desktop
  `14.86 / 13.97 / 13.16`), parent `16.46 / 16.36 / 14.17` ms (desktop `12.74 / 18.38 / 12.76`),
  `pops_per_frame` 68 221.3 and `frame_n` 1399 on every run, `g8=red` on both trees (scratches
  `/opt/data/cache/scratch-479/g8-child`, `g8-parent`, `g8-c1`, `g8-p1`, `g8-c2`, `g8-p2`). The
  unchanged parent reads above the budget by itself on this box; the workload (`pops`) is
  identical and `src/TheST.Machine` did not move: **G8 red is a host reading; no bless owed**.
- **Quick readings on `101e2cf3`**: `check-depack 22`, `check-volume 64`, `check-assets 54`,
  `check-reversec 102`, `check-probe 42`, `check-trace-diff 18`; `scripts/check-layers.sh` PASS
  `16 ok`; Debug/Release `0 Warning(s), 0 Error(s)`; harness project's own build `0 Warning(s), 0
  Error(s)`.
- **Source delta** (`git diff --numstat ec4ea3c4 101e2cf3 -- src tools tests`): `Cli.cs` +4 −2,
  `MedwayPack.cs` +320, `CheckDepack.cs` +334, `Program.cs` +6; `validate.sh` +11 (not under
  `src tools tests`); `src/TheST.Machine` diff empty; `TheST.sln` unchanged; no package.

## 6. What is left

- **Merged on the owner's word** (`ignore G8, merge and push`) with PR #529 after the branch took
  `origin/main` `5d1a3212` (`1fecedfa`, two conflicts resolved by union: `Cli.cs`'s no-verb list
  and `design/game-revival.md`'s opening paragraph and §5 register rows). `Closes #479` in the PR
  body closes the ticket on the merge. Merged-tree readings: `check-depack 22`, `check-volume 64`,
  `check-assets 92`, `check-reversec 102`, `check-probe 42`, `check-trace-diff 18`,
  `check-layers.sh` PASS, builds `0 Warning(s), 0 Error(s)`.
- Nothing of #479's own is unbuilt: the residue is not this ticket's — a packer (re-packing) is
  still not built (`tooling-gaps.md`'s workarounds say so); `RICK.DAT` rebuild material remains the
  packed file's own project.
- Next sittings: the sibling briefs already on `main` — `the-st-485-487-asset-decoders.md`
  (#485/#486/#487), `the-st-490-input-inject.md` (#490), `the-st-450-451-sound-records.md`
  (#450/#451). This landing removes the scratch depack step from their unpack workaround.
