# D1 & D2 (#752, #753) — the optimization ledger and the wake budget: the two rulings that close map #743

> **Handoff for the two `wayfinder:grilling` tickets that close map [#743](https://github.com/laurentprudhon/the-st/issues/743).**
> Written 2027-01-02 on `65-abl` at `9c523c89` (the-st-wt/744-played). Every measurement either ticket
> depends on is closed: W1 #744, W2 #745, W3 #746, M1 #747, M2 #748, M3 #749, M4 #750, M5 #751. Neither
> ticket is claimed; both are the owner's rulings — this file is the grilling program: the context,
> the numbers, the questions (Q1, Q2), and what each answer lands.
>
> **The first act is not a ruling: it is landing what is still unmerged** — `65-abl` (the reference
> workload v2, §39, and §36/§37/§38/§40) and M5's §33.5 are not on `main`, and `main` has moved ahead
> (`#740–742` fixes, P1 `63848744`, #757/#758). §0 does that reconciliation, docs/scripts only, and
> this file rides that landing to `main`. Until it runs, every number quoted from `65-abl` and every
> number from `main` are from two different machines.

## the two tickets

| ticket | the door | state on `65-abl` `9c523c89` / `main` `2669bcdd` |
|---|---|---|
| **D1** [#752](https://github.com/laurentprudhon/the-st/issues/752) | grilling — the optimization ledger: what lands, in what order, at what readability cost | open, unassigned, no brief before this file; inputs M1 §34, M2 §35, M3 §40, M4 §37, M5 §33.5; P1 already landed on `main` (`63848744`, §35.11); c4 on `origin/65-exp-c4` (`dea00eb3`) |
| **D2** [#753](https://github.com/laurentprudhon/the-st/issues/753) | grilling — the wake budget: fewer and fatter wakes, or a cheaper one? (ADR 0009 ruling) | open, unassigned, no last comment, no brief before this file; inputs §31.6's ladder re-priced, M2 §35, M3 §40, M4 §37, M5 §33.5 |

**Put Q1 and Q2 to the owner in the session's first message**, before any ruling is written; the
`A` steps that record a ruling wait for his sentence. The recommendations below are what to propose,
not the verdict.

---

## Q1 — D1: the optimization ledger (§752)

**The question, quoted from the ticket.** *"Given M1–M5's numbers, which optimizations land, in what
order, and at what readability cost? Each candidate is judged on: ms/frame in the reference workload
(pairs) and G8, whether the folds stay identical or need an owner re-bless, the lines and the concepts
it adds to the machine, and the witness that would keep it honest afterwards. The deliverable is one
ledger comment on this ticket with the ordered list and the dropped candidates with their reasons."*

**Why it is the owner's call.** He set the bar (readability and simplicity preserved, behaviour
unchanged unless ruled) and owns the re-bless of the folds.

**The board as it stands today (all numbers measured; the tree and stamp named per row).**

*Already landed — do not re-open:*
- **P1** — `WakeReason` is a DEBUG-only payload (`Wakes.cs`, `#if DEBUG`, shape A): **−0.60 ms window**
  (−0.60 / −0.55 / −0.61 over 3 alternating pairs), cpu −0.423 ms/frame, instructions identical,
  folds identical on boot and the 1 400-frame workload (§35.11). Landed on `main` `63848744`
  (`0505252f` on `752-p1-wakereason`). This is the only per-wake lever that measured above the bar.

*Take — recommended first and only immediate land:*
- **SREQ arm `c4`** (`origin/65-exp-c4` `dea00eb3`, the branch is on `origin`): removes the SCU's
  `SREQ` subscription while DMA sound plays — **−36 711.1 subscriptions/f, −233.6 pops/f, −0.33 ms
  median over 5 alternating pairs (5/5 negative), folds identical** on boot and the 1 400-frame
  workload (`4dccc119…` / `f30639e7…` / 40 276 303 batches / 9 688 693 instructions, sound counters
  identical; §37.4). Diff ≈ 45 lines in `Sound.cs` (cached `_nextPop`) and `SystemControlUnit.cs`
  (E2's cached `_sreqLevel`, `SoundSlotIsOwed()`, the pop-date arm, no second slot at a served
  instant) — no engine change, no re-bless. M3 §40 counts it on the new mix: **74 316.2 `SREQ`
  subscriptions/f** in the low window and 59 809.5/f in Brain Damage's body (250.5 / 213.2 fires/f) —
  the largest situational arm in the machine. **Caveat to put in front of him:** c4's −0.33 ms was
  taken on the old-mix §33 guest (`refer-full.st`); it has **not been re-paired on the ruled v2 mix**
  (§39's `refer-low-full.st`/`refer-mono-full.st`). Re-take the pair on the reconciled tree before
  the ledger quotes a v2 number (A2).

*Prototype / decide later — no diff exists, each needs its own ticket if approved:*
- **Timers `MFPCS` guard** (the "MFPCS re-arm wake" on §31.6's ledger): 1 800 of 2 195.8 Timers wakes/f
  are `MFPCS`; the 1 991.7 that find no work cost **0.23 ms/f on the boot** (M1 §31.6). A GPIP *read*
  moves no deadline yet wakes the chip to re-arm; a guard (wake on a write or on a moved deadline)
  is the fix. Not built; **a removed wake renumbers arrivals and moves the stream** (#44's
  precedent), so expect a fold decision. M3 §40 measured the new mix's `MFPCS` wakes: 1 102.2/f low,
  28.1/f Rick, 8.2/f mono, 0.0–8.3/f WP — smaller on the v2 mix than the boot's 1 801/f.
- **M1 item 1 — the SCU wake body's own remainder (`WaitFor` arm + loop)**: 2.77 ms/f on the
  reference workload (48.6 % of the SCU body, 25.2 % of the 11.0 ms clean frame; 1.25 ms/f boot);
  more than doubles when the DMA channel plays (1.25 → 2.77 ms). It includes 133 158 subscriptions/f
  of which 36 813 are the `SREQ` arm c4 removes. **After c4, re-run M1's bracket census to re-rank
  it before any rewrite** — do not guess its residual.
- **M1 item 4 — the SCU event path** (`NextEvent` 7.2 ns × 87 751 calls/f = 0.63 ms, `PerformBusCycle`
  29 ns × 32 913 = 0.95 ms, `HandleEvent` 76 ns × 9 158 = 0.70 ms; 2.28 ms/f total): 40 % of the SCU
  body; worth a cheaper event evaluation only after item 1.
- **M5's await shape** (`§33.5`): **+1.02 ms/f** on the sound-off guest (3/3: +1.25 / +0.85 / +1.02),
  folds identical — ≈13 ns a wait over 77 862 waits; on the full guest the window is unchanged
  (−0.04 ms) and process CPU +0.295 ms/f (the boot's ~67 400 sound-off waits). **The lever is real
  but no shape took it:** `lean-pair` +0.38 ms slower (3/3), `one-type` +1.14 slower (3/3), both
  rejected; M2's P3 smaller-awaiters +0.28 slower confirms. Route to D2's protocol question, not a
  D1 diff today.
- **M1 item 2 — CPU bus cycle begin/end**: 1.59 ms/f reference (32.0 % of the CPU body, 14.4 % of
  the frame), 1.48 ms/f boot, ~48 ns a cycle across the two calls (two record appends, log lookups,
  state bookkeeping → ADR 0008's record shape). Recommend **no** unless D2 changes the protocol.
- **M1 item 3 — the CPU instruction loop (1.90 ms/f reference, 15 359 CPU wakes/f resume at the `Run`
  box) = §31.6's L3 fold.** That is D2's ruling (Q2); keep the two tickets from ruling it twice.

*Dropped — each with its measured reason:*
- **E1 (drop the SREQ arm outright)**: −0.41 ms but **moves the folds** (6 248 refills slip a strobe,
  +737 empty batches); dominated by c4, which keeps both folds for 0.08 ms less (§37.3/§37.4).
- **P2** `Record` 40→32 B: −0.13 ms, 2/3 negative → neutral; public record shape changes and
  `Channel.Name` is lost in traces (§35.7).
- **P3** smaller awaiters: +0.28 ms slower, 3/3 (§35.7); M5's `lean-pair`/`one-type` slower again.
- **P4** dispatch-guard split: +0.05 ms window, mixed signs → neutral; CPU continuation is
  polymorphic across 104 state machines (§35.11).
- **AVX2 video group loop**: −0.041 ms/f projected, below the bar; **blitter delegate→switch**:
  ≤0.0003 ms/f; **sound block SIMD**: whole block-path ceiling 0.208 ms/f; **bounds-check
  elimination**: ≤0.1 ms/f derived, unsafe; **data-locality compaction**: ~2 ns/wake headroom for a
  readability cost; **runtime switches**: defaults already optimal (off costs +1.1 to +6.1 ms) (§35.8).
- **M3's situational arms beyond c4**: MFP `DE` gated (rent: −393.9 wakes/f low, −1 139.9/f mono) but
  **moves both folds** (MFP register anchor, §40.3) and is worth 0.044–0.127 ms/f → drop at the
  0.3 ms floor; Timer A/B/C gating only removes 4.0–4.9 wakes/f on Brain Damage/Speedball II
  (<0.001 ms/f) and needs `CatchUp` → drop. Timer D is already gated (§32) (§40.4).
- **M2's unpriced item** — the batch pick (`NextInstant`/`DrainInstant`'s 3-source pick, per batch not
  per wake, inside the rent gap §34.5) — is not claimed; route to D2, no D1 ticket.

**Q1 to ask the owner (recommended order):**
1. **Take `c4` subject to a re-taken v2 pair** — yes/no? (Recommended: **yes**; it is the only
   fold-identical wake win left, ≈45 lines and no engine change; the re-take in A2 makes it a v2
   number before the ledger quotes it.)
2. **After c4, does the map continue?** — (a) close the ledger with c4 only, or (b) commission one
   prototype ticket for the SCU arm remainder after a re-run of M1's bracket census, or (c)
   commission the Timers `MFPCS` guard prototype (0.23 ms boot, stream-moving), or (d) both.
   (Recommended: **(a) close with c4 only**, and carry the MFPCS guard as a named dropped candidate
   for now — 0.23 ms does not buy a fold move; reopen only if the owner wants another pass after
   c4's re-measure.)
3. **Confirm the dropped list** (E1, P2, P3, P4, AVX2/blitter/SIMD/bounds/locality/switches, M3's DE
   and Timer A/B/C, M5's await shape routed to D2) — any item he wants kept alive goes in the ledger
   with a ticket, not as a promise.

**What each answer means:** his sentence is recorded in one ledger comment on #752 (ordered list +
dropped list with reasons + the readability/witness line per item). If he approves c4, **file a new
task ticket** for it (naming the approved diff, the v2 pair re-take, boot+workload folds, and
`check-scu-trace`/`cpu-shape-check` as witnesses) and **close #752 pointing at it**; if he approves
no code, close #752 on the ledger comment alone. Do not write the ruling for him.

---

## Q2 — D2: the wake budget (§753)

**The question, quoted from the ticket.** *"Does the wake count itself deserve a change of shape —
§31.6's L3, folding the instruction layer into one dispatch (1.4–2.1 ms on the boot), and the cheaper
wake from M2 — or do M2/M3's numbers show the remaining cost is better attacked inside the chips?
What it decides: a ruling for ADR 0009's budget: what the wake protocol is allowed to cost per bus
cycle, how many wakes per cycle is right, and whether any of the three families' levers justify an
ADR revision."*

**The numbers he judges it on (all counted unless marked):**

- **How many wakes the machine arms** (M3 §40, window counts ÷ frames):
  low **124 464.5 wakes/f** — SCU 74 316.2 (59.7 %), CPU 40 968.1 (32.9 %), Video 4 395.6, Blitter
  2 407.8, Timers 1 509.9, IKBD 454.8, Sound 376.7, Disk DMA 34.6, Floppy 0.8; boot **111 418.0**
  (SCU 67 384.9, CPU 36 977.6, Video 4 401.5 …); mono **55 856.6**; titles N=4 111 910.1 (BD) /
  129 122.5 (Rick) / 127 797.3 (SB2) / 73 056.9 (WP).
- **What one wake costs** (M2 §35.1, after P1 took 0.60 ms off the Release enqueue path — ≈−4.7 ns a
  wake; the table is the pre-P1 census): SCU **76.1 ns** (5.98 ms/f), CPU **119.9 ns** (5.15 ms/f),
  Video 91.2 (0.40), Sound 322.7 (0.24), Timers 130.2 (0.06), Controllers 140.4 (0.06), Blitter 95.3
  (0.06); the chips **11.95 ms/f** on 128 206.3 resumes. The engine's own resume path is **2.7–3.1 ns
  a wake (0.31 ms/f)** (§31.6) — the frame is inside the chips' bodies (43–50 %), not the machinery.
- **What the bench says inside one CPU bus cycle** (M2 §31.7 / §35.1, re-measured with the #755 fix —
  `tools/cpu-dissection` now prints the paired median after 8 untimed warm-up rounds, commit
  `2669bcdd`): on the 300k trace (157 816 instructions, 425 097 A/D resumes), warm `bench 8`:
  A (suspend) **111.1 ns/cycle**, B (answer inline) 54.4, C (no async) 41.4; **A − B (suspension)
  56.5 ns/cycle** (median 16.940 ms/pass, 8/8 positive; mean 17.104), **B − C (async frame)
  13.4 ns/cycle** (4.027 ms; 8/8). The CPU still runs **1.28 wakes a bus cycle** (bench 1.42
  resumes a cycle).
- **§31.6's ladder, re-priced on today's tree:** L1 runtime async **landed** (3.72 ms when it landed,
  §19/§20; the tree builds with `runtime-async=on` — closed, not a decision); L2 pooled boxes closed
  (no boxes; 0.00 MB/f alloc); L4 memory leaf closed as a measured no; L5 Timer D landed; L6 the
  residual closed as a question (engine resume path 2.7–3.1 ns a wake). Remaining on the ladder:
  - **L3 — fold the instruction layer into one dispatch**: the old ~375 ns/cycle ≈ 5.3 ms estimate;
    today the CPU runs 1.28 wakes/cycle, one dispatch removes the extra 0.28–0.42 wakes/cycle =
    **8 100–12 150 wakes/f ≈ 1.4–2.1 ms** at 171.2 ns/wake (before P1's 0.6 ms), plus the coroutine
    frame that is not a suspension (B − C, 13.4 ns/cycle with the #755 bench) = **0.23–0.52 ms**;
    the prize shrank 2.5–4× with #62/#169. **An ADR 0009 decision**; not built, not measured as a
    diff; M1 item 3 (1.90 ms/f reference) is the same code.
  - **MFPCS re-arm wake** (0.23 ms/f boot): a wake-count lever, carried by D1's board.
  - **M5 await shape** (+1.02 ms/f sound-off guest; no shape worked, §33.5): a wake-protocol cost.
  - The batch pick (per batch, unpriced, §35.1 item 1): not claimed.

- **The three families' balance after M1–M5:** cost of one wake — **P1 is the only above-bar lever
  and it has landed**; P2/P3/P4 neutral or worse; the per-wake price is 76–320 ns by chip with the
  machinery 2.6–9.7 ns of it. Number of wakes — **M3 leaves no situational arm worth taking beyond
  `c4`** (c4 removes subscriptions, not wakes; DE and Timer A/B/C are priced and dropped). Code
  between wakes — the four M1 items are unbuilt, and the largest is the CPU instruction loop (L3's
  1.4–2.1 ms).

**Q2 to ask the owner (recommended order):**
1. **Does ADR 0009's budget change?** (a) **No** — keep the protocol as it is; write the measured
   numbers into the ADR's budget paragraph as the current reading (≈166 ns a wake after P1;
   1.28 CPU wakes a bus cycle; 124 464.5 wakes/f low; the machinery is 2.7–3.1 ns of a wake), or
   (b) set a written target (e.g. a ns/wake ceiling or a wakes/cycle ceiling) that future work must
   beat. (Recommended: **(a)** — the numbers show the protocol is not where the frame is; every
   family's lever is either spent or architecture-level.)
2. **L3, the instruction-layer fold (1.4–2.1 ms, the largest remaining lever):** (a) rule it out on
   readability/ADR-0009 grounds, (b) commission a **spike** to measure the fold on today's CPU
   before any design commitment (no landing), or (c) build it as a ticket. (Recommended: **(b) the
   spike**: the 1.4–2.1 ms is arithmetic on the 1.28 wakes/cycle, not a measured diff, and the
   B − C async-frame half is now 13.4 ns/cycle; a spike that reports the real number and the lines
   lets him judge the readability cost with evidence. If he prefers a clean cut, (a) is a defensible
   ruling too — the prize has already shrunk 2.5–4×.)
3. **M5's await shape (1.02 ms/f):** (a) close it in the record with "cost confirmed, no shape
   worked" (recommended), or (b) commission a third shape. (Recommended: **(a)**; `lean-pair` and
   `one-type` both slower.)
4. **`c4` is D1's, not D2's** — if D1 takes it, record here that the wake-count family's actionable
   item is c4 and nothing else.

**What each answer means:** his sentence lands in **the design doc ADR 0009's budget paragraph**
(with the measured numbers beside it; update the in-place sentence and any re-open condition the
ruling contradicts, in the same docs commit), and as a comment on #753, which closes. If he picks
the L3 spike, **file a task ticket** naming the approved spike and close #753 pointing at it; the
spike is a task session with its own brief later.

---

## §0 — the one thing first: land 65-abl onto main (docs/scripts only, no src conflict)

Two trees must become one before a ruling quotes a number: `65-abl` (`9c523c89`, the ruled reference
workload v2 in §39, plus §36, §37, §40 and the v2 scripts) is **not** an ancestor of `main`
(`2669bcdd`), and `main` carries what `65-abl` lacks: the #740–742 fixes, #757/#758 (`XSINT`), P1
(`63848744`), §34 (M1), §35 (M2) and §35.11. The `65-abl` delta from the merge-base `60110d2f` is
**docs/scripts only**: `git diff --name-only 60110d2f origin/65-abl -- src tools ui TheST.sln` is
empty — `git merge-tree` shows **4 conflicts** (`scripts/{make-reference-disk,measure-reference,
ablate-reference}.py` add/add and `tests/performance/FINDINGS.md` content), no `src/` conflict.

**A1 — the reconciliation (one docs/scripts commit, fast-forward onto `main`).**

```bash
cd ~/the-st && git fetch origin
git worktree add -b 743-land-v2-and-m5 ~/the-st-wt/743-land-v2-and-m5 origin/main
cd ~/the-st-wt/743-land-v2-and-m5
git log --oneline -1 origin/main          # 2669bcdd at writing; if it moved, rebase before landing

# 1. the 65-abl-only files and the v2 scripts (main's copies are the old §33 v1 scripts):
git checkout origin/65-abl -- \
  docs/handoffs/the-st-745-the-reference-mix.md \
  docs/handoffs/the-st-746-reference-v2.md \
  docs/handoffs/the-st-749-wake-census.md \
  docs/handoffs/the-st-752-753-the-ledger-and-the-budget.md \
  scripts/sreq-summary-diff.py \
  scripts/make-reference-disk.py scripts/measure-reference.py scripts/ablate-reference.py

# 2. FINDINGS: start from main's file, then (a)-(c) below; never replace it with 65-abl's copy
git checkout origin/main -- tests/performance/FINDINGS.md
```

**(a) the §33.1 correction block.** `65-abl`'s §33.1 carries a blockquote that `main`'s does not:
the paragraph beginning `> **Corrected 2027-01-02 (#741, #740, #742).**` (the base bytes are
latches; `$44E` stays the fixture's route; the alert's outcome is measured). Insert it at the end
of `main`'s §33.1, after its closing paragraph and before `### 33.2`.

**(b) §33.5, M5 (#751), which never landed.** It is on the branch
`origin/751-sound-path-census-findings` at `60dd68a9` (pushed 2027-01-02 by this sitting; it was
local only). Take the whole `### 33.5` section — heading through its last line — from
`git show origin/751-sound-path-census-findings:tests/performance/FINDINGS.md` and insert it after
`main`'s §33.4, before `## 34.`. Its references to `§33.2`, `§33.3`, `§34` (M1) and `§35` (M2) are
already in `main`'s numbering — insert it unchanged.

**(c) the five 65-abl sections, renumbered after `main`'s §35.11.** Both branches minted a §34 and
a §35 with different contents; `main`'s numbers stand. Append `65-abl`'s five sections in their
landing order as **§36–§40**:

| 65-abl (old) | heading | main (new) |
|---|---|---|
| §34 | W1 measured from play (#744) | **§36** |
| §35 | The SREQ arm (E1) to the bottom (#750) | **§37** |
| §36 | The W1 census sample closed at four (#744) | **§38** |
| §37 | The reference workload v2 (#746, W3) | **§39** |
| §38 | The wake census (#749, M3) | **§40** |

Rename every `## NN.` and `### NN.k` heading and every `§NN` / `§NN.k` cross-reference inside
those five sections in **one pass** (map §34→§36, §35→§37, §36→§38, §37→§39, §38→§40; use temporary
tokens so a mapped number is not mapped again — the trap that turns §34 into §38). Do the same
remap in the three carried handoffs (`the-st-745-…`, `the-st-746-…`, `the-st-749-…`) and in this
file's own section pointers — each was written against `65-abl`'s numbering. Leave `main`'s own
§34/§35 references (in §34, §35, §35.11 and M5's §33.5) alone. Verify:
`grep -n '^## 3[4-9]\|^## 40' tests/performance/FINDINGS.md` lists §34, §35, §36, §37, §38, §39,
§40 once each, and `grep -n '§3[4-9]' tests/performance/FINDINGS.md | sed -n '1,200p'` shows no
reference to a section that no longer exists (no `§35.4`/`§35.5`/`§37.1` left pointing at the old
meaning).

**Prove it is docs/scripts only and the scripts are the v2 ones:**

```bash
git ls-tree -r origin/main -- src tools tests TheST.sln | sha256sum   # before
git diff --stat origin/main -- src tools ui TheST.sln                # must be empty
python3 scripts/make-reference-disk.py /tmp/ref-low.st --variant low  && sha256sum /tmp/ref-low.st
#   expect 2662a72957ecbe4068f799737d9a4ab655236d88e3dc6caab29d38fcb605f849
python3 scripts/make-reference-disk.py /tmp/ref-mono.st --variant mono && sha256sum /tmp/ref-mono.st
#   expect 5d17f68cc507a3774260fb5cf1f90e3bb9fdd2957e9c7887d8fcba38bc4b708b
git add -A && git commit -F <msg> && git push origin HEAD:main       # fast-forward, never a merge commit
```

Then `git fetch origin` and confirm `git log --oneline -1 origin/main` is your commit. Comment on
map #743 with one line: the v2 workload, §33.5 and §36–§40 are on `main` at `<sha>`; the frontier is
D1/D2. (The map body's "frontier today" line and its ticket table still say M3 — fix them in the
same turn if the API body edit is clean, or say in the comment that the map's frontier line is
superseded.)

**A2 — the baseline, re-taken on the reconciled tree, before any ledger number is quoted.**

```bash
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
cd ~/the-st-wt/743-land-v2-and-m5
dotnet build TheST.sln -c Release -v q --nologo
uptime
python3 scripts/measure-reference.py --variant low  --tag d1-low    # §39: 10.82-10.83 ms, 23 856 992 instr,
                                                                     # 56 556.6 pops/f, 150 463.0 subs/f, 22 740 int, 472 FDC
python3 scripts/measure-reference.py --variant mono --tag d1-mono   # §39: exit 1 (gates), 10 972 098 instr,
                                                                     # 38 910.3 pops/f, 78 832.2 subs/f, 10 491 int, 55 FDC
```

**The §39 numbers were taken on a tree without main's #740–742 fixes and without P1.** If the
re-taken counters or folds differ from §39's, **say so in the ledger's first paragraph** (whose
stamp each number carries) before any candidate is judged — an unchanged reading is the
expected case, a moved one is a finding to report, not to explain away. Then take c4's pair on this
tree (A2b): build `origin/65-exp-c4` (`dea00eb3`) and run
`python3 scripts/ab-reference.py <base harness> <c4 harness> --pairs 5 --out /tmp/ab-c4`
on the v2 low window (and the boot/workload Debug folds if cheap), and quote the **v2** median beside
§37.4's old-mix −0.33 ms. Do not judge c4 on the old-mix number alone.

**A3 — the D1 grilling.** Put Q1 in the first message (with A1/A2's numbers already in hand),
record his sentence as the ledger comment on #752, file the c4 ticket if he takes it, close #752
(see Q1 above).

**A4 — the D2 grilling.** Put Q2 in the same first message; record his sentence in ADR 0009's
budget paragraph (and any re-open sentence it contradicts) plus a comment on #753, file the L3
spike ticket if he picks it, close #753.

**A5 — the map.** Update #743's "Decisions so far" with the two rulings and the landing sha; close
the map if both tickets are closed.

---

## §1 — what the tree hands you (re-taken per ticket)

**D1's tree state:** P1 landed (`63848744`, §35.11); the only open code candidate is c4 on
`origin/65-exp-c4`; every other measured lever is in §34.6/§35.8/§35.9/§40.4 and the dropped list
above. No brief has ever been on #752 — this file is its first.

**D2's tree state:** the ladder's landed rungs (§19/20 runtime async, L2/L4/L5/L6) are closed; §31.6
re-prices only L3 and the MFPCS wake as open; §40 settles the wake-count family (no arm beyond c4);
the #755 bench fix (`2669bcdd`) makes the paired median the datum and warms up 8 rounds, so the
bench's own numbers behind the budget (A − B 56.5, B − C 13.4 ns/cycle) are now reproducible from a
cold `bench 8` — quote them, not §35.1's 58/12 (which were the tail of a 16-pass run).

## §2 — the bar to reproduce

- A1: the content-address hash of `src/`, `tools/`, `tests/` unchanged against `origin/main`
  before the commit; both fixtures' sha256 equal §39's; `git diff --stat origin/main -- src tools ui
  TheST.sln` empty; the commit fast-forwards `main` with no merge commit.
- A2: low exit 0, `frames_run` 2400, window 10.82–10.83 ms at the load printed (`os.getloadavg` in
  every JSON row), instructions 23 856 992, pops/f 56 556.6, subscriptions/f 150 463.0, interrupts
  22 740, timer_d 167, blitter 4 586 / 2 616 880, FDC 472, `F000:24` marks, `F018=0x28e`,
  `F01C=AD000003`, `F080:8` handle `0000 0006` / Fread `0002 c000`; mono exit 1, `frames_run` 1900,
  10 972 098, 38 910.3, 78 832.2, 10 491, 27 / 182 010, 55, `F018=0x36a`, `F080` zero, `FF8260`
  `0000`. Any deviation from §39 goes in the ledger's opening stamp sentence.
- A2b (c4): five alternating pairs on the reconciled low window, median and every pair's sign;
  Debug folds boot + low workload identical to the reconciled baseline; `instructions` identical.
- A3/A4: the ruling's witness is the ticket's own deliverable — one ledger comment on #752 and the
  ADR 0009 budget paragraph + comment on #753; if a code ticket is filed, its Done names its own
  witnesses (pairs, folds, checks).

## §3 — traps

1. **Two numberings collided.** `main` has §34 = M1 (between-wakes) and §35 = M2 (one wake); `65-abl`
   has §34 = W1 play and §35 = M4 (SREQ). Renumber the incoming five in one pass (table above) and
   never rewrite `main`'s merged sections; grep for dangling `§35.4`/`§37.1` after the edit.
2. **M5's §33.5 is not on either branch.** It is `origin/751-sound-path-census-findings` at
   `60dd68a9` (pushed only now). Without A1(b) the ledger quotes M5 from a branch nobody else can
   read and D1/D2 lack the 1.02 ms await-shape number. Its cross-references match `main`'s §34/§35
   (M1/M2), so insert it unchanged.
3. **§39 was measured before `main`'s #740–742 fixes and P1.** The reconciliation lands docs and
   scripts only, but the machine `main` builds is not the machine §39's numbers came from. Re-take
   A2 and name the stamp; do not quote §39's ms as the reconciled tree's.
4. **c4's −0.33 ms is an old-mix (§33 guest) number.** Re-pair on the v2 low window (A2b) before the
   ledger's row quotes a v2 figure; its folds were identical on boot + the old-mix workload.
5. **Grilling is the owner's court.** Put Q1/Q2 in the first message; his sentence is the ruling.
   Do not write it for him, and do not build the option he has not chosen.
6. **No fold may be blessed by the session.** c4 keeps folds (no re-bless); L3's spike is a
   measurement, not a landing; the MFPCS guard and M3's DE gating move folds and need his word.
7. **The box:** run pairs alone (no sibling `validate.sh`/`boot` beside them), quote `loadavg` per
   row, use `scripts/ab-reference.py` for any before/after, and delete bulk run files after each
   pair (`find runs -name run.digest -o -name run.stream -delete` — a Debug run writes ~600 MB).
8. **Don't re-open a closed rung.** L1 runtime async is already in the tree (`runtime-async=on`,
   §19/§20); L2/L4/L5/L6 are closed; P1 is already on `main`. The ledger's context names them as
   landed, not as candidates.
9. **The map's frontier line is stale** (it says M3). Update #743 in A1/A5 rather than letting the
   next session read "M3" from the map.

## §4 — reading list

- Map #743 body (Notes, the three families, ticket table, Decisions) and the last comments on #752
  (#749's hand-off) and #753 (empty).
- Tickets #752 and #753 bodies; FINDINGS **§34** (M1, ranked list §34.6), **§35.1** (cost model),
  **§35.7** (P1–P3 prototypes), **§35.8** (ranked levers), **§35.9** (neutral findings + #755),
  **§35.11** (P1 landed; P4 rejected; current-main folds), **§33.5** (M5, on the branch named above),
  **§36–§40** after the renumbering (§36 W1 play, §37 M4 SREQ, §38 W1 four-title sample, §39 W3
  reference v2, §40 M3 wake census), **§31.6** (the ladder re-priced), **§19/§20** (runtime async).
- ADR 0009 (the wake protocol and its budget — the sentence Q2 edits), ADR 0008 §7 (the conditions
  a fold move needs), `design/scheduler.md` §4–§5.
- Scripts: `scripts/measure-reference.py`, `scripts/ab-reference.py`, `scripts/make-reference-disk.py`
  (v2 after A1), `scripts/ablate-reference.py`; `tools/cpu-dissection/README.md` (the #755 fix:
  median datum, `--warmup`).
- Branches: `origin/65-abl` `9c523c89` (the ruled v2 + §36–§40 + this file), `origin/65-exp-c4`
  `dea00eb3` (the c4 candidate), `origin/751-sound-path-census-findings` `60dd68a9` (M5 §33.5),
  `main` `2669bcdd` (P1 `63848744`, #740–742, #757/#758, the #755 cpu-dissection fix).
