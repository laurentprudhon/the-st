# Recipes — the commands per step, and the reading order

## Reading order before you touch anything

1. `design/analysis-toolchain.md` §5 (the reversible C), §7 (the kit and the process), §4.3 (the store).
2. `research/st-disk-image-analysis.md` §4 (the loading path), §5 (bytes to routines), §5.6 (naming).
3. The listing of the entry function (`disasm`), then `decompile` for the placed functions (take the
   function list from `decompile`: `cfg` also seeds a function from every relocated pointer, so it can
   list data as code), then `cfg` for blocks and coverage.

## 1. Survey and extract

```sh
analysis-cli survey disks/<image>            # format, geometry, BPB, boot checksum, entropy by track
analysis-cli files  disks/<image>            # the tree, with chains and diagnostics
analysis-cli extract disks/<image> --file all --out work/extracted
analysis-cli extract disks/<image> --file AUTO/GAME.PRG --out work/extracted
```

Read the entropy list first: a high-entropy band is packed data or a loader; a clean `$1234` boot
sector means the boot sector itself is the first program.

## 2. Loading phases — `run`

```sh
analysis-cli run disks/<image> --frames 800
analysis-cli run disks/<image> --frames 300 --break time:2000000 --dump 0x400:64
analysis-cli run disks/<image> --rom roms/emutos-1.4/etos256uk.img --until 4000000
```

- `--break` takes the seam's closed set: `time:<instant>`, `chip:<i>:<n>`, `pc:<addr>`,
  `mem:<addr>`, `record:<wire>` (a wire or channel name, e.g. `record:FDC command`).
- The answer's `phases` is the loading-phase map: `pc` (the handler that issued the read), `drive`,
  `dmaStart`/`dmaEnd`, `tracks`/`sides`/`sectors`, `firstInstant`/`lastInstant`, `reads`. Read it as
  the study's §4.3 table: who ran, which sectors, where they landed, what ran next.
- `sectorReads` is the raw ledger size; `video.screenBase`, `video.mode`, `video.palette` are the
  screen facts at the stop; `dumps` are taken at the stop (the break, or the end of the run).
- Use the Release build of `analysis-cli` for `run` and `keys`: a 1 600-frame boot is ~12 s in Release
  against a minute-plus in Debug. The desktop is up around frame 600 and a program's screen may paint
  only several hundred frames later — run at least ~1 600 frames before judging a dump blank.

## 3. The program

```sh
analysis-cli prg work/extracted/GAME.PRG                 # verdict, header, fixups, symbols
analysis-cli depack work/extracted/RICK.DAT --out work/RICK.unpacked   # a packed file, the tree's depacker (#479)
analysis-cli disasm work/extracted/GAME.PRG --base 0x1C000 --text
analysis-cli cfg work/extracted/GAME.PRG --base 0x1C000
analysis-cli decompile work/extracted/GAME.PRG --base 0x1C000 --out work/GAME.project.json
analysis-cli decompile work/unpacked/body.bin --base 0x00CB04 --symbols work/body-seeds.sym --out work/body.json
analysis-cli compile --verify work/project       # a project directory
```

- `--base` is the address of the PRG's first byte; the entry is `base + 28`. For a program loaded
  by GEMDOS the TEXT sits at the process's text base (`base page + $100`). A raw image needs
  `--rom <file> --base <addr>`; `--symbols <sym>` seeds code entry points (`T` lines).
