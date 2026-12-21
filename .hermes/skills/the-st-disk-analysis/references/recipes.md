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
analysis-cli disasm work/extracted/GAME.PRG --base 0x1C000 --text
analysis-cli cfg work/extracted/GAME.PRG --base 0x1C000
analysis-cli decompile work/extracted/GAME.PRG --base 0x1C000 --out work/GAME.project.json
analysis-cli compile --verify work/GAME.project.json
```

- `--base` is the address of the PRG's first byte; the entry is `base + 28`. For a program loaded
  by GEMDOS the TEXT sits at the process's text base (`base page + $100`).
- `decompile` answers `manifest` (original bytes, header, relocations), `declarations`,
  `statements`, `census` (tier-1/tier-2 counts per family).

## 4. The session store

```sh
analysis-cli session disks/<image> --store store            # show (present: false when none)
analysis-cli session disks/<image> --store store --lint     # exit 1 while a name has no evidence
analysis-cli session disks/<image> --store store --merge other.json
```

Write the document at `store/analyses/<id>.json` (schema `the-st/analysis/1`; `<id>` is printed in
the answer's `image.id`), then lint it.

## 5. The decompiled project — `init`, edit, `verify`

```sh
analysis-cli init work/project --prg work/extracted/GAME.PRG --base 0x1C000 --disks disks/<image>
cd work/project && ANALYSIS_CLI=/path/to/analysis-cli ./verify
```

`init` writes `disks/`, `project.json` (PRG hash, base, manifest), `decl/machine.h`,
`decl/declarations.c`, `src/statements.c`, `assets/`, `analysis/`, `skills/the-st-disk-analysis/`
and the `verify` script, and reports the initial `verify.equal`. It refuses a directory that
already holds a `project.json`.

Then, for every naming/retyping pass: edit `decl/declarations.c` (data, structs) and
`src/statements.c` (functions, labels), run `./verify`. A failure names the statement's address,
its line, and the expected and actual words.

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
analysis-cli assets sndh   work/tune.sndh --write assets/tune.sndh
analysis-cli assets rsc    work/GAME.RSC
```

- `--png <path>` is the PNG file to write; `--png-roundtrip` asserts binary → PNG → binary is
  identical and reports the PNG's signature, sha256, geometry and palette count; the PNG's `tEXt`
  carries the first word, palette and geometry (`the-st-asset/1`). `--write <path>` is the sndh
  verb's write-out, not the screen's.
- The palette words are the ST `$0RGB` latch words; the machine paints `Rotate(latch) & $0FFF`.

## 7. Inputs — `keys`

```sh
analysis-cli keys roms/emutos-1.4/etos256uk.img --frames 900 --type rick --type-frame 650 --image etos256uk.img
```

The typed keys only reach TOS's console after its desktop is up (~frame 600+), so set `--type-frame`
after that and `--frames` past it; `--image <name>` chooses the layout the ROM's key table resolves
through.

The answer carries the keyboard ACIA ledger (each byte's instant and the handler PC that read it),
the installed vectors and the injection rows that were typed through the image's own key table.

## 8. The report

`analysis/` gets: the phase map (from `run`), the survey facts, the program's census, the names and
their evidence (from the store), the asset round-trips, the key map and the final `verify.equal`.
Name the image by its hash or file name; never copy it into the-st.
