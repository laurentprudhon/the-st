#!/usr/bin/env bash
# ============================================================================================
# scripts/validate.sh — the gate of design/validation.md §3, as far as stage 1 can carry it.
#
# Rows run here:  the layer invariant (ADR 0016, #126), G4 (check-clocks), T1's packed-decimal
# conformance (#72: 525 312 silicon-captured cases against the matrix's cell), the stores' round-trip,
# the FDC against a synthetic track
# (#121), the drive and the media behind it (#122), the controller's write path through that drive
# (#124), the drive view's projection in TheST.Emulator (#126), G1 and G2 on the synthetic trace, the stage-1
# half of G3
# (assertions 1, 2, 6 and 7 must stay silent through every run), G7 (retention under a live reader),
# ADR 0008 §6's "never release" (the digest is absent from a Release build), ADR 0014's falsifier
# (no chip holds a store), the decode's 65 536-word table (#89: the family, the dispatch path and the
# static trap, against tests/680x0/decode-golden.txt), the witness (#132: the System Control Unit's and Timers and events'
# per-wake traces against their goldens, and each one's boot hash chain), the MFP's cheap rows (#136:
# the channel map and the three datasheet corners), the boot to the GEM desktop
# (G5, G6), G1/G2 on that boot, and G8 — the frame budget, in Release, with the host and the crossing
# count it was measured at.
#
# The host layer's rows (map #217, #231) are here too: the run loop, the RGBA expansion, the rectangle
# diff, ScreenGeometry and the seam's recorded session — headless, and none of them boots to a desktop.
#
# Rows NOT run here, and who owns them: M1 is the owner's (the pixels have no automatic witness).
#
# CI is permanently offline (ADR 0010): this script is the verdict, run by hand. Exit code 0 = pass.
# ============================================================================================
set -uo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root" || exit 1

stamp=$(date -u +%Y%m%dT%H%M%SZ)
stampdir="runs/$stamp"
mkdir -p "$stampdir"

fail=0
step() { printf '\n== %s\n' "$*"; }
ok()   { printf '   ok    %s\n' "$*"; }
bad()  { printf '   FAIL  %s\n' "$*"; fail=1; }

# ---- environment -------------------------------------------------------------------------
# The build host has no ICU, so every dotnet invocation needs the invariant switch, and DOTNET_ROOT
# lets the apphost find a runtime that is not under /usr/share/dotnet. The built executables set
# InvariantGlobalization themselves, which the release run below proves by unsetting the variable.
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

if ! command -v dotnet >/dev/null 2>&1; then
    for candidate in /opt/data/.dotnet /opt/data/dotnet "$HOME/dotnet" /usr/share/dotnet; do
        if [ -x "$candidate/dotnet" ]; then
            PATH="$candidate:$PATH"
            break
        fi
    done
fi

if ! command -v dotnet >/dev/null 2>&1; then
    echo "validate.sh: no dotnet on PATH" >&2
    exit 1
fi

export DOTNET_ROOT="${DOTNET_ROOT:-$(dirname "$(command -v dotnet)")}"

harness() { "$root/tools/validation-harness/bin/$1/net11.0/validation-harness" "${@:2}"; }

echo "The ST — validation (stage 1: the loop, the clock arithmetic, the stores)"
echo "runs in $stampdir"

# ---- build -------------------------------------------------------------------------------
step "build — Debug and Release (warnings are errors in both projects)"
for config in Debug Release; do
    log="$stampdir/build-$config.log"
    if dotnet build TheST.sln -c "$config" >"$log" 2>&1; then
        warnings=$(grep -oE '[0-9]+ Warning\(s\)' "$log" | tail -1)
        errors=$(grep -oE '[0-9]+ Error\(s\)' "$log" | tail -1)
        ok "$config build: ${warnings:-?}, ${errors:-?}"
    else
        bad "$config build failed — see $log"
        tail -n 20 "$log"
    fi
done

# ---- ADR 0016's layer invariant (#126) -----------------------------------------------------
# The Emulator project appeared with the drive view, and ADR 0016 §5 asks for the check with the
# first host project: the graph, the TFMs, the Machine's banned host facts and the Emulator's
# portability, all of them things a commit can break while the build stays green. Not a gate row
# (G1-G8 keep their meaning) but a precondition of them: a Machine that has learned File.Open has
# no digest anyone can trust.
step "layers — Host → Emulator → Machine, the TFMs, the banned host facts and no web stack below (ADR 0016, ADR 0020)"
if bash scripts/check-layers.sh >>"$stampdir/check-layers.log" 2>&1; then
    ok "layers: $(grep -c '   ok' "$stampdir/check-layers.log") assertions, no edge up"
else
    bad "layers: the project graph, a TFM or a banned host fact has moved — see $stampdir/check-layers.log"
    tail -n 20 "$stampdir/check-layers.log"
fi

# ---- G4 ----------------------------------------------------------------------------------
step "G4 — the clock arithmetic is ADR 0001's (check-clocks, pure arithmetic)"
if harness Debug check-clocks | tee "$stampdir/check-clocks.log"; then
    ok "G4"
else
    bad "G4"
fi

# ---- T1, the hardware-captured packed-decimal table (#72) -----------------------------------
# 525 312 cases captured from silicon (flamewing's verifier: a Model 1 Genesis and a Model 3 VA2):
# every ABCD/SBCD (dst, src, X, Z) and every NBCD (dst, X, Z), the result and all five flags, against
# the matrix's own cell. The corpus is the other half — cpu-tests grades the instruction around the
# cell — and this row is what makes the BCD families hardware-green rather than corpus-green.
step "conformance — T1's packed-decimal table, 525 312 cases (#72)"
if harness Debug check-conformance | tee "$stampdir/check-conformance.log"; then
    ok "conformance"
else
    bad "conformance"
fi

# ---- the corpus still runs (#69's residue, #72's S4) ----------------------------------------
# The corpus is vendored, not tracked (`scripts/fetch-m68000-tests.sh`), so this row SKIPS loudly on a
# tree that has not fetched it — a row that cannot run is not a row that passed. What it catches is the
# failure #69 was: the instrument not running at all, which no other row in this gate can see.
corpus_file=tests/680x0/mame/ADDX.b.json
if [ -f "$corpus_file" ]; then
    step "corpus — the instrument still runs: one opcode file (cpu-tests, #69/#72)"
    if harness Debug cpu-tests --corpus mame --file ADDX.b --quiet > "$stampdir/corpus-smoke.log" 2>&1; then
        ok "corpus smoke — 2 500 records, see $stampdir/corpus-smoke.log"
    else
        bad "corpus smoke"
    fi
else
    step "corpus — SKIPPED: $corpus_file is absent (scripts/fetch-m68000-tests.sh)"
fi

# ---- the bus's arbitration (#162) ------------------------------------------------------------
# The core's half of the bus protocol — the manual's Figure 5-18(a) in BUS CONTROL. Its rows are
# the design's table (ADR 0019 §4.1, seventeen transitions written as (state, R, A) → (state, G, T)),
# the S0/S1 hold, the delayed grant, the two-stage synchroniser, and the hook: an instruction run
# with BR asserted ends its cycle with BG up, and the same instruction with none ends it with BG
# down and the unit still in `top`. That last pair is the "inert without a requester" claim in
# executable form — the corpus and the boot pair are the same claim at scale, and this row is what
# a future wiring ticket can move without silently changing what the unit does.
step "arbitration — BUS CONTROL: seven states, seventeen transitions, the hold, the delay (#162)"
if harness Debug check-arbitration | tee "$stampdir/check-arbitration.log"; then
    ok "arbitration: $(grep -c '   ok ' "$stampdir/check-arbitration.log") assertions, 17 transitions of ADR 0019 §4.1"
else
    bad "arbitration — see $stampdir/check-arbitration.log"
fi

# ---- the bus's wires (#163) -------------------------------------------------------------------
# The grant chain as the board carries it: `BR` and `BGACK` wired-OR with two drivers each and a
# *reported* conflict (ADR 0007) where a second master acknowledges, `BG` point to point through the
# relay whose pass-through adds no record (crossings.md §5), the owner select answering whoever
# holds `BGACK`, and a disk burst's own six records — BR -> BG -> BGACK, the grant falling on the
# acknowledge, the acknowledge and the request together at the end. Every row is the design's
# sentence; the burst row reads the record stream, never the model's counters.
step "bus — BR / BG / BGACK, the resolvers, the relay and the disk burst's six records (#163)"
if harness Debug check-bus | tee "$stampdir/check-bus.log"; then
    ok "bus: $(grep -c '   ok ' "$stampdir/check-bus.log") assertions"
else
    bad "bus — see $stampdir/check-bus.log"
fi

# ---- the reset line (#101) --------------------------------------------------------------------
# The wire's own account, then its receivers. One `RESET`, one `STOP`: two records low then high,
# 496 master ticks between them (124 clocks at four ticks a clock), the release at or before the
# instruction's one read ($104, FC=6), and the pin answering the level — true inside the hold,
# false after the release. The receivers' half is the edge rule: a register written before the assert
# is cleared (MFP `VR`, PSG `R0`, U400's `SYNCSEL`), one written *inside* the hold survives
# the release, two records cost one clear, and a program with no `RESET` clears nothing. And the row
# that does *not* clear: the Shifter's `$FF8260` across the edge, because that part has no reset pin.
step "reset — /RESET's two edges, the 496-tick hold, the receivers and the edge rule (#101)"
if harness Debug check-reset | tee "$stampdir/check-reset.log"; then
    ok "reset: $(grep -c '   ok ' "$stampdir/check-reset.log") assertions"
else
    bad "reset — see $stampdir/check-reset.log"
fi

# ---- the trace exception's sampling instant ---------------------------------------------------
# TPEND is sampled at the instruction's start ("if the T bit is asserted at the beginning of the
# execution of an instruction…"): the instruction that sets T is not itself traced, and a trace
# handler's RTE lets its target run once before the next trace is owed. The disk boot of #6 caught
# the end-sampled boundary looping on the first decrypted instruction.
step "trace — TPEND is sampled at the instruction's start (check-trace)"
if harness Debug check-trace | tee "$stampdir/check-trace.log"; then
    ok "trace: $(grep -c '   ok ' "$stampdir/check-trace.log") assertions"
else
    bad "trace — see $stampdir/check-trace.log"
fi

# ---- the host's reset (#239) -----------------------------------------------------------------
# The wire's *second* driver: the reset network the page's button pulls. A host reset writes two
# records, both carrying the network's id (never the CPU's), exactly 496 ticks apart at the machine's
# own instants; the pin reads asserted inside the hold; the CPU re-enters at the ROM's vectors on the
# release (SR $2700, SSP from $0, the fetches at the vector's PC) and executes the word that is there
# *then*; the RAM survives (the warm/cold distinction — a fresh machine answers zero at the same
# address); the guest's own `RESET` inside the hold is two declared drivers on one non-exclusive net
# (no third record, no conflict, the rising edge the last puller's); a stopped part is re-initialised;
# and the seam answers `{"reset":"warm"}`, keeps the machine, and refuses while paused or off.
step "host-reset — the network's two edges, the entry at the vectors, the RAM kept (#239)"
if harness Debug check-host-reset | tee "$stampdir/check-host-reset.log"; then
    ok "host-reset: $(grep -c '   ok ' "$stampdir/check-host-reset.log") assertions"
else
    bad "host-reset — see $stampdir/check-host-reset.log"
fi

# ---- U101's engine (#164) ---------------------------------------------------------------------
# The register file, the loop and the window behind #163's pads. Every row is the design's sentence
# or a second transcription of its own table: the 16 x 4 sweep carries its own copy of the sixteen
# rows (value and declared flags), the end masks are selected by position, the skew and FXSR/NFSR
# rows count the reads, the window row proves the 63-of-64 with a scripted bus edge inside the
# start latency, and the timetable is the design's 8/16/24 ms recomputed and then measured. The
# decode is still shut, so the block itself is reached only through the chip's own entry points.
step "blitter — the register file, the loop and the window: the 16 x 4 table, the masks, the skew, 63/64, the timetable (#164)"
if harness Debug check-blitter | tee "$stampdir/check-blitter.log"; then
    ok "blitter: $(grep -c '   ok ' "$stampdir/check-blitter.log") assertions, 64 table rows and the window's 63/64"
else
    bad "blitter — see $stampdir/check-blitter.log"
fi

# ---- the stores --------------------------------------------------------------------------
step "stores — Ram / Rom: the pins, machine byte order, lane isolation (ADR 0014)"
if harness Debug check-stores | tee "$stampdir/check-stores.log"; then
    ok "stores"
else
    bad "stores"
fi

# ---- the memory history (#426) ------------------------------------------------------------
step "mem-history — RAM keeps value, set-at, previous and previous-set-at (#426)"
if harness Debug check-mem-history | tee "$stampdir/check-mem-history.log"; then
    ok "mem-history: $(grep -c '^  ok  ' "$stampdir/check-mem-history.log") assertions"
else
    bad "mem-history — see $stampdir/check-mem-history.log"
fi

# ---- the disk controller (#121) -----------------------------------------------------------
# The chip is not in the machine until #125 wires it, so this row is the only thing that exercises
# it: a synthetic 9 × 614 track, the Type I commands, the read path, the timeout, the motor rule.
# Deterministic by construction — the track is a literal and the tick grid is the machine's own.
step "fdc — the WD1772: registers, Type I, the read path (#121)"
if harness Debug check-fdc | tee "$stampdir/check-fdc.log"; then
    ok "fdc"
