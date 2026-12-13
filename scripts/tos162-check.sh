#!/usr/bin/env bash
# ============================================================================================
# scripts/tos162-check.sh — the TOS 1.62 verdict (#294): the rows EmuTOS has had since #84,
# graded against the operating system the STE actually shipped with.
#
#   scripts/tos162-check.sh <tos-image-dir>
#
#   <tos-image-dir> holds the owner's own images — `tos162uk.rom` and `tos162fr.img` (the
#   262 145-byte French dump, so the trim rule is exercised by the real file). Nothing is
#   copied into the tree: the images stay the owner's, ADR 0010 §4's rule, and this script
#   only ever reads them.
#
# Rows, exit 0 only if every one holds:
#
#   1. the images     — both files verify against `roms/tos-hashes.json` through `boot --tos`,
#                       the identity and provenance printed (a retail dump and the trim, or a
#                       reconstruction and its warning).
#   2. each language  — `boot --frames 1400 --tos <image>`, and the run's own `run.state` must
#                       carry this script's blessed `frames_to_desktop`, `paint_frame`,
#                       `digest_sha256`, `stream_sha256`, `g5=green` and `g6=green`.
#   3. G1 and G2      — the UK boot twice, and once with `--inject`: identical `digest_sha256`
#                       and `stream_sha256`. The EmuTOS rows' determinism, on an OS that has to
#                       be deterministic too — and TOS reads the real-time clock, the NVRAM and
#                       the IKBD's own clock, which is exactly the surface a host dependency
#                       would leak through.
#   4. the refusals   — ADR 0010 §4.2's three rules, each row asserting the *sentence* and not
#                       merely a non-zero exit: an unknown hash (one byte flipped in a copy of
#                       the UK image), the NTSC image (country byte $1D = 0), a 262 145-byte
#                       file whose last byte is not 0xFF, and a truncated image. A refusal row
#                       that only checked the exit code would pass on a typo.
#   5. EmuTOS still   — the blessed pair at `--frames 1400`, so a machine change that TOS wants
#                       and EmuTOS does not survive is caught in the same run, and the TOS rows
#                       cannot be paid for with the rows that came before them.
#
# Everything it ran is under runs/<stamp>/tos162/, and the table it prints is meant to be quoted
# into the record verbatim.
#
# Traps this script encodes:
#   · the accept-list is the identity — the anchors are facts (five addresses and the map they
#     came from, `roms/tos-1.62-anchors.json`), never a vendored symbol table (ADR 0010 §4.3);
#   · `boot` exits 0 only when G5/G6/L1 are green and 2 when no desktop was reached, so a row
#     reads the state file *and* the exit code: an exit 2 read as "a red gate" hides a boot that
#     never happened;
#   · the French file is 262 145 bytes and only its *trimmed* hash is accepted — a row that
#     hashed it raw would refuse the owner's own image;
#   · the fixtures are built from the owner's image inside runs/<stamp>/ (git-ignored), never
#     written beside it, and never committed.
# ============================================================================================
set -uo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root" || exit 1

# ---- the bar, in one place. A re-bless edits these constants and nothing else. ---------------
# Blessed 2026-12-13 (#294, `boot` Debug, 1 400 frames, measured on the tree after #291's landing was
# merged in — the fold and the TOS pair both re-cut there, because a sibling's machine change moves
# every record the guest's boot makes). The two
# systems' desktops are not at the same frame and that is the point of the pair: EmuTOS's AES hands
# the screen over at 789 and TOS's at 759, and each image's own paint follows its own start-up
# (EmuTOS's 241 frames of floppy timeouts, TOS's three probes of `A:`).
#
# The **mono** tube is reported and not gated: TOS 1.62 reaches its desktop there too (measured
# 2026-12-13: frame 762, paint 833, `stuck_frames 0`), but G5 and G6 grade a boot against the
# *colour* catalogue and the SM124's raster is not the colour tube's (`_frclock` advanced 197 over
# 138 frames; design/validation.md's L1 row carries the 1.4269 harness frames a VBL the SM124 runs
# at) — EmuTOS's own mono boot reds the same two rows on every tree, so a mono TOS row would add a
# red that says nothing about TOS.
EXPECT_EMUTOS_DIGEST=2eb7e7e2
EXPECT_EMUTOS_STREAM=5c84df90
EXPECT_EMUTOS_DESKTOP=789

