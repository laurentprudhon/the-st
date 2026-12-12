# `#232` — the keyboard, the pointer and the ports: `post` acts, and the five levels say which port

**Branch `232-input`, six commits off `12eb22e`: the machine's one reading, the seam's four acting paths,
the harness row, the page, the documents, and this record. Gate `scripts/validate.sh` on the committed
tree — stamp `runs/20261212T092219Z` — **green on every row the ticket owns, with the two reds named in §4.3
and §4.4 explained**: `scu-trace`'s chain golden was stale at the base (the parent read the same
`fb8babd5…` as this branch; `main` has since re-cut it in `d0b5ace` and the merged tree passes), and G8 read
8.65 ms of a box a sibling ticket's Debug boot was holding a core of (alternating Release series, §4.4).
This record's own commits are the only ones after the gate and they are Markdown.
**The folds did not move**: `boot --frames 1400`, Debug, from this branch — `run.digest` `719611a3…` /
`run.stream` `17fb76c0…`, the base's `EXPECT_DIGEST`/`EXPECT_STREAM` to the byte (§4.2 carries the bar the
merged tree is read against).

## 1. The commits, and what each was allowed

| commit | what moved |
|---|---|
| `5d3f867` | the machine's one reading (`Video.Mode`, `VideoMode`), `FrameMode`, `MachineHost.Mode`, `PointerScale`, `PointerAccumulator`, `mode` in two projections, `ProjectionSource.Window`, and `InternalsVisibleTo` for the harness |
| `d10bece` | `SeamSession.Post` acts — keys, counts, stick, blur — `post-ack`'s three counts, and `CommandSet`'s two socket verbs |
| `4162422` | `check-input-post` (seven legs, 33 assertions), its `Program.cs` row and its `validate.sh` step |
| `5b069f0` | the page: keystrokes, pointer capture, the two sockets, `blur`, and the keyboard table drawn from the new rows |
| `4ae49b4` | `design/host-layer.md` §2.1 and §6, `design/input-path.md` §6 |
| this | the record |

## 2. The brief's asks, each with the witness that grades it

| the ask | what landed | the witness |
|---|---|---|
| §2.1 the mode, not the raster | `Video.Mode` (`00` low, `01` medium, `10` mono, `11` read as low — not a mode the machine defines), `MachineHost.Mode` reading the register live, `mode` in `screen-geometry` and `status` | `check-input-post` leg 1 writes `$FF8260` = 0/1/2 with a guest program's own `MOVE.B` — **through the bus** — and leg 6 reads the projection after the guest's write and after a live `$FF8260` = 1 |
| §2.1's scale table | `PointerScale.Of(mode, zoom)` is the only home of 2Z × 2Z / Z × 2Z / Z × Z; `PointerAccumulator` carries the fraction per axis | leg 1b's six rows; leg 3's 6 counts from 12 host pixels, 50 + 50 from 100 + 100 at Z 1, 25 + 25 at Z 2 |
| §2.2 `post` acts | `SeamSession.Post` → `Key`, `Pointer`, `Stick`, `Blur`; every instant is `MachineHost.MachineTime` (trap 3) | leg 2: `abc` posted as three pairs through `SeamSession.Receive`, and TOS's own ring answers `$1e→$61, $30→$62, $2e→$63`; leg 5: three cells closed, none after `blur`; `UnknownKeys` 0, `PressedCells` 0 |
| §2.3 the page's input | keystroke → character + block + held; pointer capture on enter, release on leave, on Escape and on blur; motion in host pixels | the page, driven in a browser against the release shell: the wire carried `{"kind":"key-down","character":"a","block":0,"held":0}`, `block: 1` for the keypad's `1`, `held: 1` for Shift, `\r` for Enter, nothing for an arrow, and `blur` when the window lost focus |
| §2.4 the two ports stop refusing | `port0` mouse/joystick/none, `port1` joystick/none, one pad and one socket; `Stick`'s five levels are **port 1's** | leg 4: `port1 joystick` reaches `Controllers.Stick` and the scan builds `$FF`'s record; `port0 joystick` takes the mouse's place (no `PointerEvents`, no counts); `port0 mouse` + `port1 none` restores |
| §2.5 the break on focus loss | `blur` → `KeyResolver.ReleaseAll`, every make and every wrapper's restore | leg 5 |
| §2.6 the table's columns | one column per position the image names, its plain character and its shifted alternative; `the-st/keyboard-table/2` with `positions`/`pairs`/`singles`/`alternatives` | leg 7 counts them from the image's own table: **78 positions, 54 pairs, 24 singles**, 48 of the 54 shifted characters reached at their own position through the Shift wrapper |