else
    bad "fdc"
fi

# ---- the STX descriptor at the FDC (#342, #343, #344) --------------------------------------
# The loader's own rows stop at the map; this row drives the FDC from descriptor fixtures: the
# ID's size code sets the transfer/CRC/completion, the descriptor's CRC/RNF/deleted bits reach the
# status, the fuzzy table's pointer and a simple track's fuzzyCount align, and duplicate IDs stay
# two fields with the nearest ahead chosen.
step "stx — the descriptor into the FDC: sizes, flags, fuzzy pointers, duplicate IDs (#342, #343, #344)"
if harness Debug check-stx | tee "$stampdir/check-stx.log"; then
    ok "stx: $(grep -c '   ok ' "$stampdir/check-stx.log") assertions"
else
    bad "stx — see $stampdir/check-stx.log"
fi

# ---- the drive and the media (#122) -------------------------------------------------------
# The drive is not in the machine until #125 wires it either, so this row is the only thing that
# exercises it: a synthetic 9 × 614 media behind the same controller, the spindle, the carriage,
# NoDisk and DiskWithoutImage, the sector write in place, the tab, the 83 auto-raise, the raw
# write's normalisation and the snapshot. Deterministic by construction — the media is a literal,
# the tick grid is the machine's own, and the digest at the end is the witness.
step "drive — the drive and the media: spindle, carriage, write, snapshot (#122)"
if harness Debug check-drive | tee "$stampdir/check-drive.log"; then
    ok "drive"
else
    bad "drive"
fi

# ---- a mount while the machine runs (#290) --------------------------------------------------
if harness Debug check-disk-mediach | tee "$stampdir/check-disk-mediach.log"; then
    ok "disk-mediach: $(grep -c '   ok ' "$stampdir/check-disk-mediach.log") assertions"
else
    bad "disk-mediach — see $stampdir/check-disk-mediach.log"
fi

# ---- the controller's write path (#124) ---------------------------------------------------
step "write — Write Sector, Write Track, the gate, the splice, the refusals (#124)"
if harness Debug check-write | tee "$stampdir/check-write.log"; then
    ok "write"
else
    bad "write"
fi

# ---- the disk in the machine (#125) ---------------------------------------------------------
# The chip that replaces the stub: U300 (the DMA controller) with the WD1772 U301 behind its device
# window, two drives on PSG port A, INTRQ on the MFP's I05 and the burst performed by the SCU. A
# 68000 program drives the real bus, so the row covers the SCU's decode (`$FF8606` used to reach the
# FDC's sector register), the window's CA2:CA1 select, the counter's write and read order, the selects,
# the interrupt level, 32 bursts a sector and NoDisk's timeout rule.
step "disk — U300 and U301 in the machine: the decode, the drives, the interrupt, the burst (#125)"
if harness Debug check-disk | tee "$stampdir/check-disk.log"; then
    ok "disk: $(grep -c '   ok ' "$stampdir/check-disk.log") assertions"
else
    bad "disk — see $stampdir/check-disk.log"
fi

# ---- the byte clock's cadence (#128, #129) ------------------------------------------------
# The controller's byte clock was the nominal 32 µs (a flat 1 024 ticks) until #128; `design/
# disk-path.md` §3's correction of 2026-11-28 makes it the track's. The nominal track is exact by
# construction (6 250 × 1 024 = 6 400 000), so the three checks above cannot see the difference and
# this row is the only witness: a literal 6 283-byte track, the real drive, a Read Sector whose
# start, DRQ cadence, completion and successor are asserted against the arithmetic — and the write
# path's 543 744-tick gate and 6 250-byte Write Track, which must not follow the cadence. #129 adds
# the drive's own pair (`NextInstantOf`/`BytePosition`, an inverse over every offset) and a real
# Write Sector whose gate opens on the byte's cadence instant, read off the erase coil's edge.
step "cadence — the byte instants on a 6 283-byte track, and the write's own clock (#128, #129)"
if harness Debug check-cadence | tee "$stampdir/check-cadence.log"; then
    ok "cadence"
else
    bad "cadence"
fi

# ---- the image loader (#123) --------------------------------------------------------------
# The loader is the one component that opens a file, and it lives in TheST.Emulator. This row is its
# only witness: the five readers against literals built from the formats' own field tables, the size
# table with the 737 280-byte collision, the four layout rows closing the revolution, the 11-sector
# interleave, the refusals of §6, the fuzzy mask mixed from machine state, and the write-back store's
# in-place sector, copy-on-write .stx and .wpt sidecar. Deterministic by construction — the containers
# are literals, no disk image is vendored, and the digest is the check's own count.
step "loader — the five image readers, the layout, the mask, the store (#123)"
if harness Debug check-loader | tee "$stampdir/check-loader.log"; then
    ok "loader: $(grep -c '   ok ' "$stampdir/check-loader.log") assertions"
else
    bad "loader — see $stampdir/check-loader.log"
fi

# ---- the drive view's projection (#126), and the frame snapshot (#161) -----------------------
# The renderer is host-side (§6) and lives in TheST.Emulator; it is fed by DiskDrive.View(now) and
# holds no state. This row is the only witness it has: §6's E5 list — the radius and the angle at
# tracks 0/40/79/81, the sector under the head against the controller's byte position at the same
# tick, a seek moving the head and not the media, a write's window and splice, a NoDisk view with no
# rotation — one printed assertion each. A renderer no check can see is a picture, not a model.
# #161 adds nine rows for the Emulator's frame snapshot, and one enum mirror: the screen and the block as
# one value, each half a copy with its own stamp — null before the first frame, 5 000 entries and 840 × 284
# words at frame 1, a snapshot that a later palette write and PSG level cannot reach, the picture half
# holding the completed picture while the raster in flight is mid-paint, the two grids (the raster's
# 641 024 ticks, the silicon's VBL period, against the block's 640 000 — one frame of lag a 626), and the
# raster itself: the SM124's 640 × 400 in mono, with no picture, because a mono machine is not the colour
# one resized. #186 adds eight rows for the bus's fetch timeline: the four words a group drawn at
# group − 48 / − 32 / − 16 / 0 or on the group's own stamp (the default), both instants on every row, a
# literal log proving the words are the group's sequence and not its instant, and the 21st group a
# prefetching line delivers at the window's close — a drawing in TheST.Emulator, with the machine's pair
# and picture untouched.
step "view — the drive view's projection (#126), the frame snapshot (#161) and the fetch timeline (#186)"
if harness Debug check-view | tee "$stampdir/check-view.log"; then
    ok "view: $(grep -c '   ok ' "$stampdir/check-view.log") assertions"
else
    bad "view"
fi

# ---- the input views (#152) ----------------------------------------------------------------
# The same three faces the drive view has, for the input path: one Controllers.Sample(now) drawn as
# the 15 × 8 matrix (the make code in its square, the lit line, the debounced re-sample), the ball's
# two slotted wheels on the Gray walk with the counts still owed and the threshold a report waits on,
# the stick's four contacts and its trigger from DR4/DR2 with the record the chip queues, and the
# state strip (the five modes, the reset window and its latches, the ring and the counters). The rows
# drive the real chip and read the bytes off the ACIA, so a projection that invented a state cannot
# pass; the last two are the guards every projection owes — the mirror by reflection, and no
# TheST.Machine type in the Emulator's public surface (ADR 0016 §2).
step "input-view — the matrix, the ball, the stick and the strip, from one sample (#152)"
if harness Debug check-input-view | tee "$stampdir/check-input-view.log"; then
    ok "input-view: $(grep -c '   ok ' "$stampdir/check-input-view.log") assertions"
else
    bad "input-view — see $stampdir/check-input-view.log"
fi

# ---- the resolver (#148) -------------------------------------------------------------------
# A character becomes a position in the image's own table (design/input-path.md §6). Nothing here
# runs in a machine — no engine, no clock, no digest — so the row runs in both configurations and
# prints one line. The load-bearing row is the bijection over all 22 layouts (3 290 column entries,
# 2 640 exact and 650 duplicates that print the same code), and beside it the rows pin the Caps
# column never being searched, the block table (keypad `1` vs main-row `1`, Undo in the main block,
# eighteen keypad positions), the two Swedish layouts' six shifted disagreements, 1.62-cz's one code
# above `$7F`, the ASCII fallback list and the Shift wrapper.
step "resolver — character → position over all 22 layouts (#148)"
if harness Debug check-resolver | tee "$stampdir/check-resolver.log"; then
    debug_assertions=$(grep -c '   ok ' "$stampdir/check-resolver.log")
    if harness Release check-resolver >"$stampdir/check-resolver-release.log" 2>&1; then
        ok "resolver: $debug_assertions assertions, Debug and Release"
    else
        bad "resolver — the Release run failed, see $stampdir/check-resolver-release.log"
    fi
else
    bad "resolver — see $stampdir/check-resolver.log"
fi

# ---- the SCU's register block (#133) -------------------------------------------------------
# The block's read nets are a *decision* and no trace can carry it: a model that answers
# `_regs[i]` for every address passes every digest and proves nothing about the part. This row
# sweeps $FF8000–$FF8265, classifies every address from the design's own net names (study §3.5),
# and asserts that only the addresses the drawings give an `R…` twin answer a load. Pure: a
# constructed machine and the block's accessors, no engine run.
step "scu-registers — the read nets written down once, \$FF8000–\$FF8265 swept (#133)"
if harness Debug check-scu-registers | tee "$stampdir/check-scu-registers.log"; then
    ok "scu-registers: $(grep -c '   ok ' "$stampdir/check-scu-registers.log") assertions, $(grep -c '   note ' "$stampdir/check-scu-registers.log") counted gap(s)"
else
    bad "scu-registers — see $stampdir/check-scu-registers.log"
fi

# ---- the IO widths and byte lanes (#340, #348) ----------------------------------------------
# The oracle sweep: the transcribed table (hatari ioMemTabST/STE + Steem device_map.h) checked
# as provenance, then rows through the CPU bus for the blitter pair (the known-correct example),
# the MFP word lane, the video counter's read-only pair, the SCU block's word lanes, the two
# Shifter pairs, the PSG pair and the two ACIAs. #348 adds the structural two-layer census, the
# oracle-address classification registry ("io-widths-registry.tsv"), the divergence data file
# ("io-widths-divergences.tsv") and the table-driven rows for FDC/DMA, sound/Microwire, ports,
# palette/Shifter, absent devices and long cycles. Debug only: the rows drive the engine.
step "io-widths — the table-driven bus-boundary suite: widths, byte lanes and the structural census (#340, #348)"
if harness Debug check-io-widths | tee "$stampdir/check-io-widths.log"; then
    ok "io-widths: $(grep -c '   ok ' "$stampdir/check-io-widths.log") assertions, $(grep -c '   note ' "$stampdir/check-io-widths.log") named divergence(s)"
else
    bad "io-widths — see $stampdir/check-io-widths.log"
fi

# ---- the IO polled-status suite (#349) ------------------------------------------------------
# #340's record §4 table as data (io-polled-status.tsv: 15 rows, 8 devices) and every busy-wait
# loop graded through Machine / the CPU bus: blitter BUSY/GPIP3/tas wait, FDC status/INTRQ/GPIP5
# and DMA status, MFP GPIP/IPR/IER/IMR/Timer A, keyboard+MIDI ACIA TDRE/RDRF/IRQ, STE sound
# SCNTL/counter/SINT, the video counter pair, the absent SCC (recorded divergence) and the port
# block's idle answers. Debug only: the rows drive the engine.
step "io-polls — the polled-status table and its busy-wait loops through the bus (#349)"
if harness Debug check-io-polls | tee "$stampdir/check-io-polls.log"; then
    ok "io-polls: $(grep -c '   ok ' "$stampdir/check-io-polls.log") assertions, 15 table rows, 8 devices"
else
    bad "io-polls — see $stampdir/check-io-polls.log"
fi

# ---- the SCU's phases (#133) ---------------------------------------------------------------
# The timetable is a decode of a phase ring, and the ring is one macro cell whose internals no
# netlist shows — so the model's vocabulary is the grid, not a gate graph. The rows are sheet 48's
# waveform in the chart's own numbers (RAS at 0 and 8, CAS two numbers later, DCYC one number after
# TIME1) and ADR 0009's answering rule recomputed in the check; the chip's functions are called and
# never asked for the expected value. Pure arithmetic, no emulation.
step "phases — RAS at phase 0, CAS at 2, DCYC one after TIME1, TIME0's polarities (#133)"
if harness Debug check-phases | tee "$stampdir/check-phases.log"; then
    ok "phases: $(grep -c '   ok ' "$stampdir/check-phases.log") assertions"
else
    bad "phases — see $stampdir/check-phases.log"
fi

# ---- the machine API (#426) -------------------------------------------------------------------
# The pause machinery, the live MachineView interfaces and every Breaks factory: a paused-and-resumed
# boot's DigestWords equal the plain run's, the counters count resumes, each factory fires at its
# instant, and the interfaces expose no setters.
step "machine-api — the machine pauses on a condition and shows (#426)"
if harness Debug check-machine-api | tee "$stampdir/check-machine-api.log"; then
    ok "machine-api: $(grep -c '^  ok  ' "$stampdir/check-machine-api.log") assertions"
else
    bad "machine-api — see $stampdir/check-machine-api.log"
fi

