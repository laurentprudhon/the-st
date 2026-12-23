# #519 — inject runs: the schedule's conditions, the peek diff and the reached report

**Brief written 2026-12-23 on `origin/main` `2c51417c`** (the readings in §0 were re-taken on that
tree in a throwaway worktree and the block was run end to end before this file landed). Ticket
**#519**, filed 2026-12-22 from the #505 sittings (body quoted in §1). **This file is the whole
program for #519** and absorbs A2 of `the-st-517-519-verification-instruments.md` (that brief is
rewritten as #517's closing state and names this file; #517 landed as `e99e731f`,
`check-citations` 15 `  ok  `). **#519 rides on #490's instrument**: `keys --floppy` and the raw
IKBD schedule (`--scancode`, `--stick`), `RawInjection`, and `check-input-inject` (23 `  ok  `)
were executed on branch `490-input-inject` (commits `c327f5b4`…`8a685097`, PR #533) and were **not
on `main` at writing** (`check-input-inject` is absent there). If `main` does not carry them when
the session starts, land #490 first per its closing brief `the-st-490-input-inject.md` (its record
`the-st-490-after-input-inject.md`), then take the clauses below on the same verb; keep the two
tickets' commits, witnesses and close comments apart.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-519; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 519-inject-run-conditions /opt/data/the-st-wt/519-inject-run-conditions origin/main
cd /opt/data/the-st-wt/519-inject-run-conditions
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-input-map check-input-inject check-reversec check-probe check-st-calls check-assets check-citations check-sound-record; do
  printf '%-20s %s ok\n' "$c" "$($H $c 2>&1 | grep -cE '^\s+ok\s')"
