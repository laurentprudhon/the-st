# `the-st` — `#214` the IKBD's reset input: executed, and the closing state

**Executed 2026-12-11 on the branch cut from `main` = `2daa630`** (`origin/main` has since moved to a
docs-only brief for #231 — `git diff --stat 2daa630 origin/main` touches one handoff file, so every number
below still describes the sources). The `RESET` instruction's `IKBD_Reset(false)` is now a receiver:
`Controllers.ResetKeyboard(long)`, one shared boot state, four rows in `check-reset` (13 → 17) and §5.1's
IKBD row rewritten. Code commit `421a8d9`; the after-record is `the-st-214-after-the-ikbds-reset-input.md`.

**Next ticket: #231** (the host layer v1 — "it runs, it serves, it shows the desktop"), whose brief is
already filed as `docs/handoffs/the-st-231-host-layer-v1.md`; the parallel alternative is **#213** (the
FDC's reset input), which has its own brief and touches nothing this ticket built.

## §1 — what the tree hands you

| the row's clause | the tree today |
|---|---|
| the receiver | `Controllers.ResetKeyboard(long)`, called from `ApplyReset()` at the top of the coroutine's loop; `/RESET` is the **fifth input** of the wait `Run()` already had (`Wires.Reset, _resetSeq`). `PinResets` counts the pin; `Resets` still counts the host's `$80 $01` — the two doors are counted apart on purpose |
| the boot state | one `BootRom(long)`, shared by the `$80` command and the pin (`ikbd.c:500-523` both reach `IKBD_Boot_ROM(false)`): both buffers emptied, the command parse state cleared, the key state and the firmware's cursors cleared, the hand's kept (`_closed`, `_phase`), the mouse relative at 1,1 with its origin at the top, the stick in `StickMode.Events` (`AUTOMODE_JOYSTICK`, `:558`), the scan restarted at column 1, `$F1` queued, the reset window opened |
| "the SCI is cleared" | a **date**, `_receiveBarrier = edge + CharacterTicks`: a command record landing before it is dropped by the sink and not counted received; one written after the edge lands past it. The owner's decision (2026-12-11): the receive side's clear, and the in-flight character dies. The log's cursor is **not** usable here — the engine materialises a record at its landing instant, so the log is empty at the edge |
| "the clock RAM kept" | the six BCD cells (`ClockCell(i)`) survive the edge; `IKBD_Reset(true)` — the cold variant that clears them (`ikbd.c:540-547`) — is not this instruction and is not modelled |
| the greeting | `TransmitOne` offers `$F1` at the edge; the ACIA drops it while unprogrammed (`design/input-path.md` §5.6 rule 1), which is what the boot's own `RESET` at tick 1416 does; `ResetWindowOpen` closes when the byte leaves |
| the rows | `check-reset`, 17 `ok`: the byte in flight (with a no-`RESET` control), the clock kept across the edge, the byte written inside the hold, and `$F1` read off the ACIA's registers with `$80`'s counter unmoved |
| the census | `design/emulator-limitations.md` §5.1's IKBD row is `documented`, modelled; M3's residue is now the FDC, the ACIA and the blitter |

## §2 — the residue that is not this ticket's

- **The FDC's reset input** — #213, its own brief; `Floppy`/`Disk` still have no reset entry point.
- **The blitter's `XRESET`/`XRES`** — the board and `customreset` disagree; a `read` row (§5.1), no model
  change until the owner rules.
- **The 6301 core and its ROM image** — #143. Everything this ticket landed is the firmware *transcribed*:
  the boot state is the model's reading of the reset path, never an instruction trace, and #143 is the part
  that would replace both.
- **The cold answer `$F0`** — the tree records `$F1` only ("on every release after the first"), and a
  reset's greeting is the warm one. Do not invent `$F0`.
- **The boot's own delay** — Hatari sends the greeting `IKBD_RESET_CYCLES` (502 000 cycles, ~63 ms) after the
  boot and keeps `bDuringResetCriticalTime` for the same span; this model offers `$F1` at the edge and closes
  the reset window when it leaves (~1.3 ms). Guest-invisible at boot (the ACIA is unprogrammed then, and TOS
  programs `$96` long after), but a guest that programs the ACIA and then resets sees a shorter window than
  the reference's — [#238](https://github.com/laurentprudhon/the-st/issues/238), filed with the row that
  would settle it.
