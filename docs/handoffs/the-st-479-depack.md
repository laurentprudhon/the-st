# #479 — CLOSING STATE: analysis-cli depack, the Medway packer decoder and check-depack

> **Closing state written 2026-12-23 on `101e2cf3`** (branch `479-depack`: `101e2cf3` code + the
> docs commit; PR #529; sources identical to `101e2cf3`; then `1fecedfa`, the merge of
> `origin/main` `5d1a3212` — merged-tree readings `check-depack 22`, `check-volume 64`,
> `check-assets 92`, `check-reversec 102`, `check-probe 42`, `check-trace-diff 18`, layers PASS,
> builds `0 Warning(s), 0 Error(s)`). Ticket #479, filed by S1
> (`docs/handoffs/the-st-477-after-s1-the-unpack.md`, base `0d98cd1e`), **merged on the owner's
> word**: the gate on `101e2cf3` (`runs/20261223T054005Z`) is 3 084 `   ok` rows with **1 FAIL — G8
> only**, proven a host reading against the parent alone under the sibling sessions' gates; the PR
> body carries `Closes #479`. The record is `docs/handoffs/the-st-479-after-depack.md`.
>
> **Next tickets** — the sibling briefs filed 2026-12-22 and still on `main`:
> **#485/#486/#487** (`the-st-485-487-asset-decoders.md`), **#490**
> (`the-st-490-input-inject.md`), **#450/#451** (`the-st-450-451-sound-records.md`). No successor
> brief is filed here because each is already on `main`; this landing removes the scratch depack
> step from their unpack workaround (`analysis-cli depack` is the tree's own decoder now).

## What the tree hands you (taken on `101e2cf3`, 2026-12-23)

| mechanism | lands as |
|---|---|
| the Medway decoder | `MedwayPack.Depack(byte[])` → `MedwayDepackResult(Prg, OutLen, Words, Header)` in `src/TheST.Emulator/Analysis/MedwayPack.cs`: a pure function of the packed GEMDOS PRG's bytes — `text_end = 28 + tlen`, `outlen` at `text_end - 4`, dead seed at -8, seed 0 at -12, words read at `a0 -= 4`; LSB-first bit machine with the `0x80000000 \| (w >> 1)` refill sentinel; output built backwards from `outlen` with the six tokens, overlap byte-by-byte; the decoded header validated (`601A`, sizes fitting). Named `InvalidDataException` refusals: not a PRG, TEXT length not fitting or too short for the end layout, `outlen` below a header or above the 32 MiB limit, the stream past the start of TEXT, a copy beyond the written output or at offset 0, a literal/copy passing `outlen`, a decoded magic ≠ `601A`, decoded sizes not fitting the output |
| the verb | `analysis-cli depack <file> [--out <prg>]` (`Cli.DepackVerb`; `Cli.Run` lists `depack` and exempts it from the generic `--out` pre-parse beside `extract`): one JSON object `{ok, verb:"depack", outlen, sha256, words, header{magic, tlen, dlen, blen, slen, flags, absflag}}`; `--out` writes the decoded PRG and stdout keeps the object; refusals answer `{ok:false, error, where:"depack"}`, exit 1, nothing written |
| the harness check | `check-depack` — `tools/validation-harness/CheckDepack.cs`, `Program.cs` case beside `check-rebuild`, `validate.sh` row after the rebuild block with the two-space `  ok  ` prefix — **22 `  ok  ` rows**: a literal 92-byte packed PRG covering all six tokens across 8 refill words (11 words consumed) decoding to a literal 52-byte PRG (bytes, sha256 `3483f0032628cf3833ad4f2051553371be00ecba4b38fee4d1dde6c135bd4bbe`, header, the dead-seed flip), the CLI envelope and `--out`, eight named refusals through the decoder and `ok:false` (exit 1) |
| external witness (S1's `RICK.DAT`, sha256 `f5d3676b…`, outside the-st) | `analysis-cli depack RICK.DAT --out out.prg` → `outlen 227278`, sha256 `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`, `words 24772`, header `601A` tlen 227246; `analysis-cli prg out.prg` → verdict `prg`, 0 fixups, no errors |
| test readings on `101e2cf3` | `check-depack 22`, `check-volume 64`, `check-assets 54`, `check-reversec 102`, `check-probe 42`, `check-trace-diff 18`; `check-layers.sh` PASS `16 ok`; Debug/Release `0 Warning(s), 0 Error(s)`; harness project `0/0`; `validate.sh` on `101e2cf3` (stamp `runs/20261223T054005Z`): **3 084 `   ok`, 1 FAIL — G8 only** (20.60 ms of 11.50 under five sibling gates; parent alone on `ec4ea3c4` read 16.46 / 16.36 / 14.17 ms with the same 68 221.3 pops — host reading, no bless owed) |
| design and skill | `design/analysis-toolchain.md` §7.1 verb row, §9 check row; `design/game-revival.md` register row and §4.1 bullet; `.hermes/skills/the-st-game-revival/references/tooling-gaps.md` `depack` row landed; `SKILL.md` pipeline step 4 |

## Residue that is not this ticket's

- Re-packing (a packer) is not built — `tooling-gaps.md` says so under the workarounds; `RICK.DAT`
  rebuild material is still the packed file's own project (its payload is opaque data).
- The title files (`RICK.DAT`, the unpacked PRG) stay outside `the-st`.

## Next

- **#485/#486/#487** (`the-st-485-487-asset-decoders.md`), **#490**
  (`the-st-490-input-inject.md`), **#450/#451** (`the-st-450-451-sound-records.md`) — all briefed on
  `main`; the `depack` step of their unpack workaround is now `analysis-cli depack`.
- #479's own merge: merged on the owner's word (`ignore G8, merge and push`) with PR #529;
  `Closes #479` closes the ticket on the merge.