done
bash scripts/check-layers.sh | tail -1
```

Expected readings on `2c51417c` (the three builds print `0 Warning(s), 0 Error(s)`; the harness
project's own build prints `0 Error(s)`):

```
check-input-map      26 ok      check-reversec      102 ok
check-probe          42 ok      check-st-calls       48 ok
check-assets         92 ok      check-citations      15 ok
check-sound-record   33 ok
check-input-inject   0 ok       <- absent on main; 23 ok once #490 lands (its brief)
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host   (16 ok)
```

The checks print counts on their `  ok  ` rows (two spaces); `validate.sh` counts each check with
the check's own prefix. The owner's image, the scratch injector and the S4 measurements live outside
the tree (`/opt/data/the-st-analysis/rick-dangerous/`); fixtures in the tree are literals only.

## 1. What the tree hands you (on `2c51417c`)

The ticket's ask, verbatim from #519's body:

> - A **condition** on the schedule: `{expect: {addr, mask, value}}` / `{stop_when: …}` /
>   `{stop_when_pc_in: [lo, hi]}` — the run stops at the first frame it holds and reports
>   `reached: frame N`, the peek values and the ledger tail; a condition never reached fails loudly
>   (`reached: false`, exit 1) instead of finishing silently.
> - A **`peek-diff`** output mode: only the changes of the watched words — `frame, address, old → new`.
> - A **`reached` summary**: the frame at which a caller-named "in play" condition first held, so a
>   script says for itself whether it ever got past the title/briefing.

| the ticket's claim | the tree today |
|---|---|
| the instrument is #490's | on `main`: `KeysVerb` (`src/TheST.Emulator/Analysis/Inputs/KeysCli.cs:17`) accepts only `--frames`, `--type`, `--type-frame`, `--layouts`, `--layout`, `--image` (`:27-41`), mounts a ROM only (`:104-105`), and its envelope is `ok, verb, frames, frameTicks, reached, ledger{bytes,reads,vectors}, map{bytes,handlers,vectors}, injected[]` (`:143-251`). On branch `490-input-inject` (PR #533) the same verb adds `--floppy <image>`, `--scancode MAKE:DOWN:UP`, `--stick PORT:LEVELS:DOWN:UP`, `RawInjection` (`Analysis/Inputs/InputSchedule.cs`) and raw `injected[]` rows `{kind, make|port+levels, downFrame, upFrame}`; `check-input-inject` **23 `  ok  `** |
| what a peek looks like today | `probe --peek FRAME:ADDR:LEN` (repeatable, `ProbeCommand.cs:105-122`) writes text lines `peek@<frame> <addr:x6>: <HEX>` to `peek.txt` (`:282`); the probe payload is `ok, verb, frames, pc, instructions, machineTime, callHits, traceLines` (`:310-316`); the probe has no injection. `keys` has no `--peek` at all yet |
| nothing stops or reports | `grep -rn 'stop-when\|peek-diff\|expect' src/TheST.Emulator/Analysis tools/validation-harness/Program.cs` finds no condition, no diff mode, no reached summary; every run goes to `--frames` |
| **the name `reached` is taken** | `keys`' envelope already carries `reached` = the **number** `machine.Engine.MachineTime` (`KeysCli.cs:148`, still at `:205` on `490-input-inject`), and `check-input-map` reads it as `GetInt64()` (`CheckInputMap.cs:623`); `probe` calls its instant `machineTime` (`ProbeCommand.cs:314`). A second top-level `reached` would be a duplicate JSON key. **Ruling fixed here**: the numeric `reached` keeps its shape and value (the machine instant at stop or end); the condition summary is a new top-level object **`stop`** (shape in §2 A1) — no rename, `check-input-map` stays untouched |
| a frame is `Ticks.Frame` | frame `f` opens at `f × Ticks.Frame` (641 024 ticks, 50 frames a second) — the clock the schedule (#490) and the conditions both use; `debugger.RunTo(frame * Ticks.Frame)` is the boundary |

What does **not** exist on `main`: any condition, any diff mode, any `stop`/`reached` summary, and
`keys --peek`. The scratch driver outside the tree
(`/opt/data/the-st-analysis/rick-dangerous/work/s4-injector/`) has `sites` (read-site counters),
`peeks` and a per-frame log; it stays outside.

## 2. The ticket's asks, in the order to take them

**A1 — the conditions, the peeks and the `stop` summary on `keys`.**

1. **Options** (names fixed by this brief; hex fields accept `0x…`/`$…`/bare, frames decimal, as
   `--scancode`/`--stick` do):
   - `--expect ADDR:MASK:VALUE` (repeatable) — a condition that **must** hold. `ADDR` an even
     16-bit word address; `MASK`, `VALUE` 16-bit (`0..0xFFFF`). Holds when
     `(PeekWord(ADDR) & MASK) == (VALUE & MASK)`.
   - `--stop-when ADDR:MASK:VALUE` (repeatable) — same grammar; ends the run without failing.
   - `--stop-when-pc LO:HI` (repeatable) — holds when the CPU's PC at the frame boundary is in
     `[LO, HI]` (24-bit addresses, inclusive).
   - `--peek FRAME:ADDR:LEN` (repeatable, the probe's own form) — record `LEN` bytes at `ADDR`
     (`1..1048576`) at the boundary of `FRAME`.
   - Refuse by name: a malformed triple, a mask/value past `0xFFFF`, an odd `ADDR`, a `LEN` of 0,
     `--stop-when-pc` with `LO > HI`, a frame outside `[1, frames]`, and `--peek-diff` without
     `--peek`.
2. **Evaluation order, per frame `f` = 1..`frames`**: `debugger.RunTo(f * Ticks.Frame)`; post the
   schedule's events whose `downFrame`/`upFrame` is `f` (as #490 does); answer the `--peek` words
   asked for `f`; then evaluate every condition on the machine's state at that boundary. Stop the
   run at the first boundary any condition holds (no further frames are run, no further injections
   are posted). With no condition the run behaves as #490's verb does today.
3. **The envelope** (the existing keys fields keep their shape: `ok, verb, frames, frameTicks,
   reached` (number = `machine.Engine.MachineTime` at stop or end), `ledger`, `map`, `injected`;
   `--out` stays the payload file, the stdout `{ok, verb, outBytes}` small envelope, byte-stable, no
   host paths):
   - **`stop`** object, always present: `{"reached": bool, "frame": int|null, "kind":
     "expect"|"stop-when"|"stop-when-pc"|null, "condition": "expect 03C33E:FFFF:000A"|null}`.
     `reached` = a condition held and stopped the run; `frame` = that frame; `kind`/`condition` =
     which one, in the payload's own spelling (address lowercase 6 hex, mask/value uppercase 4 hex,
     e.g. `stop-when-pc 0003F968:0003F990`), `null`s when the run simply reached `--frames`.
     When several conditions hold at the same boundary, the first in the option order is named.
   - **`peeks`** array, in option order then frame order: `{"frame": 1700, "address": "03C33E",
     "bytes": "0008"}` (address lowercase 6 hex, bytes uppercase hex).
   - **Exit code**: `ok:false` and exit 1 **iff** at least one `--expect` was given and no
     `--expect` condition ever held (the run ended at `--frames` or at a non-expect stop); otherwise
     `ok:true`, exit 0. A `--stop-when`/`--stop-when-pc` that holds is success (exit 0).
4. **`--peek-diff <path>`**: a text file, one line per change of the `--peek` words, in frame
   order: the first reading of each watched word prints `<frame> <addr:x6> -- -> <value>`, and each
   later line prints `<frame> <addr:x6> <old> -> <new>` when the value changed (values uppercase
   hex, the word as `LEN` bytes); an unchanged word prints nothing after its first line. The file
   ends with `\n`; two runs are byte-identical. It is a file beside the JSON envelope, never lines
   inside it (a `--peek-diff` with no `--peek` is refused).

**A2 — the witness.** Extend `check-input-inject` (once #490 is on `main`) with a section for the
conditions — **literal fixtures only** (the `InputBench` pattern and `CheckInputInject`'s fixture
builder as they stand):

1. A fixture whose guest flips a known word at a known frame from its **own counter** (e.g. a word
   written from a VBL or loop counter the check can read, not a frame number guessed from a
   schedule): `--expect ADDR:FFFF:VALUE` stops at the first boundary the word holds; the check
   asserts `stop.reached`, `stop.frame` equals the guest's own counter's frame, and that the run's
   last machine instant is that frame's boundary; `stop.kind`/`stop.condition` name the clause.
2. `--stop-when` stops with `ok:true`, exit 0, `stop.reached:true`; `--stop-when-pc LO:HI` stops on
   a PC inside the handler range; a condition that never holds → `stop.reached:false`, `ok:false`,
   exit 1; with no condition the run ends at `--frames` with `stop.reached:false, kind:null` and
   exit 0.
3. `--peek` rows in the envelope (`frame/address/bytes`), and `--peek-diff` writing exactly one
   line per change plus the first reading per word; the refusals of A1 §1 by name.
4. Two runs byte-identical (payload, diff file); `--out` writes the payload and prints the small
   envelope; no host path in either. One mutated expectation observed red, restored; quote the
   check's new count (`check-input-inject` 23 → N `  ok  `) from the final run.

If the session instead lands #490 first, its own rows stay as they are; the clauses above are a
separate commit and witness on top.

**A3 — the docs.** `design/analysis-toolchain.md` §7.1 (`keys` row: `--expect`, `--stop-when`,
`--stop-when-pc`, `--peek`, `--peek-diff`, the `stop`/`peeks` fields) and §9 (`check-input-inject`
row with the count from the run); `the-st-analysis-toolchain` →
`references/assets-and-inputs.md` (the input section: the conditions and the diff format);
`.hermes/skills/the-st-game-revival/references/tooling-gaps.md` row `#519` → landed and
`design/game-revival.md` §5's row.