# ---- the debugger's views (#427) -------------------------------------------------------------
# The five live views over the machine view, the sector-read ledger captured at each read's
# boundary and the loading-phase map: a literal fixture disk booted to the desktop, its boot
# sector's two Read Sector commands matched by the ledger's sectors and DMA addresses, the base
# page read back at its breakpoint, and TOS's own input probes and vector installs.
step "debugger — the views and the sector ledger (#427)"
if harness Debug check-debugger | tee "$stampdir/check-debugger.log"; then
    ok "debugger: $(grep -c '^  ok  ' "$stampdir/check-debugger.log") assertions"
else
    bad "debugger — see $stampdir/check-debugger.log"
fi

# ---- the volume and the program (#428) -------------------------------------------------------
# FAT12 chains, subdirectories, extraction, boot checksum and the PRG reader (header, DRI
# symbols, the 1-byte relocation rule, absflag) plus the CLI survey/files/extract/prg envelope.
step "volume — FAT12, PRG relocations and the analysis CLI envelope (#428)"
if harness Debug check-volume | tee "$stampdir/check-volume.log"; then
    ok "volume: $(grep -c '^  ok  ' "$stampdir/check-volume.log") assertions"
else
    bad "volume — see $stampdir/check-volume.log"
fi

# ---- the annotated disassembly and the CFG (#428) --------------------------------------------
# Literal sample listing re-encodes exactly (refused 0), trap/hardware/symbol annotations, the
# recursive CFG (functions, blocks, edges, jump table, coverage, no $4E4F trap), CLI disasm/cfg.
step "disasm — annotated listing, encoder, CFG and CLI (#428)"
if harness Debug check-disasm | tee "$stampdir/check-disasm.log"; then
    ok "disasm: $(grep -c '^  ok  ' "$stampdir/check-disasm.log") assertions"
else
    bad "disasm — see $stampdir/check-disasm.log"
fi

# ---- the Atari ST standard library, part 1 (#442) ----------------------------------------------
# The call/register/vector catalogue as data, the annotator's trap and hardware sites (signature,
# argument locations, field meanings, subscriptions), the census, and the CLI library verb.
step "st-calls — the TOS call and ST register catalogue, annotator sites and library CLI (#442)"
if harness Debug check-st-calls | tee "$stampdir/check-st-calls.log"; then
    ok "st-calls: $(grep -c '^  ok  ' "$stampdir/check-st-calls.log") assertions"
else
    bad "st-calls — see $stampdir/check-st-calls.log"
fi

# ---- the replay probe and the trace diff (#472) ------------------------------------------------
# The machine-behaviour debugging workbench: analysis-cli probe over a literal fake-ROM fixture
# (frames.csv, trace, call ring, RAM dumps, peeks, pictures, the FDC log, --insert-at swapping two
# literal disks, the Debug-only cycle watch and Release's named refusal, neutrality against a plain
# machine run), analysis-cli trace-diff over inline literal traces/logs/RAM/CSV fixtures, and the
# Hatari oracle script's parser self-check (no Hatari needed for the gate).
step "probe — the replay probe's files, the call ring, media insert and neutrality (#472)"
if harness Debug check-probe | tee "$stampdir/check-probe.log"; then
    ok "probe: $(grep -c '^  ok  ' "$stampdir/check-probe.log") assertions"
else
    bad "probe — see $stampdir/check-probe.log"
fi

step "trace-diff — the PC streams, the counts, the RAM classes and the lag-4 scan (#472)"
if harness Debug check-trace-diff | tee "$stampdir/check-trace-diff.log"; then
    ok "trace-diff: $(grep -c '^  ok  ' "$stampdir/check-trace-diff.log") assertions"
else
    bad "trace-diff — see $stampdir/check-trace-diff.log"
fi

# ---- the reversible C (#429) -------------------------------------------------------------------
# Literal fixture PRG: decompile -> compile round trip equal per segment (header, TEXT, DATA,
# relocations) and per function; renames/types/comments recompile to the same bytes; mutations are
# reported at their address/line with expected and actual words; the tier census; the totality sweep
# of all 65 536 first words; the tier-3 sugars; CLI decompile / compile --verify.
step "reversec — the reversible C: decompiler, compiler and round-trip gate (#429)"
if harness Debug check-reversec | tee "$stampdir/check-reversec.log"; then
    ok "reversec: $(grep -c '^  ok  ' "$stampdir/check-reversec.log") assertions"
else
    bad "reversec — see $stampdir/check-reversec.log"
fi

# ---- #550: the instruction equivalence table (families × sizes × addressing modes) --------------
# The table derived from the decoder sweep × extension probes: the mode vocabulary is OperandKind,
# every row's spelling lowers to its encoder witness, the census agrees with LoweringTable, the
# 65 536-word sweep lands on a row, and design/reverse-c-notation.md's generated block equals the
# generator's own output (a hand-edited row or a drifted block fails here). ~7 s.
step "lowering-table — #550: the reverse C instruction equivalence table, graded against the tree"
if harness Debug check-lowering-table | tee "$stampdir/check-lowering-table.log"; then
    ok "lowering-table: $(grep -c '^  ok  ' "$stampdir/check-lowering-table.log") assertions"
else
    bad "lowering-table — see $stampdir/check-lowering-table.log"
fi

# ---- #447 S9: EmuTOS decompiled, named from its own symbols, verified byte-identical -----------
# The real 256 KB UK image: the symbol-seeded CFG (coverage, the stub's vector handlers, the unknown
# bytes listed with reasons), the plain and symbol-named decompiles, compile --verify on the JSON
# and on the init directory, the rebuilt image's sha256 equal to the ROM's, the census, the tampered
# statement reported. Heavy witness: ~30 s.
step "emutos-reversible — #447 S9: EmuTOS decompiled, named and verified byte-identical"
if harness Debug check-emutos-reversible | tee "$stampdir/check-emutos-reversible.log"; then
    ok "emutos-reversible: $(grep -c '   ok ' "$stampdir/check-emutos-reversible.log") assertions"
else
    bad "emutos-reversible — see $stampdir/check-emutos-reversible.log"
fi

step "emutos-step — #447 S9: the PC resolves into EmuTOS's reversible C project"
if harness Debug check-emutos-step | tee "$stampdir/check-emutos-step.log"; then
    ok "emutos-step: $(grep -c '   ok ' "$stampdir/check-emutos-step.log") assertions"
else
    bad "emutos-step — see $stampdir/check-emutos-step.log"
fi

# ---- #602: the machine's hardware names as the notation's own enums -----------------------------
# The S7 catalogue is the vocabulary: every HardwareRegisters row (used or not), every vector row,
# the PSG/MFP tables and the documented value sets are enumerated once with unique names; the
# machine header carries the block; the shipped EmuTOS project carries and uses it.
step "machine-vocabulary — #602: every hardware register, vector and value set as a declared enum"
if harness Debug check-machine-vocabulary | tee "$stampdir/check-machine-vocabulary.log"; then
    ok "machine-vocabulary: $(grep -c '^  ok  ' "$stampdir/check-machine-vocabulary.log") assertions"
else
    bad "machine-vocabulary — see $stampdir/check-machine-vocabulary.log"
fi

# ---- #614: EmuTOS's own names and constants, generated from the source tree --------------------
# EmutosSourceNames.cs (the C signatures' parameter table, seven domain enums, the TOS sysvar and
# Line-A tables, the _aestrap rename and the literal rewrites) is generated by scripts/derive-emutos-source.py
# from roms/emutos-1.4/src
# and the .sym/.src; the committed file must equal a fresh run. check-machine-vocabulary grades the
# table against the source tree and the shipped project's use of it.
step "emutos-source — #614: the source-derived names table is in sync with the EmuTOS 1.4 source tree"
if python3 scripts/derive-emutos-source.py >"$stampdir/emutos-source.log" 2>&1 && git diff --quiet -- src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs; then
    ok "emutos-source: $(cat "$stampdir/emutos-source.log")"
else
    bad "emutos-source — regenerate with scripts/derive-emutos-source.py"
fi

# ---- the assets and the input map (#430) -------------------------------------------------------
# Literal fixtures only: a planar screen and palette decode compared against the committed tube
# face, masked sprites and tiles, the own PNG writer's binary -> PNG -> binary, a scripted PSG
# register capture over a bare machine's bus wire, the SNDH wrap and the RSC reader; the keyboard
# ACIA ledger's reading PC with one injected scancode, attributed and frame-compared.
step "assets — screens, sprites, palettes, sounds, PNG and RSC (#430)"
if harness Debug check-assets | tee "$stampdir/check-assets.log"; then
    ok "assets: $(grep -c '^  ok  ' "$stampdir/check-assets.log") assertions"
else
    bad "assets — see $stampdir/check-assets.log"
fi

step "input-map — the ACIA ledger, the reading PC and deterministic injection (#430)"
if harness Debug check-input-map | tee "$stampdir/check-input-map.log"; then
    ok "input-map: $(grep -c '^  ok  ' "$stampdir/check-input-map.log") assertions"
else
    bad "input-map — see $stampdir/check-input-map.log"
fi

# ---- the input instrument: raw IKBD traffic on a floppy boot (#490) --------------------------
# Literal fixtures only: the raw schedule parser and its refusals, a bare machine's polling
# handler with a scancode and a port-1 stick record through the raw path, and a literal ROM
# loader + 368 640-byte .st whose boot sector polls the ACIA through `keys --floppy`.
step "input-inject — raw IKBD traffic on a floppy boot, the ACIA ledger (#490)"
if harness Debug check-input-inject | tee "$stampdir/check-input-inject.log"; then
    ok "input-inject: $(grep -c '^  ok  ' "$stampdir/check-input-inject.log") assertions"
else
    bad "input-inject — see $stampdir/check-input-inject.log"
fi

# ---- the guide's citations (#517) --------------------------------------------------------------
# Literal fixtures only: a project document, a store and a ledger built under the temp directory, a
# clean guide and two dirty ones. The four counts and exit 0 over the clean guide; a `name` at a
# wrong address, an address inside the skipped whole-image blob and an unknown symbol over the
# dirty one (three unresolved rows, exit 1); both sides of the five-hex-digit rule and the pair /
# mention split; excerpt's verbatim fenced block and its two named refusals; the book form (#576:
# --book drops only the trailing listing, --lines slices, an out-of-range range and an unknown
# option refused, and a chapter's fenced C blocks graded against the statements); --out, determinism
# and no host path.
step "citations — a guide's citations checked from the tree and the excerpt helper (#517)"
if harness Debug check-citations | tee "$stampdir/check-citations.log"; then
    ok "citations: $(grep -c '^  ok  ' "$stampdir/check-citations.log") assertions"
else
    bad "citations — see $stampdir/check-citations.log"
fi

# ---- the guide builder and its checker (#565) ---------------------------------------------------
# Literal fixtures only: a three-file fixture guide and its assets under the temp directory — the
# build's counts and the page's shape (chapter links mapped to anchors, the heading ids, the code
# classes and the fenced block left plain, the palette filled from the manifest, the nested list
# inside its item), two builds byte-identical and no host path, the check clean with its decode
# statement, each rule red on a broken copy (a .md href, a dead anchor, an external url, a truncated
# data URI, a non-inline src, an empty palette, an unexpanded directive, a collapsed list, a banned
# token and a malformed rule), a missing asset failing the build and an external link printed as
# text; and `guide maps` (#564) over a two-level fixture scene and five 256 × 32 RGB screen images:
# the counts (2 levels, 6 files, the epilogue skipped), the layout JSON (rects from the stitch
# rule, markers, the self and back connectors), the PNG pixels, the SVG (embedded PNG, labels,
# connectors), determinism, and the named refusals; and the map overlays (#567): a one-level overlay
# scene (5 files, the objects layer's family counts and symbol positions, the legend; the masks
# layer's five hidden groups with their bits, tile counts and rects) and the layered ::map figure
# (the stack, the inlined layer with ids suffixed per placement, one checkbox per mask group, the
# script's toggle, 4 inline svgs) with its two refusals. The check on the real guide lives in
# scripts/guide-check.sh: that guide is the-st-software's.
step "guide — the self-contained book builder and its checker (#565)"
if harness Debug check-guide | tee "$stampdir/check-guide.log"; then
    ok "guide: $(grep -c '^  ok  ' "$stampdir/check-guide.log") assertions"
else
    bad "guide — see $stampdir/check-guide.log"
fi

# ---- the figure kit (#571) ----------------------------------------------------------------------
# Literal fixtures only: a two-file fixture guide whose chapter carries one figure of every kind —
# a block map, a chain, a flow with a back-edge, an address layout, a typed record, a bit plate, a
# timing graph — each read back from the page's inline SVG, two builds byte-identical, the check
# clean with seven <svg>, one tiny fixture per failure class (each failing the build for its own
# reason and naming the line) and each check rule red on a broken copy of the page.
step "guide figures — the figure kit: blocks, chains, flows, bands, records, bits and timing (#571)"
if harness Debug check-guide-figures | tee "$stampdir/check-guide-figures.log"; then
    ok "guide figures: $(grep -c '^  ok  ' "$stampdir/check-guide-figures.log") assertions"
else
    bad "guide figures — see $stampdir/check-guide-figures.log"
fi

# ---- the rebuild: FAT12 volume writer, .st encoder and the rebuild verb (#478) -----------------
# Literal fixtures only: a 368 640-byte FAT12 .st at the owner image's geometry, a same-size replace
# on a contiguous and on a fragmented chain (diff census, tail sentinel, untouched neighbours),
# the named refusals, StWriter's length check and round trip, and analysis-cli rebuild replacing
# both same-named entries with the image sha256 equal to the original's.
step "rebuild — the FAT12 volume writer, the .st encoder and analysis-cli rebuild (#478)"
if harness Debug check-rebuild | tee "$stampdir/check-rebuild.log"; then
    ok "rebuild: $(grep -c '^  ok  ' "$stampdir/check-rebuild.log") assertions"