EXPECT_UK_DESKTOP=759
EXPECT_UK_PAINT=835
EXPECT_UK_DIGEST=51808e68
EXPECT_UK_STREAM=344c033b

EXPECT_FR_DESKTOP=759
EXPECT_FR_PAINT=837
EXPECT_FR_DIGEST=2c16822c
EXPECT_FR_STREAM=1f7df37a

FRAMES=1400

stamp=$(date -u +%Y%m%dT%H%M%SZ)
stampdir="runs/$stamp/tos162"
mkdir -p "$stampdir"

fail=0
step() { printf '\n== %s\n' "$*"; }
ok()   { printf '   ok    %s\n' "$*"; }
bad()  { printf '   FAIL  %s\n' "$*"; fail=1; }

# ---- environment ---------------------------------------------------------------------------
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
    echo "tos162-check.sh: no dotnet on PATH" >&2
    exit 1
fi

harness="tools/validation-harness/bin/Debug/net11.0/validation-harness.dll"

step "the harness (Debug: the digest and the assertions live in no other build)"
if ! dotnet build tools/validation-harness -c Debug >"$stampdir/build.log" 2>&1; then
    bad "the harness does not build — see $stampdir/build.log"
    printf '\n== verdict\n   FAIL  the build, before any row\n'
    exit 1
fi
ok "built"

# ---- the images ----------------------------------------------------------------------------
tosdir=${1:-}
if [ -z "$tosdir" ] || [ ! -d "$tosdir" ]; then
    echo "usage: scripts/tos162-check.sh <tos-image-dir>" >&2
    echo "       (the directory holding the owner's tos162uk.rom and tos162fr.img — ADR 0010 §4)" >&2
    exit 1
fi

uk="$tosdir/tos162uk.rom"
fr="$tosdir/tos162fr.img"

step "the images (the accept-list is the identity; nothing is copied into the tree)"
for image in "$uk" "$fr"; do
    if [ ! -f "$image" ]; then
        bad "$image is not there — the owner's own dump, ADR 0010 §4"
    fi
done

if [ "$fail" -ne 0 ]; then
    printf '\n== verdict\n   FAIL  the images, before any boot\n'
    exit 1
fi

# `--identity`: a zero-frame run that only verifies and names the image. It is `boot`'s own
# verifier, so the identity a boot uses and the identity this row prints cannot drift apart.
identity() {
    local image=$1 label=$2
    local dir="$stampdir/identity-$label"
    dotnet "$harness" boot --frames 1 --tos "$image" --out "$dir" >"$dir.log" 2>&1
    local status=$?
    # 0 = a desktop in one frame (impossible), 2 = verified and ran its frame without reaching one —
    # which is what an identity check is. 1 is the verifier's own refusal, and that is the failure.
    if [ "$status" -eq 1 ]; then
        bad "$label: refused — $(grep -m1 'boot FAILED' "$dir.log" || tail -1 "$dir.log")"
        return
    fi
    local id; id=$(grep -m1 '^tos=' "$dir/run.state" | cut -d= -f2-)
    local language; language=$(grep -m1 '^tos_language=' "$dir/run.state" | cut -d= -f2-)
    local provenance; provenance=$(grep -m1 '^tos_provenance=' "$dir/run.state" | cut -d= -f2-)
    local sha; sha=$(grep -m1 '^sha256=' "$dir/run.state" | cut -d= -f2-)
    ok "$label: $id ($language, $provenance), sha256 ${sha:0:16}…"
}

identity "$uk" uk
identity "$fr" fr

