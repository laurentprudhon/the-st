#!/usr/bin/env python3
"""Fetch and build WinUAE's CPU-tester core as a one-instruction referee (#72, T2).

WinUAE's CPU tester is the program whose output is run on real Amigas and corrected until the
hardware agrees — the only expectation this project can own that is not another emulator's
(`tests/680x0/CONFORMANCE.md`, tiers).  Its generator executes each test instruction on a special
core that `gencpu` emits when built with `CPU_TESTER` set.  This script builds that core, on Linux,
and leaves a `winuae_referee` binary that answers one case per line (the protocol is the driver's
own, `winuae_referee.cpp`).

Nothing here is committed: the sources are fetched at their pins into `tools/referee/src/` and the
build lands in `tools/referee/build/`, both git-ignored.  Three files come from the referee project
that published the numbers this ticket cites (`alewman/m68000-python` @ `c827cca`, MIT) — the two
Unix adjustments (`winuae_shim.h`'s char overloads, `machdep/m68k.h`'s `cctrue()`) and the driver
itself.  WinUAE is GPL-2.0+; it is built here, never vendored.

    scripts/build-winuae-referee.py            # fetch if needed, build (~40 s)
    scripts/build-winuae-referee.py --clean    # drop the build directory first

Requires `g++` (C++17) and zlib's headers.  The 68000 core is `cpuemu_90_test.cpp`: cycle-exact,
prefetch, address and bus errors — the 680x0 part of the tester, which is the part this machine is.
"""
from __future__ import annotations

import argparse
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parent.parent
BASE = ROOT / "tools" / "referee"
SOURCES = BASE / "src"
BUILD = BASE / "build"

WINUAE_REPOSITORY = "https://github.com/tonioni/WinUAE"
WINUAE_REVISION = "1977af501f6c3389c2eefe119ecb10c82d6582f3"       # 2026-09-17, the pin in provenance.json
REFEREE_REPOSITORY = "https://raw.githubusercontent.com/alewman/m68000-python/c827cca6617ddcfb82e2735f3f30fe14971335f0"
JOBS = min(8, os.cpu_count() or 1)


def run(command, cwd: Path = BUILD) -> None:
    result = subprocess.run(["nice", "-n", "10", *map(str, command)], cwd=cwd,
                            capture_output=True, text=True)
    if result.returncode:
        sys.stderr.write(result.stdout[-4000:] + result.stderr[-4000:])
        raise SystemExit(f"failed in {cwd}: {' '.join(map(str, command[:4]))} ...")


def fetch_winuae() -> Path:
    target = SOURCES / f"winuae-{WINUAE_REVISION[:12]}"
    if (target / ".complete").exists():
        return target
    SOURCES.mkdir(parents=True, exist_ok=True)
    print(f"winuae: fetching {WINUAE_REVISION[:12]} …", flush=True)
    with tempfile.TemporaryDirectory(dir=SOURCES) as temporary:
        archive = Path(temporary) / "winuae.tar.gz"
        with urlopen(f"{WINUAE_REPOSITORY}/archive/{WINUAE_REVISION}.tar.gz", timeout=300) as response:
            archive.write_bytes(response.read())
        with tarfile.open(archive, "r:gz") as bundle:
            bundle.extractall(temporary, filter="data")
        (root,) = [p for p in Path(temporary).iterdir() if p.is_dir()]
        root.rename(target)
    (target / ".complete").write_text(WINUAE_REVISION + "\n")
    return target


