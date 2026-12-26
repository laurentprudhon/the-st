# #588 — `CpuView.NextInstruction` (the seam's `debug-cpu` `next`) decodes at `Cpu.PC` = `_au`: the word after the opcode, not the instruction the CPU executes next

> **Brief written 2026-12-26 on `origin/main` `9ba46ff1`** plus #531's landing (`34f6fcc2`, its
> docs commit). Ticket **#588**, filed from #531's record; open, unassigned. One sitting: the
> projection and its witness. **A machine surface decision comes first** (§2.1) — the fix needs
> the instruction's own address (`_at`), which `ICpuView` does not carry.

## 0. Setup — and the precondition that makes the witness valid

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-588; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 588-debugger-next-instruction /opt/data/the-st-wt/588-debugger-next-instruction origin/main
cd /opt/data/the-st-wt/588-debugger-next-instruction
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-debugger | grep -cE '^  ok '        # 36 on the #531 tree
$H check-input-inject | grep -cE '^  ok '    # 44
```

**Precondition:** the literal fixture reproduces — the counter guest of
`tools/validation-harness/CheckInputInject.cs` (`BuildCounterRom`, as #531 corrected it:
`move.w #$2200,sr`), whose 256 KiB ROM is these words at `$E03000`:

```python
import struct
words = [0x13FC,0x0000,0x00FF,0x820A, 0x23FC,0x00E0,0x3020,0x0000,0x0070,
         0x46FC,0x2200, 0x60FE, 0x4E71,0x4E71,0x4E71,0x4E71,
         0x3039,0x0000,0x0400, 0x0C40,0x0006, 0x6C06, 0x5279,0x0000,0x0400, 0x4E73]
rom = bytearray(0x40000)
rom[0:4] = struct.pack('>I', 0x0007F000); rom[4:8] = struct.pack('>I', 0x00E03000)
for i, w in enumerate(words):
    rom[0x3000+2*i] = w >> 8; rom[0x3000+2*i+1] = w & 0xFF
open('/opt/data/cache/scratch-588/counter.rom', 'wb').write(rom)
```

`tools/analysis-cli/bin/Debug/net11.0/analysis-cli probe --rom $TMPDIR/counter.rom --frames 2 --dir
$TMPDIR/p --frames-csv --trace 0:1` answers `"pc":"e0301a"` (frames 1–2 `e0301a`); `trace.txt`
shows `e03016 60fe` (`bra.s *` at `$E03016`) on every line. To see the projection, print
`Cpu.NextInstruction` in `ReplayProbe.Run` right after `Engine.Run(frame * frameTicks)` (temporary;
remove before the commit): it reads **`E0301A: 4E71 nop`** — the pad word after the branch, while
the machine's next instruction is `bra.s $E03016` (`IRD = 60FE`, `_at = $E03016`, `_au = $E0301A`).
If it does not show the `nop`, the projection has moved: rewrite this brief before answering.

## 1. What the tree hands you

| fact | value |
|---|---|
| where the projection is | `CpuView.NextInstruction => InstructionText.Format(_view, _view.Cpu.PC)` (`src/TheST.Emulator/Debugger/CpuView.cs:99`); the seam builds `debug-cpu`'s `next` from it (`Seam/DebugProjections.cs:129`) |
| what `Cpu.PC` is | `M68000.PC` = `_au`, the 68000's address adder — at an instruction boundary the next word to fetch; the opcode is at `_au − 4` (`IRD` is that word, `M68000.cs:1531-1536`, `AtEqualsConsumed`) |
| the instruction's own address | `_at` (the decode's latch; the corpus's `ir_addr` column; `#if DEBUG` `M68000.Emulator.LastFrameIrAddress` at the boundary) |
| what the view carries | `ICpuView` (`src/TheST.Machine/CoreView.cs:24-63`): `D0–D7`, `A0–A7`, `USP`, `SSP`, `PC`, `SR`, `Ird`, `Ir`, `Irc`, `IrcValid`, `Instructions`, `Stopped`, `Halted`, `Cycle` — **no `_at`** |
| why the witness row is green | `check-debugger` compares `NextInstruction` with `InstructionText.Format(machine.View, debugger.Cpu.PC)` (`tools/validation-harness/CheckDebugger.cs:358-361`) — the same call, a tautology; its printed line at the desktop breakpoint (`move.w 12(sp),$0C0000 at $E2D0FA`) is plausible by accident |
| the frozen surface | `validation-harness cpu-surface` reflects `M68000`'s public members against ADR 0015 §1's allow-list (`SurfaceCommand.cs`); explicit interface implementations (`ushort ICpuView.Ird => _ird;`, `M68000.Debug.cs`) are **not** public members — an `ICpuView` addition implemented explicitly does not trip it, and must still be checked |
| the same sample elsewhere | `debug-emutos` with no argument resolves `debugger.Cpu.PC` through `EmutosProject.Containing` (`DebugProjections.cs:53`, `EmutosProject.cs:59`) — containment, documented in `design/analysis-toolchain.md` §4.1; the #531 record's reader table |