**A4 — external acceptance (not committed).** On the owner's image, rerun the S4 start schedule
through the conditions: `keys <rom> --floppy ... --frames 2400 --scancode 14:1300:1302 --stick
1:80:1700:1703 --stick 1:80:2100:2103 --stick 1:08:2200:2330 --peek ... --expect 03C33E:FFFF:000A
--peek-diff <file>` — `0x3C33E` steps `0x08 → 0x0A → …` from frame 2200 (S4's `player_update`),
so `--expect 03C33E:FFFF:000A` stops at the first frame the player moved; quote `stop.reached`,
`stop.frame`, the `peek-diff` lines and `reached` in the after-record. The image stays under
`/opt/data/the-st-analysis/`.

## 3. The bar to reproduce

- **Analysis only**: `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; no new package;
  `net11.0`; the CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS (16 ok);
  `TheST.sln` Debug and Release `0 Warning(s), 0 Error(s)`; the harness project's own build
  `0 Error(s)`.
- The §0 readings on the tree you cut from: `check-input-map` **26 ok**, `check-reversec` **102**,
  `check-probe` **42**, `check-st-calls` **48**, `check-assets` **92**, `check-citations` **15**,
  `check-sound-record` **33**, **`check-input-inject` 23** once #490 is on `main` (quote from the
  run; your own rows change it). Nothing else moves; one mutated expectation red, restored.
- `scripts/validate.sh` **PASS** with a stamp on the clean committed tree, its own
  `TMPDIR=/opt/data/cache/scratch-519`, no sibling harness; the machine readings and folds unmoved,
  **no bless owed** (analysis only). G8 on a shared box reads the box: quote `pops a frame` beside
  the ms and name what was running.
- The external acceptance run recorded in the after-record (not committed). If the session lands
  #490 to unblock #519, close #490 with its own record, count and comment; #519 closes with its
  own.

## 4. Traps

1. **A condition is read at the frame boundary, after that frame's injections.** A word a guest
   writes during frame `f` may be visible at `f` or `f+1` depending on where the boundary falls:
   assert against the fixture's own counter (a word it writes from its own clock), never against a
   frame number guessed from the schedule.
2. **`reached` is already a number in the `keys` envelope** (`KeysCli.cs:148`, `GetInt64()` in
   `CheckInputMap.cs:623`) — a second top-level `reached` is a duplicate JSON key. The summary is
   the `stop` object (A1 §3); leave `reached` and `check-input-map` untouched.
3. **`probe --peek` is text in `peek.txt`** (`peek@<frame> <addr:x6>: <HEX>`, `ProbeCommand.cs:282`)
   and the `keys` envelope is JSON: two shapes. The new `--peek` rows live in the JSON envelope
   (`peeks[]`); the `--peek-diff` file is text with its own path (A1 §4); never print diff lines
   into the JSON and never parse `peek.txt` as an envelope.
4. **Evaluate on the machine's state, after `RunTo(frame * Ticks.Frame)`**; `--stop-when-pc` reads
   the PC at that boundary (the debugger's current PC), not the last instruction a trace named.
5. **Don't stop before answering the boundary's peeks and injections**: at frame `f` the schedule's
   events for `f` are posted, the `f` peeks are answered, then the conditions are evaluated — a
   check that stops before the peek loses the stop frame's own value.
6. **A stopped run's `reached` (number) is the machine instant at the stop** (`Engine.MachineTime`
   after the boundary), not `frames × Ticks.Frame` — assert it on the guest's own counter.
7. **`--out` stays the payload file** (the generic pre-parse consumes it, `Cli.cs:28-43`); the
   diff file needs its own path; the stdout envelope stays `{ok, verb, outBytes}`.
8. **Existing keys fields keep their shape** — `frames`, `frameTicks`, `reached` (number),
   `ledger`, `map`, `injected`; `check-input-map` 26 ok and `check-citations` 15 ok stay green.
9. **Harness counts use the check's own prefix** (`  ok  `, two spaces; `validate.sh` counts
   `grep -c '^  ok  '`); take the count from the check's own run after its last edit.
10. **#490 stays its own ticket.** If the sitting lands it to make #519 possible, close #490 with
    its own witnesses, count and brief's bar; keep #519's clauses as a separate commit/witness pair
    and never merge the two ticket numbers into one comment.
11. **The ask is the general instrument.** No title's addresses, frame numbers or word values in an
    option default or a verb's signature; the external acceptance run carries them in the record.

## 5. Reading list

- Tickets **#519** (the body quoted in §1) and **#490** (its body, its closing brief
  `the-st-490-input-inject.md` and record `the-st-490-after-input-inject.md` once landed);
  `docs/handoffs/the-st-517-519-verification-instruments.md` (now #517's closing state).
- `design/analysis-toolchain.md` §7.1 (verbs), §9 (checks), §3.2 (the Controllers rows);
  `the-st-analysis-toolchain` → `references/assets-and-inputs.md` (the input section, the map,
  the envelope), SKILL (the input rules).
- `src/TheST.Emulator/Analysis/{Cli.cs,ProbeCommand.cs,Inputs/KeysCli.cs,Inputs/InputMap.cs}` and,
  once #490 is on `main`, `Analysis/Inputs/InputSchedule.cs` (`RawInjection`);
  `Debugger/{ReplayProbe.cs,MachineDebugger.cs}`; `src/TheST.Machine/Chips/Controllers.cs`.
- `tools/validation-harness/{CheckInputMap.cs,CheckInputInject.cs (when landed),Program.cs}`,
  `scripts/validate.sh`.
- `/opt/data/the-st-analysis/rick-dangerous/work/s4-injector/` (the scratch driver's `sites`,
  `peeks`, per-frame log; `scripts/t-left-exit3.json` is the start schedule),
  `analysis/s4-inputs.md`, `analysis/s4-keys-title.json`; `.hermes/skills/the-st-game-revival/
  references/{formats.md §5.6,process.md §4.9,tooling-gaps.md}`, `design/game-revival.md` §4.5/§5.