else
    bad "rebuild — see $stampdir/check-rebuild.log"
fi

# ---- the Medway packer decoder and analysis-cli depack (#479) ------------------------------------
# Literal fixtures only: a hand-built packed GEMDOS PRG whose stream covers all six tokens across
# eight refills and decodes to a literal 52-byte PRG (bytes, sha256, header, dead second seed), the
# depack envelope with --out writing the PRG, and eight named refusals (ok:false, exit 1).
step "depack — the Medway packer decoder and analysis-cli depack (#479)"
if harness Debug check-depack | tee "$stampdir/check-depack.log"; then
    ok "depack: $(grep -c '^  ok  ' "$stampdir/check-depack.log") assertions"
else
    bad "depack — see $stampdir/check-depack.log"
fi

# ---- the address select (#134) ---------------------------------------------------------------
# The multiplexed address is one decode over four select terms (sheet 23's printed table) and ten
# 4:1 muxes (sheet 25); the refresh cycle is CAS-less because the bank select drops it, not because
# the phase does — sheet 22's CAS equation carries no ADDRSEL term, so it cannot see the owner. The
# rows are the sheet's, driven both ways where the table prints an `X`; the chip's functions are
# called and never asked for the expected value. Pure: a constructed machine, no engine run.
step "address-path — sheet 23's five rows, the contested slot, and the CAS-less refresh (#134)"
if harness Debug check-address-path | tee "$stampdir/check-address-path.log"; then
    ok "address-path: $(grep -c '   ok ' "$stampdir/check-address-path.log") assertions"
else
    bad "address-path — see $stampdir/check-address-path.log"
fi

# ---- the counters (#134) --------------------------------------------------------------------
# Two instruments, two questions. `refresh-walk` is the ten-stage chain alone: its 1 024 steps,
# the tap order (tap 1 is RA9), the 2 µs grid, the value the chip keeps at a line's start, and the
# anchor the owner kept (2026-11-30: "keep the memory refresh records"), whose payload is now the
# counter's RA9…RA0 rather than a line index. `counters` runs the machine: the video counter's
# reload from the three base bytes, its one word a cycle through a whole window, the read-only
# pair answering it rather than the base's latches, and the sound counter's counted zero.
# Both read the chip's fields; neither takes an expectation from the model's own helper.
step "refresh-walk — the ten-stage walk on the 2 µs tap, the tap order, and the anchor's payload (#134)"
if harness Debug check-refresh-walk | tee "$stampdir/check-refresh-walk.log"; then
    ok "refresh-walk: $(grep -c '   ok ' "$stampdir/check-refresh-walk.log") assertions"
else
    bad "refresh-walk — see $stampdir/check-refresh-walk.log"
fi

step "counters — the video reload and one word a cycle, the read pair, the sound zero (#134)"
if harness Debug check-counters | tee "$stampdir/check-counters.log"; then
    ok "counters: $(grep -c '   ok ' "$stampdir/check-counters.log") assertions"
else
    bad "counters — see $stampdir/check-counters.log"
fi

# ---- the chip's outward faces (#135) --------------------------------------------------------
# Two rows a golden cannot carry: the combiner's *table* (nine named inputs, the three levels the
# manual prints, and the four nets that enter the package and own no lane) and the sound channel's
# *sentences* (the memo's four: the boundary is `count == top`, the values take effect at it, a held
# condition makes the pre-enable writes immediate, and `SINT` is a 480 ns pulse — two records apart).
# Both run the machine, so both are Debug; neither takes an expectation from the chip's own helper.
step "ipl — the nine inputs, the manual's three levels, and the four nets with no lane (#135)"
if harness Debug check-ipl | tee "$stampdir/check-ipl.log"; then
    ok "ipl: $(grep -c '   ok ' "$stampdir/check-ipl.log") assertions"
else
    bad "ipl — see $stampdir/check-ipl.log"
fi

step "sound-boundary — the memo's registers, count == top, the mid-frame write, SINT's pair (#135)"
if harness Debug check-sound-boundary | tee "$stampdir/check-sound-boundary.log"; then
    ok "sound-boundary: $(grep -c '   ok ' "$stampdir/check-sound-boundary.log") assertions"
else
    bad "sound-boundary — see $stampdir/check-sound-boundary.log"
fi

# ---- the sound oracle suite — CPU-visible sound vs both vendored oracles --------------------
# The tables and scenarios transcribe Steem (ior/iow/mmu/shifter) and Hatari (psg/dmaSnd/
# ioMemTabSTE/ioMem/mfp). The suite reports every divergence vs both oracles and every oracle
# split with its verdict; it does not change product behaviour.
step "sound-oracles — the CPU-visible sound suite against Steem and Hatari (tables + scenarios)"
if harness Debug check-sound-oracles | tee "$stampdir/check-sound-oracles.log"; then
    ok "sound-oracles: $(grep -c '   ok ' "$stampdir/check-sound-oracles.log") assertions, $(grep -c '   DIFF ' "$stampdir/check-sound-oracles.log") divergence(s) vs both oracles, $(grep -c '   SPLIT ' "$stampdir/check-sound-oracles.log") oracle split(s)"
else
    bad "sound-oracles — see $stampdir/check-sound-oracles.log"
fi

# ---- the machine's identity (#291) ----------------------------------------------------------
# EmuTOS's own probe: `check_read_byte($FF8901)` must complete and `check_read_byte($FF8941)` must
# fault, or `has_microwire` is 0 and the BIOS never opens the LMC1992 — the mix stays at -80 dB
# whatever a guest programs. The block decoded its whole 256-byte window and answered every byte, so
# TOS took this STE for a Falcon. The rows read the two probes through the bus and then every hole in
# `$FF8900-$FF89FF`: "one register too wide" is a claim about the window, not about one address.
if harness Debug check-ste-identity | tee "$stampdir/check-ste-identity.log"; then
    ok "ste-identity: $(grep -c '   ok ' "$stampdir/check-ste-identity.log") assertions"
else
    bad "ste-identity — see $stampdir/check-ste-identity.log"
fi

# ---- the sound path's three stages (#157, #158, #159) ---------------------------------------
# The YM2149 as a part, its rows the datasheet's arithmetic: the sixteen registers and the select
# held across accesses, the three tone counters' half-periods (TP x 128 ticks), the noise LFSR's
# recurrence and its 2^17-1 period, the envelope's four shape bits, the two port latches and the
# declared reset. #158 adds the requester, 23 rows: `SREQ` as a level and the four-word grant, the
# divider's four rates and the frame counts (1 000/500/250/125), the high-byte-first split and mono's
# two samples a word, the held latch under an underrun and a frame end, and D2 (the counter's
# 1 000 words a frame over three frames, no drift). #159 adds 16: the Microwire's 32-tick bit, the
# LMC's 352-tick latch and the Shifter's 512-tick read-back, the mask's rotation, the abort, the eight
# functions, the 6-bit 2 dB volume ladder with its −1.0 dB absolute, the 5-bit faders, the
# two-register mute, the selector, the 6.8 nF corners and the part's power-up state. #160 adds 28:
# the block's grid, its stamp and the frame snapshot, the PSG's level arithmetic through the mix, the
# DMA's bytes held for each of the four dividers (stereo and mono), the LMC's volume ratio, selector,
# mute and the two 6.8 nF shelves measured at 5 and 12.5 kHz, and the run grain — the bulk and step
# counter paths held against each other, the mid-frame write, and the proof that a frame of block
# appends no record at all. #424 replaces the PSG's two linear rows with eight measured-table tuples
# (the YM2149's 16-level by 3-voice table, Hatari's) and adds one DMA-only byte-scale row: the block's
# byte × 48 where the model carried byte × 192 (4× Hatari's), and the step's count was already stale
# (it said 106 against the check's 116); the rows now print 123. #434 adds 1: the SCU's wake loop with
# sound enabled and a burst's RDY record still in the ring — the stale cursor used to complete the
# await synchronously and spin the frame at one instant; the rows now print 124.
# Debug only, like every row that runs the machine.
step "sound — the PSG (#157), the requester (#158), the Microwire/LMC (#159), the block (#160/#424) and the stale burst wake (#434): 124 rows"
if harness Debug check-sound | tee "$stampdir/check-sound.log"; then
    ok "sound: $(grep -c '   ok ' "$stampdir/check-sound.log") assertions"
else
    bad "sound — see $stampdir/check-sound.log"
fi

# ---- the sound out (#516) ----------------------------------------------------------------------
# Literal fixtures only: a 256 KB "ROM" whose 68000 program selects the 50 Hz field, writes a PSG
# tone and programs the LMC1992 through the Microwire, and the same program with the writes removed
# as the silent control — the WAV's header, length and two-channel rule, the per-frame log reading
# Sound.BlockCount, --from-frame, the byte-identical second run, the named refusals and a mutated
# header refused by the reader. Debug only, like every row that boots the machine.
step "sound-record — the PSG output to a WAV and the per-frame log (#516)"
if harness Debug check-sound-record | tee "$stampdir/check-sound-record.log"; then
    ok "sound-record: $(grep -c '^  ok  ' "$stampdir/check-sound-record.log") assertions"
else
    bad "sound-record — see $stampdir/check-sound-record.log"
fi

# ---- every sound the game can play (#561) ------------------------------------------------------
# Literal fixtures only: an 8 070-byte tracker driver whose channel table carries the 29 bookings
# (9 songs, 17 effects, 3 timer lanes) over a body image holding the timer streams, and the chip's
# tone fixture for the synth's row against the machine's own block. Debug only, like every row that
# boots the machine.
step "sound-render — the 29 bookings to clips, the synth against the chip, the render verb (#561)"
if harness Debug check-sound-render | tee "$stampdir/check-sound-render.log"; then
    ok "sound-render: $(grep -c '^  ok  ' "$stampdir/check-sound-render.log") assertions"
else
    bad "sound-render — see $stampdir/check-sound-render.log"
fi

# ---- the witness (#132) --------------------------------------------------------------------
# The boot pair says *that* something moved and never what, and it cannot see anything the machine
# does not record: a register nobody reads, the counters between records, `nextDeadline` at all. These
# two rows are the campaign's permission to refactor: a per-wake trace of each of the first two chips
# on a short scripted workload (a committed golden, `--re-bless` the only way it changes) and the
# boot's per-wake hash chain (the long leg, folded, with the ladder a bisect halves). Both are Debug
# instruments — the engine's wake sink is compiled out of Release (ADR 0008 §6) — and neither writes
# a record, issues a bus access to sample a chip, or adds a wake to observe one.
step "witness — the System Control Unit's per-wake trace and the boot's chain (#132)"
if harness Debug check-scu-trace | tee "$stampdir/check-scu-trace.log"; then
    ok "scu-trace: golden $(grep -oE 'sha256 [0-9a-f]{16}' "$stampdir/check-scu-trace.log" | head -1 | cut -d' ' -f2)…, $(grep -oE '[0-9,]+ wakes' "$stampdir/check-scu-trace.log" | head -1)"
else
    bad "scu-trace — see $stampdir/check-scu-trace.log"
fi

step "witness — Timers and events' per-wake trace and the boot's chain (#132)"
if harness Debug check-mfp-trace | tee "$stampdir/check-mfp-trace.log"; then
    ok "mfp-trace: golden $(grep -oE 'sha256 [0-9a-f]{16}' "$stampdir/check-mfp-trace.log" | head -1 | cut -d' ' -f2)…, $(grep -oE '[0-9,]+ wakes' "$stampdir/check-mfp-trace.log" | head -1)"
else
    bad "mfp-trace — see $stampdir/check-mfp-trace.log"
fi

# ---- the MFP's cheap rows (#136) -----------------------------------------------------------
# Two rows a golden cannot carry by itself: the channel map is a table (GPIP bit n is source n only
# for n <= 3, then 4→6, 5→7, 6→14, 7→15) and the three corners are *sentences* the datasheet states
# and the model used to get wrong. check-mfp-corners' scripted twin is in the witness above — the
# workload gained the four scenarios, so the golden sees what these rows assert — but a corner whose
# expectation lives only in a trace is a corner nobody can read.
step "gpip-channels — GPIP bit n → the IPRA/IPRB bit that moves (#136)"
if harness Debug check-gpip-channels | tee "$stampdir/check-gpip-channels.log"; then
    ok "gpip-channels: $(grep -c '   ok ' "$stampdir/check-gpip-channels.log") assertions, one per bit"
else
    bad "gpip-channels — see $stampdir/check-gpip-channels.log"
fi

step "mfp-corners — the armed data write, the DS latch, the falling edge (#136)"
if harness Debug check-mfp-corners | tee "$stampdir/check-mfp-corners.log"; then
    ok "mfp-corners: $(grep -c '   ok ' "$stampdir/check-mfp-corners.log") assertions"
else
    bad "mfp-corners — see $stampdir/check-mfp-corners.log"
fi

# ---- Timer A and the port (#137) ----------------------------------------------------------
# Two rows that no golden can carry alone: Timer A is a counter with a delay the trace shows as a
# date (`aedge`), and the port is eight lines whose *drivers* the model now has. check-gpip-port
# also prints the two halves that did NOT land, with the measurement that stopped them — the read-
# multiplexer and the FDINT driver — because a gap that lives only in a comment is a trap.
step "timer-a — the event counter, the 4 µs delay, source 13 and the I4 cross-talk (#137)"
if harness Debug check-timer-a | tee "$stampdir/check-timer-a.log"; then
    ok "timer-a: $(grep -c '   ok ' "$stampdir/check-timer-a.log") assertions"
