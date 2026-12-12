# #232 — the keyboard, the pointer and the ports

The second slice of the host layer's build (map [#217](https://github.com/laurentprudhon/the-st/issues/217)),
after [#231](https://github.com/laurentprudhon/the-st/issues/231). It turns the page's `post` into the machine's
input: a character becomes the make and break its image's table asks for, the pointer's motion becomes counts at
§5's per-mode scale with the fraction carried, the two port selectors displace the mouse, and losing focus leaves
no key down.

**Readings in this file were taken on `f5f6b17`** (the tip #231 left, 2026-12-11, this WSL host, Debug in a fresh
worktree). Read the sha from `git log --oneline -1` rather than from this line: the brief lands in the commit
after it. Already in the tree: the whole of #231 — `MachineHost`, `FrameMailbox`, `FrameWire`, `ScreenGeometry`,
`Seam/`, `src/TheST.Host`, `ui/` — and the five host rows in `scripts/validate.sh`.

**Next ticket.** This one. The small alternative is #233 (sound) or #234 (disks); #235 (M1) is last. **The owner
picks**; take #232 unless he names another.

## §0 — the one thing first

```bash
git -C /opt/data/the-st worktree add -b 232-input /opt/data/the-st-wt-232 origin/main
cd /opt/data/the-st-wt-232
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                 # the vendor tree is fetched, not tracked
cp -a /opt/data/the-st/roms/. roms/               # the boot image is not in a fresh worktree

export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug -v q              # 0 errors (warnings are errors)
dotnet build TheST.sln -c Release -v q            # 0 errors (the gate runs the Release apphost)

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh                      # layers PASS — 16 ok
$H check-view                                     # view PASS — 90 ok        (must not move)
$H check-input-view                               # input-view PASS — 45 ok  (must not move)
$H check-resolver                                 # resolver PASS — 78 ok     (the table's own rows)
$H check-seam                                     # seam PASS — 13 ok        (H4, the seam this ticket extends)
$H check-controllers                              # controllers PASS — 61 ok  (the chip this ticket drives)
```

If `check-layers` is not 16 ok, or the four harness rows are not 90 / 45 / 78 / 13 / 61, stop: the numbers belong
to `f5f6b17` and the tree in front of you is a different machine.

## §1 — what the tree hands you (`f5f6b17`)

| the ticket's clause | the tree today |
|---|---|
| `post` exists and is accepted | `SeamSession.Post` counts the events and answers `post-ack` (`Seam/SeamSession.cs`); nothing reaches the machine yet. The event shape is `SeamEvent(kind, character, block, at, button)` and the page's `post` handler is absent — `ui/main.js` has no `keydown`, no pointer capture, no joystick |
| the character → bytes path | `Input/KeyResolver.cs` — `Resolve(KeyStroke, Span<KeyTarget>)` (≤ 3 targets), `Press` (≤ 6 bytes: a Shift make plus the make), `Release` (≤ 2), `ReleaseAll` (one byte a held key plus the Shift's own break); `KeyStroke(Character, Block, Position, Held)`; 22 layouts from `research/keyboard-layouts.json`, `check-resolver`'s 78 rows |
| the machine's own input seam | `Chips/Controllers.cs` — `Press(byte make, long instant)` / `Release(byte make, long instant)` close and open a **matrix cell** (a make code the table does not carry is counted in `UnknownKeys` and dropped); `Scancode(int cell)` maps a cell to its make code; `CellOf(make, out cell)`. Instants are clamped to the machine's own drained time (`Math.Max(instant, Engine.MachineTime)`) |
| the pointer | `Controllers.Move(int dx, int dy, bool left, bool right, long instant)` — counts, `dy` growing downward (ADR 0017 §3.4), spent one state a column by the scan; `Pending(axis)` is what the scan still owes; `CountsSpent`/`LostCounts` are reported |
| the stick | `Controllers.Stick(up, down, left, right, trigger, instant)` — port 1's five levels; `StickEvents` counted |
| the host's reach into the machine | `MachineHost.Machine` is `internal` (`Host/MachineHost.cs`), so `Seam/` can call `Host.Machine.Controllers.Press(...)` at `MachineTime` without a shell seeing a `TheST.Machine` type — the reason `check-layers.sh`'s "the Host never names a Machine type" still passes |
| the pointer's scale inputs | `ScreenWindow` gives `Zoom` and `RowRepeat` (`Host/ScreenGeometry.cs`); **the mode is missing** — `FrameSnapshot.Raster` collapses low and medium into `Colour`, and `Video.Raster` answers only `(shifter[$FF8260] & 3) == 2` (`Chips/Video.cs:225`). §5's table wants low `2Z × 2Z`, medium `Z × 2Z`, mono `Z × Z` — so the low/medium bit has no host-side reader today (see §2.1) |
| the ports | `CommandSet` refuses `port0`/`port1` with `#232 owns the pointer and the sticks' ports`; the page's two selectors are `disabled` in `ui/index.html` |
| the keyboard table | `ProjectionSource.Keyboard` (a `KeyResolver` the shell builds from `--layouts`) and the `keyboard-table` projection: one row per printable character (95 rows for the UK image) with `position`, `shift`, `source`; the page draws them as keys. The ticket's own question — *how the columns group* — is still open (see §2.6) |
| the witness for a typed character | `boot --type TEXT` and G9 (`validate.sh`): four boots, TOS's own ring `_ikbdiorec` read back, the UK and French images resolving the same characters at their own positions, and two identical runs plus a perturbed one. That is the end-to-end witness this ticket's `post` path must reproduce |
| the rows | `check-input-view` 45 and `check-controllers` 61 are the chip's and the views'; neither is this ticket's to change |

## §2 — the asks, in the order to take them, each with its witness

1. **The mode, first, because the pointer's scale needs it.** The smallest honest reader: a `mode` string
   (`low` / `medium` / `mono`) in the `screen-geometry` and `status` projections, derived from the Shifter's
   register through one accessor the Emulator may call (`Video` exposes `Raster` only today). Do **not** put the
   low/medium bit into `FrameSnapshot.Raster`: the raster is genuinely two values, and ADR 0012's seam is not this
   ticket's to widen. *Witness*: a row in `check-geometry` (or `check-seam`, whichever owns the projection) that
   sets `$FF8260` to 0, 1 and 2 through the bus and asserts `low` / `medium` / `mono` — and that the scale table
   it feeds is `2Z × 2Z`, `Z × 2Z`, `Z × Z`.
2. **The characters.** `SeamSession.Post` stops counting and starts acting: `key-down` and `key-up` carry a
   character, a block and a held-mask; the session holds one `KeyResolver` per loaded image (the shell already
   builds it), calls `Press`/`Release` and passes each resulting make byte to `Controllers.Press`/`Release` at the
   machine's instant — the *make code*, never the cell position, because that is what the chip's seam takes.
   *Witness*: a new harness row, propose **`check-input-post`**, which boots EmuTOS, posts `abc` as three
   `key-down`/`key-up` pairs through `SeamSession.Receive`, and reads TOS's own ring `_ikbdiorec` back — the same
   three positions G9 reads for the `--type` boot. A second row asserts the `UnknownKeys` count stays 0 and
   `PressedCells` returns to 0 when every key has been released.
3. **The pointer.** Capture on entering the display area, release on leaving (§6): the page reports motion in
   host pixels, the session divides by the mode's scale (`counts += Δhost / scale`, per axis, the fraction
   carried in the session — ADR 0017 §3.4 amended) and calls `Controllers.Move` with the two button levels.
   *Witness*: a `check-input-post` leg that posts 100 host pixels at Z 1 low res and asserts the counts the scan
   spends (`CountsSpent` rises by 50 a axis and 50 a axis), and the same motion at Z 2 giving 25; plus the
   fraction: four 3-pixel moves at scale 2 produce 6 counts, not 4 or 8.
4. **The ports.** `port0` = mouse or one joystick, `port1` = nothing or one joystick (§6, ADR 0017 §3.7 amended);
   the two commands stop refusing, and a stick on port 0 displaces the mouse for the pointer's purpose only
   (`Controllers.Stick` is port 1's seam today — say in the ticket which port `Stick`'s five levels belong to,
   because the chip's method predates the two selectors). *Witness*: a row posting the stick's levels and reading
   the chip's own `StickEvents` and the record the scan builds (`check-controllers`' pattern).
5. **Losing focus sends a break.** `KeyResolver.ReleaseAll` already answers one byte a held key plus the Shift's
   break; the page sends `blur` and the session posts those bytes. *Witness*: the row asserts `PressedCells` is 0
   after a focus loss with three keys down.
6. **The keyboard table's columns — the ticket's own question, settled here.** ADR 0017 §3.1 makes the mapping the
   image's: the columns are the *positions* the image's table names, and the pairs that are one direct mapping
   are the ones whose two columns carry the same make code in the image's table (`KeyboardLayout.CodeAt`), the
   alternatives being the ones the resolver reaches through a Shift wrapper (`NeedsShift`). Decide it from
   `research/keyboard-layouts.json` with a row that counts them, and write the answer into
   `design/input-path.md` §6's keyboard paragraph — a hard-coded pair list is the thing the ADR forbids.
   *Witness*: the row's counts, in the ticket's resolution comment, and the page's table drawn from them.

## §3 — the bar

- `scripts/validate.sh` green, with `check-input-post` added as a row.
- `check-input-view` 45 and `check-controllers` 61 **unmoved**: this ticket feeds the chip, it does not change it.
  If either moves, a shape was touched that the ticket did not ask for.
- **The folds move, and that is this ticket's bless ask**: a posted character puts bytes on the keyboard wire, so
  `run.digest`/`run.stream` move exactly as `--type` moves them. Quote G9's three-way comparison (two identical
  typed boots, one perturbed, the French image's own positions) and ask the owner for the bless with both trees'
  pairs; the PR that moves them never edits `EXPECT_DIGEST`/`EXPECT_STREAM`.
- Release compiles, and the page has no framework and no build step (ADR 0020 §2's falsifier).

## §4 — traps

1. **`Controllers.Press` takes a make code, not a position.** The resolver answers a matrix position (0–127, 95 of
   them named); `Controllers.Scancode(position)` is the join, and a position whose cell carries no make is counted
   in `UnknownKeys` and dropped silently — assert the count.
2. **The Shift wrapper is the resolver's, not the page's.** `Press` may return two bytes (a Shift make, then the
   key's) and `Release` one or two; a session that posts the character's own byte only loses every shifted key,
   and a page that sends Shift as its own key event double-wraps.
3. **The instant is the machine's.** Every `Controllers` seam clamps to `Engine.MachineTime`; a session that
   stamps the page's `at` (a host clock) gives a record that moves between runs and a G2 red. Post at
   `host.MachineTime`, never at the page's number.
4. **The scan spends the pointer's counts one state a column** — `Move` queues counts, the chip's scan spends
   them; a check that asserts a record's instant must wait for the scan, not for the `Move` (the pattern is
   `check-input-view`'s, which polls the ACIA in column steps).
5. **`dy` grows downward** in `Move` (ADR 0017 §3.4), and the image's `$10` origin is the default. A page that
   sends `screenY` differences unchanged is right only while the pointer starts at the top-left.
6. **The pointer's scale needs the mode, and the mode is not in the snapshot** (§1's last row, §2.1). Deciding
   this by inferring the mode from the picture's content is the fabrication the ticket's first ask exists to
   avoid.
7. **Capture must not be a keyboard trap.** The page's capture ends when the pointer leaves the display area and on
   `Escape`; losing focus sends the break (§2.5) — a capture that also swallows the browser's own shortcuts
   makes the page unusable and is not the ticket's.
8. **A posted key is a record-stream change, so `boot --type`'s pair is not the canonical one.** Do not compare a
   typed run's digest to `EXPECT_DIGEST`; G9's own three-way identity is the witness (see `validate.sh`'s G9
   step), and the bless ask quotes both trees.

## §5 — reading list

- `design/host-layer.md` §2 (the seam), §6 (input, including the keyboard table's shape), §8 (the page's
  regions); §2.1 for the projections' shapes as they landed.
- ADR 0017 §3.1 (a character, not a key), §3.2 (the image's table is read once), §3.4 and its 2026-12-10
  amendment (the per-mode, per-axis scale and the carried fraction), §3.7 and its amendment (the ports, the mouse
  as a device).
- `design/input-path.md` §5.2 (the matrix walk), §6 (the resolver), §7 (the instants).
- `src/TheST.Emulator/Input/KeyResolver.cs`, `KeyboardPositions.cs`, `KeyboardLayouts.cs`;
  `src/TheST.Emulator/Seam/SeamSession.cs`, `Projections.cs`, `Commands.cs`;
  `src/TheST.Machine/Chips/Controllers.cs` (`Press`, `Release`, `Move`, `Stick`, `Sample`);
  `tools/validation-harness/CheckInputView.cs` and `BootCommand.cs` (`--type`, `_ikbdiorec`).

## §6 — done, and what is not

**Done** is the ticket's own gate: a key pressed on the host arrives as the character the image's table expects,
in the layout the host reports; the pointer's motion on the machine matches its motion on screen at the mode's
scale; a joystick on port 0 displaces the mouse and capture stops; losing focus leaves no key down — with
`check-input-post` green and `validate.sh` PASS.
**Not here**: sound (#233), disks (#234), M1 (#235), V2's tabs and step-by-step control, the WASM build, the
reset's host driver (#239).
