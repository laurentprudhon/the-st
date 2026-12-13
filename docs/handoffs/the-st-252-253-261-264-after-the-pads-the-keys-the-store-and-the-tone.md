# The pads, the keys, the store and the tone — what the session landed

**Executed 2026-12-12 on this host, `main` at `2490612`** (the brief's sha; the readings re-taken there and
on the branch). Five slices, four tickets and their prerequisite: `#261`, `#251`, `#264`, `#253`, `#252`.
The gate passes on the branch — `runs/20261212T193402Z`, 1 609 `ok` rows, quoted in the bar below.

## 1. Commits, by slice, and what each was allowed

| commit | what it is | what moved |
|---|---|---|
| `b9cd763` | **#261** the host's pads, by name | `ui/index.html`, `ui/main.js`, `ui/style.css` — the two `<select>`s are rebuilt from `navigator.getGamepads()`, one option per connected device labelled with its own `gamepad.id`; the device a socket holds is absent from the other's list; one line under them says which socket the machine reads |
| `1e70738` | **#251** `keyboard-table` answers `layout` | `Seam/Projections.cs` (one `WriteString`), `CheckInputPost.cs` (one row). The format does not move: `/2` promised the member |
| `5524f24` | **#264** the panel draws the machine's rows | `Input/KeyboardGrid.cs` (new), `WriteGrid` in the projection, `--keyboard-rows` in the shell, `research/keyboard-rows.json` (new), `scripts/check-keyboard-rows.py` (new), the page's `drawKeyboard`, the answer's format `/3`, `design/host-layer.md` §2.1 and `design/input-path.md`, a `validate.sh` row |
| `69cb516` | **#253** the entry keeps its name and its id | `IMediaStore.Refile`, `SpoolStore.Refile`/`Rekey`, the spool's `Open` hanging it on the store, ten rows in `CheckSpool.cs`, `design/host-layer.md` §9 |
| `6bf997b` | **#252** a disk that plays a tone | `scripts/make-tone-disk.py` (new), `ToneChecks.cs` (new, `check-tone`), the `validate.sh` row, `design/sound-path.md` §8.2b |

Each slice is its own commit because each has its own witness: the tickets' `Done` are independent, and
`#251` is `#264`'s prerequisite (its tooltips read the member `#251` writes).

## 2. The witnesses, before and after

