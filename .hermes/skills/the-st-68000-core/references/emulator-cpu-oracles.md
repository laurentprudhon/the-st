# The emulator CPU cores as a cross-check for instruction semantics

When a CPU rule is not settled by the corpus or its table — and always when the owner asks for a CPU-semantics
change to be "checked with hatari and steem source code" — cross-check against the two emulator CPU cores
vendored in the tree before landing it. The answer the owner expects is the file, the symbol and the line,
not only the manual's sentence: the manual states the law, the cores show what two independent models actually
implemented.

Where the code lives:

- **Hatari / UAE** — `hatari/src/cpu/newcpu.c` (register state, `MakeFromSR_x`, exception entry) and
  `hatari/src/cpu/gencpu.c` (the generator that emits per-instruction code; read it for special cases such as
  `RTE`).
- **Steem SSE** — `steemsse-V4.2.0_R10/steem/cpu.cpp` (the instruction loop, `PSWT` / `Cpu.tpend`).
- **The OS** — a TOS image's vector init is in its own source (`th-otto/tos1x`, the commit named in
  `roms/tos-1.62-anchors.json`: `bios/startup.S` `vecs_init`, and the `listings/tos102*.s` / `tos104*.s`
  disassemblies for the 0xFC-base ROMs).

## Spurious interrupt acknowledge and `/RESET` after HALT

Two rules a live dump can show the core breaking, both confirmed by the emulator CPU cores (and the MFP's own
`Iack`):

- **A faulted interrupt acknowledge is spurious vector 24, a recoverable exception — never HALT.** Hatari's
  `newcpu.c` `Exception_ce000` returns vector 24 for an IACK cycle no device answered and halts the CPU only for
  double fault / bus reset (vectors 2 and 3). Steem's `mfp.cpp` `Iack` raises `EXCEPTION_SPURIOUS_EXCEPTION` and
  the CPU enters it. In the model, a `BERR` on the request cycle sets `_busFaulted`; clear the fault latches
  before `EnterExceptionAsync`, or its post-frame `if (_busFaulted)` reads a double fault and halts.
- **`/RESET` takes the CPU out of HALT.** Hatari `m68k_reset2` calls `cpu_halt_clear`; Steem's hardware reset
  restarts the core. A halted `Run()` must stay on the reset wire and re-enter `ResetSequenceAsync` on the
  release; if it simply returns, the host's reset latch (`_resetPending`) has no reader and the reset button is
  dead.

The IRQ line's release on reset belongs to the peripheral side of the same check: Hatari `MFP_Reset` clears the
interrupt registers and sets `IRQ = 0` / `IRQ_CPU = 0`; the model's chip reset must publish that level to the SCU
rather than clear its own asserted latch before the IRQ update (which then early-returns and leaves a stale IPL).

## The trace exception (vector 9) is sampled at the instruction's start

Law (MC68000 manual §5.3.8): "if the T bit is asserted at the beginning of the execution of an instruction, a
trace exception will be generated after the execution of that instruction is completed." T is the bit at the
instruction's start; the trace is owed after it completes.

- An instruction that sets T (`MOVE to SR`, `RTE`) is not traced itself; the next instruction begins with
  T=1 and is traced after it completes.
- A trace handler's `RTE` restores T=1, but the trace after the `RTE` is decided by T **before** the RTE
  (0 in the handler) — the target executes once before the next trace is owed. An end-of-instruction sample
  re-enters the handler at the same PC for ever.
- An instruction that clears T while T was set is still traced, and the exception pushes the new SR (T=0).

How the references encode it:

- **Hatari** `MakeFromSR_x` (`newcpu.c`): `int oldt1 = regs.t1;` before the SR write; `activate_trace()`
  (sets `SPCFLAG_DOTRACE`) only if the old T (or T0 on 020+) was set — comments: *"If this SR modification set
  Tx bit, no trace until next instruction."* and *"Always trace if Tx bits were already set, even if this SR
  modification cleared them."* `RTE` is special-cased in `gencpu.c`: `if (g_instr->mnemo == i_RTE)` emits
  `if(oldt1) opcode |= 0x10000;` (decided by the old T, not the restored T), every other instruction uses
  `regs.t1`. `exception_check_trace` clears `t1` on entry and leaves the trace pending only for internal
  exceptions (`div0, chk, trapv, trap #x`, before 68040).
- **Steem SSE** (`cpu.cpp`): at the instruction's start `if (PSWT) Cpu.tpend = true;`, then the instruction's
  handler, then `if (Cpu.tpend) { take trace exception; Cpu.tpend = false; }`. `PSWT` is `pswT`, refreshed
  from SR by `update_flags_from_sr()` when SR is written — so it reads T as it stood before this instruction.

Both sample at the start; a change that reads T at the boundary contradicts both.

## Proving a trace rule with a gate row

- Write the row with a tiny RAM program and a CodeBench-style bench (reset SSP/PC into the program, code in
  RAM at `$100`, handler at `$200`): set the trace vector (`move.l #$200,$24.l`), enable T with
  `move.w #$A700,sr` (T=1, **S=1**, mask 7 — `0x8700` sets T but leaves user mode and `RTE` then
  privilege-violates), then traced instructions that increment `$400`, a handler that increments `$402` and
  `RTE`s, then `move.w #$2700,sr` and `STOP`.
- Expected on the fixed order: 2 traced instructions executed, 3 handler entries (the MOVE to SR that clears T
  is traced because T was set at its start). On an end-sampled boundary: 0 executed and the handler re-enters at
  the same PC (the count runs away).
- Prove the row **red** against the old line: stash or revert the source hunk, rebuild Debug, run the check and
  quote the failing numbers, then reapply and see green. Then re-run the Debug fold pair (`boot --frames 1400`)
  to show the CPU change moved nothing else.

## Protected boot blocks use the trace exception as a key

A CopyLock (Rob Northen) boot block installs its own level-1 handler, clears T and decrypts code a few bytes
per instruction under the trace exception. On a start-sampled CPU it works; on an end-sampled one it loops on
the first decrypted instruction (the instruction's PC never appears in `cpu.trace`, the ring repeats the
handler). After decrypting, it checks the OS's exception vectors and refuses ROMs whose vectors are below
`$FC0000`: TOS 1.02/1.04 live at `$FC0000` and pass; 256K TOS 1.62 and EmuTOS load at `$E00000` and fail — it
writes `bra.s *` (`60fe`) at `$7c` and points the vectors to `$7c`, so the first interrupt walks into the
self-loop at `$7c`. That refusal is the protection discriminating between ROM layout and the OS's real
vectors, not automatically our defect — and the disk image itself may be bad (ask the owner or try it in
Hatari/Steem before chasing it).
