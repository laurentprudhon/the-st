# #440 — after-record: the braindamage halt — a stale MFP level, a spurious acknowledge, and `/RESET` leaving HALT

> **EXECUTED — #440 is CLOSED (2026-12-20).** Merge **`f06be866`** (PR #449). Code `a8e4ea55` on
> the base `e3e80ce4`; `origin/main` `619eabcc` (#447 ReverseC analysis + #429/#442/#443 docs) merged
> as `08ec96c9` — the merged tip's sources are byte-identical to the merge (`git ls-tree -r <ref> --
> src tools tests '*.sln' | sha256sum` = `23018b58…` on both). This record commit is docs only.
>
> Gate `scripts/validate.sh` **`runs/20261220T082214Z`** on `a8e4ea55` (clean tree): **PASS — 3 211
> `ok`, 0 `FAIL`**; G8 **7.15 ms** of 20.03 (budget 7.50, **6.55** desktop), n 1329, **38 572.2**
> pops a frame; boot desktop 939; G1/G2 6 255 506 digest words identical; `timers-interrupts` 59
> assertions; `host-reset` 23. On the merged tip `08ec96c9`, `runs/20261220T085327Z`: 3 251 `ok`,
> 1 `FAIL` — G8 **8.13 ms** on a host that had slowed (desktop 7.73; single Release boot probes in
> the same minutes read 7.47 → 7.82 → 8.55 → 9.48 → 7.82 ms on byte-identical binaries); every
> functional row green. `cpu-shape-check.sh e3e80ce4` `runs/20261220T092349Z` on `08ec96c9`: corpus
> 317 500 / 317 500 both columns, folds `6b42ff6e… / 859b4816…` 939, mono `bba91c42… / 1bcfebfc…`
> 929, **interface PASS** (cpu-surface frozen, comment-states 0, gen.py Sync+Folded Release build
> ok); G8 red on the host only — child 7.72 / 7.79 / 7.70 vs parent 8.06 / 7.52 / 7.60 (both medians
> above 7.50), desktop deltas −0.27 / +0.44 / −0.07 (median −0.07 inside the +0.6 slack), desktop
> 7.05 / 7.38 / 6.91 vs 7.32 / 6.94 / 6.98 (390 vs 390 frames), pops 38 572.2 both sides. Earlier
> shape stamps on `a8e4ea55`: `084645Z` (child 7.87/8.03/7.83 vs parent 8.16/7.75/7.62, delta
> median +0.30) and `075101Z` (child 7.86/7.71/7.55 vs parent 8.00/7.46/7.56, delta median −0.13).
> **No fold moved, no bless asked.**

## 1. The incident

On the Release host serving `main` `e3e80ce4` (`e3e80ce4` + #428/#436), the owner's braindamage demo
ran to **108 818 277 instructions** (23 669 frames) and stopped responding; the page picture froze
and **reset did nothing**. The host process stayed alive (~30 % CPU, not the 100 % spin of #434).
A `dotnet-dump` before any restart gave the field table (full table in #440):

- `MachineHost`: `FramesRun=23669`, `TicksRun=_deadline=15172401504`, `LastFrameMs=3.965973`,
  `instructionsAtTickStart=108818277`, loop ticking in `Tick()` — no thread on `_gate`.
- `M68000`: `_halted=true`, `_stopped=false`, `_busFaulted=true`, `_resetPending=true`,
  `_acknowledge=Spurious`, `_acknowledgeLevel=6`, `_faultAddress=0xFFFFFFFC` (`0xFFFFFFF0 | 6 << 1`
  — the interrupt-acknowledge cycle), `_sr=0x2600`, `_frameFetchPc=0xE0AC78` (EmuTOS ROM).
- `SystemControlUnit`: `_mfpLevel=6`, `_resolvedLevel=6`, `_vbl=true`.
- `TimersAndEvents`: `_pending=_enabled=_masked=_inService=0`, `_irqAsserted=false`, `_r` all zero
  (just reset).

## 2. The three linked faults, fixed (`a8e4ea55`)

1. **The MFP's `/RESET` left the SCU's MFPINT level at 6** (`Chips/TimersAndEvents.cs`).
   `ResetRegisters()` set `_irqAsserted = false`, so `ApplyReset()`'s `UpdateIrq(record.Instant)`
   returned on its first line (`asserted == _irqAsserted`, both false) and never called
   `_scu.SetMfpInterrupt(false, …)`. The latch is now left to `UpdateIrq` (and `Reset()` drops it at
   a cold reset). **Oracle:** Hatari `src/mfp.c:519` `MFP_Reset` clears `IPRA/IPRB/ISRA/ISRB/IERA/
   IERB/IMRA/IMRB/VR` and sets `IRQ = 0`, `IRQ_CPU = 0`; Steem `mfp.cpp` `UpdateIrq` drives `Irq`
   from the selected source.
2. **A faulted acknowledge halted the CPU instead of taking vector 24** (`Cpu/M68000.Exception.cs`).
   `CheckInterruptAsync` turned the acknowledge's `BERR` into `_acknowledge = Spurious` / vector 24
   but left `_busFaulted` set by `Cycle()`; `EnterExceptionAsync`'s post-frame `if (_busFaulted)`
   then read a double fault and set `_halted = true`. The fault latches are cleared when the faulted
   acknowledge becomes the spurious vector. `design/cpu-core.md` §5 already states the rule.
   **Oracle:** Hatari `src/cpu/newcpu.c:3018` ("If none of DSP, MFP or SCC returned a vector during
   the IACK sequence, then we have a spurious interrupt … we use vector 24 and we jump to $60");
   `Exception_ce000` halts only for `nr == 2 || 3`. Steem `mfp.cpp` `Iack` sets
   `vector = EXCEPTION_SPURIOUS_EXCEPTION` and enters the exception; `cpu.cpp:1493` halts only on a
   bus/address error in group-0 handling.
3. **`/RESET` could not revive a halted 68000** (`Cpu/M68000.cs`). `Run()` returned on `_halted`, so
   `ResetNetwork.Release`'s `LatchResetPin()` only set `_resetPending = true` with no coroutine left
   to sample it. The loop now waits on `Wires.Reset` while halted (`WaitWhileHaltedAsync`) and
   re-enters `ResetSequenceAsync` on the release — the STOP path's own edge rule. **Oracle:** Hatari
   `newcpu.c:3966` `cpu_halt_clear()` / `m68k_reset2` clears `halted` before the reset vectors;
   Steem `cpu.cpp:1248` `m68k_halt` comment: "there are hardware ways to restart it (ijor)".

Design notes updated: `design/cpu-core.md` §5, `design/timers-and-events.md` §5.

## 3. Witnesses, red → green

| row | parent `e3e80ce4` | after `a8e4ea55` |
|---|---|---|
| `check-timers-interrupts` — `TheResetAndTheLevel` | **FAIL** — level 6→6, no IPL release record (`IPL 6 @32792 then ≠6 @-1`) | **ok** — Irq True→False, pending 0020→0000, level 6→0, `IPL 6 @32792 then ≠6 @34768` |
| `check-timers-interrupts` — `TheSpuriousInterrupt` | **FAIL** — marker `$00`, `halted True (halted at pc=000358 sp=0007eff4 t=20168)`, SR `$0000` | **ok** — marker `$5B`, halted False, stale 0→1, BusFaults 0→1, taken 1→2, SR `$2600` |
| `check-host-reset` — `TheHaltedPart` | **FAIL** — `halted True, marker $01, instructions 3 → 3` | **ok** — halted False, marker `$02`, instructions 3 → 311 |
| `check-timers-interrupts` | 3 of 59 differ (54 old + 5 new) | PASS — 59 assertions |
| `check-host-reset` | 1 FAIL (21 ok + 2 new) | PASS — 23 assertions |
| `cpu-tests --corpus mame --quiet` | 317 500 / 317 500 both columns | 317,500 / 317,500, exact-clock 317,500 (100.0 %) |
| folds / mono fold | `6b42ff6e… / 859b4816…` 939 · `bba91c42… / 1bcfebfc…` 929 | same |
| `check-scu-trace` / `check-mfp-trace` | green | green (goldens unmoved) |

`TheResetAndTheLevel` and `TheSpuriousInterrupt` live in `tools/validation-harness/TimersInterruptsChecks.cs`
(a bus-driven MFP bench, and a guest program that forces a level-6 request with no source behind it);
`TheHaltedPart` lives in `tools/validation-harness/CheckHostReset.cs` (an unmapped SSP + `ILLEGAL`
produces the double-fault halt; the host reset then runs the code at `$100` again).

## 4. Beside it

- The owner also reported the demo's **3D part flashes and some screens look off** — a separate
  rendering/display analysis phase, not folded into #440.
- The server was stopped for the diagnosis and fix (`pid 929480`), the dump deleted after the field
  table was recorded; the host is re-served from this merge for the owner's replay.
