# `#81` brief — written at the end of the `#154` session

**Written** 2026-12-06 08:35 UTC on `wslc`. **Tree**: `/opt/data/the-st-wt/154-illegal`, branch
`154-illegal` at `525978a`, pushed as `origin/154-illegal` (`main` is `a350fac`). The full record of the
`#154` session is `docs/handoffs/the-st-154-after-the-legal-ea.md` at that commit; this file is the
session's own copy, and where the two disagree the repo file wins.

**Next ticket**: **`#81`**, the last 212 words of the class `#154` closed — the ticket's own title names
the fix and its machine half already landed (FINDINGS row 81). The map's lettered route (`#82`) points
at **`#90`**, the sequencer, which is a season's work; the owner picks, and `#81` is one `Enter…` group.

## 0. The one thing first

```bash
cd /opt/data/the-st-wt/154-illegal          # or a fresh worktree off 154-illegal
git log --oneline -3                        # the bless commit, then #154's twelve slices
git status --short                          # must be empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden | head -1          # 65 536/65 536
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-vectors | tail -1        # 59 815/59 815, 352 MOVEM apart
tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame | grep '^cpu-tests'   # 317 500/317 500
python3 scripts/decode-illegal-census.py | head -4                                            # map 212 / listing 212, 0 reverse
```

`tests/680x0/mame` and `tests/680x0/full` are symlinked to `/opt/data/the-st/tests/680x0/…` and
`research/vendor/m68000/` is copied in from the main checkout — neither is in a fresh worktree, and both
are git-ignored. Do not commit them.

## 1. What the ticket is, with the count re-derived

`#154` made the decode answer `Family.Illegal` wherever the listing has no term, and the dispatch take
vector 4 there. The **only** family it did not finish is `MOVEM`, and the census says so on every run:

```
map:       212 words no term claims and this decode names a family for; 0 the reverse
listing:  1526 instruction terms;   212 words no term claims and this decode names a family for
212 words, 1 families — the slice queue:  Movem 212   (by dispatch site: script:movem 212)
```

Re-derive the split (it decides the shape of the fix) with the listing applied as a PLA over the
golden — the census's own `load_listing`, or:

| form | unclaimed | classes | `Vector` today | the machine today |
|---|---|---|---|---|
| store `.w`/`.l` | 28 (14 each) | mode 3 `(An)+`; mode 7 regs 2–7 | **Illegal** | traps in `MovemToMemoryAsync` (row 81's `mode is 3` set) |
| load `.w`/`.l` | 184 (92 each) | mode 0 `Dn`, mode 1 `An`, mode 4 `-(An)`, mode 7 regs 4–7 | **Illegal** | traps in `MovemLoadAsync`'s class test |
| load, **bit 7 clear** | **72** | the *legal* classes (mode 2/3/5/6, mode 7 regs 0–3) of `0x4C00`–`0x4C7F` | **None** | **runs a walk and writes memory** |

So 140 of the 212 already raise vector 4 — from *inside the script* — and 72 do not, because their class
is legal and what is wrong is a **bit outside every field the decode reads**: `MOVEM <ea>,<list>` is
`0100 1100 1s mmm rrr`, and the `1` in `1s` is **bit 7**, which `0x4C00`–`0x4C7F` clear. The store
direction's `0x4880` carries bit 7 set by construction, so only the load block has the hole. This is why
`MovemEaEncoded` — the function the `Vector` arms use, and the one the fix will reuse — answers
`None` for them: it is a class test, and the class is fine.

**The decode's own reading is the other half of the defect**: `EnterSinglePurpose`'s
`case 0xC: return Make(opcode, Family.Movem, MovemSize(opcode));` claims the whole `0x4C00`–`0x4CFF`
range, while the script's `IsScriptedMovem` (`(op & 0xFF80) is 0x4880 or 0x4C80`) claims only bit 7 set.
The 72 words are named `Movem` by the decode, claimed `script:movem` by `Line4Async`'s `case 0xC`, and
`MovemLoadAsync` walks them — a register list read from an address the EA machine built for a class the
part has no term for.

## 2. The shape of the fix — one group, one bit, one deletion

1. **Give `MOVEM` its term list in the decode, the way every other group got one in `#154`.** Both
   directions already have the predicate: `MovemEaEncoded(op)` answers the listing's two sets (store:
   mode 2, 4, 5, 6, 7:0–1; load: mode 2, 3, 5, 6, 7:0–3). It needs the one addition of **bit 7**, and
   then the two sites answer `Family.Illegal` from it:
   - `case 0x8`'s store arm (`IsScriptedMovemStore`) — already narrowed by its own mask, unchanged in
     effect, but write it as the predicate so the group reads as one list;
   - `case 0xC` — the load — which is where the 72 live:
     `return Make(opcode, MovemEaEncoded(opcode) ? Family.Movem : Family.Illegal, MovemSize(opcode));`
   The cleanest place for the bit is inside `MovemEaEncoded` itself, because it *is* the arm's set
   (`1s` and `1D` are part of the encoding); then `Vector`'s two `MovemEaEncoded(op)` arms keep
   answering the same thing they answer today, and a reader finds one list.