else
    bad "timer-a — see $stampdir/check-timer-a.log"
fi

step "gpip-port — the drivers, the direction register and the even lane (#137)"
if harness Debug check-gpip-port | tee "$stampdir/check-gpip-port.log"; then
    ok "gpip-port: $(grep -c '   ok ' "$stampdir/check-gpip-port.log") assertions, $(grep -c '   note ' "$stampdir/check-gpip-port.log") counted gap(s)"
else
    bad "gpip-port — see $stampdir/check-gpip-port.log"
fi

# ---- the MFP as the CPU sees it (#362-#369) --------------------------------------------------
# The CPU-facing witness: pending gated on IER and IER writes clearing pending, live timer data
# reads at the DS edge, stop preserving the main counter, per-timer change-gated control writes and
# their masks, pulse-width controls 9-15 folded to delay, Timer B's AER-bit-3 DE edge, and VR S=0
# clearing ISR/IRQ. The three Timer D rows are the confirmed ADR 0013 §4 ruling and print notes.
step "timers-interrupts — the MFP's timers and interrupts as the CPU sees them (#362-#369)"
if harness Debug check-timers-interrupts | tee "$stampdir/check-timers-interrupts.log"; then
    ok "timers-interrupts: $(grep -c '   ok ' "$stampdir/check-timers-interrupts.log") assertions, $(grep -c '   note ' "$stampdir/check-timers-interrupts.log") confirmed-ruling note(s)"
else
    bad "timers-interrupts — see $stampdir/check-timers-interrupts.log"
fi

# ---- the keyboard link's part (#145) --------------------------------------------------------
# The MC6850 as a part: EmuTOS's two control writes answered $02, TDRE returning one bit time after
# a write (4 096 ticks at ÷64, when the bit clock moves TDR to TSR; a second write overwrites TDR in
# place), the word-select frame (7E2 is eleven bits), one-byte receive with the new word lost on
# overrun, IRQ as a level into GPIP4, the ÷16 second instance with no peer, and the unprogrammed
# gate. The part is not wired into Machine in this stage, and the check's last row says so; row 7
# of the ticket is the boot pair, quoted in the resolution comment.
step "acia — the 6850 as a part, one class and two instances (#145)"
if harness Debug check-acia | tee "$stampdir/check-acia.log"; then
    ok "acia: $(grep -c '   ok ' "$stampdir/check-acia.log") assertions"
else
    bad "acia — see $stampdir/check-acia.log"
fi

# ---- the keyboard link's chip (#146) --------------------------------------------------------
# The ROM's program transposed into C#: the reset handshake (the command lands one character after
# the write, $F1 one character after that), the command sink and its two buffers (7 usable in,
# 21 cells / 20 usable out), the 120-cell matrix whose 95 populated cells are exactly the scan
# codes Hatari's key map names, the fifteen-column walk at 1 408 ticks, the debounce, and the
# clock. The chip is built in the bench: Machine's member is still the stub, and row 9 is the
# assertion; the boot pair is quoted in the ticket's resolution comment.
step "controllers — the keyboard on the wire (#146)"
if harness Debug check-controllers | tee "$stampdir/check-controllers.log"; then
    ok "controllers: $(grep -c '   ok ' "$stampdir/check-controllers.log") assertions"
else
    bad "controllers — see $stampdir/check-controllers.log"
fi

# ---- the keyboard link as the CPU sees it (#378-#385) ---------------------------------------
# The Controllers chip through the machine's own bus, graded against Steem, Hatari and the 6301
# ROM: ACIA divisor pacing, the one-bit TDRE / TDR overwrite / word-select frame, the command
# parser, the status family and its silent gaps, the $16/$0D guards, pause/resume, clock
# rollover and $1B tick phase, the $20 data phase and the zero-threshold record builder. Rows
# that document a deliberate simplification or an oracle split stay as notes; any difference is
# a failure.
step "controllers-cpu — the chip as the CPU sees it (#378-#385)"
if harness Debug check-controllers-cpu | tee "$stampdir/check-controllers-cpu.log"; then
    ok "controllers-cpu: $(grep -c '   ok ' "$stampdir/check-controllers-cpu.log") assertions, $(grep -c '   note ' "$stampdir/check-controllers-cpu.log") oracle divergence note(s)"
else
    bad "controllers-cpu — see $stampdir/check-controllers-cpu.log"
fi

# ---- the Shifter's open behaviours (#130) ---------------------------------------------------
# The model's screen had no witness at all: G5 counts groups, G6 reads the boot's symbols and M1 is
# the owner's eyes. Five rows, each driven through the real bus so the decode is part of the claim —
# the bound ($FF8264/$FF8265 are stores, not dropped array writes), the palette's byte duplication
# and its rotation at the pixel, the border on all 284 rows, the twenty-first group a scrolled line
# fetches (and G5's 4 000 when it does not), and the pixel counter's missed edge reloads.
step "video — the bound, the palette, the border, the 21st group, the counter (#130)"
if harness Debug check-video | tee "$stampdir/check-video.log"; then
    ok "video: $(grep -c '   ok ' "$stampdir/check-video.log") assertions"
else
    bad "video — see $stampdir/check-video.log"
fi

# ---- the video oracle suite — CPU-visible video vs both vendored oracles ---------------------
# The tables and scenarios transcribe Steem (ior/iow/mmu/shifter/glue) and Hatari
# (video/ioMemTabSTE/ioMem/m68000). The suite reports every divergence vs both oracles and every
# oracle split with its verdict; it does not change product behaviour.
step "video-oracles — the CPU-visible video suite against Steem and Hatari (tables + scenarios)"
if harness Debug check-video-oracles | tee "$stampdir/check-video-oracles.log"; then
    ok "video-oracles: $(grep -c '   ok ' "$stampdir/check-video-oracles.log") assertions, $(grep -c '   DIFF ' "$stampdir/check-video-oracles.log") divergence(s) vs both oracles, $(grep -c '   SPLIT ' "$stampdir/check-video-oracles.log") oracle split(s)"
else
    bad "video-oracles — see $stampdir/check-video-oracles.log"
fi

# ---- the beam raster's witnesses (#404–#408, design/beam-raster.md §8.2) -----------------
# Eleven scripted write sequences on the live raster, asserted on the tube's committed picture and
# the beam field: the opened right and bottom borders, the 263/313-line stays, the sync-scroll
# address sum, the mode-3 stop, the STE prefetch, the hidden 400-line colour field, the reset edge,
# a mid-line palette write and a mid-line resolution switch.
step "beam — the 12 witnesses of the beam raster (design §8.2)"
if harness Debug check-beam | tee "$stampdir/check-beam.log"; then
    ok "beam: $(grep -c '   ok ' "$stampdir/check-beam.log") assertions"
else
    bad "beam — see $stampdir/check-beam.log"
fi

# ---- the painted picture is the screen (#178) --------------------------------------------
# `boot --frame-out` hands out `Video.Frame`, and #165's gate compares that image; until this row
# nothing had checked that the image is the screen. `check-video` builds its own screens and never
# reads the boot's, and it was green through every month the base latches lost A16.
step "picture — the paint is the screen, 128 000 pixels at two bases (#178)"
if harness Debug check-picture | tee "$stampdir/check-picture.log"; then
    ok "picture: $(grep -c '   ok ' "$stampdir/check-picture.log") assertions"
else
    bad "picture — see $stampdir/check-picture.log"
fi

# ---- the palette inside a chunk (#185) ------------------------------------------------------
# The photos of 1987: a Spectrum 512 picture changes a colour every four pixels — four times inside
# one of the paint's sixteen-pixel chunks — so a paint that samples the palette once per chunk
# cannot draw the class at all (`research/palette-per-scanline.md` §4). Three rows: a store at an
# exact pixel instant, injected; the same claim through the bus (a bare-metal program's store); and
# a 199-line raster of 80 writes a line compared pixel by pixel against the design's arithmetic.
step "palette — a pixel's colour is the palette at that pixel's instant (#185)"
if harness Debug check-palette | tee "$stampdir/check-palette.log"; then
    ok "palette: $(grep -c '   ok ' "$stampdir/check-palette.log") assertions"
else
    bad "palette — see $stampdir/check-palette.log"
fi

# ---- the host seam: the block resampled, and a slow host's drop (#184) ----------------------
# The machine commits 250 000 entries a second; the device wants 44 100 or 48 000. The Emulator's
# resampler takes Hatari's own ratio (`FreqRatio = ((int64_t)rate << 32) / nAudioFrequency`) and, when
# the host is too slow to drain the ring, drops the block, resynchronises and counts the event —
# Hatari's `Sound_BufferIndexNeedReset`, named rather than printed (`design/sound-path.md` §2.4).
# Five rows over the Emulator's own type: the ratio, DC, a ramp, the drop and a host in step.
step "resampler — 250 kHz to the device's rate, and a slow host's drop counted (#184)"
if harness Debug check-resampler | tee "$stampdir/check-resampler.log"; then
    ok "resampler: $(grep -c '   ok ' "$stampdir/check-resampler.log") assertions"
else
    bad "resampler — see $stampdir/check-resampler.log"
fi

# ---- the page's ring and the PCM on the frame (#233) -------------------------------------------
# The block resampled is not yet a sound: the page owns a ring of one nominal frame plus one device
# quantum (1 088 samples at 48 000 Hz), a starved ring is silence plus a count, a page that fell behind
# drops its oldest, the frame message carries the PCM beside its picture (version 2 — and a still screen
# still carries sound), the master gain is applied once where a sample enters the ring, and a minute of
# frames at the machine's own period produces and consumes the same samples to one, with a 1 kHz tone
# that stays 1 kHz. `design/host-layer.md` §7, ADR 0018 §1–§2.
# ---- the drives' own noise (#233's follow-up) -------------------------------------------------
# A floppy's motor and head are mechanics, not the machine's mix: the Emulator derives the events from the
# two drives' state and the page plays four samples. The rows are the event model — a disk in and out, the
# spindle's two edges, one click for a step and one rattle for a jump of more than one track, silence when
# nothing moved — the seam's `drive-sound` message round-tripped, and the session that ends powered off, whose
# last word on the wire is `motor-on` (#274: quiet is the machine's state, not an event).
step "drive-sound — the drives' mechanics as the page's four sounds (#233's follow-up, #274)"
if harness Debug check-drive-sound | tee "$stampdir/check-drive-sound.log"; then
    ok "drive-sound: $(grep -c '   ok ' "$stampdir/check-drive-sound.log") assertions"
else
    bad "drive-sound — see $stampdir/check-drive-sound.log"
fi

step "audio — the page's ring, the PCM on the frame, the gain, and a minute without drift (#233)"
if harness Debug check-audio | tee "$stampdir/check-audio.log"; then
    ok "audio: $(grep -c '   ok ' "$stampdir/check-audio.log") assertions"
else
    bad "audio — see $stampdir/check-audio.log"
fi

# ---- #252: a disk that plays a tone --------------------------------------------------------------
# Nothing in this tree made a sound, so M1's sound row and #233's listening half could not be taken by
# anyone. `make-tone-disk.py` writes a 720 KB image whose boot sector sums to $1234 — the one thing that
# makes TOS jump into it — programs the PSG for tone A at 125 000 / 284 = 440.14 Hz and spins; this row
# boots it, reads the register file back off the chip, and measures the committed 250 kHz block's square
# wave. **The period, not the amplitude**: a DC offset passes `peak > 0` and has no crossings at all.
step "tone — #252: a boot sector that plays 440 Hz, and the block's own period"
if python3 scripts/make-tone-disk.py "$stampdir/tone.st" >"$stampdir/make-tone-disk.log" 2>&1 \
    && harness Debug check-tone "$stampdir/tone.st" | tee "$stampdir/check-tone.log"; then
    ok "tone: $(grep -c '   ok ' "$stampdir/check-tone.log") assertions — $(grep -oE 'a square wave at [0-9]+ Hz \(one toggle every [0-9]+ entries' "$stampdir/check-tone.log" | head -1)"
else
    bad "tone — see $stampdir/check-tone.log and $stampdir/make-tone-disk.log"
    tail -n 8 "$stampdir/check-tone.log" 2>/dev/null
fi

# ---- the host layer (#231) -------------------------------------------------------------------
# The tickets of map #217 build the host one slice at a time, and their rows are headless like every
# other: the machine host's loop (`design/host-layer.md` §4), the wire's pixel format and rectangle diff
# (H1, H2), `ScreenGeometry` (§5, H3) and the seam's recorded session (H4). None of them boots to a
# desktop, none touches the corpus, and none can move a fold — they are the Emulator's own types, and
# `check-host-loop` and `check-seam` read EmuTOS only to have a guest that commits pictures.
step "host-loop — one frame a tick at 20.032 / 14.028 ms, nothing while paused, nothing for a dead machine (#231, #274)"
# ---- the shell's door: N pages mid-publish (#287) --------------------------------------------
if harness Debug check-serve | tee "$stampdir/check-serve.log"; then
    ok "serve: $(grep -c '   ok ' "$stampdir/check-serve.log") assertions"
else
    bad "serve — see $stampdir/check-serve.log"
fi

if harness Debug check-host-loop | tee "$stampdir/check-host-loop.log"; then
    ok "host-loop: $(grep -c '   ok ' "$stampdir/check-host-loop.log") assertions, both periods and the mailbox"