| witness | before | after | the tree it was read on |
|---|---|---|---|
| `check-input-post` | **33** `ok` rows | **36** — `layout`, the grid (6 rows / 95 slots / offsets), the four classes | 2490612 → 6bf997b, Debug |
| `check-spool` | **29** `ok` rows | **40** — the picked name kept, the file renamed to its new hash, the same for a re-encoded `.msa`, and a mount-and-eject leaving the file byte-identical | 2490612 → 6bf997b, Debug |
| `check-tone` | *(no row existed; nothing in the tree made a sound)* | **13** — the `$1234` door, TOS's read at frame 312 and its jump at 313, the chip's registers, and the block's square wave at **284.00 entries a toggle (440.14 Hz)**, peak 6 845 | 6bf997b, Debug |
| `check-keyboard-rows` | *(no row)* | **16** — 95 slots in six rows, the image's 78 printing positions each exactly once, no slot orphaned, the eighteen keypad keys where the matrix puts them | 6bf997b, `python3` |
| `check-audio` | 22 | **22**, unmoved | both |
| `check-controllers` (Debug) | 64 | **64**, unmoved — the brief's "61" is a filing-day count | both |
| the page (M1's region) | one wrapped line of spans, every tooltip `— undefined` | **95 keys in six rows** at their own offsets and widths, the ST's legend in white, the host's key in grey; the tooltip carries the image's layout id | the shell at `6bf997b`, booted in a browser |

**The sharpest proof of the session is `#253`'s**, because it is the one that shows the defect and its
removal in the same tree: with the single line that hangs `Refile` on the store **ablated**, four rows go
red (`spool FAIL — 4 assertion(s)`) — the listing answers a hash where the user's name was, and the file's
name is not the hash of its bytes; restored, all four are green. `#252`'s is the second: with the sector's
checksum left invalid, TOS skips the sector and the row says so (`R7 still $C0 after 1200 frames`), which
is the trap the brief's §4.8 names — a tone row against a sector TOS skips would grade an idle machine.

**`#264`'s second conclusion, measured rather than asserted:** the same 95 slots drew AZERTY legends with
`etos256fr.img` booted (`<` on the ISO key, `a`/`q` swapped, the keypad unchanged), and
`check-keyboard-rows --image` passes against `etos256fr`, `de`, `se` and `cz` — one grid, every language.

## 3. What the session found beside the tickets

- **`#291` filed** (the session's one machine-side finding): this machine is a 1040 STE and its EmuTOS
  takes it for a **Falcon**. `detect_dmasound` probes `$FF8941` (`gpx_data_port`), the SCU answers a read
  there where a real machine faults, so `has_microwire = 0` and `lmc1992_init` never runs — the LMC1992
  stays at −80 dB and **the mix is silent for ever, whatever a guest programs**. Measured: `lmcVol=0
  lmcIn=0 passes=False gain0=0` while the guest's PSG was at `R7=$3E` with 1 565 390 toggles. The fix is a
  decode decision whose record stream moves, so it is its own ticket and needs the owner's bless; the tone
  disk's guest opens the LMC by hand in the meantime (six Microwire writes), which is the crutch `#291`
  retires.
- **The ticket's own photo decode was wrong twice, and the grid file says so**: the cursor keys are not on
  the keypad's `2 4 6 8` (they are `$48` `$4B` `$50` `$4D`, with `Insert`/`Clr Home` beside them), and the
  reference image's *shifted* column **prints** at those positions — the keypad's digits, the ST's way of
  typing a digit from the cursor cluster. Only the ten function keys, `Help`, `Undo` and the five
  modifiers print nothing. The panel draws the machine: the up arrow shows `↑` with a small `8`.
- **`#279`, `#269`, `#278`, `#254` are closed by siblings**, so the brief's "after this file" list is
  stale — the frontier is the page/disk queue (see §6).
- **The 1 088-sample ring, the 250 kHz block and the tone all agree**: `check-audio`'s 22 rows never moved,
  which is what says the tone's row grades the machine and not a rebuild of the ring.

## 4. Traps that were real

1. **The tone's arithmetic is the model's clock.** `N = 125 000 / 440 = 284`, not the ticket's `$8A2`
   (2 210 = 56.6 Hz, two octaves and a fifth low). The block's entries are 250 kHz *steps*, and the tone
   counter steps once per entry — so a toggle is **284 entries**, not 568; 568 is the full period.
2. **A boot sector TOS does not jump into is silent for the wrong reason**, and the door is the checksum.
   `_proc_lives`-style instruments cannot see it; the row reads the sector's own bytes and then looks for
   TOS's boot buffer (`_dskbufp`, `$4C6`) to prove the read happened.
3. **The Microwire's registers are at `$FF8922`/`$FF8924`, not `$FF8822`.** The first guest wrote the
   second (a typo in the address bytes) and the SCU routed it to the PSG's page, where it wrote nothing:
   the row's parse *and* the generator agreed, so the row was green on a program that did nothing. Two
   lessons: a parser written beside a generator can share its bug, and `mwTransfers=0` was the only honest
   signal.
4. **A Microwire write abandons the one before it.** The latch is at +352 ticks and a second write inside
   the shift resets the word, so six commands back to back land only the last. Each needs its own wait —
   the guest's `DBRA` loop — which is exactly what TOS does by polling the data register.
5. **A 1u key with a longer word expands the flex row.** `flex: 0 0 auto` with a `width` still honours
   `min-width: auto`, so `Delete` on a 26 px key pushed the whole keyboard off the page; `min-width: 0` and
   a smaller face for named keys is the fix.
6. **This toolchain mangles `$"{value:02X}"`** — it prints the value with no format and appends the
   specifier's tail (`$46604X` for `$1234`). Every hex in the new rows is `ToString("X2")`/`("X4")`; a
   record that quotes a formatted hex should be read with this in mind.
7. **`grep -c` exits 1 when it counts zero**, so a build chained to a check with `&&` through it skips the
   check. It cost a 3-minute run here; the skill says so and it still bites.
8. **A G8 red can be the session's own leftover process.** The first gate read **7.31 ms** against the
   7.00 budget with the same `37648.3 pops a frame`; a `TheST.Host` left running at 100 % CPU from the
   page's French-image check was the load. Killed, the same commit reads **6.73 ms** (desktop 6.19). Both
   series are in the record: the workload never moved, the host did.

## 5. The bar as it now stands

- **gate `scripts/validate.sh` PASS** — `runs/20261212T193402Z`, 1 609 `ok` rows, both builds clean,
  G8 **6.73 ms** a frame of 20.03 (budget 7.00, 6.19 on the desktop), `n` 1 179, **37 648.3 pops a frame**
  (2.49 a bus cycle). An earlier run of the same commit, `runs/20261212T191641Z`, read **7.31 ms** with a
  leftover host process on the box; the pops figure is identical in both, which is what says the workload
  did not move.
- **the three checks of the brief's §0, unmoved except where a ticket moved them**: `check-spool` 29 → 40,
  `check-audio` **22** unmoved, `check-controllers` **64** in Debug unmoved.
- **no fold moves.** The five commits touch no file under `src/TheST.Machine` (`git diff --stat
  2490612..6bf997b -- src/TheST.Machine` is empty — the last code commit, so the number cannot go stale when
  a sibling lands; the *merge* brings `CpuActivity.cs` from the sibling's `#278`/`#254`, which is theirs),
  so the pairs, the corpus and the desktop frame are the blessed ones:
  `EXPECT_DIGEST=a92b5f47…`, `EXPECT_STREAM=53ce4ce5…`, desktop 789 — read green in the gate's boot row
  (`reached the desktop at 789`).
- **the new rows**: `tone` 13, `keyboard-rows` 16, `input-post` 36, `spool` 40.

## 6. What is next

The frontier file is `docs/handoffs/the-st-278-254-the-halted-mono-guest.md` — rewritten by its own closing
session, whose last line queues "the page/disk queue `#269` `#268` `#267` `#266`". Of that queue **`#269` is
closed**; what is left is:

1. **`#268`** (the STE's three LEDs, on the page) and **`#267`** (the upload's size bound refuses a real
   Pasti `.stx`): both takeable, both page/store work.
2. **`#266`** (a disk inserted after boot still reads as empty from the desktop) is **blocked by `#290`**
   (the boot cannot insert a disk mid-run — no `--insert-at`), which is the instrument it needs.
3. **`#283`** (B7's corner at `SKEW ≠ 0`) whenever a demo or game draws through `NFSR` with a skew — it is
   not a sitting until that artifact exists.
4. **`#291`** is the session's own new ticket and it is **a bless ask**, not a page ticket: the STE's
   identity and the LMC. It should be taken by a session that can spend the owner's attention on a pair
   that will move.
