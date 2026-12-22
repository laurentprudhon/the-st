# #490 — analysis-cli: inject raw IKBD traffic on a floppy boot and log the ACIA ledger (the S4 input instrument)

**Brief written 2026-12-22 on `origin/main` `31c86a3a`** (sources identical to `df9abb78`, the #501
merge; readings taken on that tree). Ticket #490, filed by the S4 sitting
(`docs/handoffs/the-st-488-after-s4-inputs.md`; measurements
`/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md`). **This file is the whole program
for #490** — the owner asked for it directly on 2026-12-22. Sibling briefs filed the same day:
`the-st-485-487-asset-decoders.md`, `the-st-479-depack.md`, `the-st-450-451-sound-records.md`;
#492's remaining sections are with its own session.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-490; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 490-input-inject /opt/data/the-st-wt/490-input-inject origin/main
cd /opt/data/the-st-wt/490-input-inject
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-input-map check-assets check-rebuild check-volume check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^\s+ok\s')"
done
bash scripts/check-layers.sh | tail -1
```

Expected readings (re-taken on `df9abb78`, 2026-12-22; the two builds and the harness project's own
build print `0 Warning(s), 0 Error(s)`):

```
check-input-map    PASS — 26 ok
check-assets       PASS — 54 ok
check-rebuild      PASS — 39 ok
check-volume       PASS — 64 ok
check-probe        PASS — 42 ok
check-trace-diff   PASS — 18 ok
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host — 16 ok
```

## 1. What the tree hands you (on `df9abb78`)

| the ticket's claim | the tree today |
|---|---|
| `keys <rom>` boots a ROM only — no `--floppy`, no injection | `Cli.Run` dispatches `"keys" => KeysVerb` (`src/TheST.Emulator/Analysis/Cli.cs:58`); `KeysVerb` (`Analysis/Inputs/KeysCli.cs:17`) accepts only `--frames`, `--type`, `--type-frame`, `--layouts`, `--layout`, `--image` (`:27-41`), builds `new Machine(Monitor.Colour)` + `LoadRom` (`:104-105`) and never mounts a disk. The verb's positional is the ROM image (`:21-22`) |
| `probe --rom … --floppy …` has no injection | `ProbeUsage` (`Analysis/ProbeCommand.cs:18-24`): `--rom --floppy --insert-at --frames --dir --frames-csv --ram-at --ram-hit --peek --call-* --trace --no-digest --picture-at --fdc-log --read-watch --write-watch --watch-from --watch-to` — no injection. `ReplayProbe` mounts a disk at `_machine.Disk.Drive(0).Insert(mounted.Media, 0)` (`Debugger/ReplayProbe.cs:213`), which is the mount call a `--floppy` reuses |
| raw input paths exist | `Controllers.Press(byte make, long instant)` / `Release` (`src/TheST.Machine/Chips/Controllers.cs:510,513`), `Stick(int port, bool up, bool down, bool left, bool right, bool trigger, long instant)` (`:580`); `KeyInjection.Post` / `Type` / `Scancode` (`Analysis/Inputs/InputMap.cs:211,236,253`); `MachineDebugger.RunTo(long)` (`Debugger/MachineDebugger.cs:113`) and `debugger.Input.Ledger` (`InputView.cs:48,86`) |
| the ledger and JSON shape exist | `InputKeyMap.FromLedger` (`InputMap.cs:83`); `KeysVerb` writes `ledger.bytes[{receivedAt,value,readAt,readingPc}]`, `ledger.reads[{at,pc,value}]`, `ledger.vectors[{at,address,value,pc,bytes}]`, `map.{bytes,handlers[{pc,bytes,firstAt,lastAt,values}],vectors}`, `injected[]` (`KeysCli.cs:141-230`); one JSON object, exit 0/1, stable keys, no host paths |
| a literal handler witness already exists | `CheckInputMap.cs` §3 `TheLiteralHandlerWitness` (`tools/validation-harness/CheckInputMap.cs:218-470`): `InputBench` bare machine, handler at `$3000` polls `$FFFC02`, stores the byte at `$400`, one make/break through `KeyInjection.Post`, state and reading-PC asserted, uninjected control frame compared; §4 is TOS's own handler on EmuTOS; §5 the `keys` CLI on a literal ROM. `check-input-map` **26 ok** |
| harness plumbing | `tools/validation-harness/Program.cs:135` `case "check-input-map"`; `scripts/validate.sh:559-564` runs it, counts `grep -c '^  ok  '` |

What does **not** exist: a CLI verb or option that mounts a floppy *and* injects raw scancode/stick
events; any JSON row for a raw injection schedule; a harness check for a floppy-boot injection; and
the in-tree home of the S4 title measurements (S4 used a scratch driver outside the tree,
`/opt/data/the-st-analysis/rick-dangerous/work/s4-injector/`).

## 2. The ticket's asks, in the order to take them

**A1 — the CLI verb/option.** Extend `keys` (preferred: one verb, one ledger shape) with:

- `--floppy <image>`: mount the image in drive 0 exactly as `ReplayProbe` does
  (`DiskImageLoader.Open(path).Media` → `machine.Disk.Drive(0).Insert(media, 0)`), before `Start()`.
  Both keys and floppy together: the ROM positional stays the TOS image.
- a raw schedule, repeatable in argument order: `--scancode MAKE:DOWN:UP` (make byte `0x00..0x7F`;
  matrix cell via `Controllers.Press(make, downInstant)` / `Release(make, upInstant)`) and
  `--stick PORT:LEVELS:DOWN:UP` (port 0 or 1; `LEVELS` the record byte `0x00..0xFF`, bit 0 up, bit 1
  down, bit 2 left, bit 3 right, bit 7 trigger — `Controllers.cs` `Up 0x01, Down 0x02, Left 0x04,
  Right 0x08, Trigger 0x80`; down = those booleans at `DOWN*Ticks.Frame`, release = all false at
  `UP*Ticks.Frame`, via `Controllers.Stick`). Reject a frame outside `[0, frames)`, `DOWN >= UP`, a
  make above `0x7F`, a port outside 0..1, and a malformed triple by name.
- the output is the existing `keys` envelope plus `injected[]` rows that name the raw schedule
  (`kind` `"scancode"`/`"stick"`, the byte/levels, `port` for a stick, `downFrame`, `upFrame`); keep
  `frames`, `frameTicks`, `reached`, `ledger`, `map` unchanged in shape; keep `--out` the payload
  file (small envelope on stdout) and the payload byte-stable across two runs and free of host
  paths. `--type` stays the character path (a resolved key, not a raw scancode).

**A2 — the witness.** Preferred: a new `check-input-inject` (its own `Program.cs` case after
`check-input-map` and its own `validate.sh` row with the check's own `ok` prefix and the count from
the run), *or* a clearly named new section of `check-input-map` if the fixture is shared. Literal
fixtures only (no owner disk):

1. a bare-machine handler (the `InputBench` pattern, code at `$3000`, ACIA divisor `$96` at
   `$FFFC00`, vector `$118` installed) which polls `$FFFC02` and stores the byte; inject one scancode
   make/break and one port-1 stick `$80` trigger + release through the new raw path; assert the
   ledger bytes (`$FF` header, `$80` record; the make and its break), that each read is attributed to
   the polling PC inside the handler range, and that the state byte changed while the uninjected
   control run is untouched;
2. a CLI leg: a literal ROM fixture (as `CheckInputMap.BuildCliRom` builds) plus a literal disk
   fixture (the `CheckRebuild.BuildDisk` 368 640-byte FAT12 builder or the harness `make-disk`
   layout, with a short 68000 boot program that polls the ACIA) — `analysis-cli keys <fixture-rom>
   --floppy <fixture.st> --frames N --scancode … --stick … --out …` returns exit 0, the `injected[]`
   rows, `ok:true`, and the ledger's byte attributed to the program's reading PC;
3. prove the new rows can fail (break one expectation, observe FAIL, restore) and quote the count.

**A3 — the docs.** `design/analysis-toolchain.md` §7.1 (the verb row: `keys` options) and §9 (the
check row, with the count from the run); the-st-analysis-toolchain `references/assets-and-inputs.md`
(the input section's CLI paragraph); `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`
row `#490` open → landed when the ticket lands. Do not rewrite the S4 record.

