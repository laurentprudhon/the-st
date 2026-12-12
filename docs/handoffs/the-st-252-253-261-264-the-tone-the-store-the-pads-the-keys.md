# `#261` `#264` `#253` `#252` — closed; and `#251` with them

**Executed and closed 2026-12-12 on this host, briefed on `main` at `f3f9c14`, landed on `main` above
`2490612`.** All four tickets and their prerequisite are done, and the session's record is
`docs/handoffs/the-st-252-253-261-264-after-the-pads-the-keys-the-store-and-the-tone.md` — read it for the
commits, the witnesses and the traps. This file is the closing state: what the tree now hands you, and what
is left that is **not** these tickets.

## 1. What the tree hands you

| mechanism | where it is, and what it answers |
|---|---|
| **the host's pads** (`#261`) | `ui/main.js`'s `drawPads`/`drawPort`: the two `<select>`s are rebuilt from `navigator.getGamepads()` on `gamepadconnected`/`gamepaddisconnected`, one option per **connected** device labelled with its own `gamepad.id` trimmed of its vendor tail, `value` still the verb's word (`Commands.Port`), and the device a socket holds **absent** from the other's list. A pad unplugged mid-session takes its socket with it (`none`, silently). `pollStick` posts the port-1 pad's four switches and trigger as `stick`, on change. The bar says `the machine reads one pad, in port 1` — the brief's A1 step 4, the page reading, taken and named |
| **the socket fork the ticket left open** | **still open, and still a machine ticket**: `Controllers.Stick0Header = 0xFE` is declared and nothing emits it, `SeamSession.Stick` refuses every port-0 pad. A page that lists two pads says which one acts; a chip that reports both is `#261`'s residue and nobody's ticket yet |
| **`keyboard-table`** (`#251`, `#264`) | `the-st/keyboard-table/3`: `layout` in **both** branches (the image's id when a table is loaded, `null` when not), `positions`/`pairs`/`singles`/`alternatives`, `rows[]` of `position`/`block`/`plain`/`shift`, and **`grid`** — the keyboard's places (`the-st/keyboard-rows/1`), six rows of slots with a position, a name (only where the cap is a word), a left offset, a width and one of four classes. `null` in a shell started without `--keyboard-rows` |
| **the grid as data** | `research/keyboard-rows.json`: 95 slots — 60 `legend`, 18 `keypad`, 12 `chrome`, 5 `modifier` — and **no character at all**, because the legends are the image's and the places are the keyboard's. `scripts/check-keyboard-rows.py` grades it (16 rows; `--image` re-grades the same grid against another shipped image, and passes on `fr`, `de`, `se`, `cz`) |
| **the panel** (`#264`) | `ui/main.js`'s `drawKeyboard`/`drawRow`/`drawKey`: one flex line per physical row, keys at the grid's own offsets and widths (`--key-unit` x 1 / 1.5 / 2 / 8.5), the ST's legend in white with the shifted column small above it, the host key that types it in grey below (the browser's `getLayoutMap`, plus what the owner's own typing teaches it), the tooltip carrying the image's layout id. The panel's size is the bar's one scale (`#259`) — no second control |
| **the store's write-back** (`#253`) | `IMediaStore.Refile`: the spool hangs its naming rule on the store when it opens an entry, and `Flush` renames its own file to the hash of what it holds and moves the picked name to the new id (`SpoolStore.Refile`/`Rekey`). `SourcePath` moves with the file. `check-spool` grades it for `.st` and for a re-encoded `.msa`, and grades the empty case (a mount and an eject touch nothing) |
| **a disk that plays a tone** (`#252`) | `scripts/make-tone-disk.py` writes a 720 KB image whose sector 0 sums to `$1234`, programs tone A at `N = 284` (440.14 Hz) and spins; `check-tone <image>` reads the door out of the sector, boots it (TOS reads sector 0 at frame 312 and jumps at 313), and measures the committed 250 kHz block's square wave — **284.00 entries a toggle**, peak 6 845. `tone.st.expected` beside the image states the registers, the count and the frequency |

## 2. The residue that is not these tickets

- **`#291` — the machine is an STE and its EmuTOS sees a Falcon.** Found by `#252`'s row and filed in the
  same session: `detect_dmasound` probes `$FF8941`, the SCU answers a read there where a real machine
  faults, so `has_microwire = 0`, `lmc1992_init` never runs, and **the mix is silent at -80 dB whatever a
  guest programs**. A decode decision whose record stream moves: it needs the owner's bless. The tone
  disk's guest opens the LMC by hand (six Microwire writes) until it lands, which is the crutch it retires.
- **`#261`'s machine half** — a `$FE` record in `Controllers`, so a pad in port 0 acts. No ticket carries
  it: file one if the owner wants both sockets live.
- **`#264`'s photo decode** — the ticket's comment is wrong in two places (the cursor keys are their own
  keys, `$48` `$4B` `$50` `$4D`, and the reference image's shifted column prints the keypad's digits
  there). The correction lives in `research/keyboard-rows.json`'s `corrections` field; the comment is
  history and stays as written.
- **A second legend source** — nothing draws the Alt layer or the dead keys. `#21`'s Alt pairs are in the
  data (`research/keyboard-layouts.json`) and the panel does not show them; not a ticket yet.

## 3. After this file

The frontier file is `docs/handoffs/the-st-278-254-the-halted-mono-guest.md`, whose closing line queues the
page/disk tickets. `#269` is closed; the queue is **`#268`** then **`#267`**, then **`#266`** — which is
**blocked by `#290`** (no `--insert-at`, so the chain stops at the chip) — and **`#283`** whenever a demo
draws through `NFSR` with `SKEW != 0`, which is not a sitting until that artifact exists. `#291` is the
session's own new ticket and it is a bless ask, so it belongs to a sitting that can spend the owner's
attention on a pair that will move.