## 2. The questions, in order

1. **What should `next` mean at a pause that is not an instruction boundary — the decision?**
   The debugger can pause at any engine boundary (`debug-break pc:`/`mem:`/`time:`, `pause`,
   `step-instruction`'s overshoot of up to 8 ticks). At an instruction boundary the next opcode is
   at `PC − 4`; mid-instruction `_au` is the stream's read position (in the shift/multiply/divide
   loops a counter — `AuEqualsDataRegister`), so no expression on the current view gives `_at`.
   The owner's call among:
   - **add the instruction's own address to `ICpuView`** (e.g. `uint InstructionAddress` /
     `At`), implemented explicitly on `M68000` (`uint ICpuView.At => _at;`) — a
     `src/TheST.Machine/CoreView.cs` + `M68000.Debug.cs` change; `cpu-surface` and the corpus
     witness it does not move; `validate.sh` is the gate when the machine is touched;
   - **boundary-only**: `NextInstruction` formats at `PC − 4` and the seam/host pause only at
     instruction boundaries — its doc says so, and a mid-instruction pause shows the current
     instruction's word (a documented limit);
   - **rename the projection** to what it is ("the word at the PC adder").
   Answer with the option taken and its sentence in `design/analysis-toolchain.md` §4.1 and
   §8, and the code comment on `CpuView.NextInstruction`.
2. **Make the check grade it.** `check-debugger`'s row must compare against the machine's own
   answer (the instruction word `IRD` at the boundary, or the next executed instruction in a
   trace) instead of the same formatter call, and a row on the literal fixture above asserts that
   at a boundary whose next instruction is `bra.s *` at `$E03016` the projection names `$E03016` /
   `60FE` — the row goes red on today's tree.
3. **`debug-emutos` with no argument** — say in the same edit whether it stays containment (and
   names the adder in its doc) or reads the same instruction address as `next`.

## 3. The bar

- The new/changed row on the literal fixture; `check-debugger` and `check-input-inject` re-run
  and their counts quoted from the check's own run (the docs that quote them: `design/
  analysis-toolchain.md` §9, `design/game-revival.md`, `.hermes/skills/the-st-game-revival/…`,
  `the-st-analysis-toolchain/references/assets-and-inputs.md`).
- If `src/TheST.Machine` moved: `scripts/validate.sh` PASS (clean `runs/`, bulk deleted, no
  sibling harness), `cpu-surface` green, the folds unmoved (`EXPECT_DIGEST`/`EXPECT_STREAM`
  read off `scripts/cpu-shape-check.sh` — a read-only accessor moves no wake; if they move,
  measure the pair before asking a bless).
- If only `TheST.Emulator` moved: the affected checks (`check-debugger`, `check-seam-debug`,
  `check-probe`, `check-input-inject`), `scripts/check-layers.sh`, both builds, `src/TheST.Machine`
  diff empty — the tooling-only ruling.

## 4. Traps

1. **The tautology.** `check-debugger`'s `NextInstruction` row compares the projection with the
   expression it is made of; make it read the machine's answer.
2. **`PC − 4` is the opcode address only at an instruction boundary** — mid-instruction the adder
   has moved by two per fetched word (or is a loop count).
3. **`_at` is internal** — `ICpuView` has no address latch; `LastFrameIrAddress` is `#if DEBUG`
   and lives on `M68000.Emulator.Instruments` (reachable from the Machine side, not the view).
4. **The frozen surface** — `cpu-surface` reflects public members of `M68000` against ADR 0015
   §1; explicit interface implementations are not public members, but check rather than assume.
5. **A pause can be mid-instruction** — `StepInstruction()` stops up to 8 ticks after the counter
   moves (`MachineHost.cs:611-639`), and `Breaks` fire at every engine boundary (`Engine.cs:298`).
6. **`debug-emutos` reads the same sample** — fix or document it beside `next`.

## 5. Reading list

- #588's body; #531's record (`docs/handoffs/the-st-531-after-cpu-pc-at-frame-boundary.md` §1, §4)
  and its brief's closing state; `design/machine-debugging.md` §4.1 (the adder sample),
  `design/analysis-toolchain.md` §3.4, §4.1, §8.
- `src/TheST.Emulator/Debugger/CpuView.cs:96-102`; `Debugger/InstructionText.cs:37-44`;
  `Seam/DebugProjections.cs:42-85,120-180`; `src/TheST.Machine/CoreView.cs:24-63`;
  `Cpu/M68000.Debug.cs`; `Cpu/M68000.cs:1529-1537,1600-1606`.
- `tools/validation-harness/CheckDebugger.cs:330-370`; `CheckInputInject.cs` (`BuildCounterRom`);
  `SurfaceCommand.cs`; `the-st-handoffs` (landing, record shape).
