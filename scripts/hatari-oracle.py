#!/usr/bin/env python3
"""hatari-oracle.py — the parameterised Hatari control-socket driver for the-st's
machine-behaviour debugging loop (#472, design/machine-debugging.md §4 Slice C).

It replaces the scratch one-off drivers (hatari_oracle.py, orch5.py..orch10.py): boot the demo
disk in drive A, poll guest RAM's swap word through the control socket, swap to disk B, arm a
breakpoint ladder on the demo's anchor PC with per-hit RAM dumps, optionally capture a
cpu_disasm trace window between two hits, and write a timeline JSON.

Protocol and traps (all of them bite the first time):
  * Hatari connects to a Unix socket the driver binds and listens on
    (--control-socket <path>); the socket must not exist before bind.
  * Every command needs its tool prefix: `hatari-debug ...`, `hatari-option ...`.
  * Hex arguments need 0x or $; a bare `b` is rejected; --cmd-fifo is not used.
  * Breakpoint ladder: `hatari-debug b pc = $21634 :N :trace :once :file <cmds>`. `:N` fires at
    hits N, 2N, ...; `:1` is INVALID — omit the number to hit the first match. `:trace` prints
    instead of dropping into the debugger, and `:file` runs debugger commands on each hit
    (`savebin <path> $0 $100000` dumps the 1 MiB RAM).
  * The PC stream: at the --trace-from-hit a hit runs `trace cpu_disasm`; at the
    --trace-to-hit a hit runs `trace none` (and its own savebin). The log carries ~1 070
    symbol-loading lines to filter; analysis-cli trace-diff filters them.
  * Screenshots are `.bmp` only in this build (no libpng): `hatari-debug screenshot <path.bmp>`.
  * Realtime only: `--fast-forward on` loops the AMEN starfield and never reaches the demo, so
    this driver never passes it. A run to hit 5 is roughly 185 s wall on the braindamage disks
    (43 s to the swap, ~141.5 s to the first heavy field, ~1.6 s for 80 hits).
  * The disks must be the store `.msa`s or the double-sided `.st` decodes; the single-sided
    `braindamage_*.st` decodes in /opt/data/cache/stuck2-440 are half-disks — never boot those.

Outputs in --out: hatari-hN.bin (per hit), hatari-trace.txt (the disasm lines between the
markers, when a trace window was asked), hatari-final.bmp (a .bmp screenshot at the end),
hatari.log (Hatari's own stdout), timeline.json (or --timeline PATH).
"""

import argparse
import json
import os
import re
import socket
import subprocess
import sys
import time

DEFAULT_HATARI = "/opt/data/cache/hatari-build/src/hatari"
DEFAULT_SDL_LIB = "/opt/data/cache/sdl-prefix/lib"
DEFAULT_TOS = "roms/emutos-1.4/etos256uk.img"
DEFAULT_BREAK_PC = "21634"
DEFAULT_HITS = "3,5,9,17,33,65"
DEFAULT_SWAP_WORD = "0xF01FE/0xC60A"
MAX_SAVEBIN_BYTES = 0x100000


# ---------------------------------------------------------------------------------------------
# pure functions (the --self-check exercises these without Hatari)
# ---------------------------------------------------------------------------------------------

def parse_hits(text):
    """'3,5,9,17,33,65' -> [3, 5, 9, 17, 33, 65] (sorted, unique, positive)."""
    hits = sorted({int(item.strip(), 10) for item in text.split(",") if item.strip()})
    if not hits or any(hit <= 0 for hit in hits):
        raise ValueError(f"--hits '{text}' is not a comma-separated list of positive hit numbers")
    return hits


def parse_swap_word(text):
    """'0xF01FE/0xC60A' -> (0xF01FE, 0xC60A). Accepts 0x… or $… for both halves."""
    parts = text.split("/")
    if len(parts) != 2:
        raise ValueError(f"--swap-word '{text}' is not '<ADDR>/<VALUE>'")

    def number(token):
        token = token.strip()
        if token.startswith("$"):
            return int(token[1:], 16)
        return int(token, 0)

    address = number(parts[0])
    value = number(parts[1])
    if not (0 <= address <= 0xFFFFFF) or not (0 <= value <= 0xFFFF):
        raise ValueError(f"--swap-word '{text}': address or value out of range")
    return address, value