else
    bad "host-loop — see $stampdir/check-host-loop.log"
fi

step "frame-rgba — H1: 0RGB → RGBA8, x17 a channel, alpha 255 (#231)"
if harness Debug check-frame-rgba | tee "$stampdir/check-frame-rgba.log"; then
    ok "frame-rgba: $(grep -c '   ok ' "$stampdir/check-frame-rgba.log") assertions"
else
    bad "frame-rgba — see $stampdir/check-frame-rgba.log"
fi

step "frame-rect — H2: the rectangle diff against the last frame sent (#231)"
if harness Debug check-frame-rect | tee "$stampdir/check-frame-rect.log"; then
    ok "frame-rect: $(grep -c '   ok ' "$stampdir/check-frame-rect.log") assertions"
else
    bad "frame-rect — see $stampdir/check-frame-rect.log"
fi

step "geometry — H3: ScreenGeometry — 750 x 556 colour and 672 x 416 mono (#231)"
if harness Debug check-geometry | tee "$stampdir/check-geometry.log"; then
    ok "geometry: $(grep -c '   ok ' "$stampdir/check-geometry.log") assertions"
else
    bad "geometry — see $stampdir/check-geometry.log"
fi

step "seam — H4: a recorded session of commands, projections and a frame, decoded without a socket (#231)"
if harness Debug check-seam | tee "$stampdir/check-seam.log"; then
    ok "seam: $(grep -c '   ok ' "$stampdir/check-seam.log") assertions"
else
    bad "seam — see $stampdir/check-seam.log"
fi

# ---- #431: the seam's debug verbs and projections ---------------------------------------------
# The debugger's wire: the five verbs (debug-break, debug-break-clear, debug-mem, debug-poke,
# debug-disasm) and the five projections (debug-state, debug-cpu, debug-mem, debug-disk, debug-input)
# over the fake transport — a condition armed, fired, held, poked while paused, cleared; each refusal
# with its reason; no host path in any payload; the shapes equal across two runs.
step "seam-debug — #431: the debug verbs and projections over a fake transport"
if harness Debug check-seam-debug | tee "$stampdir/check-seam-debug.log"; then
    ok "seam-debug: $(grep -c '   ok ' "$stampdir/check-seam-debug.log") assertions"
else
    bad "seam-debug — see $stampdir/check-seam-debug.log"
fi

# ---- #295: the page's operating system, chosen at power-on -------------------------------------
# The image is a start-up input, the tube's rule one word further: four entries (EmuTOS and TOS 1.62,
# each in UK and FR) with the sentence that explains an entry the shell could not vouch for, three
# refusals in the verb's own voice (on, unknown id, unverified file), and the witness that separates a
# selector from a label — after `boot-image` and `power on`, the machine's ROM store holds the chosen
# file, every byte of it, and a warm reset keeps it. The TOS half is a documented skip without
# `TOS162_DIR`, because the images are the owner's (ADR 0010 §4).
if [ -n "${TOS162_DIR:-}" ]; then
    boot_image_args="--tos-dir $TOS162_DIR"
else
    boot_image_args=""
fi
step "boot-image — #295: four images with their reasons, three refusals, and the chosen bytes in the ROM"
if harness Debug check-boot-image $boot_image_args | tee "$stampdir/check-boot-image.log"; then
    ok "boot-image: $(grep -c '   ok ' "$stampdir/check-boot-image.log") assertions"
else
    bad "boot-image — see $stampdir/check-boot-image.log"
fi

# ---- #232: the page's post as the machine's input --------------------------------------------
# The seam's input half, graded against the machine rather than against itself: the mode `$FF8260`
# carries through the bus, `abc` posted through `SeamSession.Receive` and read back out of TOS's own
# ring at the image's positions, the pointer's counts per mode with the fraction carried, the two
# socket selectors, and the break a lost focus sends. One boot, to the desktop, because the typing
# witness needs TOS's IKBD driver live (`design/input-path.md` §7).
step "input-post — #232: the mode at \$FF8260, the characters in TOS's ring, the counts, the sockets"
if harness Debug check-input-post | tee "$stampdir/check-input-post.log"; then
    ok "input-post: $(grep -c '   ok ' "$stampdir/check-input-post.log") assertions"
else
    bad "input-post — see $stampdir/check-input-post.log"
fi

# ---- #264: the keyboard panel's grid -----------------------------------------------------------
# The panel draws the machine's keyboard from `research/keyboard-rows.json`, and no harness row can see a
# missing slot: the projection knows characters, not places. This row is that grid's own check — every
# position the reference image prints at appears exactly once, no slot is orphaned, the eighteen keypad
# keys are where the matrix puts them, and the four classes are the image's own two halves (78 printing,
# 17 silent). `--image` re-grades the same grid against another shipped image, which is the ticket's
# second conclusion: one grid, every language, legends moved and slots kept.
step "keyboard-rows — #264: the panel's grid against the reference image, every position exactly once"
if python3 scripts/check-keyboard-rows.py >"$stampdir/check-keyboard-rows.log" 2>&1; then
    ok "keyboard-rows: $(grep -c '   ok ' "$stampdir/check-keyboard-rows.log") assertions — $(grep -oE '95 slots in six rows' "$stampdir/check-keyboard-rows.log" | head -1)"
else
    bad "keyboard-rows — see $stampdir/check-keyboard-rows.log"
    tail -n 12 "$stampdir/check-keyboard-rows.log"
fi

# ---- #234: the spool, the upload, and the two verbs -------------------------------------------
# The host layer's last build slice: an upload named by its content, base64 chunks through the
# seam's own `SeamSession.Receive` with their three refusals, `store` as a projection, the two verbs
# answering `drive-views`, and a guest's Write Sector through the real FDC landing in the spooled
# file on the eject's flush — with one string search over every answer for the spool's own path.
# The machine is a synthetic ROM with vectors, so this row boots no desktop and cannot move a fold.
step "spool — #234: the content hash, the upload's chunks and refusals, the two verbs, the write-back"
if harness Debug check-spool | tee "$stampdir/check-spool.log"; then
    ok "spool: $(grep -c '   ok ' "$stampdir/check-spool.log") assertions"
else
    bad "spool — see $stampdir/check-spool.log"
fi

# ---- G7: a ring never answers from outside its window ------------------------------------
# The one failure a digest structurally cannot see: a record overwritten under a live sampler changes
# an answer while the record stream stays identical, so two runs agree and both are wrong (ADR 0004).
# #43 replaced the append-only log's retention cadence with a fixed ring, so check-window tests the
# ring's algebra over 1 000 appends into 256 slots, and runs a sampler 1 000 ticks into the past while
# a writer appends eight times as fast as the window can hold.
step "G7 — a ring answers inside its window, and nothing outside it (ADR 0004, #43)"
if harness Debug check-window | tee "$stampdir/check-window.log"; then
    ok "G7"
else
    bad "G7"
fi

# ---- ADR 0014's boundary falsifier -------------------------------------------------------
# The stores are data inside the System Control Unit and the host layer's business, and nowhere
# else: the SCU itself (they are its own decode's memory) and Machine.cs (the host's view) are the
# two files allowed to name them. Every other chip in Chips/ is checked, which is the row's point.
step "ADR 0014 falsifier — no chip holds a store (Ram/Rom/MachineBytes outside the stores, the SCU and the host)"
boundary=$(grep -rnE '\b(Ram|Rom|MachineBytes)\b' --include='*.cs' src tools 2>/dev/null \
    | grep -vE '^(src/TheST\.Machine/Stores/|tools/validation-harness/|src/TheST\.Machine/Chips/SystemControlUnit\.cs|src/TheST\.Machine/Machine\.cs)' || true)
if [ -z "$boundary" ]; then
    ok "0 references outside the stores, the System Control Unit and the host layer"
else
    bad "a chip found a private handle on a store:"
    printf '%s\n' "$boundary"
fi

# ---- the decode's total table (#89) -------------------------------------------------------
# One line per word of the 65 536, generated on the parent tree with this instrument added and
# nothing else changed: the decoded family, the dispatch path that actually claims the word (read
# off the dispatch, never re-derived — the three top-level script tests, the line's case, then the
# script a handler hands it to), and the word's static trap. It changes no answer, so this row is
# a diff, not a verdict: a line that moves is a decode change nobody declared, and the FINDINGS
# line says which. The distribution it prints is the table's first fact (Move 10 752, Illegal
# 9 925, Moveq 4 096, …). Debug only: the dispatch record is a per-record instrument.
step "decode-golden — the decode's answer for all 65 536 words, against tests/680x0/decode-golden.txt (#89)"
if harness Debug decode-golden | tee "$stampdir/decode-golden.log"; then
    ok "decode-golden: $(grep -oE '[0-9,]+ / [0-9,]+ words match' "$stampdir/decode-golden.log" | tail -1)"
else
    bad "decode-golden: the table differs from tests/680x0/decode-golden.txt — see $stampdir/decode-golden.log"
fi

# ---- the exception the machine takes (#154) -----------------------------------------------
# The golden's trap column is the decode's static answer; this row is the machine's, one step per
# word: the vector `EnterExceptionAsync` gave, against `Decode.Vector`. The runtime-decision
# families (CHK, DIV, TRAPV, the branches) and MOVEM — #81's class list — are counted apart in the
# row's own line, so the exclusion is visible at every run. Debug only, like the row above.
step "decode-vectors — the exception the part takes, per word, against the decode's own vector (#154)"
if harness Debug decode-vectors | tee "$stampdir/decode-vectors.log"; then
    ok "decode-vectors: $(grep -oE '[0-9,]+ / [0-9,]+ words take' "$stampdir/decode-vectors.log" | tail -1)"
else
    bad "decode-vectors: a word takes a vector other than the decode's — see $stampdir/decode-vectors.log"
fi

# ---- the core's public surface (ADR 0015 §1, #85) ---------------------------------------
# The chip's declared surface is the programmer's model, four nested types and one verb — asserted by
# reflection against the ADR's list, in both directions (a member it names and the type lacks, a public
# member it does not name). It costs nothing and it is the only witness a rename has.
step "cpu-surface — the core's public surface is ADR 0015 §1's, exactly and only"
if harness Debug cpu-surface | tee "$stampdir/cpu-surface.log"; then
    ok "cpu-surface: $(grep -oE '[0-9]+ divergence' "$stampdir/cpu-surface.log" | tail -1)"
else
    bad "cpu-surface: the surface has diverged from ADR 0015 §1 — see $stampdir/cpu-surface.log"
fi

# ---- G1 / G2 on the synthetic trace ------------------------------------------------------
step "G1 — two runs of the synthetic trace, same N, byte-identical run.digest"
harness Debug run --frames 100 --out "$stampdir/g1-a" >"$stampdir/g1-a.log" 2>&1 \
    && harness Debug run --frames 100 --out "$stampdir/g1-b" >"$stampdir/g1-b.log" 2>&1 \
    && ok "two runs completed" \
    || bad "a run failed — see $stampdir/g1-*.log"

if [ -f "$stampdir/g1-a/run.digest" ] && [ -f "$stampdir/g1-b/run.digest" ]; then
    # `diff` is the one-line answer validation.md §4 asks for: the first differing batch, the instant
    # it drained at (from the sparse run.batches index), and each run's tail. `cmp` could only say
    # "byte 12 345 678".
    if harness Debug diff --a "$stampdir/g1-a" --b "$stampdir/g1-b" | tee "$stampdir/g1-diff.log" | grep -q 'identical'; then
        ok "G1: $(wc -l <"$stampdir/g1-a/run.digest") digest words, identical"
    else
        bad "G1: the streams differ — $(head -3 "$stampdir/g1-diff.log" | tr '\n' ' ')"
    fi
else
    bad "G1: no run.digest was produced"
fi

step "G2 — the same stream with host scheduling perturbed (--inject)"
if harness Debug run --frames 100 --inject --out "$stampdir/g2-inject" >"$stampdir/g2.log" 2>&1; then
    if harness Debug diff --a "$stampdir/g1-a" --b "$stampdir/g2-inject" | tee "$stampdir/g2-diff.log" | grep -q 'identical'; then
        ok "G2: identical to G1's stream (yields, allocation noise, collections, frame pacing)"
    else
        bad "G2: injection changed the stream — $(head -3 "$stampdir/g2-diff.log" | tr '\n' ' ')"
    fi
else
    bad "G2: the injected run failed — see $stampdir/g2.log"
fi

# ---- G3 (stage-1 half): the assertions must be silent ------------------------------------
step "G3 (assertions 1, 2, 6 and 7) — silent through a whole run"
if grep -q "ASSERTION" "$stampdir"/g1-a.log "$stampdir"/g1-b.log "$stampdir"/g2.log 2>/dev/null; then
    bad "an assertion fired"
else
    ok "no assertion fired in any run"
fi

# ---- ADR 0008 §6: the digest never reaches a release build --------------------------------
step "ADR 0008 §6 — the digest and the assertions do not exist in Release"
release_dlls="src/TheST.Machine/bin/Release/net11.0/TheST.Machine.dll tools/validation-harness/bin/Release/net11.0/validation-harness.dll"
symbols=0
for dll in $release_dlls; do
    [ -f "$dll" ] || continue
    # Member names live in the metadata as ASCII; literals (the assertion text) are UTF-16.
    ascii=$(grep -a -c -E 'Digest' "$dll" || true)
    utf16=$(strings -e l "$dll" | grep -c -E 'ASSERTION|Digest' || true)
    symbols=$((symbols + ascii + utf16))
