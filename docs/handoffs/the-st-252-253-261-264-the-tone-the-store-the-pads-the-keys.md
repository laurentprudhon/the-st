# `#261` `#264` `#253` `#252` — the pads, the keys, the store and the tone

**Briefed 2026-12-12 by the session that closed `#262` and briefed `#266–#269` and `#278`/`#254`, on
`main` at `f3f9c14`** (this host, Release build; the readings re-taken there). Four tickets from the
owner's second look, in the order they are cheapest to take. One of them (`#252`) is an **instrument**
ticket — the witness M1's sound row does not have — and it is the only one that needs a new file rather
than a member, a table or a row.

`#251` (**open**, "the `layout` member is dropped whenever a table is loaded") is not one of the four,
but `#264`'s tooltips cannot read right until it lands: it is three lines in the projection and it is
A2's first slice.

## 0. First, before anything else

```bash
cd /opt/data/the-st && git fetch && \
  git worktree add -b 252-264-pages /opt/data/the-st-wt/252-264-pages origin/main && \
  cd /opt/data/the-st-wt/252-264-pages && \
  cp -a /opt/data/the-st/roms/. roms/ && \
  export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
         DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 && \
  mkdir -p /opt/data/cache/scratch-252-264 && \
  dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release && \
  H=tools/validation-harness/bin/Release/net11.0/validation-harness && \
  $H check-spool && $H check-audio && \
  tools/validation-harness/bin/Debug/net11.0/validation-harness check-controllers
```

Three readings, with what they say on `f3f9c14` — all PASS, and they are the baselines to keep:

```
check-spool        spool PASS — an upload is named by its content, the two verbs mount it, and the write-back lands in the spool
check-audio        audio PASS — 1 088 samples a ring, silence for a starved quantum, the PCM beside the picture, the gain applied once, and 3 000 frames without drift
check-controllers  controllers PASS        (Debug only: 61 `ok` rows; the Release binary answers "the check drives chips through the engine — Debug only")
```

**The corpus symlinks and the microcode fetch are not needed** (no listing walk, no decode). `roms/` is
needed for A4's boot and is not in a fresh worktree. `check-spool` writes fixtures under
`Path.GetTempPath()`, so give the gate its own `TMPDIR` (`mkdir -p` it first).

## 1. What the tree hands you, per ticket

### `#261` — the host's pads: the page half, and half of that already landed

| the body says | the tree today |
|---|---|
| two `<select>`s carry fixed options `mouse` / `none` / `joystick` | yes: `ui/index.html:33–38`, exactly those three strings, port 1 without `mouse` |
| nothing asks the browser for its gamepads | yes: `git grep -n 'getGamepads\|gamepadconnected' ui/` answers nothing |
| `#port-pad` repeats the state as a sentence | **already gone**, with the reason written beside it: `ui/main.js:215` — *"the `pad unplugged` sentence is gone: the two selects are the whole truth — #261 owns the host's pads"* |
| one pad at a time is the page's rule to draw | **the seam already holds the rule**: `Commands.cs:84`'s `Pad` answers one index, and `:302–318` clears the other port's joystick whenever one is set to `joystick`. The page's list must be drawn from the same rule, or it will offer a choice the seam silently reverses |
| the chip has one stick path and it is port 1's | yes: `Stick()` (`Controllers.cs:520`) queues port 1's four switches and trigger; `Stick0Header = 0xFE` is declared at `:129` and **nothing emits it** (`git grep` finds the constant and no use) |
| `ADR 0017 §3.7` promises the socket is the user's choice | yes, and it promises more than the chip does: *"What crosses, whichever socket it is in: the d-pad or stick's four directions become the port's four switch lines"* (`docs/adr/0017-*.md:234–248`) |

