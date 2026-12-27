#!/usr/bin/env python3
"""Apply function-scoped text edits to a v2 reversible-C project, verify, and revert on failure.

usage: apply-v2-edits.py <project-dir> <spec.json>

<project-dir> is the directory holding project.json + decl/ + src/ (the one the CLI's
`compile --verify` takes). <spec.json> is:

  {"functions": [
     {"func": "score_draw",
      "head": ["<old head line>", "<new head line>"],            # optional, exact first line of the block
      "inserts": [["<exact anchor line>", ["<line 1>", "<line 2>"]]],  # optional, anchor must be unique
      "edits": [["<old>", "<new>", 1]]}, ...]}                 # count optional (default 1; must match exactly

Edits are plain string replacements scoped to the function block (head line to the closing '}' at
column 0), so the `// 0xADDR mnemonic` listing comments stay untouched when old/new cover only the
code before `//`. The oracle is the toolchain's own round trip: the script runs
`<analysis-cli> compile --verify <project-dir>` (CLI = $ANALYSIS_CLI or --cli) and prints EQUAL, or
the compile error / round-trip mismatch; on anything but EQUAL the statements.c is restored byte
for byte. Exit 0 on EQUAL, 1 otherwise.

Run under the exported .NET env (DOTNET_ROOT, PATH, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1).
"""
import json
import os
import re
import subprocess
import sys


def bounds(lines, func):
    pattern = re.compile(r'^[A-Za-z0-9_]+ ' + re.escape(func) + r'\(.*@ 0x[0-9A-F]{8} \{')
    start = next((i for i, l in enumerate(lines) if pattern.match(l)), None)
    if start is None:
        raise SystemExit('function not found: ' + func)
    for j in range(start + 1, len(lines)):
        if lines[j] == '}':
            return start, j
    raise SystemExit('no end brace at column 0 for: ' + func)


def apply_one(lines, spec):
    s, e = bounds(lines, spec['func'])
    seg = lines[s:e + 1]
    if spec.get('head'):
        old, new = spec['head']
        if seg[0] != old:
            raise SystemExit('head mismatch:\n  have %r\n  want %r' % (seg[0], old))
        seg[0] = new
    for anchor, insert in spec.get('inserts', []):
        hits = [i for i, l in enumerate(seg) if l == anchor]
        if len(hits) != 1:
            raise SystemExit('insert anchor hits=%d: %r' % (len(hits), anchor))
        seg[hits[0] + 1:hits[0] + 1] = insert
    text = '\n'.join(seg)
    for item in spec.get('edits', []):
        old, new = item[0], item[1]
        expected = item[2] if len(item) > 2 else 1
        found = text.count(old)
        if found != expected:
            raise SystemExit('edit count %d != %d for %r' % (found, expected, old))
        text = text.replace(old, new)
    lines[s:e + 1] = text.split('\n')
    return lines


def main():
    args = sys.argv[1:]
    cli = os.environ.get('ANALYSIS_CLI')
    if '--cli' in args:
        i = args.index('--cli')
        cli = args[i + 1]
        del args[i:i + 2]
    if len(args) != 2:
        raise SystemExit(__doc__)
    project, spec_path = args
    cli = cli or 'analysis-cli'
    path = os.path.join(project, 'src', 'statements.c')
    orig = open(path).read()
    lines = orig.split('\n')
    try:
        for spec in json.load(open(spec_path))['functions']:
            lines = apply_one(lines, spec)
    except SystemExit as ex:
        print('APPLY-FAIL', ex)
        return 1
    open(path, 'w').write('\n'.join(lines))
    r = subprocess.run([cli, 'compile', '--verify', project], capture_output=True, text=True)
    try:
        j = json.loads(r.stdout)
    except Exception:
        print('RAW', r.returncode, r.stdout[:400], r.stderr[:400])
        j = {'ok': False}
    if j.get('ok') and j.get('equal'):
        print('EQUAL')
        return 0
    print(json.dumps({k: j.get(k) for k in ('ok', 'equal', 'error', 'detail', 'statement', 'expected', 'actual')
                      if j.get(k) is not None}))
    open(path, 'w').write(orig)
    print('reverted')
    return 1


if __name__ == '__main__':
    sys.exit(main())