done

if [ "$symbols" -eq 0 ]; then
    ok "release assemblies carry no Digest symbol and no ASSERTION text"
else
    bad "release assemblies still carry $symbols digest/assertion strings"
fi

# The release executable must run with no ICU variable at all, and must write no digest.
# (`env` cannot run a shell function, so this row calls the apphost directly.)
release_exe="$root/tools/validation-harness/bin/Release/net11.0/validation-harness"
if env -u DOTNET_SYSTEM_GLOBALIZATION_INVARIANT \
    "$release_exe" run --frames 5 --out "$stampdir/release" >"$stampdir/release.log" 2>&1; then
    if [ -f "$stampdir/release/run.digest" ]; then
        bad "the release build wrote a digest"
    else
        ok "the release build ran with no ICU variable and wrote no run.digest"
    fi
else
    bad "the release build did not run — see $stampdir/release.log"
fi

# ---- the boot: the desktop, and the boot's half of G3, G5 and G6 ---------------------------
# 1 400 frames is the measured boot with room to spare: #140 made the device probing honest, so EmuTOS
# now waits out its own probes — the floppy's on an empty drive (1.5 s a poll, TEAC §12.2(1)) and the
# ACSI port's silence (3 s) — and the desktop is executed at frame 1 123 instead of 602, where a
# fabricated `GPIP` read had been answering "the device finished" on the first poll. The harness then
# runs 150 more frames to let the AES event loop settle before it reads the OS's own counters. `boot`
# exits 0 only when
# the desktop was reached AND G5 and G6 are green, so this row is four gate rows in one run. Debug,
# because G3's assertions exist only there.
#
# #182 moved the settle window's anchor, and the two face rows with it. `_deskstart` is the frame the
# AES *hands the screen over* (786); the desktop then spends 241 frames in TOS's own floppy timeouts
# (three probes of `A:` for `EMUDESK.INF`, 1.2–1.5 s each on an empty drive, `design/disk-path.md` §5)
# before it draws the bar's titles at 1 023 and starts its event loop at 1 027. A window anchored on
# the hand-over therefore ended at 936 — 87 frames before the first glyph existed — and every screen
# dump quoted against this ticket was the AES's shell tree and its pattern, no glyph and no icon.
# The window now counts from the desktop's own `_evnt_multi` (the paint is finished and the app waits
# on the keyboard), so this boot runs to 1 177 and its screen is the desktop's face.
#
# #125 moved this row's pair by one frame and by the drive bitmap: with the real Disk chip the probe is
# *answered* — the drive is there, the motor spins, TRACK0 is true — so TOS registers two drives
# (`_drvbits` $03) and its boot-sector read against an empty drive is what fails, where the stub
# answered silence and TOS registered none. #140 moved it by 521 frames and doubled the records; the
# digest is quoted on the ticket and awaits the owner's re-bless.
step "boot — EmuTOS to the GEM desktop (G5, G6), assertions silent through it (G3)"
# `--screen-out` is #178's instrument (the 32 000 bytes at `_v_bas_ad` plus the palette), and the two
# face rows below read it: a glyph that never reached the screen and a paint that dropped one look
# the same in the picture alone, and #182's symptom lived in the gap.
if harness Debug boot --frames 1400 --screen-out "$stampdir/boot/screen.bin" --out "$stampdir/boot" >"$stampdir/boot.log" 2>&1; then
    desktop=$(grep -oE 'reached the desktop at [0-9]+' "$stampdir/boot/run.report" | head -1)
    ok "boot: ${desktop:-reached the desktop}"
    if grep -q "ASSERTION" "$stampdir/boot.log" "$stampdir/boot/run.state" 2>/dev/null; then
        bad "G3 on the boot: an assertion fired — see $stampdir/boot.log"
    else
        ok "G3 on the boot: no assertion fired from reset to the desktop"
    fi
    g5=$(grep -E '^g5=' "$stampdir/boot/run.state" | cut -d= -f2)
    g6=$(grep -E '^g6=' "$stampdir/boot/run.state" | cut -d= -f2)
    if [ "$g5" = "green" ]; then
        ok "G5: $(grep -cE '^  .* ok$' "$stampdir/boot/run.report") rates match the catalogue"
    else
        bad "G5: $g5 — $(grep -E 'MISMATCH' "$stampdir/boot/run.report" | head -3 | tr '\n' ';')"
    fi
    if [ "$g6" = "green" ]; then
        ok "G6: $(grep -E '_frclock' "$stampdir/boot/run.report" | head -1 | sed 's/^  //')"
    else
        bad "G6: $g6 — see $stampdir/boot/run.report"
    fi
    # #182: the desktop's face, counted from the screen the AES wrote. The bar's ten rows hold the
    # four titles (Desk, File, View, Options); the desktop's own area holds the drive icons, the
    # Trash, the Printer and their labels. Both counts exclude the pattern's two colours, so the
    # pattern that fills an un-painted desktop counts zero — which is exactly what the tree read
    # before the window moved: 0 in the bar and the pointer's own 72 below it.
    face_bar=$(grep -E '^face_bar=' "$stampdir/boot/run.state" | cut -d= -f2)
    face_desk=$(grep -E '^face_desktop=' "$stampdir/boot/run.state" | cut -d= -f2)
    if [ "${face_bar:-0}" -ge 200 ]; then
        ok "the desktop's face: the menu bar's rows hold $face_bar pixels that are neither palette 0 nor the pattern (the four titles, #182)"
    else
        bad "the desktop's face: the menu bar holds ${face_bar:-no count} such pixels — the titles never reached the screen (#182)"
    fi
    if [ "${face_desk:-0}" -ge 500 ]; then
        ok "the desktop's face: its own area holds $face_desk such pixels — the drive icons, the Trash and the Printer, the pointer's 72 included (#182)"
    else
        bad "the desktop's face: its own area holds ${face_desk:-no count} such pixels — the icons never reached the screen (#182)"
    fi
else
    bad "boot: see $stampdir/boot.log and $stampdir/boot/run.state"
fi

# ---- L1: the SM124's guest is alive for the whole run (#278) --------------------------------
# The row the mono halt left behind, and it is a *longer* run on purpose. The blessed mono fold
# (`cpu-shape-check.sh`, 1 400 frames) escaped this defect by about a hundred frames: the guest stopped
# retiring instructions at ~1 445, so every bar read at 1 400 was green on a machine that died at 1 450.
# The fold's own bar is the owner's to re-cut; this row is headless and blesses nothing, so it asks the
# part directly: over each frame after the desktop, did it retire an instruction? A part that retires
# none is `stuck` (CpuActivityRule, #254) whatever its STOP latch says — and a STOP latch is exactly what
# the halted guest had, because it re-entered the STOP wait inside the handler it never finished. That
# state held for 157 frames of this run before the fix.
#
# Release, not Debug, and that is the cost argument: the defect is state, not a digest (a Release boot
# at 1 600 frames is ~11 s, a Debug one ~15 min), and the digest pair is the shape check's business.
# 8 000 000 is a floor, not a measurement: the fixed machine reads 8 378 283 here and the halted one
# 7 951 032, and no timing change can move either (the engine is deterministic).
step "L1 — the SM124's guest retires instructions for the whole run (#278)"
if harness Release boot --monitor mono --frames 1600 --keep-frames --out "$stampdir/mono" >"$stampdir/mono.log" 2>&1
then
    ok "boot: the mono run exited green"
else
    # G5/G6 are the colour tube's rates and are red on the SM124 by design (the raster is 71.286 Hz and
    # 14.028 ms a frame), so the row is the state's, never the exit code's.
    ok "boot: the mono run exited $? (G5/G6 are the colour tube's rows and are red on the SM124 by design)"
fi
mono_desk=$(grep -E '^frames_to_desktop=' "$stampdir/mono/run.state" | cut -d= -f2)
mono_stuck=$(grep -E '^stuck_frames=' "$stampdir/mono/run.state" | cut -d= -f2)
mono_state=$(grep -E '^cpu_state=' "$stampdir/mono/run.state" | cut -d= -f2)
mono_ins=$(grep -E '^instructions=' "$stampdir/mono/run.state" | cut -d= -f2)
mono_frclock=$(grep -E '^_frclock=' "$stampdir/mono/run.state" | cut -d= -f2)
mono_vbl=$(grep -E '^vbl=' "$stampdir/mono/run.state" | cut -d= -f2)
mono_ticks=$(grep -E '^machine_time=' "$stampdir/mono/run.state" | cut -d= -f2)
if [ -z "${mono_ticks:-}" ]; then
    bad "L1: the mono boot wrote no run.state — see $stampdir/mono.log"
else
    # The window, not the digit: the desktop's frame moved 780 → 929 when the drive's pin started rising on an
    # empty drive (#305/#306's re-bless) — a ~25 % longer boot, because EmuTOS polls with its shorter timeout —
    # and 891 → 1191 when the VBL request moved to the field's wrap (#492, the fifth sitting: EmuTOS's
    # empty-drive probe takes its longer timeout, +300 frames; the colour tube stayed 1121).
    if [ "${mono_desk:--1}" -ge 700 ] && [ "${mono_desk:--1}" -le 1400 ]; then
        ok "L1: the desktop is reached on the SM124 at frame $mono_desk"
    else
        bad "L1: the mono boot reached the desktop at '${mono_desk:-never}', outside the 700–1400 window the fold is blessed in (1191)"
    fi
    if [ "${mono_stuck:-1}" = "0" ]; then
        ok "L1: no frame on the desktop found the part stuck — cpu $mono_state at the end ($mono_ins instructions)"
    else
        bad "L1: ${mono_stuck:-?} frame(s) with no retired instruction and no STOP to excuse it — the guest is stuck (cpu $mono_state, $mono_ins instructions)"
    fi
    if [ "${mono_ins:-0}" -ge 8000000 ]; then
        ok "L1: $mono_ins instructions retired over the run (the halted mono machine read 7 951 032)"
    else
        bad "L1: only ${mono_ins:-0} instructions over the run — the machine is not retiring them (the floor is 8 000 000)"
    fi
    # The signature #254 names, from the guest's side: its own clock must keep up with the raster. On the
    # SM124 that is 1.4269 VBLs a harness frame (`Ticks.Frame` 640 000 = 20.000 ms against the tube's
    # 14.028), so the ratio — not the frame count — is the row.
    if [ -n "${mono_frclock:-}" ] && [ -n "${mono_vbl:-}" ] && [ "${mono_vbl:-0}" -gt 0 ]; then
        harmonic=$(awk -v f="$mono_frclock" -v v="$mono_vbl" 'BEGIN { printf "%.4f", f / v }')
        if awk -v r="$harmonic" 'BEGIN { exit !(r > 0.99 && r < 1.01) }'; then
            ok "L1: the guest's own VBL counter kept up with the raster — $mono_frclock against $mono_vbl vbl ($harmonic : 1)"
        else
            bad "L1: the guest's VBL counter is $mono_frclock against the raster's $mono_vbl ($harmonic : 1) — the guest stopped ticking"
        fi
    else
        bad "L1: the run does not carry _frclock/vbl — see $stampdir/mono/run.state"
    fi
fi

# ---- G9: typed at the desktop (#149) -------------------------------------------------------
# The map's destination row. The host's characters (ADR 0017 §3.3 step 1) resolve through #148's
# per-image tables into make/break bytes, the machine stamps them with its own drained instant, the
# ACIA and the IKBD pace them a character each, and EmuTOS's own ring (`_ikbdiorec`, the address from
# the image's .sym) holds the image's characters at the image's positions. Four boots: two identical
# (G1's rule on the typed run), one with the scheduler perturbed (G2's), and the French image typing
# the same host characters at its own positions — ADR 0017's ruling measured end to end.
#
# The typed boot's pair is **not** the canonical one and is never compared to it: `--type` changes
# the record stream on purpose, and its identity is the three-way comparison below.
step "G9 — typed at the desktop: the host's characters through the resolver, the seam and the wire"
harness Debug boot --frames 1400 --type abc --out "$stampdir/typed-a" >"$stampdir/typed-a.log" 2>&1; ta=$?
harness Debug boot --frames 1400 --type abc --out "$stampdir/typed-b" >"$stampdir/typed-b.log" 2>&1; tb=$?
harness Debug boot --frames 1400 --type abc --inject --out "$stampdir/typed-g2" >"$stampdir/typed-g2.log" 2>&1; tc=$?
harness Debug boot --frames 1400 --image roms/emutos-1.4/etos256fr.img --type abc --out "$stampdir/typed-fr" >"$stampdir/typed-fr.log" 2>&1; tf=$?
if [ -f "$stampdir/typed-a/run.state" ] && [ -f "$stampdir/typed-fr/run.state" ]; then
    g9=$(grep -E '^g9=' "$stampdir/typed-a/run.state" | cut -d= -f2)
    g9fr=$(grep -E '^g9=' "$stampdir/typed-fr/run.state" | cut -d= -f2)
    uk_positions=$(grep -E '^type_positions=' "$stampdir/typed-a/run.state" | cut -d= -f2)
    fr_positions=$(grep -E '^type_positions=' "$stampdir/typed-fr/run.state" | cut -d= -f2)
    uk_read=$(grep -E '^type_read=' "$stampdir/typed-a/run.state" | cut -d= -f2)
    fr_read=$(grep -E '^type_read=' "$stampdir/typed-fr/run.state" | cut -d= -f2)
    if [ "$g9" = "green" ] && [ "$g9fr" = "green" ]; then
        ok "G9: the UK image types $(grep -E '^type_chars=' "$stampdir/typed-a/run.state" | cut -d= -f2) at \$-$uk_positions and TOS's ring holds $uk_read"
        if [ "$uk_positions" != "$fr_positions" ]; then
            ok "G9: the French image types the same characters at its own positions (\$-$fr_positions) and its ring holds $fr_read — the image's table, not the host's"
        else
            bad "G9: the French image resolved to the UK positions (\$-$fr_positions) — the resolver is not reading the image's table"
        fi
        if harness Debug diff --a "$stampdir/typed-a" --b "$stampdir/typed-b" | tee "$stampdir/typed-g1-diff.log" | grep -q 'identical'; then
            ok "G9: two typed runs are byte-identical — the injection point is the harness's, never the host's speed"
        else
            bad "G9: two typed runs differ — $(head -3 "$stampdir/typed-g1-diff.log" | tr '\n' ' ')"
        fi
        if harness Debug diff --a "$stampdir/typed-a" --b "$stampdir/typed-g2" | tee "$stampdir/typed-g2-diff.log" | grep -q 'identical'; then
            ok "G9: the perturbed run (--inject) is identical — the typed boot's digest is the machine's"
        else
            bad "G9: injection changed the typed stream — $(head -3 "$stampdir/typed-g2-diff.log" | tr '\n' ' ')"
        fi
    else
        bad "G9: the typed boot is $g9 (UK, exit $ta) / $g9fr (French, exit $tf) — see $stampdir/typed-a.log"
        grep -E '^  ' "$stampdir/typed-a/run.report" | sed -n '/G9/,/^$/p' | sed 's/^/       /'
    fi