So the residue is: `navigator.getGamepads()` plus the two events, one option per **connected** device
labelled with `gamepad.id` (trimmed), and the "chosen elsewhere ⇒ absent here" rule — with the
`$FE`-or-say-so decision left where the ticket puts it (the owner's).

### `#264` — the keyboard panel: the study is done, the table and the panel are not

| the body says | the tree today |
|---|---|
| one wrapping line of `<span class="key">`, one per position | yes: `ui/main.js:259–292`, `answer.value.rows` mapped into spans; the line breaks are the browser's |
| the table carries `position`, `block`, and the two characters — no row | yes: `Projections.cs:325–375` writes `format`, `positions`/`pairs`/`singles`/`alternatives`, and `rows[]` of `position`, `block` (`main`/`keypad`), `plain`, `shift` |
| the `layout` name is missing (**#251**) | yes: `layout` is written **only** in the no-table branch (`Projections.cs:331`); with a table loaded the answer has no such member and the tooltip reads `— undefined` (`ui/main.js:277` reads `answer.value.layout`). The fix is one write from `resolver.Layout.Id` (`KeyboardLayouts.cs:291`, with `Family` beside it) |
| "a size that is readable at 2560 × 1600 (see the scale ticket)" | **already landed**: `#259` is closed, and the page's `ui-scale` select carries 100–200 % (`ui/index.html:44–47`) |
| the study's own conclusions | the ticket's **comment** carries them: the photo's rows (1040ST: `Esc F1…F10 Help Undo`; the number row; QWERTY; home; bottom; the keypad with the arrows *on* it), and the two conclusions — the visual rows **cannot** come from the position order (the keypad's run is column-major and the modifiers, function keys and arrows print nothing), and the physical grid is **one for every language** (the 18 images move legends, not slots) |

What exists for the table: `research/keyboard-layouts.json` (a 128-byte table per image) and
`research/keyboard-layouts.md`, derived by `scripts/derive-keyboard-layouts.py`. What does **not** exist:
any physical table (rows × slots × widths × class) — this ticket's first artefact.

### `#253` — the store: the cause is in the sidecar's key, and no row grades it

| the body says | the tree today |
|---|---|
| the sidecar is keyed by id and the id is recomputed from the bytes | yes: `_names` is `Dictionary<string,string>` keyed by id (`SpoolStore.cs:66`), `RecordName(id, name)` at `:462`, and `Refresh()` at `:94` re-hashes every file |
| after a write the entry loses its name | yes: `DisplayName(held.Id, name)` (`:143`) finds nothing under the new id and falls back to the file's leaf |
| an `.msa` is re-encoded whole on `Flush` | yes: `MediaStore.cs:174` and `:219` — *"An RLE stream has no site to patch"* |
| the check must be a row | **no row exists.** `check-stores`/`StoreChecks.cs` is the **RAM** (banks, rows, columns, the span) — not the spool. The spool's check is `check-spool`/`CheckSpool.cs`, and it has no write-back row at all |

### `#252` — the tone: the instrument, and one arithmetic correction

| the body says | the tree today |
|---|---|
| the PSG is modelled, `check-audio` grades it headless | yes; `check-audio` prints **22 `ok` rows** on this tree, not the body's 112 — re-derive the count before quoting either |
| nothing in the tree makes a sound | yes: the machine has no click, and `scripts/make-tos-disk.py` says so in its own docstring: *"**Not a boot-sector program.** The Atari boot checksum (the 256 big-endian words summing to $1234) is left invalid, so TOS skips the code and goes on to mount the volume"* |
| a boot sector that programs the PSG and spins | that is the whole ask, and the door is the checksum: a sector whose 256 words sum to `$1234` **is** jumped into |
| "A4, 440 Hz: the tone's period is then `$8A2` ticks at 250 kHz" | **the arithmetic is wrong.** The PSG's clock in this model is 2 MHz, not 250 kHz (`Sound.cs:11`, `design/sound-path.md:190–193`), and its tone counter divides by 16 — 125 kHz. So 440 Hz needs `N = 125000 / 440 = 284` (`$011C`), which gives 440.1 Hz; `$8A2` = 2210 would be 56.6 Hz, two octaves and a fifth low |
| `make-spect512.py` is the shape to sit beside | yes: a `scripts/` generator that writes its own `bitmap.bin`, `palette.txt` and `expected.ppm` and keeps the source out of the tree — the precedent for a reproducible oracle |

## 2. The asks, in the order to take them

### A1 — `#261`, the pads by name (a short sitting, page only)

1. `navigator.getGamepads()` once at start, then `gamepadconnected` / `gamepaddisconnected`; keep the
   connected map, and re-read it on either event (a pad's `id` is stable; its index is not).
2. Each `<select>` is rebuilt on every change: `mouse` (port 0 only), `none`, then one option per
   connected device with `value="joystick"` and the label the device's own `gamepad.id`, trimmed of the
   `(Vendor: … Product: …)` tail. **The value stays the verb's vocabulary** (`Commands.cs:285–300`'s three
   strings) — the device is the label, never the wire's word.
3. A device chosen for one port is absent (not just disabled) from the other's list, and the rule is the
   seam's own: `Pad` answers one index (`Commands.cs:84`).
4. The owner's `$FE` decision: either the page says only port 1 acts (one line under the selects, in the
   command bar's own voice), or `Controllers` grows a `$FE` record — the second is a machine ticket and
   **not this one**. Say in the PR which reading was taken.

**Witness:** the page's own state — with two pads connected the two lists never share a device; plugging
and unplugging changes the list without a reload; and the wire still carries `port0: joystick`. Headless,
`check-controllers` (Debug, 61 rows) must not move: it is the machine's bar, and this slice does not
touch it.

### A2 — `#251` then `#264`, the panel (one sitting)

1. **`#251` first, its own commit:** write `layout` from `resolver.Layout.Id` in the loaded branch of
   `KeyboardJson()` (and keep `layout: null` for the empty answer). The witness is `check-input-post`'s own
   row 7 (`CheckInputPost.cs:500–530`), which already asks the projection for the table and counts its
   columns — assert the member there beside the counts, and the tooltip's `— undefined` becomes the image's id.
2. **The physical table** — `research/keyboard-rows.json` (or a `.md` beside `keyboard-layouts.md`):
   one entry per visual row, slots in reading order, each with `position`, a width in key units (1, 1.5,
   and the space bar) and a class (`legend`, `modifier`, `keypad`, `chrome`). The ticket's comment has the
   rows; the positions are `keyboard-layouts.json`'s own.
3. **A script check for the table** — `scripts/check-keyboard-rows.py` (or a row in the existing
   `comments-inventory.py`-style tooling): every position that prints a character in the *reference*
   image's table appears **exactly once**, every slot's position exists in the 128-column table, and no
   row is empty. A table that drops a position is the panel silently losing a key.
4. **The page draws the rows:** one flex row per physical row, the ST's legend in white and the host key
   that produces it in grey below (`event.code` → the browser's own label, from the same keydown the page
   already posts), widths from the table, the panel's size from the page's one scale (`#259`, landed).

**Witness:** the script check above; the page's tooltips carrying the layout instead of `undefined`; and
`check-input-post` + `check-seam` unmoved. The rows are graded by the table's check, the panel by the
owner's eyes (M1 is his row — do not claim a headless page check that does not exist).

### A3 — `#253`, the entry that loses its name (half a sitting)

Take the ticket's first route, because it keeps the store's one invariant: **after `Flush` the file is
renamed to the hash of what it now holds, and the sidecar is re-keyed to the same id** —
`RecordName(newId, displayName)` plus the file move, in the same place the flush already lands. The
second route (key the sidecar by path) is the ticket's alternative and it weakens the content-address;
do not take both.

**Witness, in `CheckSpool.cs`** (not `StoreChecks.cs` — that file is the RAM):

- spool an `.msa`, mount it, write one sector through the media, sync, flush, re-list: the display name is
  unchanged **and** `entries[0].id` equals the sha256 of the file now on disk;
- beside it the negative: a mount and eject with no write leaves the file byte-identical and the id where
  it was (the ticket measured `diskA.st` doing exactly that).

### A4 — `#252`, a disk that plays a tone (the sitting's real work)

1. **`scripts/make-tone-disk.py`**, beside `make-tos-disk.py` and modelled on `make-spect512.py`'s shape:
   a single-sided boot sector whose 256 words sum to `$1234`, whose code programs the PSG and spins. The
   PSG's registers are the YM2149's own: tone A fine/coarse (`R0`/`R1`) = `$1C`/`$01` for 440.1 Hz at
   125 kHz, the mixer (`R7`) with tone A enabled and noise off, and volume (`R8`) = `$0F`. Written through
   `$FF8800` (select) / `$FF8802` (data). The checksum fixup goes in the last word and the script says so.
2. **The image is reproducible byte for byte** and its `.ppm`-equivalent expectation is a *headless* row:
   what the PSG's output must be (a square wave at 440.1 Hz with the period's own sample count), so a
   session can grade pitch without ears.
