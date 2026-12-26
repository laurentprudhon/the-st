# #531 — `Cpu.PC` at a frame boundary is `_au`: what a boundary sample means inside an exception entry — the record (study)

> **Session 2026-12-26** on `origin/main` `9ba46ff1` (#528's closing docs; sources unchanged above
> it — #551's docs-only `b61d28eb` merged while the sitting ran and is merged into the branch),
> branch `531-cpu-pc-boundary`, worktree `/opt/data/the-st-wt/531-cpu-pc-boundary`. One harness
> commit `34f6fcc2` (the #519 counter fixture's mask) and this docs commit; merged as `f016e98a`
> (PR #589). Ticket #531, claimed
> and closed this sitting. **Machine unchanged** — `src/TheST.Machine` diff empty, no fold moved,
> no bless owed; `scripts/validate.sh` was not run (tooling and docs only, the owner's ruling in
> the `the-st-analysis-toolchain` skill): the evidence is `check-input-inject` **44 ok, 0 FAIL**
> (53.5 s of the stated 120 s budget), `scripts/check-layers.sh` PASS (16 `ok`), the two builds
> `0 Warning(s), 0 Error(s)` and the scratch instrumentation removed.

## 1. The answer, in four paragraphs

**1. What `_au` is at a frame boundary.** `Cpu.PC` is `M68000.PC` = `_au` (`M68000.cs:301`), the
die's address adder (`#195`, `#208`), sampled at `f × Ticks.Frame` = `f × 641 024` ticks — an
instant, not an instruction boundary. At an instruction boundary the adder is the next word to
fetch: `IRD` is the opcode at `_au − 4` (`M68000.cs:1531-1536`, `AtEqualsConsumed`), so the opcode
sits at `PC − 4` (two prefetched words sit behind the adder). Inside an instruction the adder is
the instruction stream's read position — each stream read moves it by two (`FetchAsync`'s
`_au += 2`, `M68000.cs:948`; `ReadQueueWordAsync`'s `_au = address + 2`, `:1358`) — and the
shift, multiply and divide loops use it as their counter (`AuEqualsDataRegister` → `m_au =
ext32(m_da[rx])`, `AuMinusOne`/`AuPlusOne`, `BranchCondition.Auz`), so there it is a count. Inside
an exception entry `EnterExceptionAsync` writes the frame at `_ssp − (group0 ? 14 : 6)`
(`M68000.Exception.cs:378`) and reads the vector long at `4 × n` (`:422`) at those explicit
addresses — neither moves the adder — and only the entry's closing `RefillAsync(newPc)` sets it
to the handler (`_au = target + 4`, `M68000.cs:1240/1268`). So a boundary sample inside an entry
is whatever the faulting instruction's last stream read left: a scratch value, neither the vector
cell nor the handler.

**The ticket's reading is that scratch value, because the fixture's guest had crashed.** The
ticket's literal ROM (`move.w #$2000,sr` — every level unmasked — with only the VBL's `$70`
installed) reproduces `pc = 000008` on frames 1–8 and the 45 859 instructions at frame 6, and the
counter reaches `0006` by frame 6 — but the boundary state is `_au=00000008 _at=00000004
IRD=00E0 SR=2204 SSP=0007977A LastFrameVector=4 _entryState=PushSr` inside a **vector-4
illegal-instruction entry**: the SCU raises the horizontal blank (HBL, level 2, autovector `$68`)
on all 313 lines (`design/crossings.md:158`, the 2026-11-11 correction), the guest installs no
`$68` handler, so the first line end after the unmask (t = 6 128) took a level-2 autovector through
the unset `$68` cell (ROM long 0) to `$000000`; the reset vector's own words (`0007 00E0 3000 …`)
ran as `ORI.B #$F0,D7` and an illegal opcode, vector 4's cell (`$10`) is 0 as well, and the guest
looped through vector 4 for the rest of the run (7 589 illegal entries in 2 frames; SSP fell
22 662 bytes — 3 777 six-byte frames — by frame 1). The level-4 VBL handler still ran once a
field from the storm (the storm's SR 2204 masks level 2 and leaves 4 > 2), which is why the
counter row was true and said nothing about what the CPU was doing at the sample. The ticket's
frame-5 `000006` did not reproduce at `9ba46ff1`, at #519's landing `497c8c37` or at `23d01d64`
(all frames `000008`): it is the same scratch cell at another point of the storm's 168-tick cycle
— a `probe --lines-at 2` sweep of one frame reads `000008` ×253, `000006` ×30, `000004` ×29 and
one real handler line (`e0302e`).

**2. Which value is "the executing PC".** The machine's latch for the instruction's own address
is `_at` (the decode's `AtEqualsConsumed`: `m_at = m_au` at the boundary → `_at = _au − 4`); the
corpus's `cpu-tests --corpus mame --clocks` columns are its own answer (317 500 records; 76 958
framed, `vector ≠ 0`; 240 542 clean): on the clean records `fetch_ptr == pc_counter` on 239 312
of 240 542 (the other 1 230 are the STOP seam's `+2`); on the framed records `fetch_ptr ==
pc_counter` on all 76 958, and the frame's saved PC is its own per-script declaration — `frame_pc
== pc_counter` 9 503 (12.3 %), `== ir_addr` 16 276 (21.1 %), `ir_addr + 2` 43 002 (55.9 %), `+4`
11 876 (15.4 %), `+6` 2 782, `+8` 1 034, `+10` 85; `frame_pc − pc_counter` is −2 on 27 225
(35.4 %), −4 on 16 975 (22.1 %) and 0 on 9 503. So `_at` (`ir_addr`) is the instruction's
address, the boundary cells are the adder and the fetch pointer, and `LastFramePc`/`LastFramePcCounter`/
`LastFrameFetchPointer` are the `#if DEBUG` exception instrument (`M68000.Exception.cs:367-372`).
The corpus's `pc` is this same adder convention (`m_au`, opcode at `pc − 4`), which is what
`Cpu.PC = _au` is.

**3. What each reader promises (the call).** The boundary sample is the adder; the limit is
documented per reader (design + reader doc), and `Cpu.PC` stays `_au`. The one projection that is
wrong is the debugger's next-instruction line — it formats at the adder — and it is filed
**#588** (a code slice this session could not take without a machine surface change).

| reader | reads | the promise | the call |
|---|---|---|---|
| `Cpu.PC` / `M68000.PC` | `_au` | the 68000's address adder (`#195`, `#208`) | unchanged |
| `probe` `pc` (envelope; `frames.csv`, `state.csv`, `lines-F.csv`; `cycles.txt`'s `pc=`; `ReplayProbe.Pc`) | `_au` at `f × 641 024` | the adder at the tick sample — the next fetch address (opcode + 4) at an instruction boundary, the stream's position inside an instruction, a leftover inside an exception entry | documented limit — `design/machine-debugging.md` §4.1 (rewritten) and §4.5 |
| `keys --stop-when-pc LO:HI` (`RunConditions.Holds:71`) | `_au` at the boundary | holds on the adder at the boundary: can hold mid-entry (`000008` is in `[0, $FFFF]`) and can miss a handler that ran between two boundaries | documented limit — `design/analysis-toolchain.md` §7.1 keys row |
| `Breaks.AtPc` (`Breaks.cs:172`) | `_au` at every engine boundary | the same sample | documented limit — §3.4 table row |
| `boot` desktop sampling (`BootCommand.cs:751,896,1206,1228`) | `_au` once a frame | a 128 KiB window / a 16-byte wait box; a mid-entry sample is a stray value inside the heuristic | documented limit (coarse by design, no change) |
| ledger PCs (`MachineDebugger.cs:306,329,356`) | `_au` at the drain boundary | "the prefetch PC" (already named so) | documented limit, already named |
| `CpuView.NextInstruction`; seam `debug-cpu` `next` (`CpuView.cs:99`, `DebugProjections.cs:129`) | `InstructionText.Format(view, Cpu.PC)` — the adder | "the next instruction" | **wrong**: at a boundary the opcode is at `PC − 4`, so the line decodes the word after the opcode → filed **#588** |
| seam `debug-emutos` with no argument (`DebugProjections.cs:53`) | `EmutosProject.Containing(Cpu.PC)` (`EmutosProject.cs:59`) | the statement whose range contains the adder | documented (containment, not "the executing statement") — §4.1 paragraph |

**The next-instruction witness.** On the corrected counter guest (mask level 2) at a frame
boundary the machine is at its spin: `IRD = 60FE` (`bra.s $E03016`), `_at = $E03016`, `Cpu.PC =
_au = $E0301A`, `trace.txt` shows `e03016 60fe` — and `CpuView.NextInstruction` returned
`E0301A: 4E71 nop` (the pad word after the branch). `check-debugger`'s row cannot see it: it
compares `NextInstruction` with `InstructionText.Format(machine.View, debugger.Cpu.PC)`
(`CheckDebugger.cs:358-361`), the same call; the desktop breakpoint's printed line
(`move.w 12(sp),$0C0000 at $E2D0FA`) is only plausible by accident.

**4. Is `Cpu.PC` right?** Yes. It is the die's adder (§1); the corpus's `pc` is the same
convention; the frame's own fields are per-script declarations measured by the `#76` columns. The
machine's cell is not redefined for a reader's convenience.

## 2. The readings (the witnesses, uncommitted scratch)

The ticket's fixture was rebuilt from its literal words (`$E00000`: `$E03000`
`13FC 0000 00FF 820A` = `move.b #0,$FF820A`; `23FC 00E0 3020 0000 0070` = `move.l #$00E03020,$70`;
`46FC 2000` = `move.w #$2000,sr`; `60FE` = `bra.s *` at `$E03016`; four `4E71`; handler at
`$E03020` `3039 0000 0400`, `0C40 0006`, `6C06`, `5279 0000 0400`, `4E73`).

| reading | result |
|---|---|
| `probe --rom … --frames 6 --frames-csv` (pre-fix ROM) | pc `000008` on frames 1–6 (8 with `--frames 8`); instructions 7 704 / 15 335 / 22 966 / 30 597 / 38 228 / **45 859**; `keys --peek f:400:2` 0001…0006 |
| the same ROM with the reset mask (`move.w` removed) | pc `e03016` on every frame — the witness's builder puts the `bra.s *` at `$E03012`, its next fetch `$E03016` (the brief's `e0300e` was another spelling) |
| the boundary state (§ scratch partial + print, removed) | frame 1 t=641016 `au=00000008 at=00000004 aob=00000012 ird=00E0 ir=3000 sr=2204 ssp=0007977A inInstr=True word=00E0 lastFramePc=00000004 fetchPtr=00000008 pcCounter=00000008 irAddr=00000004 vec=4 entry=LoadPc`; frame 6 `aob=0005D8B2 entry=PushSr` |
| the exception hook (`EntryObserver` on `EntryState.Vector`), 2 frames | 7 592 entries: **1 HINT** (t=6 128, level 2, `sr=2000 ssp=0007F000 au=00E0301A at=00E03016` — the last real guest state), **7 589 vector-4 illegal** entries (`inl=0`), **2 VBL** (t=534 472, t=1 068 832, level 4) |
| `trace.txt` (`--trace 0:1`) | `e03000 13fc`, `e03008 23fc`, `e03012 46fc`, `e03016 60fe` ×…, then from t=6 264 `000000 0007` / `000004 00e0` for ever; the VBL handler at `534608 e03020 3039`, … `534816 e03032 4e73` → `534896 000000` |
| `--lines-at 2` pc sweep (313 rows) | `000008` ×253, `000006` ×30, `000004` ×29, `e0302e` ×1 |
| `probe` at #519's landing `497c8c37` and at `23d01d64` (pre-#527) | `000008` on frames 1–6 — the frame-5 `000006` does not reproduce on any of the three trees |
| control — mask level 2 (`46FC 2200`, the fixed fixture) | pc `e0301a` frames 1–6 (the `bra.s *` at `$E03016` + 4), 96 107 instructions, 7 VBL entries in 6 frames; `keys` counter 0001…0006 by frame 6; boundary state `au=00E0301A at=00E03016 ird=60FE ir=4E71 next=[E0301A: 4E71 nop]` |
| control — `$68` and `$70` both installed (handler `$E03040`), every level unmasked | pc `e03024` frames 1–6 (the `bra.s *` at `$E03020` + 4), 93 645 instructions, 481 entries in 6 frames |
| the corpus, `cpu-tests --corpus mame --clocks` | 317 500 records; framed 76 958 / clean 240 542; the per-column counts of §1.2 |

## 3. What moved, and what did not

- `34f6fcc2` — `CheckInputInject.BuildCounterRom`: `move.w #$2200,sr` (mask level 2) and the
  comment naming the HBL; the check's header and the fixture's doc comment updated.
  `check-input-inject` **44 ok, 0 FAIL**, 53.5 s. The counter's own value sweep is unchanged
  (`0001`…`0006` by frame 6 — the check's rows are derived from it, no row edited).
- the docs commit — `design/machine-debugging.md` §4.1 (`pc` is the adder at the tick sample)
  and §4.5 (the #531 law), `design/analysis-toolchain.md` §3.4 (`Breaks.AtPc`), §4.1 (the PC a
  view reads), §7.1 (the `keys` row's `--stop-when-pc`), §9 (`check-input-inject` row's mask),
  the brief rewritten as the closing state, `docs/handoffs/the-st-588-debugger-next-instruction.md`.
- `src/TheST.Machine` diff empty; the folds and the desktop frame untouched (no boot run, and
  none is owed: the machine was not touched).

## 4. Findings beside the ticket

- **the #519 counter guest's mask — fixed in `34f6fcc2`.** `move.w #$2000,sr` with only `$70`
  installed took the HBL (level 2, `$68`) through an unset cell on the first line end after the
  unmask and stormed at 0 through vector 4 for the rest of the run; the counter still counted
  from the storm (mask 2 < 4), so the witness's rows passed over an illegal-instruction storm.
  The fixture masks level 2 now (`move.w #$2200,sr`).
- **`CpuView.NextInstruction` / `debug-cpu`'s `next` decodes at `Cpu.PC` — filed as #588.**
  The word after the opcode at an instruction boundary; the fix needs the instruction's own
  address (`_at`), which `ICpuView` (`CoreView.cs:24-63`) does not carry — a frozen-surface
  decision for the owner. `debug-emutos` with no argument reads the same sample through
  `Containing` (containment) and is documented as such.

## 5. Traps that were real

1. **The witness fixture is a hypothesis about the guest too.** The ticket read "the guest's
   level-4 VBL handler is running, the counter advances" and concluded the sampled CPU was in a
   handler; the counter row was true (mask 2 < 4 enters the handler from the storm) and the
   sampled CPU was inside an illegal-instruction entry. Dump `_au`/`_at`/`IRD`/`SR`/`_entryState`
   and hook `EntryObserver` before reading a boundary value as "the handler's".
2. **The level-2 autovector is the SCU's HBL, raised on all 313 lines** (`design/crossings.md`),
   so any guest that unmasks past level 2 needs a `$68` handler or mask 2; TOS's own mask does
   this. The witness's spin guest hid it (`bra.s *` with the reset mask).
3. **`probe`'s pc is the adder at an instant** — the brief's frame-5 `000006` is another phase
   of the same cell (the 168-tick storm cycle), so a single frame's value is not a stable row:
   sweep (`--lines-at`) before believing a pattern.
4. **A boundary sample inside an entry is neither the vector nor the handler** — the frame writes
   and the vector long use their own addresses; only the closing refill sets `_au`.
5. **`CpuView.NextInstruction`'s own witness row is a tautology** (`Format(view, PC)` compared
   with `Format(view, PC)`): read the printed line, not the ✓.

## 6. The bar as it stands

- `check-input-inject` **44 `  ok  `, 0 FAIL**, 53.5 s (Debug harness), on `34f6fcc2`'s tree.
- `scripts/check-layers.sh` PASS, 16 `ok`; `TheST.sln` Debug and Release `0 Warning(s), 0
  Error(s)`.
- `src/TheST.Machine` diff empty; no fold or golden touched.
- The handback is PR and merge; the successor brief is `docs/handoffs/the-st-588-debugger-next-instruction.md`.