def parse_break_pc(text):
    """A hex PC with or without 0x/$ -> the canonical upper-case string the command carries."""
    cleaned = text.strip()
    if cleaned.startswith("$"):
        cleaned = cleaned[1:]
    pc = int(cleaned, 16)
    if not (0 <= pc <= 0xFFFFFF):
        raise ValueError(f"--break-pc '{text}' is not a 24-bit address")
    return pc


def ladder_hits(hits, trace_from_hit=None, trace_to_hit=None):
    """The deduplicated sorted ladder: --hits plus the trace window's two endpoints."""
    ladder = set(hits)
    if trace_from_hit is not None:
        ladder.add(trace_from_hit)
    if trace_to_hit is not None:
        ladder.add(trace_to_hit)
    return sorted(ladder)


def hook_commands(hit, out_dir, trace_from_hit=None, trace_to_hit=None):
    """The debugger commands a hit's :file runs: optional trace on/off, then the RAM dump."""
    commands = []
    if trace_from_hit is not None and hit == trace_from_hit:
        commands.append("trace cpu_disasm")
    if trace_to_hit is not None and hit == trace_to_hit:
        commands.append("trace none")
    commands.append(f"savebin {os.path.join(out_dir, f'hatari-h{hit}.bin')} $0 ${MAX_SAVEBIN_BYTES:x}")
    return commands


def breakpoint_command(break_pc, hit, commands_path):
    """The control-socket command arming one ladder rung (`:1` is invalid — omit the number).

    break_pc is the integer address from parse_break_pc (or its hex text); it is never re-parsed
    as hexadecimal text once it is an int — `str(0x21634)` is decimal `136756`, which would arm
    `$136756` and never fire.
    """
    pc = break_pc if isinstance(break_pc, int) else parse_break_pc(str(break_pc))
    if not (0 <= pc <= 0xFFFFFF):
        raise ValueError(f"break_pc {break_pc!r} is not a 24-bit address")
    skip = "" if hit == 1 else f" :{hit}"
    return f"hatari-debug b pc = ${pc:x}{skip} :trace :once :file {commands_path}"


# ---------------------------------------------------------------------------------------------
# arming the ladder, one rung per confirmation (#546)
# ---------------------------------------------------------------------------------------------

# The debugger's own confirmation, once per accepted rung:
#   CPU condition breakpoint <n> with 1 condition(s) added:
#   -> Execute debugger commands from '<path>' file on hit.
# A `> b pc = …` echo is NOT a confirmation — a command line the socket split is echoed too
# (#544's log: `> b pc = $c3062 :3350 :trace :once :file /op` followed by `ERROR: given file '/op'`).
BREAKPOINT_CONFIRMED = "CPU condition breakpoint "
DEBUGGER_ERROR_PREFIX = "ERROR:"


def debugger_error(fresh_log_text):
    """The first `ERROR:` line in this arming's fresh log text, or None.

    Only the text written since the arming began is looked at: Hatari prints an `ERROR:` line
    of its own at start-up (the joystick it cannot find), and a slice that reached back to it
    would abort every arming.
    """
    for raw in fresh_log_text.splitlines():
        line = raw.strip()
        if line.startswith(DEBUGGER_ERROR_PREFIX):
            return line
    return None