3. **The acceptance in numbers**, as the ticket asks: the page's frame recorder sees `peak > 0` on every
   frame for a minute, the slider at 0 gives `peak 0` with no click, and the underruns stop once warm —
   the recorder's protocol is `the-st-host-layer`'s `references/page-audio-and-witness.md`.

**Witness:** a new `check-audio` row (or a `check-tone` beside it) that reads the boot's PCM for the
period, plus the page's recorder for the live half. **A tone's `peak > 0` is not a tone in pitch** — a DC
offset passes that test, so the row must read the period, not the amplitude alone.

## 3. The bar to reproduce

- **The gate**, from a clean committed tree with its own `TMPDIR`:
  `TMPDIR=/opt/data/cache/scratch-252-264 bash scripts/validate.sh` → PASS; quote the stamp's real
  directory and its counts, and the blessed pair (`EXPECT_DIGEST=a92b5f47…`, `EXPECT_STREAM=53ce4ce5…`,
  desktop 789).
- **The three checks of §0** re-taken and unmoved: `check-spool`, `check-audio` (22 rows), and
  `check-controllers` in **Debug** (61 rows — the Release binary refuses the check by design).
- **No fold moves in any of the four.** A1, A2 and A4's page half never touch the machine; A3's fix is the
  spool; A4's *disk* changes nothing in the machine. A moved digest is a signal that something reached
  into `src/TheST.Machine` that should not have. If A4 lands a machine-side row, say so and measure.
