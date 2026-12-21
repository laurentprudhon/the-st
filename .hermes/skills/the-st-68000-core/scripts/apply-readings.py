#!/usr/bin/env python3
"""Give each member's doc block its page quotation first (the quotation rule, #191's shape).

Usage:  python3 apply-readings.py <file.cs> <readings.json>

readings.json: {"Member": {"q": "\"the page's sentence\" (\u00a7n).", "reading": "optional lines"},
               "Overloaded": ... , "Overload#2": ...}

Rules it encodes, each one a trap the pass paid for:
 - a member's `[…]` attribute lines sit between the block and the declaration: the block
   goes above them, and the walk must step over them to find it;
 - a line whose `(` follows an `=`, a line beginning `await`, and a base-constructor
   clause are calls, not declarations, and are skipped;
 - a one-line `<summary>x</summary>` is expanded to four lines *before* the quotation is
   inserted, or the quotation lands past `</summary>` and renders as remarks;
 - a block carrying `<param>`/`<remarks>` is kept whole: the quotation becomes the
   summary's first line and nothing else is touched;
 - a member with no block gets `<summary>` + quotation + `reading` + `</summary>`, so a
   `reading` is required for those;
 - `Name#n` addresses the nth overload.

Prints the sites it could not find or could not handle; writes nothing if any is reported.
"""
import json
import pathlib
import re
import sys

MODS = (r'(?:public|private|protected|internal|static|async|sealed|override|virtual|abstract|'
        r'partial|unsafe|extern|new|readonly|volatile|required)')
SKIP = ('await', 'return', 'else', 'throw')


def strip_comment(line):
    out, i, n = [], 0, len(line)
    while i < n:
        c = line[i]
        if c == '/' and i + 1 < n and line[i + 1] == '/':
            break
        if c == '"':
            i += 1
            while i < n:
                if line[i] == '\\':
                    i += 2
                    continue
                if line[i] == '"':
                    break
                i += 1
            i += 1
            continue
        out.append(c)
        i += 1
    return ''.join(out)


def classify(text):
    body = text
    while True:
        m = re.match(MODS + r'\s+', body)
        if not m:
            break
        body = body[m.end():]
    if re.search(r'\b(class|struct|record|interface|enum|delegate)\b', body):
        return None
    p, a, b = body.find('('), body.find('=>'), body.find('{')
    if p >= 0 and (a < 0 or p < a) and (b < 0 or p < b) and '=' not in body[:p]:
        m = re.search(r'(~?[A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*\(', body)
        return m.group(1) if m else None
    if a >= 0 or b >= 0:
        cut = a if a >= 0 and (b < 0 or a < b) else b
        m = re.search(r'([A-Za-z_]\w*)\s*$', body[:cut])
        return m.group(1) if m else None
    return None


def members(lines):
    depth, type_depths, pending, out = 0, [], None, []
    for i, raw in enumerate(lines):
        code = strip_comment(raw)
        s = raw.strip()
        m = re.search(r'\b(class|struct|record|interface)\s+([A-Za-z_]\w*)', code)
        if m and not s.startswith('//'):
            pending = m.group(2)
        indent = len(raw) - len(raw.lstrip(' '))
        if (type_depths and depth == type_depths[-1][0] and indent in (4, 8) and s
                and s[0] not in '/[:=,' and not s.startswith(SKIP)):
            name = classify(s)
            if name:
                out.append((i, name))
        opens, closes = code.count('{'), code.count('}')
        for _ in range(opens):
            depth += 1
            if pending:
                type_depths.append((depth, pending))
                pending = None
        for _ in range(closes):
            if type_depths and type_depths[-1][0] == depth:
                type_depths.pop()
            depth -= 1
    return out


def main():
    path = pathlib.Path(sys.argv[1])
    spec = json.loads(pathlib.Path(sys.argv[2]).read_text(encoding='utf-8'))
    lines = path.read_text(encoding='utf-8').splitlines()
    occ = {}
    for i, n in members(lines):
        occ.setdefault(n, []).append(i)
    plan, report = [], []
    for key, ent in spec.items():
        base, _, nth = key.partition('#')
        hits = occ.get(base, [])
        if len(hits) < (int(nth) if nth else 1):
            report.append(f'MISSING     {key}')
            continue
        i = hits[int(nth) - 1] if nth else hits[0]
        a = i
        while a - 1 >= 0 and lines[a - 1].strip().startswith('['):
            a -= 1
        j = a - 1
        while j >= 0 and lines[j].strip().startswith('///'):
            j -= 1
        block = lines[j + 1:a]
        ind = ' ' * (len(lines[a]) - len(lines[a].lstrip(' ')))
        q = ent['q']
        reading = ent.get('reading')
        if block and any(k in b for b in block for k in ('<param', '<remarks')):
            target, expand = None, None
            for idx in range(j + 1, a):
                st = lines[idx].strip()
                if st == '/// <summary>':
                    target = idx + 1
                    break
                m = re.match(r'\s*/// <summary>(.*)</summary>\s*$', st)
                if m:
                    target, expand = idx, m.group(1).strip()
                    break
            if target is None:
                report.append(f'UNUSUAL     {key} (a <param> block with no <summary>)')
            elif expand is None:
                plan.append((target, target, [f'{ind}/// {q}']))
            else:
                plan.append((target, target + 1,
                             [f'{ind}/// <summary>', f'{ind}/// {q}', f'{ind}/// {expand}',
                              f'{ind}/// </summary>']))
            continue
        if block:
            inner = []
            for raw in block:
                t = raw.strip()[3:].strip()
                if t.startswith('<summary>'):
                    t = t[len('<summary>'):].strip()
                if t.endswith('</summary>'):
                    t = t[:-len('</summary>')].strip()
                if t:
                    inner.append(t)
            head = [f'{ind}/// <summary>', f'{ind}/// {q}']
            if reading:
                head.append(f'{ind}/// {reading}')
            plan.append((j + 1, a, head + [f'{ind}/// {t}' for t in inner] + [f'{ind}/// </summary>']))
        else:
            if not reading:
                report.append(f'NO BLOCK    {key} (a summary *and* a reading are required)')
                continue
            new = [f'{ind}/// <summary>', f'{ind}/// {q}']
            new += [f'{ind}/// {t}' for t in reading.split('\n')]
            new.append(f'{ind}/// </summary>')
            plan.append((a, a, new))
    if report:
        print('\n'.join(report))
        print('nothing written: fix the sites above and re-run')
        return 1
    for start, end, new in sorted(plan, key=lambda x: -x[0]):
        lines[start:end] = new
    path.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    print(f'{len(plan)} site(s) written')
    return 0


if __name__ == '__main__':
    sys.exit(main())