## 3. The bar to reproduce

- **Analysis layer only**: `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; CLI
  references `TheST.Emulator` only; no new package; `net11.0`; `scripts/check-layers.sh` PASS
  (`16 ok`); `TheST.sln` Debug and Release `0 Warning(s), 0 Error(s)` and the harness project's own
  build `0 Error(s)`.
- `check-input-map` **26 ok** unchanged (or its new count quoted from the run if you extend it), the
  new check green with its own printed count, and the four readings of §0 unchanged.
- `scripts/validate.sh` **PASS** with a stamp on the clean committed tree, its own
  `TMPDIR=/opt/data/cache/scratch-490`, no sibling harness; the machine readings and folds unmoved,
  **no bless owed** (analysis only).
- The ticket's own acceptance: the title witness table in #490's body — the instrument must be able
  to reproduce it on the owner's `.st` (outside the tree): `0x14/0x94` → `0xE00DC0`; `0x39/0xB9` →
  `0x03AE68`; stick port 1 `$80`/`$08` → `0x03AEBE`; stick port 0 `$08` → `0x03AEA2`. Take that
  run on the external image (if available) and put its reading in the after-record; it is not a
  committed fixture.

## 4. Traps

1. **`KeyResolver` is the character path, not the scancode path.** `KeyInjection.Resolve` maps a
   character to one key position and is the way `--type`/`boot --type` inject; a raw scancode uses
   `Controllers.Press/Release` (or `KeyInjection.Scancode`, which is just that pair) and a stick
   uses `Controllers.Stick` with its five booleans. Do not infer a scancode from a character.
2. **Stick records are change-only and queued.** `Controllers.Stick` builds the record
   `(stick & 0x0F) | (trigger ? 0x80 : 0)` (`Controllers.cs`), queued on the next column pass and
   only when the level changed; the IKBD sends a `$FF` (port 1) or `$FE` (port 0) header byte and
   then the record. Inject a change (`$80` trigger, then release) and expect the header + record;
   port 0 reports only while the mouse is off (`ikbd_init` sends `$12`); a repeated identical level
   is no record at all.
3. **`readingPc` is the prefetch address at the read boundary, not the instruction start.**
   `0x3AE68` for the read at `0x3AE60`; `0x3AEBE` for `0x3AEB6`; `0x3AEA2` for `0x3AE9A` — assert the
   handler's range or a known resolved PC, never the instruction's first byte.
4. **Bare-machine fixtures need the ACIA programmed.** Write `$96` to `$FFFC00` before any byte can
   land (`Acia6850.Receive` drops while unprogrammed), place fixture code at `$3000` (clear of the
   `$118` cell it installs), and compare the injected run with an uninjected control run up to the
   injection instant (the `InputBench` pattern).
5. **`--type` is gated on the desktop in `boot`.** On this title `frames_to_desktop=never`,
   `type_frame=never`, `type_bytes=0` (`#488` record). Do not call `boot --type` or wait for a
   desktop to decide when the injection lands — the raw schedule is frame-indexed on the machine's
   `Ticks.Frame` clock.