- **A2's `#251` slice** moves no count: the projection gains a member, the tables keep their counts.

## 4. Traps

1. **`check-stores` is the RAM, not the spool.** `StoreChecks.cs` grades banks/rows/columns and the host's
   span; the spool's check is `check-spool` (`CheckSpool.cs`). A3's row goes in the second file, and a
   session that adds it to the first grades the wrong chip.
2. **The body's counts are filing-day counts.** `check-audio` prints 22 `ok` rows on this tree, not 112 —
   and `check-controllers` is Debug-only, so the Release binary's refusal is not a red row.
3. **The tone's arithmetic is the model's own clock.** 2 MHz ÷ 16 = 125 kHz (`Sound.cs:11`,
   `design/sound-path.md:190–193`); A4 at 440 Hz is `N = 284` (`$011C`), not `$8A2`. A row written from the
   ticket's number would grade a 56.6 Hz tone as correct.
4. **The option's `value` is the verb's word, the label is the device's name.** `Commands.cs:285–300`
   accepts exactly `mouse` / `joystick` / `none`; sending a device id as the value gets a refusal that
   reads like a page bug.
5. **The page must not draw a list the seam will reverse.** `Commands.cs:302–318` already clears the other
   port's joystick; a page that offers the same device twice is offering a choice the seam silently undoes.
6. **`#264`'s rows cannot be derived from the projection.** The positioned keys exclude the function row,
   `Help`, `Undo`, `Insert`, `Clr Home`, the arrows and the modifiers (they print nothing), and the
   keypad's run is column-major — the ticket's own comment proves both. The physical table is the source of
   rows; the projection is the source of legends.
7. **`#251` is a projection fix, not a page fix.** The tooltip's `— undefined` is `layout` missing from the
   answer; do not paper over it with a fallback string in `ui/main.js`.
8. **A boot sector TOS does not jump into is silent for the wrong reason.** The checksum is the door
   (`make-tos-disk.py`'s docstring is the counter-example, deliberately invalid); a tone "row" that boots a
   sector TOS skips grades an idle machine and reads `peak 0` honestly.
9. **`make-spect512.py` is the shape to copy, and the fixture must stay out of the tree**: reproducible,
   self-checking, generated under `runs/`, never committed (the real images belong to whoever drew them).
10. **The panel's size is `#259`'s, and `#259` is closed.** Do not add a second scale control: `ui-scale`
    (`ui/index.html:44–47`) is the page's one, and `#264`'s "a size you can read" is already answered by it
    — what is left is the *layout*, not the zoom.

## 5. Reading list

- `#261`'s body beside `ui/index.html:33–38`, `ui/main.js:215` (the sentence already removed),
  `Commands.cs:78–95` and `:290–318` (the verbs and the one-pad rule), `Controllers.cs:129` (`$FE`),
  `:520` (`Stick`), and `docs/adr/0017-*.md` §3.7 (`:234–248`).
- `#264`'s body **and its comment** (the photo decode, the two conclusions, the row table) beside
  `Projections.cs:325–375` (the keyboard answer), `KeyboardLayouts.cs:262–300` (`Id`, `Family`, the
  columns), `ui/main.js:256–292` (the panel), `research/keyboard-layouts.md` and
  `scripts/derive-keyboard-layouts.py`.
- `#251`'s body (one member, one branch) — land it first.
- `#253`'s body beside `SpoolStore.cs:61–230` (the bound, `Refresh`, `DisplayName`, `RecordName`),
  `MediaStore.cs:174`/`:219` (the RLE re-encode) and `CheckSpool.cs`'s own row list.
- `#252`'s body beside `scripts/make-tos-disk.py` (its docstring's "Not a boot-sector program"),
  `scripts/make-spect512.py` (the shape), `Sound.cs:11` and `design/sound-path.md` §4–§7 (the 2 MHz clock,
  the divider), and `the-st-host-layer`'s `references/page-audio-and-witness.md` (the recorder's protocol).
- `design/host-layer.md` §9 (the spool's content-address, which A3 keeps) and §2.1 (the `keyboard-table`
  contract, which `#251` completes).

**After this file:** `#279` (the mono frame cell), `#269`'s close, then `#278`/`#254`'s search —
`docs/handoffs/the-st-278-254-the-halted-mono-guest.md` — and `#283` whenever a demo draws through
`NFSR` with `SKEW ≠ 0`.