2. **Nothing else changes.** The dispatch already takes `Decode.Ioc` at the decode, so these words stop
   reaching `script:movem`; the scripts' own `EnterExceptionAsync` arms become unreachable for them and
   stay as the record of what the part refuses (`Vector`'s note says why they stay).
3. **Delete `decode-vectors`'s exclusion.** `DecodeVectorsCommand.OwnedElsewhere` and the `352 #81's
   MOVEM classes` in its summary line go with the fix — the row then compares all 63 999 non-runtime
   words, and the doc comment loses its second bullet. That line is the anti-rot device, so removing it
   is part of the ticket, not cleanup.

## 3. What each witness will show, before it is written

- **`decode-golden`**: exactly **212** lines, `Movem/script:movem/-` → `Illegal/trap:ioc/IOC` — 184 load
  (`0x4C00`–`0x4CFF`'s class-invalid and bit-7-clear words) and 28 store. Every other line unmoved. This
  is the ticket's whole diff, and its size is known before the first line.
- **The census**: `map 0 / listing 0, 0 the reverse`, and the queue prints nothing — the first time since
  `#89` that the instrument reads clean on both tables.
- **`decode-vectors`**: **60 167 / 60 167** — 65 536 − 5 369 runtime decisions, with the `352 #81's MOVEM
  classes` gone from the line and every MOVEM word compared like any other.
- **The corpus**: 317 500 / 317 500 on both columns, unmoved, and `--families` 303 606 / 303 606 — no
  record names an encoding the part has no term for, so nothing may move here. **A move is a bug in the
  term, not a corpus finding.**
- **CLK**: 863 265 / 1 000 060 with its per-file table identical to the parent's (`--out` on both sides
  and `diff` — 33 s a run).
- **The boot pair**: EmuTOS runs no `MOVEM` in the boot (§4 of the `#154` handoff: the one illegal word
  it runs is `0x7300`, its NatFeats probe), so `run.digest` `5d3f2ab4…` and `run.stream` `781ad6cc…`
  should be byte-identical. **If they move, that is the finding**: it means the boot ran one of the 72
  bit-7-clear loads and the walk was changing memory.
- **G8**: the change adds no per-instruction work (the term is two comparisons inside a group the
  dispatch already reaches), so the three interleaved Release pairs should read inside ±0.05 ms.

## 4. Slices — two, and the second one is the interesting half

| # | slice | words | what moves |
|---|---|---|---|
| 1 | the store direction's class list as a term | 28 | `0x4898`/`0x48D8` and the mode-7 pair — the words row 81 already traps in-script |
| 2 | the load direction's term **with bit 7** | 184 | `0x4C00`–`0x4CFF`: 112 class-invalid (already trapped in-script) and the **72 that run today** |

