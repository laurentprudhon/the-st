#!/usr/bin/env python3
"""The shot/RAM ladder on scripts/hatari-oracle.py: a breakpoint ladder that takes a
screenshot at each hit and, for the hits in --dump-hits, a 1 MiB savebin of RAM — the
oracle's side of a screen-by-screen / state-by-state comparison (#492, #540, #541).

Usage:
  hatari-shots.py --disk-a A --disk-b B --break-pc 0c3062 --hits 4884,6184,6185 \
      --dump-hits 4884,6184 --out DIR [--timeout 900]

The hit is a global count of executions of --break-pc (Hatari counts from one, and its
count need not track the guest's own frame number — anchor on demo state, not on
hit + 6 216).  Each hit's commands are written to DIR/cmds-<hit>.txt; the summary is
DIR/summary.json and the log DIR/hatari.log.
"""
import argparse, json, os, socket, subprocess, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
import importlib.util
_spec = importlib.util.spec_from_file_location("hatari_oracle", os.path.join(HERE, "hatari-oracle.py"))
ho = importlib.util.module_from_spec(_spec); _spec.loader.exec_module(ho)


def main(argv):
    ap = argparse.ArgumentParser()
    ap.add_argument("--hatari-bin", default=ho.DEFAULT_HATARI)
    ap.add_argument("--sdl-lib", default=ho.DEFAULT_SDL_LIB)
    ap.add_argument("--tos", default=os.path.normpath(os.path.join(HERE, "..", "roms", "emutos-1.4", "etos256uk.img")))
    ap.add_argument("--disk-a", required=True)
    ap.add_argument("--disk-b")
    ap.add_argument("--swap-word", default=ho.DEFAULT_SWAP_WORD)
    ap.add_argument("--break-pc", required=True)
    ap.add_argument("--hits", required=True, help="comma-separated actual global hit numbers")
    ap.add_argument("--dump-hits", default="", help="subset of hits to savebin 1MiB RAM")
    ap.add_argument("--out", required=True)
    ap.add_argument("--timeout", type=float, default=420.0)
    ap.add_argument("--extra-cmd", default="")
    args = ap.parse_args(argv)

    hits = ho.parse_hits(args.hits)
    dump_hits = set(ho.parse_hits(args.dump_hits)) if args.dump_hits.strip() else set()
    address, swap_value = ho.parse_swap_word(args.swap_word)
    break_pc = ho.parse_break_pc(args.break_pc)

    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    home = os.path.join(out, "home"); os.makedirs(home, exist_ok=True)
    socket_path = os.path.join(out, "control.sock")
    log_path = os.path.join(out, "hatari.log")
    if os.path.exists(socket_path): os.unlink(socket_path)

    server = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    server.bind(socket_path); server.listen(1)

    env = dict(os.environ, HOME=home, LD_LIBRARY_PATH=args.sdl_lib,
               SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
    command = ho.hatari_command_line(os.path.abspath(args.hatari_bin), os.path.abspath(args.tos),
                                     os.path.abspath(args.disk_a), socket_path)
    started = time.time()
    events = []
    swapped = False
    timed_out = False

    def event(kind, **fields):
        e = {"t": round(time.time() - started, 3), "kind": kind}; e.update(fields)
        events.append(e); print(f"[{e['t']:6.1f}s] {kind} {fields if fields else ''}".rstrip(), flush=True)

    log_handle = open(log_path, "wb")
    process = subprocess.Popen(command, env=env, stdout=log_handle, stderr=subprocess.STDOUT, cwd=out)
    connection = None
    try:
        event("start")
        server.settimeout(max(5.0, min(20.0, args.timeout)))
        connection, _ = server.accept()
        connection.setblocking(True)

        def send(text):
            connection.sendall((text + "\n").encode())

        def command_for(hit):
            cmds = []
            shot = os.path.join(out, f"shot-h{hit}.bmp")
            cmds.append(f"screenshot {shot}")
            if args.extra_cmd: cmds.append(args.extra_cmd)
            if hit in dump_hits:
                cmds.append(f"savebin {os.path.join(out, f'ram-h{hit}.bin')} $0 $100000")
            cmds_path = os.path.join(out, f"cmds-{hit}.txt")
            with open(cmds_path, "w", encoding="ascii") as h:
                h.write("\n".join(cmds) + "\n")
            return ho.breakpoint_command(break_pc, hit, cmds_path)

        # #546: one rung per debugger confirmation, never the whole ladder in one socket burst.
        failure = ho.arm_ladder(hits, send, command_for, log_path,
                                on_armed=lambda hit: event("arm", hit=hit))
        if failure is not None:
            event("arm-failed", error=failure)
            print(f"hatari-shots: {failure}", file=sys.stderr)
            return 4
        time.sleep(0.5)

        last_poll = 0.0; last_size = 0; last_count = 0; last_check = 0.0
        last_hit = hits[-1]
        final_marker = os.path.join(out, f"cmds-{last_hit}.txt")
        while time.time() - started < args.timeout:
            now = time.time() - started
            if not swapped and args.disk_b and now - last_poll >= 0.35:
                last_poll = now
                send(ho.swap_read_command(address))
                time.sleep(0.15)
                answer = ho.parse_swap_read(ho.read_log(log_path)[last_size:], address, swap_value)
                last_size = len(ho.read_log(log_path))
                if answer is True:
                    send(ho.swap_disk_command(os.path.abspath(args.disk_b)))
                    swapped = True; last_size = len(ho.read_log(log_path))
                    event("swap")
            if now - last_check >= 0.25:
                last_check = now
                files = [os.path.join(out, f"shot-h{hit}.bmp") for hit in hits]
                present = sum(1 for f in files if os.path.exists(f))
                if present > last_count:
                    event("shots", present=present, of=len(hits))
                    last_count = present
                if present == len(hits):
                    break
            if process.poll() is not None:
                event("exited", code=process.returncode); break
            time.sleep(0.05)
        else:
            timed_out = True; event("timeout", seconds=args.timeout)
    finally:
        if connection is not None:
            try: connection.close()
            except OSError: pass
        if process.poll() is None:
            process.terminate()
            try: process.wait(timeout=5)
            except subprocess.TimeoutExpired: process.kill()
        log_handle.close()
        try: server.close()
        except OSError: pass
        try: os.unlink(socket_path)
        except OSError: pass

    summary = {"breakPc": f"{break_pc:06x}", "hits": hits, "swapped": swapped,
               "timedOut": timed_out, "elapsedSeconds": round(time.time() - started, 3),
               "shots": [f"shot-h{hit}.bmp" for hit in hits if os.path.exists(os.path.join(out, f"shot-h{hit}.bmp"))],
               "events": events}
    with open(os.path.join(out, "summary.json"), "w") as h:
        json.dump(summary, h, indent=1)
    print("done", json.dumps({k: v for k, v in summary.items() if k != "events"}))
    return 0 if (summary["shots"] and not timed_out) else 3


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
