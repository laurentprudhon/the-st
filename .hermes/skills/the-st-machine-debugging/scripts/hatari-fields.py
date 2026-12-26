#!/usr/bin/env python3
"""Per-VBL handler-entry word probe on Hatari: one run gives a stretch's per-field values.

Run from the the-st worktree root (it loads the tree's scripts/hatari-oracle.py for the
command line, swap word and log parsing). Recipe:

  1. Arm ONE breakpoint at the demo's VBL handler with NO count and NO :once:
         hatari-debug b pc = $0c3062 :trace :file <cmds.txt>
     (a counted `:N` fires only on multiples of N; `:once` deletes the breakpoint;
      `:1` is invalid in Hatari's debugger).
  2. <cmds.txt> holds `m w` word dumps, one per line, one word per 2 bytes:
         m w 0x0000d9c4-0x0000d9ca      # three words at d9c4/d9c6/d9c8 (end exclusive!)
         m w 0x00000014-0x00000016      # one word
         m w 0x00000074-0x00000078      # the long at $74 as hi/lo words
  3. Each hit prints `N. CPU breakpoint condition(s) matched M times.` — N is the
     breakpoint's INDEX (always 1 for one breakpoint) and M is its HIT COUNT; the word
     lines follow (`0000D9C4: 01fe 0000 0000`). Parse by M.
  4. The sample is taken at handler ENTRY (before the handler body runs): a value the
     handler or its hook writes in this field still reads the previous field's value.
     The-st's probe samples sit at raster line ~157.8 of a field, Hatari's here at the
     wrap — a single event's frame index can differ by 1 by phase alone; trust
     differences >= 5 fields.

The swap poll (disk B into drive A on the boot's prompt word) is the same as
scripts/hatari-shots.py. Output: <out>/hatari.log (the raw log), <out>/cmds.txt and a
parsed <out>/fields.json keyed by hit number: {hit: {addr_hex: word, ...}}."""

import argparse
import importlib.util
import json
import os
import re
import socket
import subprocess
import sys
import time


def load_oracle(path):
    spec = importlib.util.spec_from_file_location("hatari_oracle", path)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def parse_fields(log_text, addr_widths):
    """Map hit count -> {addr_hex: word}. addr_widths: [(addr_hex, words_expected)]"""
    out = {}
    hit = None
    for line in log_text.splitlines():
        m = re.match(r"\d+\. CPU breakpoint condition\(s\) matched (\d+) times\.", line)
        if m:
            hit = int(m.group(1))
            out[hit] = {}
            continue
        if hit is None:
            continue
        for addr_hex, _ in addr_widths:
            m = re.match(addr_hex + r":\s*([0-9a-f]{4})", line, re.I)
            if m:
                out[hit][addr_hex] = int(m.group(1), 16)
                break
    return out


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__,
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--oracle", default="scripts/hatari-oracle.py",
                    help="the tree's Hatari driver module (default %(default)s, run from the worktree root)")
    ap.add_argument("--hatari-bin", default=None)
    ap.add_argument("--sdl-lib", default=None)
    ap.add_argument("--tos", default="roms/emutos-1.4/etos256uk.img")
    ap.add_argument("--disk-a", required=True)
    ap.add_argument("--disk-b", required=True)
    ap.add_argument("--swap-word", default="0xF01FE/0xC60A")
    ap.add_argument("--break-pc", default="0c3062")
    ap.add_argument("--watch", action="append", default=[], metavar="ADDR",
                    help="word address to dump, hex (repeatable); pairs are added automatically")
    ap.add_argument("--out", required=True)
    ap.add_argument("--max-hits", type=int, default=3600)
    ap.add_argument("--timeout", type=float, default=420.0)
    args = ap.parse_args(argv)

    ho = load_oracle(args.oracle)
    hatari_bin = args.hatari_bin or ho.DEFAULT_HATARI
    sdl_lib = args.sdl_lib or ho.DEFAULT_SDL_LIB

    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    home = os.path.join(out, "home")
    os.makedirs(home, exist_ok=True)
    sock = os.path.join(out, "control.sock")
    logp = os.path.join(out, "hatari.log")
    if os.path.exists(sock):
        os.unlink(sock)

    # build the m w ranges: consecutive word addresses merged into one range (end exclusive +2)
    addrs = sorted({int(a, 16) for a in args.watch})
    cmds = []
    spans = []
    i = 0
    while i < len(addrs):
        start = addrs[i]
        end = start
        while i + 1 < len(addrs) and addrs[i + 1] == end + 2:
            i += 1
            end = addrs[i]
        cmds.append("m w 0x%08x-0x%08x" % (start, end + 2))
        spans.append((start, end))
        i += 1
    if not cmds:
        ap.error("give at least one --watch ADDR")
    cmds_path = os.path.join(out, "cmds.txt")
    with open(cmds_path, "w") as h:
        h.write("\n".join(cmds) + "\n")

    address, swap_value = ho.parse_swap_word(args.swap_word)
    break_pc = ho.parse_break_pc(args.break_pc)

    server = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    server.bind(sock)
    server.listen(1)
    env = dict(os.environ, HOME=home, LD_LIBRARY_PATH=sdl_lib,
               SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
    cmd = ho.hatari_command_line(hatari_bin, args.tos, os.path.abspath(args.disk_a), sock)
    started = time.time()
    logf = open(logp, "wb")
    proc = subprocess.Popen(cmd, env=env, stdout=logf, stderr=subprocess.STDOUT, cwd=out)
    conn = None
    try:
        server.settimeout(20.0)
        conn, _ = server.accept()
        conn.setblocking(True)
        send = lambda t: conn.sendall((t + "\n").encode())
        swapped = False
        last_poll = 0.0
        last_size = 0
        armed = False
        while time.time() - started < args.timeout:
            now = time.time() - started
            if not swapped and now - last_poll >= 0.35:
                last_poll = now
                send(ho.swap_read_command(address))
                time.sleep(0.15)
                ans = ho.parse_swap_read(ho.read_log(logp)[last_size:], address, swap_value)
                last_size = len(ho.read_log(logp))
                if ans is True:
                    send(ho.swap_disk_command(os.path.abspath(args.disk_b)))
                    swapped = True
                    last_size = len(ho.read_log(logp))
                    print("[%6.1fs] swap" % now, flush=True)
                    time.sleep(0.5)
                    send("hatari-debug b pc = $%x :trace :file %s" % (break_pc, cmds_path))
                    armed = True
                    print("[%6.1fs] armed" % now, flush=True)
            if armed and now - last_poll >= 0.5:
                n = ho.read_log(logp).count("> m w 0x")
                if n >= args.max_hits:
                    print("[%6.1fs] hits %d reached" % (now, n), flush=True)
                    break
            if proc.poll() is not None:
                break
            time.sleep(0.05)
    finally:
        if conn is not None:
            try:
                conn.close()
            except OSError:
                pass
        if proc.poll() is None:
            proc.terminate()
            try:
                proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()
        logf.close()
        server.close()
        try:
            os.unlink(sock)
        except OSError:
            pass

    text = ho.read_log(logp)
    widths = []
    for a in addrs:
        widths.append(("%08X" % a, 1))
    parsed = parse_fields(text, widths)
    fields_path = os.path.join(out, "fields.json")
    with open(fields_path, "w") as h:
        json.dump(parsed, h)
    print("done hits=%d fields=%s elapsed=%.1fs" % (len(parsed), fields_path, time.time() - started))
    return 0 if parsed else 3


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
