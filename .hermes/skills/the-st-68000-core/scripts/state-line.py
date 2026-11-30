#!/usr/bin/env python3
"""Render a comment block's state lines — wrapped, with the charge right-aligned at column 104.

    python3 state-line.py --op 3180 --indent 16 rmxw0 rmxw1 rmxw2 rmxw3
    python3 state-line.py --op 2140,2033 --indent 16 rmdl1 rmdl2 rmdl3 rmrl3

The statements come from `microcode-walk.py --op` (the listing is the authority for names, addresses and
statement order), the charge from `comment-states.py --index` (a state's own `m_icount` decrement), and the
lines are wrapped at **statement** boundaries so no `; ` pair is split — which is what hand-padding gets
wrong (a 105-wide line, or a charge jammed against `m_aob` with no space). Several opcodes may be given
when a batch spans listings; the first one that has a state wins.

    --indent N     the C# indentation of the state line (16 inside a `case` at 12, 24 inside its `{ }`)
    --width N      the format's column (default 104)
    --addr NAME=1a2 pin a rendering when one state renders differently per opcode (quote the shape's own)

Set `THE_ST_ROOT` to the worktree you are converting in, as for `state-blocks.py`.
"""

import argparse
import os
import re
import subprocess
import sys

ROOT = os.environ.get("THE_ST_ROOT", "/opt/data/the-st")
WALK = os.path.join(ROOT, "scripts", "microcode-walk.py")
INDEX = os.path.join(ROOT, "scripts", "comment-states.py")

LABEL = re.compile(r"^// ([0-9a-f]{3}) ([a-z][a-z0-9_#]*)$")
READ = re.compile(r"^m_edb = m_(?:opcodes|program)\.read_interruptible\((.*?)\);?$")
WRITE = re.compile(r"^m_program\.write_interruptible\((.*?), m_dbout\);?$")
BOILER = re.compile(
    r"^(m_base_ssw\s*=|m_edb\s*=\s*m_(opcodes|program)\.|m_icount\s*[-+]?=|if\(|else$|\}|"
    r"return;|m_inst_substate|m_inst_state\s*=|set_ftu_const\(\)|m_next_state|m_irc = m_edb|"
    r"m_dbin = m_edb|goto |[a-z0-9_]+:$|//|#)"
)


def listing(opcode):
    """{name: (addr, [statements])} for one opcode, the engine's boilerplate dropped."""
    done = subprocess.run([sys.executable, WALK, "--op", opcode], capture_output=True, text=True)
    if done.returncode != 0:
        sys.exit(f"state-line: microcode-walk --op {opcode} failed:\n{done.stderr.strip()}")
    states = {}
    name = addr = None
    statements = []

    def flush():
        if name and statements:
            states.setdefault(name, (addr, statements))

    for raw in done.stdout.splitlines():
        line = raw.strip()
        match = LABEL.match(line)
        if match:
            flush()
            addr, name, statements = match.group(1), match.group(2), []
            continue
        if name is None or not line:
            continue
        read = READ.match(line)
        if read:
            statements.append(f"read at {read.group(1).replace(' & ~1', '')}")
            continue
        write = WRITE.match(line)
        if write:
            statements.append(f"write m_dbout at {write.group(1).replace(' & ~1', '')}")
            continue
        if BOILER.match(line):
            continue
        statements.append(line.rstrip(";"))
    flush()
    return states


def charges():
    """{'name (addr)': charge} from the checker's index."""
    done = subprocess.run([sys.executable, INDEX, "--index"], capture_output=True, text=True)
    if done.returncode != 0:
        sys.exit(f"state-line: comment-states --index failed:\n{done.stderr.strip()}")
    table = {}
    for line in done.stdout.splitlines():
        parts = line.split()
        if len(parts) == 3:
            addr, name, charge = parts
            table[f"{name} ({addr})"] = charge
    return table


def render(indent, head, statements, charge, width):
    """One state's lines: first line names the state, continuations align under the statements."""
    first = " " * indent + "// " + head + "  "
    cont = " " * indent + "//" + " " * (len(head) + 3)
    rows, current, prefix = [], None, first
    budget = width - len(charge) - len(first)
    for statement in statements:
        candidate = statement if current is None else current + "; " + statement
        if len(candidate) <= budget:
            current = candidate
        else:
            rows.append(prefix + current)
            prefix, current, budget = cont, statement, width - len(charge) - len(cont)
    rows.append(prefix + current)
    rows[-1] = rows[-1].ljust(width - len(charge)) + charge
    return "\n".join(rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--op", required=True, help="opcode(s), hex, comma-separated (e.g. 3180,2190)")
    parser.add_argument("--indent", type=int, default=16)
    parser.add_argument("--width", type=int, default=104)
    parser.add_argument("--addr", action="append", default=[], metavar="NAME=1a2")
    parser.add_argument("names", nargs="+", help="the states, in the order they are to be printed")
    args = parser.parse_args()

    states = {}
    for opcode in args.op.split(","):
        for name, value in listing(opcode.strip()).items():
            states.setdefault(name, value)
    pinned = dict(part.split("=", 1) for part in args.addr)
    index = charges()

    blocks = []
    for name in args.names:
        if name not in states:
            sys.exit(f"state-line: `{name}` is not in the listing of --op {args.op}")
        addr, statements = states[name]
        addr = pinned.get(name, addr)
        head = f"{name} ({addr})"
        if head not in index:
            sys.exit(f"state-line: `{head}` is not a state of the ROM (check the address)")
        blocks.append(render(args.indent, head, statements, index[head], args.width))
    print("\n".join(blocks))


if __name__ == "__main__":
    main()
