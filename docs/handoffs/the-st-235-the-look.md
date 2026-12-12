# #235 — M1: the owner's look, recorded

**This one is not a build ticket.** M1 is the row `design/validation.md` §5 keeps manual on purpose: *the owner
boots the emulator in the UI and looks at it*, because an output path that commits the right state and paints
nothing is the one failure no headless probe sees. `scripts/validate.sh` cannot close it and none of its 61
steps are evidence for it.

**Take it after `#233` (sound) lands.** The map ([#217](https://github.com/laurentprudhon/the-st/issues/217))
lists `[x] #231`, `[x] #232`, `[ ] #233`, `[x] #234`, `[ ] #235`, and its "done" includes *plays the machine's
sound* — a look taken before #233 grades five regions and has to say "no audio" for the sixth. If you want the
look now anyway, that is a legitimate call: the record then says `sound — not in this build (#233 open)` and the
ticket stays open for the second look.

## §0 — the one thing first

```bash
cd /opt/data/the-st            # or any clone at main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q

src/TheST.Host/bin/Release/net11.0/TheST.Host --port 8080 --store /tmp/the-st-look
```

It prints a token and one URL per address. **The token is minted at every start** — open the URL the console
just printed, never one from an earlier run (a stale token answers the bare 403 line, which is itself a region
of the look, see §2). `--store` is where uploaded disks live; a fresh directory is fine and the default is
`store/` beside the binary.

The page needs no build step and no dependency (ADR 0020 §2): it is `ui/` beside the binary.

## §1 — what the tree hands you

| region | what draws it | the projection behind it |
|---|---|---|
| the command bar | `ui/index.html`, `main.js`'s `command()` | the twelve verbs of `Seam/Commands.cs` |
| the screen | one `<canvas>`, `putImageData` per rect + one `drawImage` at the integer zoom | `frame` (pushed, binary) and `screen-geometry` |
| the keyboard table | `<div id="keys">`, one `<span>` per position | `keyboard-table` (`the-st/keyboard-table/2`) |
| the drives | the file input, one `<select>` per drive, a progress line | `store` (`the-st/store/1`), `drive-views`, the verbs `disk-insert` / `disk-eject` |
| the status bar | `showStatus` / `showFrame` / `showDrives` / `setWire` | `status`, `machine-identity`, `drive-views` |
| the sounds | **nothing yet** — the volume slider's verb answers `{"volume":n,"applied":"#233"}` | #233's block, when it lands |

## §2 — the look, region by region

Read each row as a comparison, not an impression: the third column is what the seam says the picture should
carry at a 1920 × 1080 window, and a mismatch is the record's most valuable line.

| region | what should be on screen | the number to compare |
|---|---|---|
| the desktop | the GEM desktop: the menu bar with its four titles, the drive icons A: and B:, Trash, the Printer, the pointer | the machine reaches the desktop at frame **789**; the gate's face rows read **389** non-background pixels in the bar and **1 307** in the desktop's own area (#182) |
| the window | 750 × 556 CSS pixels at **Z 1**, from a 750 × 278 crop of an 840 × 284 raster, rows doubled | `screen-geometry`: `zoom` 1, `window` 750 × 556, `source` 750 × 278 at (45, 0), `rowRepeat` 2, `raster` colour, `mode` low |
| the frame cell | `frame X ms / 20.032 ms (N %) · picture M` | `framePeriodMs` **20.032**; the ms is the *backend's* measurement (G8 reads 7.0–7.2 on this box); the cell turns red at ≥ 90 % |
| the keyboard panel | one column per position the image's table names, shifted characters drawn above the plain one | `keyboard-table`: **78 positions, 54 pairs, 24 singles, 54 alternatives** for the tree's UK image. The `layout` name is **missing** from the answer (#251) — each key's tooltip reads `— undefined`; that is filed, not a finding |
| typing | type `abc` with the canvas focused — the desktop's own key echo / a GEM dialog shows them | `check-input-post` reads them out of TOS's ring at `$1E/$61`, `$30/$62`, `$2E/$63` |
| the drives, before a disk | both selects read `— empty —`, the captions `empty` | `store.entries` empty, `drive-views.drives[i].present` false |
| the drives, uploading | pick a `.st` / `.msa` / `.dim` / `.stx` / `.stt`: a progress line, then `<name> — <format>, <bytes> bytes` | `store`: `chunkBytes` 49 152, `maxBytes` 1 548 288; a 720 KiB image is 15 acks |
| the drives, mounted | the select holds the picked name, the caption `disk · track 0`, TOS's drive A icon live | the verb's answer is the new `drive-views`: `present` true, `mediaVersion` ≥ 1, `track` 0 |
| the drives, after a reload | the same listing, the same disk still in A (the machine is the server's) | `store.entries[i].insertedIn` 0 |
| the drives, ejected | `empty`, the entry free for both drives | `present` false, `insertedIn` null |
| the ports | mouse in port 0 by default; the pad in **port 1** only (the chip has one stick path and it is port 1's) | `port0`/`port1` answers carry `pad` |
| the wire line | `wire permessage-deflate; client_max_window_bits=15`, and **no traffic while the desktop is still** | the shell prints the negotiation at hello |
| the token | a bare `http://127.0.0.1:8080/` is `403` with one line of text | — |
| the sound | *after #233*: tones from a title, the slider's gain, no clicks | #233's rows |

## §3 — the traps of looking

1. **The token is per start.** A page opened with yesterday's token answers the 403 line and looks like a
   broken server. Read the URL off the console of the shell you just started.
2. **A stale shell holds the port.** Two shells on 8080 means the browser talks to the first one, whose token
   you no longer have. `pgrep -af TheST.Host` and kill before starting another.
3. **The zoom is the page's, the scale is the browser's.** The canvas is drawn at Z 1 in CSS pixels; a 125 %
   OS/browser scale makes the picture softer but is not the machine's geometry. Note the scale in the record.
4. **The desktop takes a few hundred frames to paint.** The `waiting for the machine…` line disappears at the
   first committed frame; the AES's face is a second or two behind it (the machine reaches the desktop at frame
   789, ~16 s at 49.92 Hz). Look after the icons appear, not before.
5. **The frame ms moves with the box.** 7.0–7.2 ms on this host against a 7.00 budget; a browser eating a core
   can push it over. It is a reading, never a pass mark.
6. **The store is a directory beside the binary** (`--store`). A disk dropped into it appears at the page's
   next `store` ask (twice a second); nothing needs restarting.

## §4 — the record, and what closes the ticket

Write `docs/handoffs/the-st-235-the-look.md`, with:

- **the tree**: the sha it was looked at (`git log --oneline -1`), and whether #233 was in it;
- **the host and the browser**: OS, browser and version, the display scale, the window size;
- **one line per region of §2's table**: what was on screen, and — where it applies — the number the seam
  answered beside the one expected (a copy of the JSON is enough);
- **what was wrong**, however small, with a screenshot path if one is kept;
- **the verdict**: M1 met or not, in one sentence.

The ticket closes on that record, not on a green row. Anything the look finds that is a defect gets its own
ticket the same turn (the record names the numbers, the ticket carries the fix), and anything it finds that is
a *design* question goes to the owner's next sitting rather than into this record as a complaint.

## §5 — reading list

- `design/validation.md` §5 (M1's row and the 2026-11-11 ruling that deferred it here) and §5a (the host's
  rows, H1–H5, which are the numbers §2's table quotes).
- `design/host-layer.md` §5 (the window's table), §6 (input), §8 (the page's regions), §9 (disks) and §10.
- `docs/adr/0020-the-emulator-is-a-server-and-the-page-is-its-client.md` §2 (no framework, no build step).
- The records beside it: `the-st-231-after-host-layer.md` (the shell), `the-st-232-input-v1.md` (the keyboard,
  the pointer, the ports), `the-st-234-after-the-spool.md` (the store, the upload, the two selects).
- `ui/index.html`, `ui/main.js` — the page is plain HTML/CSS/JS with no build step, and it is the thing being
  looked at.