Slice 1 first because it is the pure re-expression (the script already refuses them: the golden's family
answer changes, the machine's behaviour does not), so a diff of 28 lines proves the wiring; slice 2 then
carries the behaviour change.

After each: `decode-golden` (regenerate with `--write`, the diff is the slice's claim), then
`cpu-tests --corpus mame`, then `cpu-surface --families tests/680x0/mame`, then `decode-vectors`.

## 5. Risks, named before the first line

- **`MovemSize` and the two directions.** `Make(opcode, family, MovemSize(opcode))` — the size override
  must stay on the `Illegal` arm too, or an illegal long form reads as size 2 and any future reader of
  `Decoded.Size` on a trapping word gets the wrong number. `#154` hit this with NBCD (`Alterable(Nbcd,
  0)`); pass the size through.
- **`IsScriptedMovemStore` stays.** The dispatch's store arm uses it (`M68000.Instructions.cs`), and its
  `(op & 0x0038) >= 0x10` is what keeps `EXT.W` out of the family. Narrowing the decode must not narrow
  the dispatch: `IsScriptedMovem` is still `(op & 0xFF80) is 0x4880 or 0x4C80`, and it claims a
  *superset* of the legal words (the illegal ones never arrive).
- **`Line4Async`'s `case 0xC` has no term of its own.** It claims `script:movem` for the whole range and
  lets `MovemLoadAsync` test the class. After the fix no illegal word reaches it, so leave the case as it
  is — a term there would be a second class table (`#89`'s rule).
- **A `MOVEM` fault frame.** These words now trap at the decode, so the frame is written with
  `_opcodeAddress` as the saved PC and no extension word read (`SavesInstructionAddress(4)`); that is
  exactly what row 81's in-script arms already produce, which is why the 140 words' records in the boot
  (if any) should not move — but check the pair rather than assume.
- **The bit is not `IsScriptedMovem`'s.** Bit 7 is part of the *encoding's* `1s`, not of the class: put
  it in `MovemEaEncoded`, which is the arm's set, and say so in its summary — a reader who finds it in
  the mask will look for it in the class test next.

## 6. The bar to reproduce (this tree, 2026-12-06)

`decode-golden` 65 536/65 536 · `decode-vectors` 59 815/59 815 (5 369 runtime, 352 MOVEM apart) · census
map 0/listing 0 except MOVEM 212, 0 reverse · corpus MAME 317 500 state **and** exact-clock, 127 files ·
CLK 863 265 / 1 000 060 with its per-file table byte-identical to the parent's (`3f99554`) ·
`cpu-surface` 0 divergences, `--families` 303 606/303 606 · folds **blessed 2026-12-06**:
`run.digest` `5d3f2ab487b0063a1bc3d152db9b3eef15133e69da8c4b75fce88168f0f9291e`, `run.stream`
`781ad6cc0fb9aa581764075746eda6374a9039b962b93c4011aba029045cffca` **on the merged tree, the digest is
`abaa6970…` — the owner's second bless of 2026-12-06, after `main`'s channels arrived**, desktop 787,
39 077.2 pops a frame, 6 203 508 instructions · witness goldens SCU `599cffce…` (4 035 901 wakes), MFP `01de61d6…` (129 800) ·
gate `runs/20261206T080642Z` — every row green (G8 6.33 ms of the 6.66 budget) · G8 pairs at n 936:
parent 7.44/6.91/6.32 against this tree 7.49/6.90/6.33.

## 7. Traps

1. **`Vector` already answers `Illegal` for 140 of the 212** — the `MovemEaEncoded` arms. Do not read the
   witness's 352-excluded line as "352 words need work": 212 need the decode, 140 need nothing, and the
   witness excluded the family because a count would have understated it.
2. **The 72 are not a class problem.** Any fix that only moves `MovemEaEncoded`'s mode/reg sets leaves all
   72 running; the bit is the whole of their defect.
3. **The census is the instrument and it is silent about *why*.** `scripts/decode-illegal-census.py`
   prints the queue; the split in §1 comes from applying the listing to the golden, one line of Python.
   Re-derive it, do not retype it.
4. **`0x4C00`–`0x4C7F` is not "MOVEM with a bad class"** — it is not MOVEM at all. The manual's encoding
   has the `1` in `1s`; MAME's listing has no term; the part raises 4. Three sources, one answer.
5. **EmuTOS's NatFeats probe is the boot's only illegal word** (`0x7300`, `bios/natfeat.S:49`). The pair
   is stable across this ticket *because* EmuTOS runs no MOVEM of this class — if it moves, look for a
   walk, not for the probe.
6. **Slices are methods.** This ticket is one method (`EnterSinglePurpose`'s two `MOVEM` arms) and one
   predicate; the two slices are a wiring proof and a behaviour change, in that order, not two families.

## 8. Reading list

`#81`'s body (the machine half, and the two unfaithfulnesses it fixed) · FINDINGS row 81 (the `(An)+`
store, the decode-before-fetch rule) and row 92 (the class `#154` closed, and what it left) ·
`docs/handoffs/the-st-154-after-the-legal-ea.md` §2–§3 (the four class sets, the dispatch branch, the
witness) · `references/decode-golden.md` on this skill ("The illegal-class batch") ·
`research/vendor/m68000/m68000.lst`'s `movem` terms (28 of them: six classes per direction per size,
plus `dpc`/`dpci` in the load direction only) · `m68000-silicon-implementation.md` §7 (the A1/A3 plane and
`IOC`) · `#90` (the map's lettered route: the sequencer, the next season's ticket).