# The French dump's trim has to be *visible*: the row below reads the boot's own sentence. A copy
# that was already trimmed is accepted by the list (as `1.62-fr-trimmed`) and would make this row
# green over a rule nothing exercised, so the sentence is what is graded.
if grep -q '0xFF' "$stampdir/identity-fr.log"; then
    ok "the French dump's trailing 0xFF was stripped (ADR 0010 §4.2 rule 3)"
else
    bad "the French image reported no trim — this row wants the 262 145-byte dump as downloaded ($fr is $(wc -c <"$fr") bytes)"
fi

# ---- a boot, graded from its own state file -------------------------------------------------
# `boot` returns 0 (all green), 1 (a gate red) or 2 (no desktop). The three are graded apart:
# reading 2 as "a red gate" would report the boot's failure as the machine's.
boot() {
    local image=$1 label=$2 extra=${3:-}
    local dir="$stampdir/boot-$label"
    # shellcheck disable=SC2086
    dotnet "$harness" boot --frames "$FRAMES" --tos "$image" $extra --out "$dir" >"$dir.log" 2>&1
    local status=$?
    if [ "$status" -eq 2 ]; then
        bad "$label: never reached the desktop — see $dir/run.state and $dir/probes.log"
        return 2
    fi
    if [ "$status" -ne 0 ]; then
        bad "$label: a gate is red — $(tail -1 "$dir.log")"
        return 1
    fi
    return 0
}

read_state() { grep -m1 "^$2=" "$1/run.state" | cut -d= -f2-; }

compare() {
    local dir=$1 field=$2 expected=$3 label=$4
    local actual; actual=$(read_state "$dir" "$field")
    case "$actual" in
        "$expected"*) ok "$label $field $actual" ;;
        *)             bad "$label $field $actual ≠ $expected" ;;
    esac
}

step "each language boots to its own desktop (G5, G6 and the blessed pair)"
for spec in "uk:$uk:$EXPECT_UK_DESKTOP:$EXPECT_UK_PAINT:$EXPECT_UK_DIGEST:$EXPECT_UK_STREAM" \
            "fr:$fr:$EXPECT_FR_DESKTOP:$EXPECT_FR_PAINT:$EXPECT_FR_DIGEST:$EXPECT_FR_STREAM"; do
    IFS=: read -r label image desktop paint digest stream <<<"$spec"
    if boot "$image" "$label"; then
        dir="$stampdir/boot-$label"
        compare "$dir" frames_to_desktop "$desktop" "$label:"
        compare "$dir" paint_frame "$paint" "$label:"
        compare "$dir" digest_sha256 "$digest" "$label:"
        compare "$dir" stream_sha256 "$stream" "$label:"
        compare "$dir" g5 green "$label:"
        compare "$dir" g6 green "$label:"
    fi
done

step "G1 and G2 — the UK boot again, and once with the host's scheduling perturbed"
if boot "$uk" uk-again; then
    for field in digest_sha256 stream_sha256 frames_to_desktop; do
        expected=$(read_state "$stampdir/boot-uk" "$field")
        compare "$stampdir/boot-uk-again" "$field" "$expected" "G1:"
    done
fi

if boot "$uk" uk-inject --inject; then
    for field in digest_sha256 stream_sha256 frames_to_desktop; do
        expected=$(read_state "$stampdir/boot-uk" "$field")
        compare "$stampdir/boot-uk-inject" "$field" "$expected" "G2:"
    done
fi

step "the refusals — ADR 0010 §4.2, each row its own sentence"
fixtures="$stampdir/fixtures"
mkdir -p "$fixtures"