class ArmPacer:
    """The arming state machine of #546: send one rung, wait for the debugger's confirmation.

    The socket writes a burst of command lines that Hatari reads in more than one chunk, and the
    debugger parses each chunk as a command (`/op` then `t/data/...`). The pace is therefore
    the debugger's *confirmation* (`CPU condition breakpoint <n> …`), never the `> b pc` echo,
    and it is bounded: a rung the debugger never confirms ends the arming with a sentence that
    names it, and an `ERROR:` line in the fresh text aborts before the next rung is sent.
    `now` is passed in so the state machine is a pure function of (log text, time).
    """

    def __init__(self, ladder, send, *, rung_timeout=5.0):
        self.ladder = list(ladder)
        self.send = send                  # send(hit) writes the rung's command and cmds file
        self.rung_timeout = rung_timeout
        self.sent = 0
        self.offset = 0
        self.deadline = None
        self.failure = None

    @property
    def complete(self):
        return self.failure is None and self.sent >= len(self.ladder)

    def _send_next(self, now):
        hit = self.ladder[self.sent]
        self.send(hit)
        self.sent += 1
        self.deadline = now + self.rung_timeout if self.sent < len(self.ladder) else None

    def start(self, log_text, now):
        """Mark where the arming's fresh log text begins and send the first rung."""
        self.offset = len(log_text)
        if self.ladder:
            self._send_next(now)

    def poll(self, log_text, now):
        """The fresh log text, read once: confirm the last rung and send the next, or fail."""
        if self.complete or self.failure is not None:
            return
        fresh = log_text[self.offset:]
        waiting = self.ladder[self.sent - 1]

        error = debugger_error(fresh)
        if error is not None:
            self.failure = f"the debugger refused while arming rung {waiting}: {error}"
            return

        if fresh.count(BREAKPOINT_CONFIRMED) >= self.sent:
            self._send_next(now)
        elif self.deadline is not None and now >= self.deadline:
            self.failure = f"rung {waiting} was not confirmed by the debugger in {self.rung_timeout:g} s"


def arm_ladder(ladder, send, command_for, log_path, *, rung_timeout=5.0, poll_interval=0.03, on_armed=None):
    """Arms the whole ladder through `ArmPacer`, polling `log_path` between rungs.

    Returns None when every rung was confirmed, else the failure sentence (the caller names the
    event and exits non-zero). `send(text)` appends one command line to the socket;
    `command_for(hit)` writes the rung's cmds file and returns its breakpoint command.
    """
    armed = []

    def arm(hit):
        text = command_for(hit)
        send(text)
        armed.append(hit)
        if on_armed is not None:
            on_armed(hit)

    pacer = ArmPacer(ladder, arm, rung_timeout=rung_timeout)
    pacer.start(read_log(log_path), time.monotonic())
    while not pacer.complete and pacer.failure is None:
        time.sleep(poll_interval)
        pacer.poll(read_log(log_path), time.monotonic())
    return pacer.failure


def swap_read_command(address):
    """The memory-window command that reads the swap word: m w <addr>-<addr+4>."""
    return f"hatari-debug m w 0x{address:08x}-0x{address + 4:08x}"


def parse_swap_read(text, address, value):
    """Read the swap word out of the memory-window text; None while Hatari has not answered."""
    pattern = re.compile(r"%08x:\s*([0-9a-fA-F]{4})" % address, re.IGNORECASE)
    match = pattern.search(text)
    if not match:
        return None
    seen = int(match.group(1), 16)
    return seen == value


def swap_disk_command(disk_path):
    return f"hatari-option --disk-a {disk_path}"


def screenshot_command(path):
    return f"hatari-debug screenshot {path}"


def trace_lines_from_log(log_text):
    """Every line between '> trace cpu_disasm' and '> trace none' (verbatim, newline-stripped)."""
    lines = []
    inside = False
    for raw in log_text.splitlines():
        line = raw.rstrip("\r")
        if line.startswith("> trace cpu_disasm"):
            inside = True
            continue
        if line.startswith("> trace none"):
            inside = False
            continue
        if inside:
            lines.append(line)
    return lines


def hatari_command_line(hatari_bin, tos, disk_a, socket_path):
    """The realtime command line — never --fast-forward (it loops the AMEN starfield)."""
    return [
        hatari_bin,
        "--machine", "ste",
        "--memsize", "1",
        "--cpuclock", "8",
        "--sound", "off",
        "--vsync", "off",
        "--statusbar", "off",
        "--confirm-quit", "off",
        "--tos", tos,
        "--patch-tos", "off",
        "--disk-a", disk_a,
        "--control-socket", socket_path,
        "--log-level", "info",
    ]


# ---------------------------------------------------------------------------------------------
# the self-check
# ---------------------------------------------------------------------------------------------

