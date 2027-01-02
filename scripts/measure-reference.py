#!/usr/bin/env python3
"""measure-reference.py — run the #65 reference workload through `boot` and read its state.

The workload is scripts/make-reference-disk.py's REFER.PRG on an in-memory FAT12 floppy, started
from the desktop with `boot --pexec 1140:A:\\REFER.PRG`. The row this reports is a window mean
(the desktop boot stays G8's row, per tools/validation-harness/CheckPlay.cs): frames 1400..2400
are steady state — the guest has finished its setup and each frame does one pass of the loop.
The `--variant mono` guest is the Word Plus shape: booted with `--monitor mono`, frames 1900,
window mono:1400:1900.

Usage:  scripts/measure-reference.py [--harness PATH] [--out DIR] [--variant low|mono]
                                    [--frames N] [--skip BLOCKS] [--window NAME:FROM:TO]
                                    [--tag NAME]
Prints one JSON object on stdout and appends it to <out>/results.jsonl.
"""

import argparse
import hashlib
import json
import os
import resource
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
HARNESS = os.path.join(ROOT, "tools", "validation-harness", "bin", "Release", "net11.0", "validation-harness")

FIELDS = (
    "frames_asked", "frames_run", "frames_to_desktop", "frame_n", "frame_max_ms",
    "frame_mean_ms", "frame_mean_on_desktop_ms", "frame_budget_ms",
    "pops_per_frame", "subscriptions_per_frame", "suspensions_per_frame",
    "stale_wakes_per_frame", "awaited_writes_per_frame", "fast_path_share_pct",
    "pops_per_bus_cycle", "batches", "cpu", "cores",
    "instructions", "bus_cycles", "groups", "queue_pops", "interrupts",
    "timer_c", "timer_b_counts", "timer_d",
    "blitter_transfers", "blitter_accesses", "blitter_grants", "blitter_yields",
    "disk_commands", "disk_bursts", "disk_sector_count", "disk_dropouts", "disk_fdc_lost",
    "alloc_mb_per_frame", "gc_ms_per_frame",
    "panic_lives", "panic_enum", "cpu_state",
)


def environment():
    dotnet = os.path.join(os.path.expanduser("~"), ".dotnet")
    env = dict(os.environ)
    env["DOTNET_ROOT"] = dotnet
    env["PATH"] = dotnet + os.pathsep + env.get("PATH", "")
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    return env


def generate_disk(path, skip, variant="low"):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    args = [sys.executable, os.path.join(HERE, "make-reference-disk.py"), path,
            "--variant", variant]
    if skip:
        args += ["--skip", skip]
    subprocess.run(args, check=True, stdout=subprocess.DEVNULL)


def measure(harness, out, frames, skip, window_name, window_from, window_to, tag, disk, extra=(),
            variant="low"):
    os.makedirs(out, exist_ok=True)
    run_dir = os.path.join(out, tag)
    subprocess.run(["rm", "-rf", run_dir], check=False)
    args = [
        harness, "boot",
        "--frames", str(frames), "--keep-frames",
        "--floppy", disk,
        "--pexec", "1140:A:\\REFER.PRG",
        "--window", f"{window_name}:{window_from}:{window_to}",
        "--peek", "F000:24", "--peek", "F080:8",
    ] + (["--peek", "FF8260:2"] if variant == "mono" else []) + [
        "--out", run_dir,
    ] + list(extra)
    before = resource.getrusage(resource.RUSAGE_CHILDREN)
    started = time.monotonic()
    proc = subprocess.run(args, cwd=ROOT, env=environment(), capture_output=True, text=True)
    wall = time.monotonic() - started
    after = resource.getrusage(resource.RUSAGE_CHILDREN)
    # CPU seconds the harness process spent (user + sys): the load-robust reading beside the
    # Stopwatch's wall mean — the frame loop dominates the process's CPU time, and a busy box
    # stretches wall time without stretching this (G8's noise is #176's).
    cpu = (after.ru_utime - before.ru_utime) + (after.ru_stime - before.ru_stime)
    state = {}
    state_path = os.path.join(run_dir, "run.state")
    if os.path.exists(state_path):
        with open(state_path) as handle:
            state = dict(line.split("=", 1) for line in handle.read().splitlines() if "=" in line)
    fixture = hashlib.sha256(open(disk, "rb").read()).hexdigest()
    record = {"tag": tag, "variant": variant, "skip": skip, "frames": frames,
              "window": f"{window_name}:{window_from}:{window_to}",
              "fixture_sha256": fixture,
              "window_n": state.get(f"window_{window_name}_n"),
              "window_mean_ms": state.get(f"window_{window_name}_mean_ms"),
              "harness_sha256": hashlib.sha256(open(harness, "rb").read()).hexdigest()[:12],
              "wall_s": round(wall, 2), "exit": proc.returncode,
              "loadavg": round(os.getloadavg()[0], 1),
              "cpu_s": round(cpu, 2), "cpu_ms_per_frame": round(cpu * 1000.0 / max(int(state.get("frames_run", frames) or frames), 1), 3)}
    for field in FIELDS:
        if field in state:
            record[field] = state[field]
    probes = os.path.join(run_dir, "probes.log")
    if os.path.exists(probes):
        record["peeks"] = [line.strip() for line in open(probes) if line.startswith("peek")]
    if proc.returncode != 0:
        record["stderr"] = proc.stderr[-2000:]
    with open(os.path.join(out, "results.jsonl"), "a") as handle:
        handle.write(json.dumps(record) + "\n")
    return record


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--harness", default=HARNESS)
    parser.add_argument("--out", default=os.path.join(ROOT, "runs", "65-abl"))
    parser.add_argument("--variant", choices=("low", "mono"), default="low")
    parser.add_argument("--frames", type=int, default=None)
    parser.add_argument("--skip", default="")
    parser.add_argument("--window", default=None)
    parser.add_argument("--tag", default=None)
    parser.add_argument("--disk", default=None,
                        help="the image to boot from (default: <out>/refer-<skip>.st, regenerated)")
    args = parser.parse_args()

    variant = args.variant
    frames = args.frames if args.frames is not None else (2400 if variant == "low" else 1900)
    window = args.window or ("work:1400:2400" if variant == "low" else "mono:1400:1900")
    name, start, end = window.split(":")
    tag = args.tag or ("full" if not args.skip else "skip-" + args.skip.replace(",", "-"))
    disk = args.disk or os.path.join(
        args.out, f"refer-{variant}-{args.skip.replace(',', '-') or 'full'}.st")
    extra = ("--monitor", "mono") if variant == "mono" else ()
    if not args.disk:
        # always regenerated: the guest is the script's output, and a stale image left in runs/
        # after an edit to make-reference-disk.py would measure the previous guest silently
        generate_disk(disk, args.skip, variant)
    record = measure(args.harness, args.out, frames, args.skip, name, int(start), int(end), tag,
                     disk, extra=extra, variant=variant)
    print(json.dumps(record, indent=1))


if __name__ == "__main__":
    main()