# An unknown hash: the owner's own image, one byte moved. A structurally perfect TOS 1.62 that
# nobody can vouch for is exactly the case rule 1 exists for.
refuse() {
    local label=$1 expected=$2 image=$3
    local dir="$stampdir/refused-$label"
    dotnet "$harness" boot --frames 1 --tos "$image" --out "$dir" >"$dir.log" 2>&1
    local status=$?
    if [ "$status" -eq 0 ] || [ "$status" -eq 2 ]; then
        bad "$label: booted a file the accept-list does not name (exit $status)"
        return
    fi
    if grep -qF "$expected" "$dir.log"; then
        ok "$label: $(grep -m1 'boot FAILED' "$dir.log" | cut -c1-140)…"
    else
        bad "$label: refused for the wrong reason — $(grep -m1 'boot FAILED' "$dir.log")"
    fi
}

python3 - "$uk" "$fixtures" <<'PY'
import sys, pathlib
source = pathlib.Path(sys.argv[1]).read_bytes()
out = pathlib.Path(sys.argv[2])

# rule 1: a structurally valid image nobody can vouch for (one byte inside the ROM's own body)
flipped = bytearray(source)
flipped[0x10000] ^= 0x01
(out / "unknown-hash.rom").write_bytes(flipped)

# rule 2: the NTSC image — the US dump is the same ROM with the country byte 0 at $1D
ntsc = bytearray(source)
ntsc[0x1D] = 0
(out / "ntsc.rom").write_bytes(ntsc)

# rule 3's negative: 262 145 bytes whose last byte is not the 0xFF the trim rule strips
(out / "long-tail.rom").write_bytes(source + b"\x00")

# a size no TOS 1.62 image has
(out / "truncated.rom").write_bytes(source[:200000])
PY

refuse "unknown-hash" "not on the accept-list" "$fixtures/unknown-hash.rom"
refuse "ntsc" "is NTSC" "$fixtures/ntsc.rom"
refuse "long-tail" "does not end in the 0xFF" "$fixtures/long-tail.rom"
refuse "truncated" "every TOS 1.62 image is" "$fixtures/truncated.rom"

step "EmuTOS is where it was (the TOS rows are not paid for with the rows before them)"
if dotnet "$harness" boot --frames "$FRAMES" --out "$stampdir/boot-emutos" >"$stampdir/boot-emutos.log" 2>&1; then
    compare "$stampdir/boot-emutos" digest_sha256 "$EXPECT_EMUTOS_DIGEST" "EmuTOS:"
    compare "$stampdir/boot-emutos" stream_sha256 "$EXPECT_EMUTOS_STREAM" "EmuTOS:"
    compare "$stampdir/boot-emutos" frames_to_desktop "$EXPECT_EMUTOS_DESKTOP" "EmuTOS:"
else
    bad "EmuTOS: the blessed boot is red — $(tail -1 "$stampdir/boot-emutos.log")"
fi

# ---- the table ------------------------------------------------------------------------------
step "the table"
printf '   %-22s %-9s %-8s %-8s %-18s\n' "row" "desktop" "paint" "pops" "digest"
for label in uk fr uk-again uk-inject; do
    dir="$stampdir/boot-$label"
    [ -f "$dir/run.state" ] || continue
    printf '   %-22s %-9s %-8s %-8s %-18s\n' \
        "$label" \
        "$(read_state "$dir" frames_to_desktop)" \
        "$(read_state "$dir" paint_frame)" \
        "$(read_state "$dir" pops_per_frame)" \
        "$(read_state "$dir" digest_sha256 | cut -c1-16)"
done
dir="$stampdir/boot-emutos"
printf '   %-22s %-9s %-8s %-8s %-18s\n' \
    "emutos (colour)" \
    "$(read_state "$dir" frames_to_desktop)" \
    "$(read_state "$dir" paint_frame)" \
    "$(read_state "$dir" pops_per_frame)" \
    "$(read_state "$dir" digest_sha256 | cut -c1-16)"

step "verdict"
if [ "$fail" -eq 0 ]; then
    printf '   ok    TOS 1.62 UK and FR boot to their desktops, deterministically, and EmuTOS is unmoved\n'
    printf '   stamp %s\n' "$stampdir"
    exit 0
fi

printf '   FAIL  see the rows above and %s\n' "$stampdir"
exit 1
