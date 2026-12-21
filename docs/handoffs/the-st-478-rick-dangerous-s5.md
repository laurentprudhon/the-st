# #478 — Rick Dangerous sitting 5 (S5): the rebuild — the FAT12 writer, the `.st` encoder and `rebuild`

> **Brief for the next sitting of the #477 campaign — slice S5.** Written 2026-12-21 on
> `origin/main` **`179ffb67`** plus the S4 docs commit (the S4 landing; sources identical to
> `0a04619e`, compiled-source tree sha256 `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc`).
> S4's record is `docs/handoffs/the-st-488-after-s4-inputs.md` and
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md`.
>
> **This sitting takes slice S5 only** (#477 body; ticket **#478**): the rebuild — a FAT12 volume
> writer, a `.st` raw encoder, the `analysis-cli rebuild` verb, a `check-rebuild` harness row and a
> `validate.sh` row; the rebuilt PRG bytes equal the original files and the rebuilt image's sha256
> equals the owner's `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`. S6 (the
> guide) and S7 (the campaign screen) are the next tickets. The parallel alternatives are **#479**
> (`analysis-cli depack`), **#485/#486/#487** (the S3 asset decoders) and **#490** (the S4 input
> injection instrument). The sitting that lands a slice files the next ticket and its brief, claims
> it (`gh issue edit <n> --add-assignee @me`) and writes its record.
>
> **This slice lands analysis-layer code** (`TheST.Emulator`, `analysis-cli`, the harness): the
> full gate of §3 applies — `scripts/check-layers.sh`, both solution builds, the harness project's
> own build, the affected checks with their own counts, `scripts/validate.sh` PASS with a stamp on
> the clean committed tree.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-478; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 478-rick-dangerous-s5 /opt/data/the-st-wt/478-rick-dangerous-s5 origin/main
cd /opt/data/the-st-wt/478-rick-dangerous-s5
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected readings (re-taken on `179ffb67`):

```
check-volume       64 ok
check-disasm       50 ok
check-reversec     102 ok
check-st-calls     48 ok
check-assets       54 ok
check-probe        42 ok
check-trace-diff   18 ok
```

`check-probe` ~25 s; the others are sub-second. **The rules this campaign runs on**
(`design/game-revival.md` §1, skill `the-st-game-revival`): `src/TheST.Machine` untouched; owner's
images and derived game code never enter `the-st` (project in `/opt/data/the-st-analysis/rick-dangerous/`);
no circumvention; the process is the deliverable (update `design/game-revival.md` + the skill, file
the missing tooling hit, write the record and the next ticket + brief).

## 1. What the tree hands you (measured on `179ffb67`)

| fact | value |
|---|---|
| the target image | `/opt/data/the-st/store/05a43357dff2f9ab.st`, 368 640 B, sha256 `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 80×1×9×512, BPB agrees, 2 FAT copies agree, root 4 entries (no label), boot checksum `$6EB0` (not bootable; TOS mounts and runs `AUTO/RICK.PRG`), 0 diagnostics; files `AUTO/RICK.PRG` 198 B, `RICK.PRG` 198 B (same bytes, sha256 `ab932481…`), `RICK.DAT` 99 762 B (`f5d3676b…`), `RUN.S` 463 B |
| the volume reader today | `src/TheST.Emulator/Analysis/Volume.cs` is **read-only**: `Open(LoadedImage)` / `Open(byte[], ImageInfo)`, `Report`, `Files`, `Find`, `ReadFile`, `ExtractTo`, `WalkChain` — nothing writes a cluster chain back |
| the containers today | `src/TheST.Emulator/Media/MsaWriter.cs` and `StxWriter.cs` have `Encode`; **`StReader.cs` has no writer**; `StReader` reads `.st` (geometry, BPB, sector image) |
| the verbs today | `analysis-cli`: `survey files extract prg disasm cfg decompile compile assets keys run session init library probe trace-diff` — no `rebuild` |
| the projects that round-trip today | `work/rickdat-project/` (packed `RICK.DAT` as a PRG at base `0x0157D4`, 177 instructions, 4 functions, 552 code bytes, 99 178 payload bytes as data, `compile --verify` `equal: true`, rebuilt sha256 = the file's); `project/` (#431's `RICK.PRG` project, verifies equal — `RICK.PRG` = `AUTO/RICK.PRG`); `work/body-project/` (the game body, 226 120 B, 132 functions, `equal: true`); `work/unpacked-project/` (`rick-unpacked.prg`, 227 278 B, `equal: true`) |
| the project shape | `analysis-cli init <dir> --prg <file> --base <addr>` / `--rom <file> --base <addr> --symbols <file>` writes `project.json` (the project document), `decl/declarations.c`, `src/statements.c`, `verify`; `compile --verify <project>` prints `equal: true`, the rebuilt sha256 and per-segment equality |
| the witness row | none: no `check-rebuild` in the harness (`Program.cs` cases) and no `validate.sh` row |
| the checks' own prefixes | `check-volume`/`check-disasm`/`check-reversec`/`check-st-calls`/`check-assets` print `  ok  `; the seam/emutos checks print `   ok ` — a new check picks its own prefix and the `validate.sh` row uses that exact pattern |

