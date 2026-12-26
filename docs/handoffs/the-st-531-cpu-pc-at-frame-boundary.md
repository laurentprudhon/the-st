# #531 — `Cpu.PC` at a frame boundary is `_au`: what a boundary sample means inside an exception entry (study)

> **Brief written 2026-12-26 on `origin/main` `b64dc952`** (#550's merge; #528's branch merged it
> without touching the machine). Ticket **#531**, filed 2026-12-25 from the #519 witness
> (`check-input-inject`); open, unassigned until this file's commit. **The deliverable is an
> answer and a design decision, not code** — unless a reader's projection turns out wrong.

## 0. Setup — and the precondition that makes the numbers valid

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-531; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 531-cpu-pc-boundary /opt/data/the-st-wt/531-cpu-pc-boundary origin/main
cd /opt/data/the-st-wt/531-cpu-pc-boundary
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-input-inject | grep -cE '^  ok '   # 44 on the #519 landing; the witness that filed this ticket
```

**Precondition:** the `000008`/`000006` reading reproduces on the tip — the ticket's literal ROM
(`$E00000`: `move.b #0,$FF820A`; `move.l #$00E03020,$70`; `move.w #$2000,sr`; `bra.s *` at
`$E0300E`; handler at `$E03020` with `addq.w #1,$400`) through `probe --frames-csv` shows the
`pc` column `000008` on frames 1–4 and 6 and `000006` on frame 5, while `keys --peek f:400:2`
shows the counter advancing (`0000 0001 0002 …`). If it does not reproduce, the question has
moved: rewrite this brief before answering.

## 1. What the tree hands you

| fact | value |
|---|---|
| what `Cpu.PC` is | `public uint PC { get => _au; set => _au = value; }` — the 68000's address adder (`M68000.cs:301`), not the retired-instruction address |
| `_au` during an exception | the frame builder reads `_au` / `_at` to pick `returnPc` (`M68000.Exception.cs:363`) and pushes the frame at `_ssp − (group0 ? 14 : 6)` (same file `:378`); the boundary candidates are recorded `#if DEBUG` as `LastFramePc` / `LastFrameFetchPointer` / `LastFramePcCounter` (`:367-372`) |
| the probe's boundary read | `ReplayProbe.cs:339` `Engine.Run(frame * frameTicks)` then `:413` `Pc: _machine.Cpu.PC` in `ReplayFrameObservation` — an instant `Engine.Run` stops on, which is not an instruction boundary; `KeysCli.cs:67,243` uses `Ticks.Frame` the same way |
| the other boundary readers | `RunConditions.cs:71` (`--stop-when-pc`: `pc >= PcLo && pc <= PcHi` on `machine.Cpu.PC`); `Breaks.cs:172` (`view.Cpu.PC == pc`); `MachineDebugger.cs:306,329,356`; `DebugProjections.cs:53,114,202`; `CpuView.cs:63,99`; `CheckInputMap.cs:506` |
| the ticket's own findings | the reset-mask run (`move.w #$2000,sr` removed) reads `e0300e` (the `bra.s *`) at every boundary — so the reading happens only when an interrupt is taken; the guest's handler ran and returned (the `$400` counter advanced) |
| the witness | `check-input-inject` (`tools/validation-harness/CheckInputInject.cs`, sections 4–8, 44 ok on #519) — its `--stop-when-pc` rows use a `bra.s *` guest with the reset mask, so they never saw this |

## 2. The questions, in order

1. **What is `_au` at a frame boundary?** At `instant = f × Ticks.Frame`, `Engine.Run` stops the
   CPU inside whatever state sequence is due: is the CPU then retired at an instruction boundary
   (and `_au` the next fetch address) or suspended mid-instruction / inside an exception entry
   (and `_au` a scratch cell — which is why `$000008`/`$000006`, the exception vector fetch /
   frame scratch)? Instrument: dump `_au`, `_at`, `SR`, the emulator's `Instructions` and
   `LastFramePc` (Debug) at each boundary of the fixture.
2. **Which value is "the executing PC" at a boundary?** For a guest inside an exception entry or
   a handler, is there a defined answer among `_au`, `_at`, `LastFramePc` / `LastFramePcCounter`?
   Quote what the corpus (`cpu-tests --corpus mame --clocks`) records for the frame-saves rows
   — the `#76` candidates exist for exactly this.
3. **What should each reader report or promise?** `probe --frames-csv` `Pc`,
   `keys --stop-when-pc`, `breaks`, the debugger/seam projections, `boot`'s desktop sampling:
   each takes `Cpu.PC` at a tick boundary. Either a reader's projection is wrong (a corrected
   accessor — the retired instruction's address or the frame's `returnPc` — with a witness row
   on the ticket's fixture) or the limit is documented (design + the reader's doc): which, for
   which reader?
