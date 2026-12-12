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

**The blessing — owner, 2026-12-12: "bless the folds" — is recorded here as the pair's authority.** The 800-
frame pair at 789 is the machine's own timing from now on; a later ticket that moves it again inherits this
line and must bring its own reason.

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

## The bar, as it stands

**On the merged tree** (`84a59ab`'s #232 and #239 brought in before the gate), because a merge that changes
graded paths owes its own reading:

`scripts/cpu-shape-check.sh 84a59ab`, stamp `20261212T110621Z`, clean tree — **every row green but G8's
absolute half**: corpus 317 500 / 317 500 both columns, 127 files; the **folds at the blessed values**
(`a92b5f47…` / `53ce4ce5…`, desktop 789, 37 648.3 pops; mono `c53961fa…` / `2f53134c…`, desktop 780,
7 199 111 instructions, 40 332.3 pops); interface `cpu-surface` PASS, `comment-states` 0 findings, `gen.py`
Sync+Folded. G8 read parent `8.58 / 8.20 / 8.49` vs child `7.97 / 7.88 / 7.97` ms — deltas `−0.68 / −0.09 /
−0.70`, **median −0.68 ms on the desktop**, i.e. the child faster, and both sides above the 7.00 budget on a
box reading load 2–3.

`scripts/validate.sh`, stamp `20261212T105108Z` — **every row green but the same G8 half**: the layer
invariant, G4, T1, the stores, the FDC/drive/write/disk/cadence/loader rows, the device view, `check-reset`
(#239's split rows included), `check-controllers` 29, `check-input-view`, `check-input-post`, `check-host-reset`,
G9's four rows, the boot at 789 with G3 silent and the desktop's face identical (389 / 1 307), G1 (4 877 150
digest words, identical), G2, G7, and G8 at **7.66 ms a frame of 20.03 — 6.88 on the desktop**, n 1 179.

**G8's reading, taken apart, because this ticket's number is not the cost.** Three `boot --frames 1400` runs of
each tree on the same quiet minutes before the merge (`c83d4ff` in a throwaway worktree, this tree):

| tree | `frame_mean_ms` | on the desktop | `frames_to_desktop` | `pops_per_frame` |
|---|---|---|---|---|
| parent `c83d4ff` | 7.39 · 7.36 · 7.32 | 6.77 · 6.86 · 6.87 | 786 | 37 646.5 |
| this tree | 8.02 · 7.85 · 7.82 | 7.38 · 7.27 · 7.32 | 789 | 37 648.3 |

and the same pair at **2 400 frames**, where both means have settled:

| tree | `frame_mean_ms` | on the desktop | `frame_n` |
|---|---|---|---|
| parent `c83d4ff` | 7.44 | 6.80 | 1 179 |
| this tree | **7.47** | **6.88** | 1 179 |

So the cost of this ticket is `+0.03 ms` a frame on the long window and **nothing per frame at all**: the
pops moved by 1.8 in 37 646 (the boot's three extra frames), the subscriptions by 0.002 %, and the
suspensions by 31 in 41 000. What the 1 400-frame rows see is their own window: the settle cut starts 150
frames *after the desktop appears*, so a boot that is three frames longer measures three frames earlier
relative to the desktop's own startup burst — the 1400-frame reading moves by a few tenths for a change that
costs nothing once the window is longer than the burst. On the merged stamp the child reads **faster** than
its parent; every stamp today has both sides above 7.00 on a loaded box, where the same tree read ~6.9 last
night.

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