else
    bad "G9: a typed boot wrote no run.state (exits $ta/$tb/$tc/$tf) — see $stampdir/typed-*.log"
fi

# ---- G1 / G2 on the machine's own trace ----------------------------------------------------
# The synthetic trace above proves the scheduler's determinism; this proves it on EmuTOS's boot,
# where the workload is real (a ROM's instruction mix, the beam, the MFP, the RAM refresh, the RTC
# detection waits). 300 frames is the digest's cost, not its coverage: a Debug boot is ~0.55 s a
# frame and 364 MB of digest at 800, and the row above already runs the boot to the desktop. Exit
# code 2 here means "the desktop is not reached", which is expected at 300 and not this row's claim.
step "G1 on the machine's own trace — two boots, byte-identical digest"
harness Debug boot --frames 300 --out "$stampdir/boot-g1a" >"$stampdir/boot-g1a.log" 2>&1; g1a=$?
harness Debug boot --frames 300 --out "$stampdir/boot-g1b" >"$stampdir/boot-g1b.log" 2>&1; g1b=$?
if { [ "$g1a" -eq 0 ] || [ "$g1a" -eq 2 ]; } && { [ "$g1b" -eq 0 ] || [ "$g1b" -eq 2 ]; }; then
    if harness Debug diff --a "$stampdir/boot-g1a" --b "$stampdir/boot-g1b" | tee "$stampdir/boot-g1-diff.log" | grep -q 'identical'; then
        ok "G1: $(wc -l <"$stampdir/boot-g1a/run.digest") digest words, identical"
    else
        bad "G1 on the boot: the streams differ — $(head -3 "$stampdir/boot-g1-diff.log" | tr '\n' ' ')"
    fi
else
    bad "G1 on the boot: a run failed — see $stampdir/boot-g1*.log"
fi

step "G2 on the machine's own trace — the same stream with host scheduling perturbed"
harness Debug boot --frames 300 --inject --out "$stampdir/boot-g2" >"$stampdir/boot-g2.log" 2>&1; g2=$?
if [ "$g2" -eq 0 ] || [ "$g2" -eq 2 ]; then
    if harness Debug diff --a "$stampdir/boot-g1a" --b "$stampdir/boot-g2" | tee "$stampdir/boot-g2-diff.log" | grep -q 'identical'; then
        ok "G2 on the boot: identical to G1's stream"
    else
        bad "G2 on the boot: injection changed the stream — $(head -3 "$stampdir/boot-g2-diff.log" | tr '\n' ' ')"
    fi
else
    bad "G2 on the boot: the injected run failed — see $stampdir/boot-g2.log"
fi

# ---- G8: the frame budget -----------------------------------------------------------------
# Release, because a Debug frame carries the per-instant digest and the seven assertions: its wall
# time is a measurement of the instruments (validation.md §2). The row is the mean wall time of one
# frame against the **7 ms** of the 20.032 ms VBL frame — the owner's word of 2026-12-10, "the G8 gate
# is now 7 ms", 35 % of the frame (re-cut to **7.5 ms** by the owner's word of 2026-12-18 on #408: the
# accurate per-pixel tube's cost; the harness's frame_budget_ms says 7.50), replacing 2026-12-05's "3 x realtime" third (6.66 ms on ADR 0001's
# 20.000 ms frame, 6.677 on the VBL's). The change is #176's: that row's absolute half is a reading of
# the host — three runs of one tree read −1.06 / +0.91 ms apart on a loaded box — so a bar 0.02 ms above
# a host's own median grades the box and not the machine. Before 6.66: the 6 ms of 2026-12-04 sat inside
# this host's own load (the same tree reads 5.58 ms median quiet and 6.3–7.3 loaded); before it, 12 ms
# (2026-12-03, #149), 11 ms (2026-12-01, #140) and 10 ms (#38's ruling of 2026-11-14). The figure is
# read from the run's own `frame_budget_ms`, never
# spelled again here, so the row cannot disagree with the harness. It is reported with n, the host,
# the core count, the pops and — beside them, never gated — the desktop window's own mean, because the
# same number on another host means nothing (§4). 1 400 frames so the settle cut runs to 150 frames on
# the desktop: at 800 the row would spend 787 of its frames in the boot and measure the easy part.
step "G8 — the frame budget (Release: mean frame <= the harness budget of the 20 ms frame)"
harness Release boot --frames 1400 --out "$stampdir/g8" >"$stampdir/g8.log" 2>&1
g8state="$stampdir/g8/run.state"
if [ ! -f "$g8state" ]; then
    bad "G8: the Release boot produced no run.state — see $stampdir/g8.log"
else
    mean=$(grep -E '^frame_mean_ms=' "$g8state" | cut -d= -f2)
    n=$(grep -E '^frame_n=' "$g8state" | cut -d= -f2)
    cpu=$(grep -E '^cpu=' "$g8state" | cut -d= -f2)
    cores=$(grep -E '^cores=' "$g8state" | cut -d= -f2)
    pops=$(grep -E '^pops_per_frame=' "$g8state" | cut -d= -f2)
    percycle=$(grep -E '^pops_per_bus_cycle=' "$g8state" | cut -d= -f2)
    g8=$(grep -E '^g8=' "$g8state" | cut -d= -f2)
    ondesk=$(grep -E '^frame_mean_on_desktop_ms=' "$g8state" | cut -d= -f2)
    budget=$(grep -E '^frame_budget_ms=' "$g8state" | cut -d= -f2)
    if [ "$g8" = "green" ]; then
        ok "G8: ${mean} ms a frame of 20.03 (budget ${budget}, ${ondesk} on the desktop) — n ${n}, ${cpu} × ${cores}, ${pops} pops a frame (${percycle} a bus cycle)"
    else
        bad "G8: ${mean} ms a frame of 20.03 (budget ${budget}, ${ondesk} on the desktop) — n ${n}, ${cpu} × ${cores}, ${pops} pops a frame (${percycle} a bus cycle); see $stampdir/g8/run.report"
    fi
fi

# ---- the play workload (#65) ---------------------------------------------------------------
# The second clock: a workload that plays a disk, not only a boot to the desktop. The image is the
# owner's and never enters the tree (ADR 0010 §4 is the same rule for TOS; the disk is also outside
# the checkout, /opt/data/the-st/store), so this row is a **documented skip** unless he names it:
# `PLAY_DISK=/path/to.disk.st scripts/validate.sh`. It is a study row, not a gate: the desktop
# boot stays G8's row. It grades that the S4 start schedule reaches play from the guest's own
# words at frame boundaries (current_level, the player entity, the stick's move) and prints the
# four frame windows boot/title/briefing/play — reported, never gated.
step "the play workload — the second clock (#65: S4 schedule on a user-supplied disk, four windows)"
if [ -n "${PLAY_DISK:-}" ] && [ -f "${PLAY_DISK}" ]; then
    if harness Release check-play --floppy "$PLAY_DISK" >"$stampdir/check-play.log" 2>&1; then
        ok "play: $(grep -c '^  ok  ' "$stampdir/check-play.log") assertions — the schedule reaches play; the window means are in $stampdir/check-play.log"
    else
        bad "play — see $stampdir/check-play.log"
        tail -n 20 "$stampdir/check-play.log" 2>/dev/null
    fi
else
    ok "skipped: the play workload needs a user-supplied disk image (never in the tree) — set PLAY_DISK to run it"
fi

# ---- the 1st Word Plus line — the #686 witness through the scripted pointer (#698, #686 A3) --------
# The same rule as PLAY_DISK: the disk is the owner's (1st Word Plus 2.02 disk 1, the store's
# 718297d3b38e787b.stx) and never in the tree (ADR 0010 §4), so this row is a **documented skip**
# unless he names it: `WORDPLUS_DISK=/path/to/718297d3b38e787b.stx scripts/validate.sh`. It grades
# #686's witness through #698's door: the desktop launches 1st Word Plus by the scripted `--click`
# list (Disk A, the WORDPLUS.PRG icon, the item selector's OK, the create-file alert's OK), `abc`
# is typed in the editor and Return scrolled the line, and the screen memory at `_v_bas_ad` is read
# back — the three typed cells hold ink, the cells right of the cursor on the line read $00, and
# the page below reads $00. On the parent tree (f38da28e, before #710) the same run reads the band
# and the garbage page.
step "the 1st Word Plus line — the #686 witness through the scripted pointer (#698, #686 A3)"
if [ -n "${WORDPLUS_DISK:-}" ] && [ -f "${WORDPLUS_DISK}" ]; then
    if harness Release check-wordplus --floppy "$WORDPLUS_DISK" >"$stampdir/check-wordplus.log" 2>&1; then
        ok "wordplus: $(grep -c '^  ok  ' "$stampdir/check-wordplus.log") assertions — the editor's screen memory is clean after typing into it; see $stampdir/check-wordplus.log"
    else
        bad "wordplus — see $stampdir/check-wordplus.log"
        tail -n 20 "$stampdir/check-wordplus.log" 2>/dev/null
    fi
else
    ok "skipped: the 1st Word Plus witness needs the owner's disk (never in the tree) — set WORDPLUS_DISK to run it"
fi

# ---- the Pexec door (#719) ------------------------------------------------------------------
# `boot --pexec FRAME:PROGRAM` starts a GEMDOS program from the host with no desktop click: the
# stub goes into a free _vblqueue slot and TOS's VBL handler jsr's it in supervisor mode. The
# fixture is literal (a 720 KB FAT12 volume with a root PEXEC.PRG built in the check — no owner
# image, no committed disk), so this row is a hard gate row: the marker at $F000 reads 5A5A C0DE
# with the flag, 0000 0000 without it, and the stub's own clr.l leaves the slot at 0.
step "the Pexec door — boot --pexec starts a GEMDOS PRG through the VBL queue (#719)"
if harness Release check-pexec >"$stampdir/check-pexec.log" 2>&1; then
    ok "pexec: $(grep -c '^  ok  ' "$stampdir/check-pexec.log") assertions — the program runs, the slot clears; see $stampdir/check-pexec.log"
else
    bad "pexec — see $stampdir/check-pexec.log"
    tail -n 20 "$stampdir/check-pexec.log" 2>/dev/null
fi

# ---- the TOS 1.62 rows (#294) ---------------------------------------------------------------
# The owner's own image is not in the tree and never can be (ADR 0010 §4), so this row is a
# **documented skip** unless he names the directory: `TOS162_DIR=~/tos scripts/validate.sh`. The
# rows themselves are `scripts/tos162-check.sh` — its own script because it is four boots, four
# refusals and an EmuTOS re-run, and because a verdict the owner runs on his own images should be
# runnable on its own.
step "the TOS 1.62 rows — the same instrument on the OS the machine shipped with (#294)"
if [ -n "${TOS162_DIR:-}" ] && [ -d "${TOS162_DIR}" ]; then
    if scripts/tos162-check.sh "$TOS162_DIR" >"$stampdir/tos162.log" 2>&1; then
        ok "TOS 1.62 UK and FR boot to their desktops, deterministically ($TOS162_DIR); EmuTOS unmoved"
    else
        bad "the TOS 1.62 rows are red — see $stampdir/tos162.log"
    fi
else
    ok "skipped: TOS 1.62 is a user-supplied image (ADR 0010 §4) — set TOS162_DIR to run it"
fi

# ---- verdict -----------------------------------------------------------------------------
echo
if [ "$fail" -eq 0 ]; then
    echo "PASS — G1 and G2 green on the synthetic trace and on EmuTOS's own boot; G3's assertions"
    echo "       silent through both; G4; G5, G6 and G8 on a boot that reaches the GEM desktop; G7;"
    echo "       the stores' boundary intact; no digest in Release; the witness (#132) green on both chips;"
    echo "       the host layer's rows (#231: check-host-loop, H1–H4)."
    echo "       Not proven here: M1 (the owner's eyes). That row is #12's and is never automated."
    exit 0
fi

echo "FAIL — see the rows above and $stampdir"
exit 1