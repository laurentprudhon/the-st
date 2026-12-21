# #478 after-record — Rick Dangerous sitting 5 (S5): the rebuild

> **Landing.** Code landed on branch `478-rick-dangerous-s5` cut from `origin/main` **`c068f707`**
> (the #488 S4 landing; sources identical to `179ffb67`): two code commits — `ace1f571`
> `analysis(#478): the FAT12 volume writer, the .st encoder and the analysis-cli rebuild verb` and
> `b169eac5` `harness(#478): check-rebuild — the volume writer, the .st encoder and rebuild over
> literal fixtures` — plus one docs commit (this record, the revised brief, the campaign brief, the
> S6 ticket's brief, `design/`, and `.hermes/skills/the-st-game-revival/`). PR **#497**. The branch also merges the docs-only inbound `60bc52e0` (#495, three sibling handoff briefs) — sources unchanged above `c068f707`, `b169eac5`'s tree is the graded tree.
> `src/TheST.Machine` untouched; no bless owed (analysis layer only). Measurements and artefacts:
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s5-rebuild.md`,
> `analysis/s5-rebuild-rickdat.json`, `analysis/s5-rebuild-rickprg.json`,
> `analysis/s5-probe-{orig,rebuilt}.json`, `work/rebuild/step1.st`, `step2.st`.

## What the witnesses returned

| witness | reading |
|---|---|
| quick readings (fresh `478-rick-dangerous-s5` worktree of `c068f707`, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok` — same as the brief expected |
| `check-rebuild` (new, Debug harness) | **39 `  ok  ` rows, PASS**; a mutated expected cluster count (`2` → `3`) fails that one row and the check (`FAIL`), restored → `PASS` |
| `./verify` on `work/rickdat-project/` and `project/` (before the rebuild) | `equal: true` on both (unchanged) |
| `rebuild work/rickdat-project --image 05a43357…st --write work/rebuild/step1.st` | `ok:true, equal:true`; replaced `RICK.DAT` 99 762 B, 98 clusters, `originalSha256` = `compiledSha256` = `rebuiltSha256` = `f5d3676b…`; preserved `AUTO/RICK.PRG`, `RICK.PRG` (198 B, `ab932481…`) and `RUN.S` (463 B, `74e632a2…`) all `equal:true`; image `originalSha256` = `rebuiltSha256` = `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, `equal:true` |
| `rebuild project --image work/rebuild/step1.st --write work/rebuild/step2.st` | `ok:true, equal:true`; replaced **both** same-named entries `AUTO/RICK.PRG` and `RICK.PRG` (198 B, 1 cluster each, `ab932481…`); preserved `RICK.DAT` and `RUN.S`; image sha256 still `05a43357…f580`, `equal:true` |
| `sha256sum` of the two written images | `step1.st` and `step2.st` = `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, each 368 640 B |
| `analysis-cli probe --rom roms/emutos-1.4/etos256uk.img --floppy <image> --frames 1400 --no-digest --peek 1399:3AE16:4` | original and rebuilt: `pc e13ca2`, instructions 12 410 921, machineTime 897 433 584; `peek@1399 03ae16: 00000000` — identical |
| `boot --floppy <image> --frames 1300 --out …` | original and rebuilt: `pc=e13ca2`, `machine_time=833331184`, `instructions=12384375`, `interrupts=6503`, `exceptions=8900`, `bus_cycles=26940717`, `disk_commands=272`, `disk_fdc_track=23`, `frames_to_desktop=never`, `face_desktop=6072`, `type_frame=never`, `type_bytes=0`, exit 2 (the title waits for a key at the cracktro, S4; no desktop) — the two `run.state` files differ only in timing lines and the `floppy=` basename |
| `scripts/check-layers.sh` | PASS, 16 `   ok` |
| solution builds + harness project build | `TheST.sln` Debug and Release 0 warnings / 0 errors; `tools/validation-harness/validation-harness.csproj -c Debug` 0/0 |
| `scripts/validate.sh` (clean tree `b169eac5`, own `TMPDIR=/opt/data/cache/scratch-478-gate`, no sibling harness) | stamp `runs/20261221T221943Z`: **3 069 `   ok` rows and 1 FAIL — G8: 13.04 ms a frame (budget 11.50, 10.94 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68 221.3 pops a frame (2.36 a bus cycle)**. A host reading, not this code's: the parent `c068f707` booted alone (Release worktree, same `boot --frames 1400`) reads **12.33 ms** (desktop 11.27) against the branch's re-reads **12.28 / 12.17** (desktop 10.88 / 11.40), `pops_per_frame` **68 221.3 on every run** — the workload is unmoved and both trees sit over the absolute budget (loadavg 1.1–1.4 at the re-reads, 1.62's 15-min average behind the gate's run). The owner said no machine change was made and the bar need not be re-run. Every other row green: builds, layers 16, `volume 64`, `disasm 50`, `st-calls 48`, `probe 42`, `trace-diff 18`, `reversec 102`, `assets 54`, `input-map 26`, `rebuild 39`, `check-scu-trace`, `check-mfp-trace`, G1–G7, G5/G6 on the boot, G9 |
| `git diff --stat c068f707 HEAD -- src/TheST.Machine` | empty |
| ADR 0014 / ADR 0008 static rows | `grep -rnE '\b(Ram\|Rom\|MachineBytes)\b'` outside the allowed files: none; Release `TheST.Machine.dll` / `validation-harness.dll` carry no `Digest` symbol or `ASSERTION` text |

**The sharpest proof** is the chained image sha256: two `rebuild` runs — the packed `RICK.DAT`
project and the `RICK.PRG` project (which replaces both `RICK.PRG` and `AUTO/RICK.PRG`) — rewrite
the whole volume through `VolumeWriter` on each file's own cluster chain and re-encode it with
`StWriter`, and the written `.st` is byte-identical to the owner's image (`05a43357…f580`), with
`RUN.S` never touched and read back equal at each step. `check-rebuild` grades the mechanism on
literal fixtures (a fragmented chain written where the FAT says, the untouched neighbours, the
tail sentinel, the boot sector/FAT/root untouched, every refusal leaving the image unmodified).

## What was new, and what was corrected

- **The stored `FAT12` note "`Volume` is read-only" is now false**: `Volume` gained three
  read-only accessors (`LogicalImage` — the same backing array, `ClusterBytes`, `ClusterOffset`,
  the reader's own formula made public) and `VolumeWriter.ReplaceFile` is its inverse for one
  same-size file (a fragmented chain is written in chain order; only the directory entry's
  declared Size bytes are written, the last partial cluster's tail keeps the volume's bytes; the
  plan is validated before a byte moves).
- **`StWriter` is `StReader`'s inverse**: a `.st` carries no geometry, so `Encode` validates the
  length against the geometry table `DiskImageLoader.LookupSize` (the reader's own table) and
  returns the logical bytes verbatim; 368 639 bytes is refused by name.
- **`rebuild`'s mapping rule (the sitting's design)**: every volume entry whose 8.3 name equals
  the project's source name from its `project.json` (`prg.name`/`rom.name`, case-insensitive, any
  directory) — so the `RICK.PRG` project replaces `RICK.PRG` *and* `AUTO/RICK.PRG` — or exactly
  one entry with `--path <volume path>`. Untouched files are read back and reported `preserved`.
  `--write <out.st>` is the image destination (`--out` stays the CLI payload, like every verb);
  `ok:true` means the rebuild ran, `equal` says whether the bytes and the image equal the
  originals, exit 1 when `equal:false` (mirrors `compile --verify`).
- **A size change is refused by name** (the brief left it to this sitting): growing or shrinking a
  file needs cluster allocation, a rewritten FAT and directory entry; the witness's files
  round-trip to the same size, so the writer stays one mechanism.
- **The rebuilt image boots as the original does** (the S5 boot witness row): `probe` pc `e13ca2`,
  12 410 921 instructions; `boot` machine counters identical and `frames_to_desktop=never` — the
  title waits for a key at the cracktro (S4), so "same boot/probe witness" is the same wait, not
  a desktop.

## What was filed and where the campaign stands

- **#496** — `Rick Dangerous sitting 6 (S6): the guide — the mechanics document cited into the
  reversible C`: filed and claimed; brief `docs/handoffs/the-st-496-rick-dangerous-s6.md`.
- `the-st-478-rick-dangerous-s5.md` rewritten as the closing state of S5;
  `the-st-477-rick-dangerous.md` updated to closing state through S5 (next #496, residue list
  trimmed).
- **Skill** (`.hermes/skills/the-st-game-revival/`, mirrored to the profile copy): `SKILL.md`
  (S5 paragraph; the two-copies rule and the `StopWhen` trap the profile copy already carried;
  steps 10–12 rewritten; new trap rows), `references/process.md` §4.4 (the rebuild's commands and
  readings; §5's rebuild bullet rewritten), `references/formats.md` §7 (the FAT12 writer and `.st`
  encoder facts), `references/witnesses.md` (the S5 table, `c068f707`), `references/tooling-gaps.md`
  (the three #478 rows marked landed, workarounds updated).
- **Repository docs**: `design/game-revival.md` — header (S5), §2 rows 10–12 (landed), §3 map (S5
  landed, S6 #496 brief named), §4.6 the rebuild, §5 register, §6 formats (the rebuild), §7 reading
  list. `design/analysis-toolchain.md` — §4.2 `Volume` row (writer beside it), §7.1 `rebuild` verb
  row, §9 `check-rebuild` row.

## State left on (for the next sitting)

- `origin/main` after the merge = the S5 merge commit; the code tree is `b169eac5`'s plus this
  docs commit. Next brief: `docs/handoffs/the-st-496-rick-dangerous-s6.md` (#496, the guide).
- Project: `/opt/data/the-st-analysis/rick-dangerous/` — `analysis/s5-rebuild.md`,
  `analysis/s5-*.json`, `work/rebuild/{step1.st,step2.st,probe-orig,probe-rebuilt,boot-orig,boot-rebuilt}`.
  Both projects' `./verify` `equal: true`; the rebuilt image is byte-identical to the owner's.

## Unresolved (recorded, not papered over)

1. `rebuild` writes `.st` only: `MsaWriter`/`StxWriter` exist but the verb does not dispatch on
   the input container; an `.msa`/`.stx` input would be read as a volume and re-encoded as `.st`.
2. A size-changing replace (grow/shrink) is refused by name, not implemented — no ticket filed
   (not on the S5 witness path; S2's `RICK.DAT` project carries the packed payload as data).
3. The guide (S6) still has the S4 unresolved live behaviours to settle or record: `Esc` during a
   fall, the movement after the second `P`, `enter_high_score` and the level-list branches
   (static-only), the store misnomer `level_complete_flag` for `0x3C33A`.

## Traps that were real

1. **A directory matched the source name in a naive flatten.** The first run refused with
   `'AUTO' is a directory`: walking every entry of the tree to collect `preserved` files must skip
   directories (`Volume.ReadFile` refuses them by design) — filter `IsDirectory` both when
   matching targets and when reading the preserved set.
2. **`rebuild`'s `--out` is not the image.** The generic `--out` pre-parse takes the payload file
   for every verb but `extract`; the rebuilt image needs `--write` (the `assets sndh` / `assets
   screen` convention), or the JSON envelope lands in the image path.
3. **The `RICK.PRG` project maps to two entries.** `RICK.PRG` and `AUTO/RICK.PRG` are the same
   198 bytes on the volume; the name rule replaces both in one run and the envelope lists both
   (`AUTO/RICK.PRG`, `RICK.PRG`) — replacing one only would leave the other stale and still
   bootable (TOS runs `AUTO/RICK.PRG`).
4. **`boot --floppy` exits 2 on both images.** The title waits at the cracktro (`Crawcin`, pc
   `e13ca2`) and never reaches the desktop — the S4 finding; the identical reading *is* the
   witness, not a failure of the rebuilt image.
