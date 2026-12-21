# #493 — Gods disk 1 hangs on LOADING GAME again (HALT at frame 9971, pc=046e38) and reset does not revive it

> **Brief written 2026-12-21 on `origin/main` `c068f707`** (owner's sitting round 3, ticket #412;
> siblings #492 braindamage after the 3D part and #494 Xenon II disk 2). The owner's sentence,
> verbatim:
> *"the Gods disk 1 still doesn't execute until it asks for disk 2 : it stays stuck on a "Loading
> game" screen, then reset doesn't work"*
>
> **This is a regression of #417's own witness** (closed 2026-12-19 by `609251fc`). Read
> `docs/handoffs/the-st-417-gods-loading.md` and #417's body + closure comment *first*: the loader's
> trace-mode decryption (handler at `$021d20`, the key `prev dword + *(u32)0x0008`, the `$CF47`
> test, the stage-1 LCG stream at `$0451e2`/`$04529a`, the epilogue at `$045232` → `$0457a2`) is
> already documented there — do not re-derive it. Load `the-st-machine-debugging` and
> `the-st-handoffs` before the first step.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-493; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 493-gods-loading-again /opt/data/the-st-wt/493-gods-loading-again origin/main
cd /opt/data/the-st-wt/493-gods-loading-again
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset check-host-reset; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

Expected readings (re-taken on `c068f707`, 2026-12-21):

```
check-probe        42 ok
check-trace-diff   18 ok
check-fdc          80 ok
check-phases       14 ok
check-bus          24 ok
check-reset        25 ok
check-host-reset   23 ok
```

## 1. What the tree hands you (measured on `c068f707`)

| fact | value |
|---|---|
| the image | `/opt/data/the-st/store/b5a61f03c83e504c.stx` — "Gods (Disk 1 of 2).stx", 1 878 258 B Pasti `.stx`; the same file #417's closure witness used |
| #417's fix | `609251fc` — FDC: cancel the published transfer on a new command or Force Interrupt (`Floppy.CancelTransfer`; 3 `check-fdc` rows, now 80 `ok`); gate `runs/20261219T131026Z`; folds then `6b42ff6e… / 859b4816…` colour, desktop 939 |
| #417's witness, on `609251fc` | `boot --frames 15000 --floppy store/b5a61f03c83e504c.stx --frame-out … --out …` → `cpu_state=running`, `bus_faults=16`, `disk_commands=1002`, the frame-out the **"PLEASE INSERT DISK 2"** prompt |
| the regression, on `c068f707` | same command: `probes.log` ends `frame 9971  HALTED  halted at pc=046e38 sp=ffffffee t=6391477704`; `run.state` `frames_asked=15000  frames_run=9971  pc=046e38  bus_faults=29  disk_commands=927  disk_dropouts=0` |
| the same command on `dca5b66f` (after #452, **before** #467) | `frame 9992  HALTED  halted at pc=046e38 sp=ffffffee`, `frames_run=9992`, `bus_faults=29`, `disk_commands=927` — **the same halt pc** |
| the same command on `f06be866` (Merge #440, **before #452**) | **passes**: `frames_run=15000`, `cpu_state=running`, `pc=006fd8`, `bus_faults=16`, `disk_commands=1002` — identical to #417's closure witness |
| the machine diff across the three | `f06be866 → dca5b66f`: only `7fdc0d35` (#452), `src/TheST.Machine/Chips/SystemControlUnit.Phases.cs` (`AckStrobe`, 13+/4−); `dca5b66f → c068f707`: only `e4d77ff9` (#467, the same file) — **the bisect is done: the answer rule broke it** |
| the last probes before the halt | `frame 9950 pc=021ccc` (the loader's `$021c8e` routine band: the Read Track into `$4559e` / the DMA-address poll at `$021c98` from #417) → `frame 9971 HALTED pc=046e38 sp=ffffffee` — a different fault point than #417's (`$0457a2`, halt at 10228, `pc=0457a6`) |
| reset | host command `reset` (`src/TheST.Emulator/Seam/Commands.cs:138`, `MachineHost.Reset()`); `check-reset` 25 `ok`, `check-host-reset` 23 `ok`; #440's rule was `/RESET` leaves HALT (`docs/handoffs/the-st-440-after-halt-spurious.md`) |

## 2. The measurement — reproduce the halt

```sh
H=tools/validation-harness/bin/Release/net11.0/validation-harness
$H boot --frames 15000 --floppy /opt/data/the-st/store/b5a61f03c83e504c.stx \
   --out "$TMPDIR/gods" --frame-out "$TMPDIR/gods.ppm"
tail -2 "$TMPDIR/gods/probes.log"          # frame 9971 HALTED halted at pc=046e38 sp=ffffffee
grep -E '^(frames_run|pc|bus_faults|disk_commands|disk_dropouts)=' "$TMPDIR/gods/run.state"
```

`boot: never reached the desktop` is expected on both trees (the game replaces the desktop); the
witness is `frames_run`/the `HALTED` line and the frame-out picture (the "LOADING GAME" art at
the halt).

**What is ruled out**: #417's cause (`CancelTransfer` is in the tree; `check-fdc` 80 `ok`); the
image (same file as #417's pass); #467 alone (the halt is already there on `dca5b66f`, and on the
pre-#452 tree `f06be866` the boot passes with the closure witness's own numbers); every landing
before #452 (the only Machine diff between `f06be866` and `dca5b66f` is `AckStrobe`); the audio
(#424 was the separate PSG/DMA level question, #417's closure comment).

**The bisect is taken — start at the mechanism, not at the range**: the passing tree is
`f06be866` (`AckStrobe(a) = ((a + 16 + 15) / 16) * 16 + 8` — the pre-#452 formula), the failing
trees are `dca5b66f` (#452: the external-slot grid, `((a + 16 − 8 + 15) / 16) * 16 + 8`) and
`c068f707` (#467: the 4-tick grid, `((a + 16 + 3) / 4) * 4`). Both later rules changed the
answer for alignments the pre-#452 formula answered differently — the loader passes on the old
formula and fails on both newer ones, so the next observation is what the loader *measures* (a
timer/VBL count, a read-duration comparison) and which value the old formula preserved.
`git show 7fdc0d35 -- src/` is the whole machine diff to read first.

## 3. The asks, in order, each with its witness

1. **Name the landing** (the bisect above): quote the tree's boot result at each step; the first
   commit where the boot passes is the culprit's range.
2. **Name the mechanism** at the failing tree. The loader is the trace-mode self-decrypting one
   (#417 body): a wrong device answer or a wrong exception timing feeds it a wrong key and the
   next stage decrypts to garbage (then the CPU faults in a handler loop until HALT). Instruments:
   `analysis-cli probe --floppy … --frames 9990 --ring --trace 9955:9971` (or `boot --ring
   --probe-every 1`), and `--fdc-log`; registers/vectors via `--peek F:ADDR:LEN`. Suspects in the
   order to test them:
   - **#452's answer rule** (if the bisect lands there): a phase-0 assertion is answered in 6 clocks
     on that tree (one slot lost) instead of 4; a timing-sensitive loader reading the timer/VBL
     counts or comparing two read durations would take the wrong branch. Confirm: count the phase
     of the assertions in the frame around 9950–9971 (`check-phases`'s rule; the probe's `cycles.txt`
     is Debug-only), and compare the timer-B/VBL counts the loader reads (`$FFFA01`, `$FFFA21`,
     `_hz_200`) with the count the same code reads on the passing tree.
   - **$440's /RESET-leaves-HALT and MFP reset**: does the halt come from a stale IPL 6 (the #440
     class) or a genuine bus error? Read the `panic_*` fields in `run.state` (`panic_lives=27000004`,
     `panic_enum=290356` on this run), the stacked frame at `sp=ffffffee`, and the vector table
     around `$000008`/`$00000C`.
   - **#434's SCU wait / RDY-BG subscription** and **#426's pause machinery**: the last probes show
     the loader in its own Read Track band at frame 9950 — compare the FDC command/status sequence
     of `fdc.txt` against the one #417's analysis documented (Read Track `$E0` on track 5 side 0
     into `$4559e`, poll at `$021c98`, stop at `$45760`, `$D0` Force Interrupt at `$021cca`).
   - **#424's sound level table**: only if the change touches the PSG write path the loader could
     see — it is a level table, not a device answer; test order puts it last.
3. **The reset symptom** (owner: *"then reset doesn't work"*): after this halt, the page's `reset`
   must bring the machine back to the EmuTOS desktop. Reproduce it where `reset` can be issued
   (the host seam's `reset`, `Commands.cs:138`; a live `TheST.Host` on a spare port, or a bench
   over `MachineHost.Reset()`), and check what state blocks it — a stuck FDC BUSY, a stale
   interrupt level, or the 68000 still halted (`check-host-reset` 23 `ok` and `check-reset` 25 `ok`
   cover their own cases, so this is a new one). File the reset defect as its own ask in this
   ticket if it survives the halt's fix, or as its own ticket if the two are independent.

## 4. Instruments

- `validation-harness boot` (`--floppy`, `--frames`, `--frame-out`, `--out`, `--ring`,
  `--probe-every`, `--trace`, `--peek`) — the witness and the probes log; Release for long runs.
- `analysis-cli probe` (`--floppy`, `--frames`, `--fdc-log`, `--ring`, `--trace F0:F1`,
  `--call-lo/--call-hi`, `--peek`, `--ram-at F`, Debug-only `--write-watch/--read-watch` +
  `--watch-from/--watch-to`) — a `$FF8604`/`$FF8606` write watch is the FDC command detail the
  `fdc.txt` log does not carry.
- `scripts/hatari-oracle.py` — the reference (Hatari+Pasti reaches disk 2 with EmuTOS, per #417's
  comment); the ladder and swap-poll flags are in `the-st-machine-debugging/references/tools.md`.
- **Does not exist yet**: a headless way to issue the host `reset` from the harness (if you need
  one, say so in the record: `check-host-reset` is the closest bench).

## 5. The row that would catch it

- A machine-rule fix: its unit row lives in the check that owns the mechanism — `check-fdc` (80
  `ok` — the rows the #417 fix added are "Force Interrupt drops the Read Track transfer — transfer
  = null", "Force Interrupt gives DRQ back with the transfer", "Read Track publishes its transfer
  before the abort"), `check-phases` (14 `ok`), `check-bus` (24 `ok`), `check-reset`/`check-host-reset`
  (25 / 23 `ok`). A row that is red on the failing tree and green after is the red proof.
- A replay witness in the record either way: `boot --frames 15000 --floppy
  store/b5a61f03c83e504c.stx` reaching "PLEASE INSERT DISK 2" with `cpu_state=running` and
  `disk_commands≈1002` (the #417 witness's numbers), plus a reset after the halt returning the
  desktop.

## 6. What the fix costs in pair terms

A `src/TheST.Machine` fix moves the guest (speed or state) ⇒ `run.digest`/`run.stream` move and
need the owner's blessing — quote `boot --frames 1400` (Debug) on the branch beside
`scripts/cpu-shape-check.sh`'s constants, both tubes, and the two wake-chain goldens
(`check-scu-trace`, `check-mfp-trace`). A docs/instrument-only landing moves nothing.

## 7. Traps

1. **The halt is real, not a stuck-frame timeout**: `run.state` reads `cpu_state=running` while
   `probes.log` says `HALTED` — quote the `HALTED` line and `frames_run`, not the `cpu_state` field.
2. **`boot --frames 15000` is ~2 m 25 s** in Release; the 10 300-frame run of #417 is ~1 m 40 s. Do
   the bisect with the same `--frames 15000` on every tree, or the comparison means nothing.
3. **Do not "fix" the trace-mode protection**: the image runs untouched; Hatari and Steem reach
   disk 2 with EmuTOS (#417).
4. **The loader's own fault point moved** (`$0457a2` / halt 10228 in #417; now `pc=046e38` /
   halt 9971–9992): do not paste the old addresses into a new diagnosis without checking the
   `probes.log` of this run.
5. **A stashed/older tree needs its roms and vendor**: a detached worktree has no `roms/`; copy
   `/opt/data/the-st/roms/.` in, or every boot fails on a missing image (the tell is
   `DirectoryNotFoundException`).
6. **A `--floppy` alone cannot swap**: the second disk is `--insert-at F:PATH` (no `:PATH` remounts
   `--floppy`). For Gods the swap is not the issue — it halts before the prompt.
7. **The folds at the time of #417's pass were `6b42ff6e… / 859b4816…` desktop 939; today's are
   `90dd15a9… / d9c67e7d…` desktop 1121** — do not compare across the bus landings.

## 8. Reading list

- #417 body and closure comment (`gh api repos/laurentprudhon/the-st/issues/417`), and
  `docs/handoffs/the-st-417-gods-loading.md` (closing state + the loader map).
- `docs/handoffs/the-st-440-after-halt-spurious.md` (#440: `/RESET` leaves HALT, MFP reset drops its IRQ).
- `docs/handoffs/the-st-452-3d-flicker.md`, `docs/handoffs/the-st-467-after-md-wire.md` (the answer rules).
- `design/disk-loader.md` §5.4/§7 (STX ReadTime), `design/system-control-unit.md` §3/§5,
  `design/cpu-core.md` §5.
- `the-st-machine-debugging` — `references/process.md` (replay, probe, Hatari), `references/tools.md`.