- `decompile` emits **v2** (typed heads with `uses(...)`, placed declarations, sugars;
  `--no-sugars` drops the sugars; the legacy emitter and `--notation old` are retired, #669) and
  answers `manifest`
  (original bytes, header, relocations), `declarations`, `statements`, `census`.

## 4. The session store

```sh
analysis-cli session disks/<image> --store store            # show/resolve (present: false when none)
analysis-cli session disks/<image> --store store --merge other.json
analysis-cli session --store store --lint                    # whole store; exit 1 while a name is flagged
analysis-cli session disks/<image> --store store --derive work/unpacked/body.bin work/rick-unpacked.prg
```

Write the document at `store/analyses/<id>.json` (schema `the-st/analysis/1`; `<id>` is printed in
the answer's `image.id`), then lint it on a copy that holds only the analysis documents (a stray
`.show.json` in another subdirectory breaks the store lint). `--derive` records an image derived
from the session's image so that a project built on a body or a PRG resolves its store rows back
to the disk's document (#606); a rename/retype/`--store` run that creates
`analyses/<projectId>.json` means the derived claim was missing.

## 5. The decompiled project — `init`, edit, `verify`

```sh
analysis-cli init work/project --prg work/extracted/GAME.PRG --base 0x1C000 --disks disks/<image>
analysis-cli init work/body --rom work/unpacked/body.bin --base 0x00CB04 --symbols work/body-seeds.sym
cd work/project && ANALYSIS_CLI=/path/to/analysis-cli ./verify
```

`init` writes `disks/`, `project.json` (hash, base, manifest, notation), `decl/declarations.c`
(the machine's objects, enums, structs, placed declarations), `src/statements.c`, `assets/`,
`analysis/`, `skills/the-st-disk-analysis/` and the `verify` script, and reports the initial
`verify.equal`. It refuses a directory that already holds a `project.json`.

Then, for every naming/retyping pass: edit `decl/declarations.c` (data, structs) and
`src/statements.c` (functions, labels, locals), run `./verify`. A failure names the statement's
address, its line, and the expected and actual words. The deterministic passes write both the C
and the store row:

```sh
analysis-cli rename work/project old_name new_name [--scope <StructName>] [--store store --evidence "…"]
analysis-cli retype work/project --address 0x3C2EE --name Entity --struct Entity --count 1 [--store store --evidence "…"]
scripts/apply-v2-edits.py work/project spec.json      # function-scoped text edits, verify, revert on failure
```

`scripts/apply-v2-edits.py` (in the repo's `scripts/` and in the toolchain skill's `scripts/`) is the
scratch probe for a class of hand edits: copy the project, apply one candidate spelling, run
`compile --verify`, print EQUAL or the refusal, restore on failure. Use it to find the accepted
form before touching the worktree.

## 6. Assets

```sh
# the screen, from a run's dump: dump 0x<videoBase>:32000 at the end of a run
analysis-cli run disks/<image> --frames 800 --dump 0x18400:32000 --out work/run.json
python3 - <<'EOF'   # the dump's bytes -> a raw file (the JSON envelope keeps it hex)
...
EOF
analysis-cli assets screen work/screen.bin --width 320 --height 200 --planes 4 \
  --palette 0000,0777,... --png assets/screen.png --png-roundtrip
analysis-cli assets sprite work/sprites.bin --width 16 --height 16 --count 8 --offset 0 --png assets/sprite.png
analysis-cli assets tile   work/tiles.bin --width 16 --height 16 --planes 4 --count 8
analysis-cli assets map    work/level_data.bin --tileset 0x0 --tile-bytes 32 --map 0x1000 --cols 20 --rows 20 --png assets/map.png --png-roundtrip
analysis-cli assets sndh   work/tune.sndh --write assets/tune.sndh
analysis-cli assets sndh decode work/sound_engine.bin [--song n] [--frames 16]   # the tracker's tables/bookings/writes
analysis-cli assets rsc    work/GAME.RSC
```

- `--png <path>` is the PNG file to write; `--png-roundtrip` asserts binary → PNG → binary is
  identical and reports the PNG's signature, sha256, geometry and palette count; the PNG's `tEXt`
  carries the first word, palette and geometry (`the-st-asset/1`). `--write <path>` is the sndh
  verb's write-out, not the screen's. `assets sndh decode` wants the raw driver (8 070 B), not the
  SNDH wrapper.
- The palette words are the ST `$0RGB` latch words; the machine paints `Rotate(latch) & $0FFF`.
- The measured layouts of the four plane decoders (font, tilesets, masked sprites, level maps) are
  `the-st-analysis-toolchain/references/assets-and-inputs.md`.

## 7. Inputs — `keys`

```sh
analysis-cli keys roms/emutos-1.4/etos256uk.img --frames 900 --type rick --type-frame 650 --image etos256uk.img
analysis-cli keys roms/emutos-1.4/etos256uk.img --floppy disks/<image> --frames 2400 \
  --scancode 14:1300:1302 --stick 1:80:1700:1701 --peek 1399:3AE16:4 --expect 3C33A:FF:1 --stop-when 3C33C:FF:3
```

The typed keys only reach TOS's console after its desktop is up (~frame 600+), so set `--type-frame`
after that and `--frames` past it; `--image <name>` chooses the layout the ROM's key table resolves
through. With `--floppy` the raw schedule posts scancodes (`MAKE:DOWN:UP`) and stick records
(`PORT:LEVELS:DOWN:UP`) on the frame clock (#490), and `--expect`/`--stop-when`/`--stop-when-pc`/
`--peek`/`--peek-diff` watch the frame boundary (#519).

The answer carries the keyboard ACIA ledger (each byte's instant and the handler PC that read it),
the installed vectors and the injection rows.

## 8. Witnesses — the other readings

```sh
analysis-cli probe roms/emutos-1.4/etos256uk.img --floppy disks/<image> --frames 1400 --peek 1399:3AE16:4
analysis-cli sound-record --rom roms/emutos-1.4/etos256uk.img --floppy disks/<image> \
  --frames 1400 --from-frame 1200 --rate 44100 --wav work/rec.wav --log work/rec.json
analysis-cli trace-diff <replay.json> <run.json>        # with trace-spans / ram-diff beside it
analysis-cli rebuild work/project --image disks/<image> --write work/rebuilt.st
```

`probe` runs the machine without the analysis envelope and answers the final PC, instruction count
and the peeks; `sound-record` resamples the PSG blocks to a WAV; `rebuild` writes a project's bytes
back into a copy of the owner's image (`ok:true, equal:true` when the rebuilt image hashes equal).

## 9. The report and the guide

`analysis/` gets: the phase map (from `run`), the survey facts, the program's census, the names and
their evidence (from the store), the asset round-trips, the key map and the final `verify.equal`.
Name the image by its hash or file name; never copy it into the-st. A guide's citations are graded
with `analysis-cli check-citations <guide-dir> --project <p>… --store <analysis.json>` and one
function's block is quoted with `analysis-cli excerpt <project> <function>` (both #517); the guide
builder is #565 (not in the tree yet).
