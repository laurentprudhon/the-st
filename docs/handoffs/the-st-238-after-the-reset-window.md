# `the-st` — `#238` after-record: the IKBD's reset window is a timer, not a character

**Written 2026-12-12, on `b59fc78` in the worktree `238-reset-window` (base `c83d4ff`, main after #213's
merge).** Debug from the worktree root, Release built for the gate. Two commits — the model with its rows and
the two re-blessed goldens, then the design rows — plus this record.

The ticket was `#238` ("the IKBD's reset window is one character here and 502 000 cycles in the reference"),
found beside #214 and filed against #146's rule. It said the question was "a ruling, not a fix"; it was both,
and the ruling is that the reference is right and this tree's window was a shortcut inherited from another
question's answer.

## The reference's reading, which is one function and one timer

| fact | where | what it says |
|---|---|---|
| the window's length | `hatari/src/ikbd.c:108` | `#define IKBD_RESET_CYCLES 502000` — "Number of cycles (for a 68000 at 8 MHz) between sending the reset command and receiving `$F1`" |
| who arms it | `:617` | `IKBD_Boot_ROM` → `CycInt_AddRelativeInterrupt(IKBD_RESET_CYCLES, INT_CPU8_CYCLE, INTERRUPT_IKBD_RESETTIMER)`, entered by both the `/RESET` pin and the `$80 $01` command (`:1924`) |
| who ends it | `:637-651` | `IKBD_InterruptHandler_ResetTimer` clears `bDuringResetCriticalTime`, clears `bMouseEnabledDuringReset`, and **sends `$F1`** (`IKBD_Cmd_Return_Byte_Delay(IKBD_ROM_VERSION, IKBD_Delay_Random(0, 3000))`) |
| what the window silences | `:1022` | `IKBD_Send_Byte_Delay` returns early while `bDuringResetCriticalTime` — no byte leaves, from any producer |
| what it latches | `:596`, `:1967`, `:1822-1848`, `:2223-2238` | the two "enabled/disabled during reset" flags and the both-disabled reversal (§5.3, #146's rule) |
| why the length matters | `:613-616` | the self-test's own comment: the timer models "the time needed for this part (eg Lotus Turbo Esprit 2 requires at least a delay of 50000 cycles or it will crash during start up)" |

So the window and the greeting are **one instant**, and the window is not a bookkeeping interval: it is the
time the ROM spends testing every key, and the part is silent for all of it.

## What the model does now

- `Controllers.ResetWindowTicks = 502_000 * 4` (engine ticks are 4 to a CPU clock; 2 008 000 ticks, 62.75 ms)
  — **one constant, and the comment says it is the reference's timer, not a measurement**;
- `BootRom` no longer queues `$F1`; it arms `_windowAt`. `Work()` closes the window at that date, and the same
  block sends the greeting — the reference's one handler, one instant;
- `NextWake()` treats the timer as a date like the clock's second, so the chip is awake when it expires;
- `QueueReport` refuses while the window is open and counts in `ResetWindowDrops` — `:1022`'s early return,
  and the counter is what lets a check see the silence;
- the self-test's stuck-key break codes are **held** (`_bootBreaks`) and sent at the close ahead of `$F1`:
  the test *is* the timer, so its answers belong to the instant the test ends;
- `_previous` is cleared at the close, which is the model's statement of `:575-576` (`ScanCodeState[] = 0` at
  the end of the self-test's walk): a key still held at expiry is a **make** to the guest, which is why
  EmuTOS reads `$9D $F1 $1D` for Ctrl+Alt+Del and why row 11 still passes.

## What moved, and why it had to

| witness | before (`c83d4ff`) | after |
|---|---|---|
| `frames_to_desktop` | 786 | **789** — 62.75 ms is 3.1 frames, and EmuTOS waits for `$F1` |
| `boot --frames 1400`, digest / stream | `a61f107a…` / `17fb76c0…` | **`a92b5f47…` / `53ce4ce5…`** |
| `pops_per_frame` | 37 646.5 | **37 648.3** |
| the desktop itself | bar 389, area 1 307, G5/G6 green | **identical**, G5/G6 green |
| `check-scu-trace` boot chain | 4 042 403 wakes, `fb8babd5…` | **4 043 855**, `ea296daa…` |
| `check-mfp-trace` boot chain | 130 006 wakes, `d96cd971…` | **125 755**, `f054d8ea…` |

**The finding is the boot's own length.** §5.1 said "nothing in a boot can tell that apart from Hatari's
63 ms", and that was half right: the boot cannot see the *window* — its `RESET` at tick 1416 is long before
TOS writes anything — but it *waits for the greeting*, so a 1.28 ms answer made the whole boot 62 ms short.
The desktop arriving at 786 instead of 789 was the model's shortcut showing.

The wake goldens moved in opposite directions, which is worth saying plainly: the scu chain gains 1 452 wakes
and the mfp chain loses 4 251 over the same 100 frames. Both are the same cause — three frames of the run
that used to be desktop are now the boot's busy final third, and the two chains weigh the boot and the
desktop's idle differently. Neither is a behaviour change; both are re-blessed with the ladder's own bisect
(agreed to 6 frames, first moved at 12).

## The falsifiers

Two mutations, both built and run from the tree, both restored by sha256 (`scripts/mutate-and-run.sh`, logs
under `/opt/data/cache/scratch/238/mutations/`):

| mutation | red rows |
|---|---|
| `window-is-a-character` — `ResetWindowTicks = 40_960` (the value the tree had) | **6**: the constant row (40 960 against the spelled 2 008 000), the handshake (the greeting at the command's own character), the window's close (`124 080`, not `2 091 120`), the stuck-key break's order, the make that follows it, and the new silence row |
| `silent-window-off` — `QueueReport`'s gate made unreachable | **3**: row 11's break now leaves before the greeting (`$1D` then `$9D` — the boot's own bytes overtaking the timer's), row 11's make, and the silence row, where the press inside the window arrives on the line at the timer's instant instead of being refused |

The second mutation is the one this ticket's first draft would have missed: the model had the timer and every
row was green with the gate deleted, because no row pressed a key *inside* the window. Row 29 exists because
that mutation said so.

## What is left, said plainly

1. **Hatari's 0–3 000-cycle jitter on the greeting** (`IKBD_Delay_Random`) is not modelled: one exact instant
   instead of a randomised one. It is invisible to every row here (a guest can only measure the window, and a
   random tail cannot be asserted), so it stays a documented gap rather than a defect.
2. **§5.3's rule is still Hatari's generalisation** of four published command pairs; #238 settled the length
   and left the rule where it was. A title that fails *inside* the correct window is a rule finding.
3. **The `--frames 800` witnesses in older records** quote "desktop 786" and the pair they measured on their
   own dates. They are dated statements and correct as such; `validate.sh` has used 1 400 frames since #173,
   and every live witness here is 1 400.
4. **`$13` (pause output) is not modelled at all** — the reference ignores it inside the window and honours it
   outside, and this tree has no pause flag to gate. Not this ticket's, and now visibly not, because the
   window is long enough for a guest to use it.
