#!/usr/bin/env python3
"""Compare per-instant record-class summaries of two Debug runs (SREQ rise/fall, SLOAD, other)."""
import sys
from collections import Counter

def load(p):
    d = {}
    for line in open(p):
        p = line.split()
        if len(p) != 6: continue
        t, n, rise, fall, load, other = map(int, p)
        d[t] = (rise, fall, load, other)
    return d

A = load(sys.argv[1])
B = load(sys.argv[2])
onlyA = A.keys() - B.keys()
onlyB = B.keys() - A.keys()
both = A.keys() & B.keys()
differ = [t for t in both if A[t] != B[t]]
print(f'instants: A {len(A)}, B {len(B)}, common {len(both)}, A-only {len(onlyA)}, B-only {len(onlyB)}, differing tuples {len(differ)}')

def agg(keys, d):
    c = Counter()
    for t in keys:
        r, f, l, o = d[t]
        c['rise'] += r; c['fall'] += f; c['load'] += l; c['other'] += o
    return c

print('A-only totals:', dict(agg(onlyA, A)))
print('B-only totals:', dict(agg(onlyB, B)))
# for differing instants show delta distribution
deltas = Counter()
for t in differ:
    a, b = A[t], B[t]
    deltas[(tuple(b[i] - a[i] for i in range(4)))] += 1
print('delta (rise,fall,load,other) B-A at differing instants:')
for k, v in deltas.most_common(12):
    print('  ', k, v)
# time extent of the differences
if differ:
    ts = sorted(differ)
    print('first differing instant', ts[0], 'A', A[ts[0]], 'B', B[ts[0]])
    print('last  differing instant', ts[-1], 'A', A[ts[-1]], 'B', B[ts[-1]])
    # frame numbers (641024 ticks/frame)
    print('first frame', ts[0] / 641024, 'last frame', ts[-1] / 641024)
if onlyB:
    ts = sorted(onlyB); print('first B-only instant', ts[0], B[ts[0]], 'frame', ts[0] / 641024)
    c = Counter(B[t] for t in onlyB)
    print('B-only tuples:', c.most_common(8))
if onlyA:
    ts = sorted(onlyA); print('first A-only instant', ts[0], A[ts[0]], 'frame', ts[0] / 641024)
    c = Counter(A[t] for t in onlyA)
    print('A-only tuples:', c.most_common(8))
# check whether 'other' ever differs
other_diff = [t for t in differ if A[t][3] != B[t][3]]
print('instants where other-count differs:', len(other_diff))
# totals of differences over the whole tail
tot = Counter()
for t in both:
    a, b = A[t], B[t]
    for i, k in enumerate(('rise', 'fall', 'load', 'other')):
        tot[k] += b[i] - a[i]
for t in onlyB:
    r, f, l, o = B[t]
    tot['rise'] += r; tot['fall'] += f; tot['load'] += l; tot['other'] += o
for t in onlyA:
    r, f, l, o = A[t]
    tot['rise'] -= r; tot['fall'] -= f; tot['load'] -= l; tot['other'] -= o
print('net record count deltas B-A over tail:', dict(tot))
