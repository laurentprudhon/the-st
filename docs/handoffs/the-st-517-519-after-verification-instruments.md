# #517–#519 — the verification instruments: a guide's citations checked from the tree, and a run that says when it reached the game (record)

Written 2026-12-23 on branch `517-519-verification-instruments` (base `origin/main` `664e40a0`, the
#516 briefs) and closed 2026-12-25 on `origin/main` `c38b550b` (#490 landed the same day).
Batches: `the-st-517-519-verification-instruments.md` (#517; rewritten as its closing state) and,
for #519, the whole program `the-st-519-inject-run-conditions.md` (written 2026-12-23 on `2c51417c`).

**This sitting landed both tickets.**

- **#517** — `analysis-cli check-citations` and `analysis-cli excerpt` (commit `c3062985`, PR #530,
  merged `e99e731f`): the guide's citations checked from the tree, the function block quoted
  verbatim.
- **#519** — the run's conditions (`--expect`, `--stop-when`, `--stop-when-pc`), `--peek`,
  `--peek-diff` and the `stop` report on the `keys` verb (PR #543, cut from `origin/main`
  `c38b550b`).

**#490 is not this sitting's work.** Its instrument (`keys --floppy`, `--scancode`, `--stick`,
`RawInjection`, `check-input-inject` 23 `  ok  `) was landed by a sibling session as `c38b550b`
(PR #533) after this sitting had written #519 against its branch; this sitting rebuilt #519 on
`origin/main` by cherry-picking its own commit (`360dc9ec` → the landed commit, `scripts/validate.sh`
resolved by keeping #490's block and appending its own — #519 adds no `validate.sh` row of its own:
its witness is sections 4–8 of `check-input-inject`, per the #519 brief).

## 1. #517 — check-citations and excerpt (commit `c3062985`)

`src/TheST.Emulator/Analysis/Guide/GuideCitations.cs` and `GuideCli.cs`; `Cli.Run` dispatches
`check-citations` and `excerpt` and exits 1 on `"clean":false`.

- **The three classes, kept apart.** An *address token* is `0x` plus five or more hex digits (a
  shorter token is a 16-bit constant — asserted on both sides: `0xABCD` is not counted, `0x0ABCD`
  is and resolves nowhere in the fixture); it resolves when the C texts carry the value, or it
  lies inside a declared array's range, or a ledger's measured PC names it, or it is a project's
  `LoadBase`/`ImageStart`. A *`` `name` 0xADDR `` pair* must be in some vocabulary (functions,
  declarations, struct declarations, the store's names) and agree with its address; a name placed
  at two addresses is unresolved. A *symbol mention* is a backticked lowercase identifier
  containing `_` and must exist in a vocabulary or in the C identifiers; a mention and a pair of
  one name count apart.
- **The blob threshold.** An array covering more than nine tenths of its project's image is the
  whole-image blob (`d_00015838`, 227 174 of 227 246 bytes in the S8 unpacked project) and its
  range is skipped: kept, it would resolve every address and grade nothing. The body project's own
  `d_0000CC0A` (170 960 of 226 120, 75.6 %) is kept — the six guide addresses that resolve only
  through it (0x12c0a, 0x1dbda, 0x38c7e, 0x3920c, 0x3949e, 0x43db4) grade on the kept side.
- **`excerpt <project> <function>`** copies the block out of `statements.c` verbatim (the
  `name(...) @ 0xADDR {` line to the closing brace at column 0) and fences it as ```` ```c ````;
  an unknown name and a name placed at two addresses are refused by name, the second with its
  addresses. Never re-rendered from the model.
- **Envelope**: `ok, verb, guideFiles, addressTokens, pairs, mentions, unresolved, clean, gaps[]
  (file, kind, token, reason), vocabulary{projects[]{project, functions, declarations, arrays,
  arraysKept, arraysSkipped, loadBase, imageStart, imageLength}, storeNames, ledgers, measuredPcs}`;
  `--out` stays the payload file and keeps the exit code.
- **Witness** `check-citations` (`tools/validation-harness/CheckCitations.cs`): **15 `  ok  `**;
  one mutated expectation (clean `addressTokens` 10 → 11) red, restored.
- **External acceptance** (not committed): the S8 guide — 17 markdown files, 201 address tokens,
  0 pairs, 289 mentions, **0 unresolved**, exit 0; the unpacked project's blob skipped
  (`arraysSkipped` 1); `excerpt work/body-project psg_reset` 25 lines, verbatim, fenced.

## 2. #519 — the run's conditions, peek-diff and the reached report

`src/TheST.Emulator/Analysis/Inputs/RunConditions.cs` (`RunCondition`, `InputPeek`) and the
`keys` verb (`KeysCli.cs`); `Cli.Run` exits 1 on a `keys` payload whose `ok` is false.

- **Options** (the brief's names, hex fields `0x…`/`$…`/bare, frames decimal):
  - `--expect ADDR:MASK:VALUE` (repeatable) — a condition that must hold; the run stops at the
    first boundary it holds; `ADDR` an even 16-bit word address, `MASK`/`VALUE` 16 bits; holds when
    `(PeekWord(ADDR) & MASK) == (VALUE & MASK)`.
  - `--stop-when ADDR:MASK:VALUE` (repeatable) — same grammar; ends the run without failing.
  - `--stop-when-pc LO:HI` (repeatable) — the CPU's PC at the boundary inside `[LO, HI]` (24-bit,
    inclusive).
  - `--peek FRAME:ADDR:LEN` (repeatable, `probe --peek`'s form) — `LEN` bytes at `ADDR` at the
    boundary of `FRAME` inside `[1, frames]`.
  - `--peek-diff <file>` — a text file beside the JSON.
  - Refused by name: a malformed triple, a mask/value past `$FFFF`, an odd `ADDR`, an address
    outside the RAM window `$000000–$0FFFFF`, a `LEN` of 0, a peek past the window, `LO > HI`, a
    peek frame outside `[1, frames]`, `--peek-diff` without `--peek`.
- **The boundary.** Frames run `1..--frames`; frame `f` is the instant `f x Ticks.Frame`; the
  schedule's frame-0 events are posted before the first boundary. At each boundary the events due
  there are posted first, then the peeks read, then every condition evaluated; the run stops at the
  first boundary any condition holds (the first in option order named).
- **The `stop` object, always present** (the brief's shape, replacing an earlier
  `expects`/`expectReached` draft): `{"reached": bool, "frame": int|null, "kind":
  "expect"|"stop-when"|"stop-when-pc"|null, "condition": "expect 0003C33E:FFFF:000A"|null}` —
  `kind`/`condition` in the payload's own spelling (the address 8 hex, mask/value 4, `:`-separated;
  `stop-when-pc 0003F968:0003F990`), `null`s when the run simply reached `--frames`. `reached` (the
  number) stays the reached instant (`machine.Engine.MachineTime` at stop or end).
- **`peeks[]`** in the envelope: `{frame, address, bytes}` (address 8 hex, bytes uppercase hex), in
  option order then frame order.
- **Exit**: `ok:false` and exit 1 iff at least one `--expect` was given and no `--expect` condition
  ever held (a `--stop-when`/`--stop-when-pc` that holds is success, exit 0; an `--expect` cut
  short by a stop is a failure). The `--out` small envelope carries the same `ok`.
- **`--peek-diff`**: in frame order, the first reading of each watched word prints
  `<frame> <addr:x6> -- -> <value>`, each later change `<frame> <addr:x6> <old> -> <new>` (values
  uppercase hex, the word as `LEN` bytes); unchanged words print nothing; file ends with `\n`, two
  runs byte-identical.

## 3. The witness — sections 4–8 of `check-input-inject`

Per the #519 brief the witness is `check-input-inject` extended (not a new check): `CheckInputInject.cs`
gains sections 4–8 over two literal 256 KiB ROMs — a counter guest (overlay released, level-4 VBL
vector `$70` → a handler that adds one to the word at `$400` while it is below six with `rte`,
unmask, spin) and a `bra.s *` spin guest.

| witness | before | after |
|---|---|---|
| `check-input-inject` (#490's sections 1–3 + #519's 4–8) | 23 `  ok  ` | **44 `  ok  `**, PASS, 58.8 s of the stated 120 s budget |
| `check-input-map` | 26 ok | 26 ok |
| `check-citations` | 15 ok | 15 ok |
| `check-reversec` / `check-probe` / `check-st-calls` / `check-assets` | 102 / 49 / 48 / 109 | unchanged |
| `check-rebuild` / `check-volume` / `check-trace-diff` | 39 / 64 / 34 | unchanged |
| `scripts/check-layers.sh` | PASS (16 ok) | PASS |

- The fixture's own count: a peek sweep at boundaries 1..12 reads `0001 0002 0003 0004 0005 0006
  0006 …` — the boundary each value first appears at (`1→1 … 6→6`) is read from the sweep, never
  guessed; `--expect 00000400:FFFF:0006` stops at boundary 6 (`stop.frame` 6, `stop.kind` expect,
  `reached` 3 846 136 inside frame 6); the mask ANDs the value (`000F:0016` holds on `0006`).
- `--stop-when 00000400:FFFF:0003` stops at 3 with `kind` stop-when, exit 0; `--stop-when-pc
  00E03000:00E03010` on the spin guest holds at boundary 1 with `kind` stop-when-pc; a RAM range the
  guest never executes never holds (kind null, exit 0); an `--expect` cut short by a `--stop-when`
  is `ok:false`, exit 1.
- A never-held `--expect` → `ok:false`, `stop.reached` false, `frame`/`kind`/`condition` null, exit
  1, the run to its last boundary; `--out` writes the `ok:false` payload and keeps the exit code
  (stdout small envelope `{"ok":false,"verb":"keys","outBytes":407}`).
- `--peek-diff` prints exactly `1 000400 -- -> 0001`, `2 000400 0001 -> 0002`, … (6 lines), the
  JSON carries the peek row and no diff line.
- One mutated expectation (the expect's `stop.frame` `target` → `target + 1`) observed red
  (1 FAIL, exit 1), restored; the green re-run 44 `  ok  `.

## 4. External acceptance (not committed, on the owner's `.st`)

`keys roms/emutos-1.4/etos256uk.img --floppy /opt/data/the-st/store/05a43357dff2f9ab.st --frames
2400` with the S4 start schedule (scancode 0x14@1300, 0x39@1600, stick 0x80@1700/2100, stick
0x08@2200–2225, scancode 0x19@2240/2280, 0x01@2320):

- **The brief's A4 expectation, met**: `--expect 03C33E:FFFF:000A` (the player's x) stopped at
  **frame 2201** — `stop {"reached":true,"frame":2201,"kind":"expect","condition":"expect
  0003C33E:FFFF:000A"}`, `ok:true`, exit 0, `reached` 1 410 893 824 (= 2201 x 641 024).
- `--expect 03C33E:FFFF:0008` held at frame 1701 (`reached` 1 090 381 824, exact boundary).
- `--expect 03C33E:FFFF:DEAD` never held: `ok:false`, `stop.reached` false, exit 1, the run to
  `reached` 1 538 457 600 (2400 x 641 024).
- `--peek-diff` over `0x3C33E` with the schedule and no condition: 114 lines — `1 03c33e -- ->
  0000`, `780 0000 -> FF8F`, `969 -> 07C7`, `1312 -> 0000`, `1701 -> 0008`, then the stick drives
  it `2201 0008 -> 000A`, `2203 -> 000C` … `2225 -> 0022`, and after the 0x19 presses `2283 0022 ->
  0025` … `2351 008B`, `2353 008B -> 0008` (the play field wraps). A `--peek 2238:3c33a:16` row
  read `0001 0000 0022 008B 0100 0000 0022 0000` (the player entity with its type word `0001`).
- **A finding on the brief's A4 recipe**: the schedule written there omits the `0x39:1600:1601`
  press; without it the run never leaves the title — `0x3C33E` reads `0000` through frame 2400 and
  `--expect 03C33E:FFFF:000A` fails (exit 1). With the press the same expect holds at 2201.

## 5. Findings beside the tickets

1. **The `reached` name was taken.** `keys`' envelope carries `reached` = the reached instant
   (asserted as an Int64 by `check-input-map`), so the report is the `stop` object and `reached`
   keeps its shape (the #519 brief fixed this too).
2. **A guest with the VBL handler running reports PC `000008`/`000006` at the boundaries.**
   `probe --frames-csv` and `keys --stop-when-pc` read that value while the fixture's own counter
   proves the handler ran; with the reset mask (no interrupt taken) the PC reads the spin loop's
   `E0300E` as expected. Filed as **#531** (a probe/instrument reading, not a ticket fix); the
   witness's PC rows use the spin ROM and the record does not rest on the value.
3. **The overlay lesson.** A guest that installs a vector and unmasks interrupts without a
   sync-mode store first reads its vectors through the ROM overlay; the witness releases the
   overlay (`move.b #0,$FF820A`) as TOS does. Noted in the reference's Inputs section.
4. **The brief's A4 schedule needs the `0x39` press at 1600** (see §4).

## 6. Traps that turned out real

1. **The boundary sample is not one increment per frame.** At boundaries 0..12 the counter read
   `0000 0001 … 0004 0006` (5 skipped); at 1..12 it reads `0001 … 0006` one per boundary. Derive
   the frames from the fixture's own sweep; never from a schedule.
2. **The engine's `reached` instant stops inside the frame.** `--stop-when` at boundary 3 reported
   1 923 064, eight ticks short of `3 x 641 024` — `Engine.Run` leaves the clock at the last event.
   The expect rows landed exactly on `f x 641 024`.
3. **`--expect` is one string in a shell, two arguments in-process.** `Cli.Run` takes arguments, so
   option and value must be two elements.
4. **A `(ushort)` cast of a const handler address does not compile** (`CS0221`); `unchecked` or a
   shifted word. A VBL handler returns with `rte`, never `rts`: `rts` leaves the saved SR on the
   stack and the mask at 4, so the handler runs once and never again.
5. **The exit hook must read the payload, not a bespoke field.** The `keys` verb now sets
   `ok:false` and `Cli.Run` checks `"ok":false` for `keys` (the same rule as `compile`/`rebuild`);
   the brief fixed `ok:false` + exit 1 as the failure signal, so no `expectReached` field exists.

## 7. The bar

- Analysis only: `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; no new package;
  `net11.0`; CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS (16 ok);
  `TheST.sln` Debug and Release `0 Warning(s), 0 Error(s)`; harness project's own build
  `0 Error(s)`.
- Readings on the merged tree (`c38b550b` + this branch): `check-input-map` 26, `check-input-inject`
  **44** (58.8 s of the 120 s budget), `check-citations` 15, `check-reversec` 102, `check-probe` 49,
  `check-st-calls` 48, `check-assets` 109, `check-rebuild` 39, `check-volume` 64,
  `check-trace-diff` 34; layers PASS (16 ok).

## 8. The gate

`scripts/validate.sh` was not run end to end: tooling only, `src/TheST.Machine` untouched (the
owner's ruling — tooling-only work does not re-execute the machine's gates; recorded in the
`the-st-analysis-toolchain` SKILL). The evidence is the affected checks (above), the layers
script, the two builds and the empty machine diff.