## 3. The proofs, quoted

```
layers: 16 assertions, no edge up        view: 90        input-view: 45    resolver: 78, Debug and Release
controllers: 61                          host-loop: 24   geometry: 28      seam: 13
input-post: 33   ← the added row
G9: the UK image types 61,62,63 at $-1e,30,2e and TOS's ring holds 1e/61,30/62,2e/63
G9: the French image types the same characters at its own positions ($-10,30,2e)  ← unchanged
```

Every count the brief pinned is unmoved. Nothing in `View/` moved (that is why `FrameMode` lives in
`Host/PointerScale.cs`: `check-view` walks the View namespace, and its 90 assertions read the surface it
walked before).

**The page, looked at with the ticket's own shell.** Release `TheST.Host` on `etos256uk.img`: the desktop
arrives, the keyboard table draws 78 keys with each pair's shifted legend, the status bar reads
`colour low`, and ten synthetic motions of (12, 8) host pixels moved the machine's own pointer from the
centre of the desk toward the lower right — the mode's scale and the wire's format both in the path. The
socket selectors were exercised in the running page: `port1 → joystick` answered
`{"port0":"mouse","port1":"joystick","pad":1}`, then `port0 → joystick` answered
`{"port0":"joystick","port1":"none","pad":0}` and the page mirrored both.

## 4. The deviations, and the three places the brief was wrong about the tree

### 4.1 The trap 1 correction: `Scancode(position)` is not the join
`Controllers.Press` takes a **make code**, and `_cells` is keyed by it; the resolver's position *is* the
ST's make code, so the byte the resolver answers is the byte `Press` wants. `Controllers.Scancode(int)`
takes a matrix **cell** — the scan order, whose first block is CTRL at cell 2 with make `$1D` — and
passing a scancode through it lands on another key. `check-input-post`'s ring read is the witness: `$1E`
for `a`, which is `a`'s scancode and no cell index.

### 4.2 The folds do not move, and the ticket says they cannot
`§3` of the brief predicted `run.digest`/`run.stream` moving "exactly as `--type` moves them". They do not,
and they must not: this ticket adds a read-only property to `Video` and changes nothing a wake, a record or
a count can see — the skill's own rule ("a host ticket that moves a fold is wrong"). Measured at the base
`12eb22e`: `719611a3…` / `17fb76c0…`, `pops_per_frame` 37 646.5, `frames_to_desktop` 786, all three equal to
that tree's bar. So there is **no bless ask**, and `EXPECT_DIGEST`/`EXPECT_STREAM` were not touched.

**After the merge, read the pair against the main you are on.** `main` moved under this branch (`#213`,
`#214`'s bless of the IKBD's reset input, `#241`), and today's bar is `a61f107a…` / `17fb76c0…` with
`EXPECT_DESKTOP=786`. The merged tree (`16160c0`) was re-measured here: `a61f107a…` / `17fb76c0…`,
`pops_per_frame` 37 646.5, desktop 786 — **main's own bar, unmoved by this merge**, with the whole host half
of the gate re-run green on it (`check-input-post` 33, view 90, input-view 45, resolver 78, seam 13,
geometry 28, controllers 61, host-loop 24, layers 16).

