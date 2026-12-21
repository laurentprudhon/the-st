# #478 — Rick Dangerous sitting 5 (S5): the rebuild — closed

> **Executed and landed 2026-12-21.** S5 landed on `origin/main` `c068f707` as two code commits
> (`ace1f571` the volume writer, the `.st` encoder and the `rebuild` verb; `b169eac5` `check-rebuild`
> and the `validate.sh` row) and one docs commit, merged into main as `Merge #478: …`. The record is
> `docs/handoffs/the-st-478-after-s5-the-rebuild.md`; the measurements are
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s5-rebuild.md` (envelopes `analysis/s5-*.json`,
> written images `work/rebuild/step1.st`, `step2.st`). Quick readings re-taken on the fresh
> `478-rick-dangerous-s5` worktree of `c068f707`: `check-volume 64`, `check-disasm 50`,
> `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`,
> `check-trace-diff 18` `ok`; the new `check-rebuild` **39 `  ok  `**. No bless owed
> (`src/TheST.Machine` untouched).
>
> **Do not re-execute S5.** The next sitting is **#496 (S6, the guide)** — brief
> `docs/handoffs/the-st-496-rick-dangerous-s6.md`.

## What the tree now hands you (S5 landed, on `b169eac5`)

- **`StWriter`** (`src/TheST.Emulator/Media/StWriter.cs`): `Encode(ReadOnlySpan<byte> logical)` /
  `Write(logical, path)` — `StReader`'s inverse; a `.st` is the logical sector dump verbatim, the
  length validated against `DiskImageLoader.LookupSize`'s geometry table (368 639 bytes refused).
- **`Volume`** gained `LogicalImage` (the same backing array), `ClusterBytes`, `ClusterOffset(cluster)`;
  **`VolumeWriter.ReplaceFile(volume, path, bytes)`** (`Analysis/VolumeWriter.cs`) replaces one
  **same-size** file in place on its own cluster chain, in chain order, only the directory entry's
  declared Size bytes — the last partial cluster's tail, boot sector, both FAT copies, root
  directory and every other file's clusters stay byte-for-byte; a size change, a missing path and
  a directory are named refusals that leave the image unmodified.
- **`analysis-cli rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]`**:
  compiles the project (`Compiler.Compile`), replaces every volume file whose 8.3 name equals the
  project's source name (`project.json` `prg.name`/`rom.name`, case-insensitive, any directory —
  so `RICK.PRG` replaces `RICK.PRG` *and* `AUTO/RICK.PRG`) or the one at `--path`, reads every
  touched and untouched file back through a fresh volume, encodes with `StWriter` and reports
  `image.originalSha256` / `image.rebuiltSha256` / `equal`, plus `replaced[]` and `preserved[]`.
  One JSON object, stable key order, no host paths; `ok:false` on refusal, exit 1 on
  `equal:false`.
- **`check-rebuild`** (`tools/validation-harness/CheckRebuild.cs`, `Program.cs` case + usage,
  `validate.sh` row after `input-map`): 39 `  ok  ` rows over literal fixtures — a 368 640-byte
  FAT12 `.st` at the owner image's geometry with a contiguous file, a fragmented file (chain
  `8 → 5`), a same-named copy in `AUTO`, sentinel tails; the diff census, the untouched regions,
  the refusals, the encoder, and `rebuild` end to end.
- **The witness on the owner's image**: `rebuild work/rickdat-project` then `rebuild project`
  (chained) → both `equal:true`; the written `.st` is byte-identical to `05a43357…f580`
  (`RUN.S` preserved at both steps); the rebuilt image's `probe --frames 1400` (`pc e13ca2`,
  12 410 921 instructions) and `boot --floppy --frames 1300` (machine counters identical,
  `frames_to_desktop=never`, exit 2 as the original's) read as the original does.

## Residue (not S5's — whose ticket)

| residue | ticket |
|---|---|
| S6 — the guide: mechanics, level/entity formats, engine loops, interrupts/sound, screen flow, scoring/timer, controls, cited into the reversible C | **#496** — brief `docs/handoffs/the-st-496-rick-dangerous-s6.md` (assigned) |
| S7 — the campaign screen: re-read design/skill against what the sessions actually did; close #477 | named in #477, filed when S6 lands |
| raw IKBD injection on a floppy boot + the `keys`-shaped ledger + a check row | **#490** (filed by S4) |
| `analysis-cli depack` (the Medway packer decoder in the tree) + `check-depack` + `validate.sh` row | **#479** (assigned) |
| 8-px row-interleaved plane-byte tiles; unmasked longword sprite frames; PSG tracker + real SNDH player | **#485**, **#486**, **#487** (filed by S3, assigned) |
| `rebuild` is `.st`-only and same-size-only (documented, no ticket: not on the witness path) | recorded in the S5 record |
| the store misnomer `level_complete_flag` for `0x3C33A` (player entity's type word) | revise at the next naming pass (S6) |

## Sources of record

- `docs/handoffs/the-st-478-after-s5-the-rebuild.md` — the S5 after-record.
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s5-rebuild.md` — the measurements, the
  envelopes and the written images' paths.
- `design/game-revival.md` §4.6, §5, §6; `.hermes/skills/the-st-game-revival/` (`SKILL.md`,
  `references/{process,formats,witnesses,tooling-gaps}.md`); `design/analysis-toolchain.md` §7.1,
  §9.