def fetch_referee() -> Path:
    """The driver and the two shims, pinned to the project that published the cited referee table."""
    target = SOURCES / "referee-c827cca"
    if (target / ".complete").exists():
        return target
    target.mkdir(parents=True, exist_ok=True)
    for name in ("winuae_shim.h", "winuae_shim.cpp", "winuae_referee.cpp"):
        url = f"{REFEREE_REPOSITORY}/validation/referees/{name}"
        print(f"referee: fetching {name}", flush=True)
        with urlopen(url, timeout=120) as response:
            (target / name).write_bytes(response.read())
    (target / ".complete").write_text("c827cca\n")
    return target


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--clean", action="store_true", help="remove the build directory first")
    arguments = parser.parse_args()

    if arguments.clean and BUILD.exists():
        shutil.rmtree(BUILD)
    BUILD.mkdir(parents=True, exist_ok=True)
    gen = BUILD / "gen"
    gen.mkdir(exist_ok=True)
    overlay = BUILD / "overlay" / "machdep"
    overlay.mkdir(parents=True, exist_ok=True)

    source = fetch_winuae()
    referee = fetch_referee()

    # 1 — od-unix's header defines cctrue() inline; the tester brings its own.
    header = (source / "od-unix" / "machdep" / "m68k.h").read_text()
    header, count = re.subn(r"static inline int cctrue\(int cc\)\n\{.*?\n\}\n",
                            "extern int cctrue(int cc);\n", header, flags=re.S)
    if count != 1:
        raise SystemExit("machdep/m68k.h: cctrue() not found where expected")
    (overlay / "m68k.h").write_text(header)
    shutil.copy(referee / "winuae_shim.h", BUILD / "winuae_shim.h")

    include = [f"-I{BUILD / 'overlay'}", f"-I{gen}", f"-I{source / 'od-unix'}", f"-I{source}",
               f"-I{source / 'include'}", f"-I{source / 'cputest'}"]
    flags = ["-w", "-fpermissive", "-std=gnu++17", "-include", BUILD / "winuae_shim.h",
             "-DUAE_TARGET_UNIX=1", "-DUAE_NOGUI=1"]

    # 2 — gencpu with the tester switch on (the switch is a `#define 0` in gencpu.cpp), then run it:
    #     it emits cpuemu_9x_test.cpp and cpustbl_test.cpp — the 68000 in cycle-exact mode.
    gencpu = (source / "gencpu.cpp").read_text()
    if "#define CPU_TESTER 0\n" not in gencpu:
        raise SystemExit("gencpu.cpp: CPU_TESTER switch not found")
    (BUILD / "gencpu_tester.cpp").write_text(gencpu.replace("#define CPU_TESTER 0\n",
                                                            "#define CPU_TESTER 1\n"))
    print("gencpu (CPU_TESTER=1) …", flush=True)
    run(["g++", *flags, *include, "-O1", "-o", BUILD / "gencpu_tester", BUILD / "gencpu_tester.cpp",
         source / "readcpu.cpp", source / "cpudefs.cpp", referee / "winuae_shim.cpp"])
    run([BUILD / "gencpu_tester"], cwd=gen)

    # 3 — the generator project's units, with the test core's own defines.
    defines = [f"-DCPUEMU_{n}" for n in range(90, 96)] + ["-DCPU_TESTER"]
    units = [gen / "cpustbl_test.cpp", *[gen / f"cpuemu_{n}_test.cpp" for n in range(90, 96)],
             source / "cpudefs.cpp", source / "cputest_support.cpp", source / "newcpu_common.cpp",
             source / "readcpu.cpp", source / "disasm.cpp", source / "fpp.cpp",
             source / "fpp_softfloat.cpp", source / "softfloat" / "softfloat.cpp",
             source / "softfloat" / "softfloat_decimal.cpp",
             source / "softfloat" / "softfloat_fpsp.cpp", source / "ini.cpp",
             referee / "winuae_shim.cpp", referee / "winuae_referee.cpp"]
    print(f"compiling {len(units)} units, {JOBS} jobs …", flush=True)
    objects = [BUILD / (unit.stem + ".o") for unit in units]
    jobs = [["g++", *flags, *defines, *include, "-O2", "-c", unit, "-o", obj]
            for unit, obj in zip(units, objects)]
    with ThreadPoolExecutor(JOBS) as pool:
        list(pool.map(run, jobs))

    print("linking …", flush=True)
    run(["g++", "-o", BUILD / "winuae_referee", *objects, "-lz"])
    print(f"built {BUILD / 'winuae_referee'} — pin {WINUAE_REVISION}", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