4. **Is `Cpu.PC` itself right?** `PC` is `_au` because the die's adder is (`#195`, `#208`); the
   answer must not redefine the machine's cell to make an analysis reader convenient.

## 3. Phases, each with its instrument and its witness

1. **Name the reading** — the fixture through `probe --frames-csv` and `keys --peek f:400:2`; a
   scratch-only print of `_au` / `_at` / `LastFramePc` / `SR` per boundary (never committed).
   Witness: the ticket's table reproduced (frames 1–4 and 6 `000008`, frame 5 `000006`) and the
   counter row.
2. **The corpus's own answer** — `cpu-tests --corpus mame --clocks` on the frame-saves rows
   (`LastFramePc` vs `LastFramePcCounter` vs `LastFrameFetchPointer`), quote per-column counts
   as `the-st-68000-core`'s `references/field-retirement.md` does.
3. **The call** — for each reader, the sentence the design says about a tick-boundary PC sample:
   either a corrected reader (code + row on the ticket's fixture: the PC reads the guest's code
   while the handler runs) or the documented limit (design + reader doc, quote the reading).
   Then rewrite this brief as the closing state and name the follow-up ticket if a code slice
   is not this session's.

**Landing order:** the decision paragraph in the record first; the design/doc correction and
any reader row in the same commit; `Cpu.PC` unchanged. A reader fix is a harness/tool change —
`src/TheST.Machine` diff must stay empty; the machine's audit trail is the `#76` fields.

## 4. Traps

1. **`probe`'s pc is read at a tick instant, not an instruction boundary** (`ReplayProbe.cs:413`
   right after `Engine.Run(frame * Ticks.Frame)` at `:339`) — the stop instant in `Engine.Run`
   is not where a retired instruction ends.
2. **`Cpu.PC` is `_au`** (`M68000.cs:301`), and the exception entry uses it as its own scratch
   (`M68000.Exception.cs:363,378`) — do not read a boundary `_au` as a program counter without
   saying which state the CPU stopped in.
3. **`LastFramePc` and its siblings are `#if DEBUG`** (`M68000.Exception.cs:367-372`) — refer to
   them as the corpus's instrument, not as a production accessor.
4. **`keys --stop-when-pc` tests `machine.Cpu.PC`** (`RunConditions.cs:71`) at the boundary, so
   the same `_au` reading decides whether a stop condition holds mid-handler.
5. The ticket's `bra.s *` run with the reset mask reads `e0300e` everywhere: a fixture without
   interrupts proves nothing about this question.

## 5. Reading list

- #531's body — the fixture, the readings table, the question.
- `docs/handoffs/the-st-519-inject-run-conditions.md`; the #517/#519 record (§2–§8).
- `src/TheST.Machine/Cpu/M68000.cs:296-301`; `M68000.Exception.cs:355-380`.
- `src/TheST.Emulator/Debugger/ReplayProbe.cs:339,413`; `Analysis/Inputs/RunConditions.cs:60-80`;
  `Analysis/Inputs/KeysCli.cs:67,243`; `Debugger/MachineDebugger.cs:306,329,356`;
  `Seam/DebugProjections.cs:53,114,202`.
- `tools/validation-harness/CheckInputInject.cs` (the witness, sections 4–8);
  `the-st-68000-core`'s `references/field-retirement.md` (how a moved reading is reported);
  `the-st-handoffs` (study brief, record shape).