### 4.3 `scu-trace` was red at the base — a stale golden, re-cut on `main`, green after the merge
The boot's wake chain at 100 frames read `fb8babd5…` on this branch **and on `12eb22e`** (the parent
worktree, same command, same hash) against a golden `97f24a82…` last blessed by `#165`. The row was the
base's, not this branch's, and `#239`'s first commit had already named it (*"bless(#132): the boot's SCU
chain — stale before this branch, re-cut here"*). The re-cut landed on `main` as `d0b5ace` — "bless(#213):
the SCU's boot chain to #205's re-cut", whose rung 100 **is `fb8babd5…`** — so on the merged tree the row
passes, and the pass is the sharpest statement available about this branch: its machine's per-wake chain is
`main`'s own, byte for byte.

### 4.4 G8 read the box, not the machine
The gate's own row: **8.65 ms** of the 7.00 budget, `n 1176`, `pops_per_frame` 37 646.5. Alternating
Release `boot --frames 1400` runs, branch and parent, on the same box while `the-st-wt-239`'s Debug boots
held a core:

| run | tree | load | mean ms | on the desktop |
|---|---|---|---|---|
| 1 | branch | 1.69 | 7.64 | 7.02 |
| 2 | parent | 2.46 | 8.02 | 8.93 |
| 3 | branch | 2.55 | 8.45 | 7.93 |
| 4 | parent | 2.46 | 7.35 | 6.82 |
| 5 | parent | 2.29 | 7.54 | 7.05 |
| 6 | branch | 2.27 | **7.41** | **6.93** |

The two trees overlap, the parent's own series straddles the budget (6.82 to 8.93), and the workload's
fingerprint is identical — so the delta is the host's, which is what `#176`'s row already says about this
box.

### 4.5 The pad in port 0 is a recorded gap, not a silent lie
`Controllers.Stick`'s five levels become the `$FF` record — **port 1's** header, on the chip's one stick
path (the constant `Stick0Header` exists and no path emits it). The brief forbids changing the chip, so
`port0 joystick` does what §3.7's selector can do without it: the mouse is displaced (no counts, no
capture) and the pad's switches are counted `ignored` rather than reported on the wrong port. A `$FE` path
is a chip ticket; `design/host-layer.md` §6 says so where the next reader will look.

### 4.6 Two smaller ones
`post-ack` gained `acted` and `ignored` beside `accepted`, because "the seam took it" and "the machine
saw it" are different claims and H4's row (13, untouched) counts the first. And the page's `applyCommand`
was **referenced but never defined** by `#231` — every successful command threw a `ReferenceError` in the
browser. It is now real, and the two socket selectors are what it mirrors.

## 5. What this leaves for V2

**The next ticket is `#233` (sound), and its brief is already on `main`** — `docs/handoffs/the-st-233-sound-v1.md`,
landed by the session that took the ticket (`a0ee474`, PR #248, read off `84a59ab`). It is not this record's
author's: a second brief was started here the same morning and dropped when that one was found, which is the
one-authority rule `the-st-handoffs` carries (`ls -lt docs/handoffs/*.md` and `git log origin/main -3` before
writing a successor's brief — the newest handoff can be someone else's, written minutes after yours).
`#239` (the `/RESET` host driver) landed in #247 while that was happening, so `reset` is warm. `#234` (disks)
is the last build slice; `#235` (M1) follows both.

- **A key with no character has no path through this seam.** Arrows, F-keys, Help/Undo and the four
  modifiers are positions on the machine (ADR 0017 §3.3's third policy) and the page sends no position;
  the resolver's position rule exists and is unused. One field in `post` and the page's `event.code` table
  would close it.
- **The keypad's eighteen positions are drawn but not distinguished**: the table now carries `block`, and
  the page has the value; a second row of sixteen keys is the panel's, not the data's.
- **Pointer lock, not capture-by-enter**: the display area holds the relative motion only while the pointer
  is inside it, so a fast flick at the border stops. `requestPointerLock` is one call and a permission.
- **The pad's second fire button** and the `$FE` path are both chip work.