## 2. This sitting's ask — S5 (#478 body)

1. **A FAT12 volume writer** — replace a file's bytes in place on its cluster chain (a same-size
   replace rewrites the chain's sectors; a size change is the sitting's design, say which you
   chose). Preserve the rest of the volume byte-for-byte: BPB, both FAT copies, root directory,
   the other files' chains. Suggested home: `Analysis/Volume.cs`'s inverse (a `VolumeWriter` in
   `TheST.Emulator.Analysis`), net11.0, no new packages.
2. **A `.st` raw encoder** beside `MsaWriter.Encode` / `StxWriter.Encode` (`StReader`'s inverse):
   geometry 80×1×9×512 for this image (368 640 B), the boot sector and the sector data verbatim.
3. **`analysis-cli rebuild`** taking a project + the original image, replacing the files, re-encoding
   the container and reporting the rebuilt image's sha256 against the original's — one JSON object,
   stable key order, no host paths, `ok:false` on refusal. Which files a project maps to (the
   project's `project.json` names its source image/file) is the sitting's design; at minimum it
   must rebuild `RICK.DAT`, `RICK.PRG`/`AUTO/RICK.PRG` and `RUN.S` byte-identically.
4. **A harness check `check-rebuild`** with literal fixtures (no committed image: build a tiny FAT12
   volume in code, rewrite a file, assert the bytes and the untouched regions) and a `validate.sh`
   row (the check's own `ok` prefix, count from its own run); add the `Program.cs` case after the
   existing row.
5. **The witness**: each rebuilt file's sha256 = the original's; the rebuilt image's sha256 =
   `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`; the rebuilt disk boots the
   title in the machine with the same boot/probe witness as the original (see §3's boot row).

## 3. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty.
- Both solution builds 0/0 (`TheST.sln` Debug and Release) and **the harness project's own build**
  0/0 (`dotnet build tools/validation-harness/validation-harness.csproj -c Debug`); `scripts/check-layers.sh`
  PASS (16 `   ok`); affected checks green with their own printed counts (`check-rebuild`'s own
  `grep -c`); `scripts/validate.sh` PASS with a stamp on the clean committed tree (own `TMPDIR`, no
  sibling harness; G8 is the box's reading — quote the series and the parent alone).
- Machine readings unmoved against `179ffb67` unless a machine change is owned (it is not): corpus
  `317 500 / 317 500`; folds (Debug `boot --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop
  1121, mono `f51dbedf… / fd8dcfd0…` desktop 891; wake chains `404ac1b1…` (7 134 899) /
  `166b6399…` (218 858); `G8_BUDGET` 11.50, `G8_SLACK` 0.6 — **no bless is owed** (no machine change).
- Project side stays outside `the-st` (`/opt/data/the-st-analysis/rick-dangerous/`: `disks/`,
  `work/`, the projects, the analysis JSONs, the store and the report stay out).
- The rebuilt image is written outside the-st (e.g. `work/rebuild/05a43357dff2f9ab.rebuilt.st`) and
  never committed.
- Record: `docs/handoffs/the-st-478-after-s5-the-rebuild.md`, with the witnesses table, the counts
  from the run (files equal, image sha256, boot/probe reading, check rows, lint clean), what was
  filed, traps that were real. Commit messages through `-F <file>`, never `-m` with backticks;
  check `git show --stat HEAD` after every commit.

## 4. Traps

1. **The `RICK.DAT` rebuild needs no packer.** Its own project (`work/rickdat-project/`, base
   `0x0157D4`) carries the 99 178-byte packed payload as data and compiles back to the file's bytes
   (`f5d3676b…`). Re-packing the unpacked image (`rick-unpacked.prg`) into `RICK.DAT` would need the
   Medway packer — out of this ticket's witness.
2. **A file's bytes are on its cluster chain, not contiguous.** Walk the chain (the reader's
   `WalkChain`), keep the last partial cluster's tail as the volume has it, and never touch the
   other files' clusters; the two FAT copies must stay equal.
3. **`RICK.PRG` and `AUTO/RICK.PRG` are the same 198 bytes** — both are files on the volume; a
   rebuild that replaces one must replace both (or name which one it replaces).
4. **The boot sector is not a filesystem.** The `.st` encoder copies the 512-byte boot sector
   verbatim (checksum `$6EB0` here); do not "fix" it, and keep the geometry the reader reports
   (80×1×9×512 = 368 640 B).
5. **`Volume` is `TheST.Emulator.Analysis`; the `.st` reader is `TheST.Emulator.Media`.** A writer
   in Analysis that needs the container's bytes must not reach into Machine; the layer check
   (`check-layers.sh`) grades the direction.
6. **A new harness check's `validate.sh` row** uses the check's own printed prefix and its count
   comes from its own run (`grep -c`), not arithmetic; build the harness project explicitly before
   quoting a count (`dotnet build TheST.sln` does not rebuild `tools/validation-harness`).
7. **`compile --verify` is not a decode witness** — for the rebuild the witness is the byte
   comparison of the rebuilt file against the original file (sha256) and the image's sha256.
8. **The rebuilt image's boot witness**: `probe --rom roms/emutos-1.4/etos256uk.img --floppy
   <rebuilt> --frames 1400` must read as the original's (pc `e13ca2` at the cracktro — the title
   waits for a key, S4 measured it; `0x3AE16..0x3AE18` `00`). A `boot --floppy <rebuilt>` reaches
   `frames_to_desktop=never` exactly as the original does.
9. **A sibling writes `origin/main` too**: `git fetch` before writing the brief/record and again
   immediately before pushing; a rejected docs push is usually a sibling's copy of the same file.
10. **Every count is from its own run** (`grep -c '^  ok  '`), re-take the quick readings on your
    fresh worktree. `scripts/validate.sh` is owed here (code lands): run it alone on a clean tree
    with its own `TMPDIR`, quote the stamp's own name, and leave the box to it.

## 5. Reading list

- **#477** body (the campaign map S1–S7); **#478** body (this ticket's asks, witness and the facts
  S1 measured); the records `docs/handoffs/the-st-477-after-s1-the-unpack.md`,
  `the-st-480-after-s2-reversible-c.md`, `the-st-483-after-s3-assets.md`,
  `the-st-488-after-s4-inputs.md`.
- `design/game-revival.md` §2 (the pipeline, steps 10–12), §4.1–4.5 (the measurements), §5 (the
  register), §6 (formats).
- `.hermes/skills/the-st-game-revival/` (`SKILL.md`, `references/process.md` §4.1/§5,
  `formats.md` §1/§3/§4, `witnesses.md`, `tooling-gaps.md`).
- `design/analysis-toolchain.md` §7.1 (verbs), §7.3 (project shape), §9 (checks); skill
  `the-st-analysis-toolchain` (`Rules`: CLI envelope, `--out`, the encoder/decoder rules, tests and
  witnesses).
- `src/TheST.Emulator/Analysis/Volume.cs`, `src/TheST.Emulator/Media/{StReader,MsaWriter,StxWriter}.cs`,
  `src/TheST.Emulator/Analysis/ReverseC/{Project,Compiler}.cs`, `tools/analysis-cli/Program.cs`,
  `tools/validation-harness/Program.cs` and `scripts/validate.sh`.
- Project: `/opt/data/the-st-analysis/rick-dangerous/` (`work/rickdat-project/`, `project/`,
  `work/body-project/`, `work/unpacked-project/`, `analysis/s1-unpack.md`, `analysis/s4-inputs.md`).