def self_check():
    ok = True

    def check(condition, label):
        nonlocal ok
        print(f"  {'ok  ' if condition else 'FAIL'}  {label}")
        if not condition:
            ok = False

    check(parse_hits("3,5,9,17,33,65") == [3, 5, 9, 17, 33, 65], "parse_hits reads the ladder")
    check(parse_hits("5,5,3") == [3, 5], "parse_hits deduplicates and sorts")
    try:
        parse_hits("0")
        check(False, "parse_hits refuses 0")
    except ValueError:
        check(True, "parse_hits refuses 0")
    check(parse_swap_word("0xF01FE/0xC60A") == (0xF01FE, 0xC60A), "parse_swap_word reads ADDR/VALUE")
    check(parse_swap_word("$F01FE/$C60A") == (0xF01FE, 0xC60A), "parse_swap_word accepts the $ form")
    check(parse_break_pc("21634") == 0x21634 and parse_break_pc("$21634") == 0x21634, "parse_break_pc reads bare and $ hex")
    check(ladder_hits([3, 5, 9], 5, 9) == [3, 5, 9], "ladder_hits unions hits and trace endpoints")
    check(ladder_hits([3, 9], 5, 20) == [3, 5, 9, 20], "ladder_hits adds trace endpoints not in --hits")
    check(breakpoint_command("21634", 5, "/o/cmds-5.txt") ==
          "hatari-debug b pc = $21634 :5 :trace :once :file /o/cmds-5.txt",
          "a rung N>=2 carries :N :trace :once :file")
    check(breakpoint_command(0x21634, 5, "/o/cmds-5.txt") ==
          "hatari-debug b pc = $21634 :5 :trace :once :file /o/cmds-5.txt",
          "an integer PC is formatted as hex, not re-parsed as decimal text")
    check(breakpoint_command("21634", 1, "/o/cmds-1.txt") ==
          "hatari-debug b pc = $21634 :trace :once :file /o/cmds-1.txt",
          "hit 1 omits :1 (invalid on the control socket)")
    check(swap_read_command(0xF01FE) == "hatari-debug m w 0x000f01fe-0x000f0202",
          "the swap word is read through m w <addr>-<addr+4>")
    check(parse_swap_read("000F01FE: C60A 0000 C60A 0000\n", 0xF01FE, 0xC60A) is True,
          "parse_swap_read matches the polled word")
    check(parse_swap_read("000F01FE: 0000 0000 0000 0000\n", 0xF01FE, 0xC60A) is False,
          "parse_swap_read answers false on a different word")
    check(parse_swap_read("no window here", 0xF01FE, 0xC60A) is None,
          "parse_swap_read answers None when no window was printed")
    check(hook_commands(3, "/o") == ["savebin /o/hatari-h3.bin $0 $100000"],
          "a plain hit dumps the 1 MiB RAM")
    check(hook_commands(5, "/o", 5, 9) == ["trace cpu_disasm", "savebin /o/hatari-h5.bin $0 $100000"],
          "the trace-from hit starts cpu_disasm beside its dump")
    check(hook_commands(9, "/o", 5, 9) == ["trace none", "savebin /o/hatari-h9.bin $0 $100000"],
          "the trace-to hit stops the trace before its dump")
    check(swap_disk_command("/disks/b.msa") == "hatari-option --disk-a /disks/b.msa",
          "the disk swap is hatari-option --disk-a <path>")
    check(screenshot_command("/o/shot.bmp") == "hatari-debug screenshot /o/shot.bmp",
          "the screenshot is a .bmp path")
    log = ("Loading symbols...\n0e00100 4e71 NOP\n> trace cpu_disasm\n0e00040 4e71 NOP\n0e00042 51c8 DBRA\n"
           "> trace none\n0e00046 5279 ADDQ\n")
    check(trace_lines_from_log(log) == ["0e00040 4e71 NOP", "0e00042 51c8 DBRA"],
          "trace_lines_from_log keeps only the lines between the markers")
    command = hatari_command_line("hatari", "tos.img", "a.msa", "/s.sock")
    check("--fast-forward" not in command and "--control-socket" in command and "--patch-tos" in command,
          "the command line is realtime and carries the control socket")

    # (#546) the arming: 80 rungs, and the pacing that keeps the socket from splitting a line.
    rungs = list(range(1, 81))
    lines = [breakpoint_command(0x21634, hit, f"/o/cmds-{hit}.txt") for hit in rungs]
    check(len(lines) == 80 and len(set(lines)) == 80
          and all(line.endswith(f"cmds-{hit}.txt") for line, hit in zip(lines, rungs)),
          "an 80-rung ladder builds 80 distinct breakpoint commands in the ladder's order")
    check(":1 " not in lines[0] and all(f" :{hit} " in line for line, hit in zip(lines[1:], rungs[1:])),
          "` :N` rides every rung but hit 1 (`:1` is invalid on the control socket)")
    ladder85 = parse_hits(",".join(str(hit) for hit in [*range(3285, 3546, 10), *range(2235, 2806, 10)]))
    check(len(ladder85) == 85 and ladder85[0] == 2235 and ladder85[-1] == 3545,
          "the #544 ladder's own ranges parse into one sorted 85-rung ladder")

    sent = []
    pacer = ArmPacer([10, 20, 30], sent.append, rung_timeout=5.0)
    pacer.start("", 0.0)
    check(sent == [10], "arming sends the first rung at the start, and nothing before it")
    pacer.poll("> b pc = $21634 :10 :trace :once :file /o/cmds-10.txt\n", 0.1)
    check(sent == [10], "a `> b pc` echo is not a confirmation — the next rung waits")
    log = "CPU condition breakpoint 1 with 1 condition(s) added:\n"
    pacer.poll(log, 0.2)
    check(sent == [10, 20], "one confirmation sends exactly the next rung")
    pacer.poll(log + "CPU condition breakpoint 2 with 1 condition(s) added:\n", 0.3)
    pacer.poll(log + "CPU condition breakpoint 2 with 1 condition(s) added:\n"
               "CPU condition breakpoint 3 with 1 condition(s) added:\n", 0.4)
    check(sent == [10, 20, 30] and pacer.complete and pacer.failure is None,
          "walking the confirmations arms every rung in order and completes")

    stuck = []
    silent = ArmPacer([10, 20], stuck.append, rung_timeout=5.0)
    silent.start("ERROR: joystick 0 not found\n", 0.0)
    silent.poll("ERROR: joystick 0 not found\n", 4.9)
    check(silent.failure is None and stuck == [10],
          "a stale ERROR before the arming starts is not this arming's — and no confirmation yet is no failure yet")
    silent.poll("ERROR: joystick 0 not found\n", 5.1)
    check(silent.failure is not None and "rung 10" in silent.failure and stuck == [10],
          "a rung the debugger never confirms gives up after the bounded wait and names the rung")

    refused = []
    broken = ArmPacer([10, 20], refused.append, rung_timeout=5.0)
    broken.start("", 0.0)
    broken.poll("> b pc = $21634 :10 :trace :once :file /op\nERROR: given file '/op' doesn't exist!\n", 0.1)
    check(broken.failure is not None and "rung 10" in broken.failure and "ERROR:" in broken.failure
          and refused == [10],
          "an ERROR line in the fresh log aborts the arming naming the rung, instead of running to the timeout")
    print("self-check PASS" if ok else "self-check FAIL")
    return 0 if ok else 1