6. **`--out` is the payload file.** The generic pre-parse consumes `--out` for every verb except
   `extract` (`Cli.cs:28-43`); the verb prints the small `{ok,verb,outBytes}` envelope and writes the
   payload to the file. Keep that, and keep the payload deterministic (two runs byte-identical) with
   no absolute host paths.
7. **Harness count prefix.** `check-input-map` prints `  ok  ` (two spaces) and `validate.sh` counts
   `grep -c '^  ok  '` (`scripts/validate.sh:561`). A new check must use the same `Check` style and
   its own `validate.sh` row after `check-input-map`; take the count from the check's own run after
   its last edit (`grep -cE '^  ok  '` on the log).
8. **The two inputs are different storage.** A scancode lands at body `0x3AE18` via the game's
   `ikbd_isr` read at `0x3AE60`; the port-1 stick record lands at `0x3AE17` via the read at
   `0x3AEB6`; port-0 at `0x3AE16` via `0x3AE9A`. A fixture should assert bytes in the ledger, not
   assume one storage word for both.
9. **The owner's image stays outside the tree.** Fixtures are literals built in C#; the title's
   `.st` and the scratch driver are for the external acceptance run and the after-record only.

## 5. Reading list

- Ticket **#490** (body carries the measured witness table and the "facts to keep straight").
- `docs/handoffs/the-st-488-after-s4-inputs.md`; `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md`,
  `analysis/s4-keys-title.json`, `work/s4-injector/` (the measurement, not the instrument).
- `design/analysis-toolchain.md` §3.2 (Controllers rows), §6 (Inputs), §7.1 (verbs), §9 (checks).
- `src/TheST.Emulator/Analysis/Inputs/{KeysCli.cs,InputMap.cs}`,
  `Analysis/ProbeCommand.cs`, `Debugger/{ReplayProbe.cs,MachineDebugger.cs,InputView.cs}`,
  `src/TheST.Machine/Chips/Controllers.cs` (`Press`/`Release`/`Stick`, the stick records),
  `tools/validation-harness/CheckInputMap.cs`.
- `the-st-analysis-toolchain` → `references/assets-and-inputs.md` (input map, envelope, check rows);
  `.hermes/skills/the-st-game-revival/references/{formats.md §5.6,tooling-gaps.md}`.