# ---------------------------------------------------------------------------------------------
# the run
# ---------------------------------------------------------------------------------------------

def read_log(path):
    try:
        with open(path, "rb") as handle:
            return handle.read().decode("latin1", "replace")
    except OSError:
        return ""


def main(argv):
    parser = argparse.ArgumentParser(
        description="Hatari realtime oracle driver for the-st's machine-behaviour debugging loop (#472).",
        epilog=__doc__,
        formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--hatari-bin", default=DEFAULT_HATARI, help="Hatari binary (default: the vendored build %(default)s)")
    parser.add_argument("--sdl-lib", default=DEFAULT_SDL_LIB, help="directory set as LD_LIBRARY_PATH (default: %(default)s)")
    parser.add_argument("--tos", default=DEFAULT_TOS, help="TOS image (default: %(default)s)")
    parser.add_argument("--disk-a", required=False, help="boot disk in drive A (.msa or double-sided .st)")
    parser.add_argument("--disk-b", help="disk to swap into drive A when the swap word is seen")
    parser.add_argument("--swap-word", default=DEFAULT_SWAP_WORD, help="ADDR/VALUE polled for the swap (default: %(default)s)")
    parser.add_argument("--break-pc", default=DEFAULT_BREAK_PC, help="anchor PC of the breakpoint ladder, hex (default: %(default)s)")
    parser.add_argument("--hits", default=DEFAULT_HITS, help="comma-separated ladder hits (default: %(default)s)")
    parser.add_argument("--trace-from-hit", type=int, default=None, help="hit whose :file runs 'trace cpu_disasm'")
    parser.add_argument("--trace-to-hit", type=int, default=None, help="hit whose :file runs 'trace none'")
    parser.add_argument("--out", default=".", help="output directory (default: %(default)s)")
    parser.add_argument("--timeline", default=None, help="timeline JSON path (default: <out>/timeline.json)")
    parser.add_argument("--timeout", type=float, default=300.0, help="wall-clock budget in seconds (default: %(default)s)")
    parser.add_argument("--self-check", action="store_true", help="run the parser/command unit checks without Hatari")
    args = parser.parse_args(argv)

    if args.self_check:
        return self_check()

    if not args.disk_a:
        parser.error("--disk-a is required (or use --self-check)")
    # Hatari is started with cwd = --out, so every path handed to it (and every check here) is
    # resolved against the caller's cwd first.
    hatari_bin = os.path.abspath(args.hatari_bin)
    disk_a = os.path.abspath(args.disk_a)
    disk_b = os.path.abspath(args.disk_b) if args.disk_b else None
    tos = os.path.abspath(args.tos)
    for label, path in (("--hatari-bin", hatari_bin), ("--disk-a", disk_a), ("--tos", tos)):
        if not os.path.exists(path):
            print(f"hatari-oracle: {label} '{path}' does not exist", file=sys.stderr)
            return 1
    if disk_b and not os.path.exists(disk_b):
        print(f"hatari-oracle: --disk-b '{disk_b}' does not exist", file=sys.stderr)
        return 1

    try:
        hits = parse_hits(args.hits)
        address, swap_value = parse_swap_word(args.swap_word)
        break_pc = parse_break_pc(args.break_pc)
        ladder = ladder_hits(hits, args.trace_from_hit, args.trace_to_hit)
    except ValueError as error:
        print(f"hatari-oracle: {error}", file=sys.stderr)
        return 1

    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    home = os.path.join(out, "home")
    os.makedirs(home, exist_ok=True)
    socket_path = os.path.join(out, "control.sock")
    log_path = os.path.join(out, "hatari.log")
    timeline_path = args.timeline or os.path.join(out, "timeline.json")

    if os.path.exists(socket_path):
        os.unlink(socket_path)
    for stale in [os.path.join(out, f"hatari-h{hit}.bin") for hit in ladder]:
        if os.path.exists(stale):
            os.unlink(stale)

    server = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    server.bind(socket_path)
    server.listen(1)

    env = dict(os.environ, HOME=home, LD_LIBRARY_PATH=args.sdl_lib,
               SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
    command = hatari_command_line(hatari_bin, tos, disk_a, socket_path)

    started = time.time()
    events = []
    swapped = False
    timed_out = False

    def event(kind, **fields):
        entry = {"t": round(time.time() - started, 3), "kind": kind}
        entry.update(fields)
        events.append(entry)
        print(f"[{entry['t']:6.1f}s] {kind} {fields if fields else ''}".rstrip(), flush=True)

    log_handle = open(log_path, "wb")
    process = subprocess.Popen(command, env=env, stdout=log_handle, stderr=subprocess.STDOUT, cwd=out)
    connection = None
    try:
        event("start", disk=os.path.basename(disk_a), breakPc=f"{break_pc:06x}")
        server.settimeout(max(5.0, min(20.0, args.timeout)))
        try:
            connection, _ = server.accept()
        except OSError as error:
            print(f"hatari-oracle: Hatari never connected to the control socket ({error})", file=sys.stderr)
            print(read_log(log_path)[-400:], file=sys.stderr)
            return 1
        connection.setblocking(True)

        def send(text):
            connection.sendall((text + "\n").encode())

        armed_commands = {}

        def command_for(hit):
            commands = hook_commands(hit, out, args.trace_from_hit, args.trace_to_hit)
            commands_path = os.path.join(out, f"cmds-{hit}.txt")
            with open(commands_path, "w", encoding="ascii") as handle:
                handle.write("\n".join(commands) + "\n")
            armed_commands[hit] = commands
            return breakpoint_command(break_pc, hit, commands_path)

        failure = arm_ladder(ladder, send, command_for, log_path,
                             on_armed=lambda hit: event("arm", hit=hit, commands=armed_commands[hit]))
        if failure is not None:
            event("arm-failed", error=failure)
            print(f"hatari-oracle: {failure}", file=sys.stderr)
            return 4
        time.sleep(0.5)

        last_poll = 0.0
        last_size = 0
        last_hit_check = 0.0
        last_hit_count = 0
        final_dump = os.path.join(out, f"hatari-h{ladder[-1]}.bin")

        while time.time() - started < args.timeout:
            now = time.time() - started

            if not swapped and disk_b and now - last_poll >= 0.35:
                last_poll = now
                send(swap_read_command(address))
                time.sleep(0.15)
                answer = parse_swap_read(read_log(log_path)[last_size:], address, swap_value)
                last_size = len(read_log(log_path))
                if answer is True:
                    send(swap_disk_command(disk_b))
                    swapped = True
                    last_size = len(read_log(log_path))
                    event("swap", disk=os.path.basename(disk_b))

            if now - last_hit_check >= 0.25:
                last_hit_check = now
                present = [hit for hit in ladder if os.path.exists(os.path.join(out, f"hatari-h{hit}.bin"))]
                if len(present) > last_hit_count:
                    for hit in present[last_hit_count:]:
                        event("dump", hit=hit, file=f"hatari-h{hit}.bin")
                    last_hit_count = len(present)
                if os.path.exists(final_dump) and last_hit_count >= len(ladder):
                    break

            if process.poll() is not None:
                event("exited", code=process.returncode)
                break
            time.sleep(0.05)
        else:
            timed_out = True
            event("timeout", seconds=args.timeout)

        # A last .bmp screenshot (this build has no libpng), then stop Hatari.
        try:
            send(screenshot_command(os.path.join(out, "hatari-final.bmp")))
            time.sleep(0.4)
            event("screenshot", file="hatari-final.bmp")
        except OSError:
            pass
    finally:
        if connection is not None:
            try:
                connection.close()
            except OSError:
                pass
        if process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=5)
            except subprocess.TimeoutExpired:
                process.kill()
        log_handle.close()
        try:
            server.close()
        except OSError:
            pass
        try:
            os.unlink(socket_path)
        except OSError:
            pass

    log_text = read_log(log_path)
    trace_lines = trace_lines_from_log(log_text)
    trace_path = os.path.join(out, "hatari-trace.txt")
    with open(trace_path, "w", encoding="latin1") as handle:
        if trace_lines:
            handle.write("\n".join(trace_lines) + "\n")

    timeline = {
        "schema": "the-st/hatari-oracle/1",
        "hits": hits,
        "ladder": ladder,
        "breakPc": f"{break_pc:06x}",
        "swapWord": f"{address:06X}/{swap_value:04X}",
        "diskA": os.path.basename(disk_a),
        "diskB": os.path.basename(disk_b) if disk_b else None,
        "swapped": swapped,
        "timedOut": timed_out,
        "elapsedSeconds": round(time.time() - started, 3),
        "files": {
            "log": "hatari.log",
            "trace": "hatari-trace.txt" if trace_lines else None,
            "traceLines": len(trace_lines),
            "dumps": [f"hatari-h{hit}.bin" for hit in ladder
                      if os.path.exists(os.path.join(out, f"hatari-h{hit}.bin"))],
            "screenshot": "hatari-final.bmp" if os.path.exists(os.path.join(out, "hatari-final.bmp")) else None,
        },
        "events": events,
    }
    os.makedirs(os.path.dirname(os.path.abspath(timeline_path)), exist_ok=True)
    with open(timeline_path, "w", encoding="utf-8") as handle:
        json.dump(timeline, handle, indent=2, sort_keys=False)
        handle.write("\n")

    print(f"hatari-oracle: swapped={swapped} dumps={len(timeline['files']['dumps'])}/{len(ladder)} "
          f"traceLines={len(trace_lines)} timeline={os.path.basename(timeline_path)}", flush=True)
    if disk_b and not swapped:
        print("hatari-oracle: the swap word was never seen — disk B was not inserted", file=sys.stderr)
        return 2
    if timed_out:
        print(f"hatari-oracle: timed out after {args.timeout} s", file=sys.stderr)
        return 3
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
