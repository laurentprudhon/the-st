# `the-st` #231 — the after-record: it runs, it serves, it shows the desktop

**Executed 2026-12-11 on `9c13783`** (the tip the brief was written at), in `/opt/data/the-st-wt-231`
(`git worktree add -b 231-host`). The brief is `docs/handoffs/the-st-231-host-layer-v1.md`; its §0 readings were
re-taken on that sha before the first line of code — `check-layers` 11 ok, `check-view` 90, `check-input-view` 45,
`check-resampler` 9 — and the three harness rows that must not move for a host ticket did not.

**The session landed the ticket's whole §2**, six slices in three commits. The code is two of them; the third is
this record, the design's two new sections and the successor's brief.

## Landing order, and what each commit owns

| commit | what it landed | what it moved |
|---|---|---|
| `b5fb63c` host(#231): the Emulator's host layer | `TheST.Emulator/Host/` (the machine host, the mailbox, the frame's wire format, `ScreenGeometry`), `TheST.Emulator/Seam/` (the four members, the five projections, the twelve commands, the session, the transcript), five harness rows | `src/TheST.Emulator/**` only — no file under `src/TheST.Machine`, and none under the Emulator's existing `View/`, `Input/`, `Media/` or `Audio/` |
| `f5f6b17` host(#231): TheST.Host | the third product project, `ui/`, the solution entry, `check-layers.sh`'s rewrite (16 rows), `validate.sh`'s five rows and its step title | `src/TheST.Host/`, `ui/`, `TheST.sln`, `scripts/` |
| the docs commit | this record, `design/host-layer.md` §2.1, §3.1, §4's reset note and §10's command column, `design/validation.md` §5a's note, the #231 brief as its closing state, the #232 brief | `docs/`, `design/` |

`git diff --stat 9c13783..HEAD -- src/TheST.Machine src/TheST.Emulator/View src/TheST.Emulator/Audio
src/TheST.Emulator/Input src/TheST.Emulator/Media` is empty: the machine and the Emulator's committed surface
did not move, which is this ticket's first bar.

## The witnesses, before and after

| row | before (9c13783) | after | what it says |
|---|---|---|---|
| `check-layers` | 11 ok — "no Windows host yet" | **16 ok** | the graph is Host → Emulator → Machine, three net11.0 TFMs, no `-windows` TFM anywhere, and no server, socket or Web SDK below the Host (a rule #231 adds) |
| `check-host-loop` | — | **24 ok** | the colour tick is 641 024 ticks and the mono tick 448 896, exact over six ticks; six ticks offer six pictures; pause moves neither the machine nor the mailbox; a consumer that takes nothing drops 4 of 5, the machine advances once a tick, the newest is what a take returns, and the consumer's bytes survive three publishes; power off ends the loop and power on restarts at the origin |
| `check-frame-rgba` (H1) | — | **11 ok** | the six known words, 16 levels × 17 on all three channels, 954 240 bytes for the colour raster, and 238 560 pixels each its own word's expansion |
| `check-frame-rect` (H2) | — | **11 ok** | no change → no rect; one pixel → {3, 2, 1 × 1}; a row → its span; two rows one span → one rect; two spans → two; the full raster → one; and the encoder's three cases — a first frame is full, an unchanged frame is no message, a message never committed is carried again |
| `check-geometry` (H3) | — | **28 ok** | 750 × 556 (55/78) and 672 × 416 (16/8), the source crops 750 × 278 and 672 × 416, the windows at (45, 0) and (0, 58), eight Z cases, equal borders, 1.3489 : 1 and 1.6154 : 1, and the crop inside the raster |
| `check-seam` (H4) | — | **13 ok** | 15 messages recorded and decoded byte for byte (14 text, 1 binary, 955 989 bytes); every text message re-encoded to its own bytes; the geometry, status and refusal answers read out of the decoded JSON; the frame's rects and its 954 240-byte payload identical; and the session replayed on a fresh machine answers the same geometry |
| `check-view` / `check-input-view` / `check-resolver` / `check-controllers` | 90 / 45 / 78 / 61 | **90 / 45 / 78 / 61** | nothing this ticket did not own moved — the surface row still walks the `View` namespace only, which is why `Host/` and `Seam/` changed no count |
| the boot's pair | `719611a3…` / `17fb76c0…`, desktop 786 | **`719611a3…` / `17fb76c0…`, desktop 786** | the gate's own `--frames 1400` boot reads the blessed pair exactly — the pair `cpu-shape-check.sh` holds as `EXPECT_*`, and the boot's own digest |
| G5 / G6 / the face rows | green | **green** | the desktop's own titles (389 pixels in the bar) and its area (1 307) still draw |
| G9 | green | **green** | the UK image types at `1e,30,2e`, the French at `10,30,2e`, two typed runs identical and the perturbed one too |

**The sharpest proof is the page itself, and it is not a gate row.** M1 is the owner's; this session took the
informal look with the ticket's own shell. In a headless Chrome: the GEM desktop at **750 × 556, Z 1** — the bar's
four titles, the two drive icons, `DISK A`/`DISK B` — with `wire permessage-deflate; client_max_window_bits=15`
printed by both ends, the bare address answering **403** in one line, `pause` answering `paused` and `resume`
`running`. In Release the tick reads **9.45 ms of the 20.032 ms frame** (the host's own extra work — the picture
copy, its expansion, the mailbox — on top of the machine's ~6 ms), and after the desktop settles **the socket
carries nothing at all** while the machine keeps running (200 frames in 4 s, 10.7 M instructions, `dropped`
frozen): the rectangle diff pays for itself, and §3's falsifier — a full frame the page must decompress and blit
50 times a second — is not met.

## G8: a red row that is the host's, quoted both ways

`validate.sh` on `f5f6b17` is green in every row but one: **G8 read 7.41 ms against the 7.00 ms bar**, in a run
taken while another session's `validation-harness boot` (the `213` worktree, `runs/20261211T222222Z/typed-fr`)
held a core — sampled with `ps -eo etime,pcpu,args` during the row, loadavg 2.0–2.4.

The row was re-taken alone on this tree, then on the parent, because a G8 red says nothing until the same
command has been run on the tree the branch merges into:

| tree | run | `frame_mean_ms` | on the desktop | `pops_per_frame` | loadavg |
|---|---|---|---|---|---|
| `f5f6b17` (this branch) | gate, contended | 7.41 | 6.82 | 37 646.5 | 2.0–2.4 |
| `f5f6b17` | alone, quiet | 7.23 | 6.56 | 37 646.5 | 0.68 |
| `9c13783` (parent) | alone, run 1 | 7.17 | 6.59 | 37 646.5 | 0.83 |
| `9c13783` | alone, run 2 | 7.09 | 6.57 | 37 646.5 | 0.85 |
| `9c13783` | alone, run 3 | 6.97 | 6.39 | 37 646.5 | 0.88 |

The **parent reads at the budget** (median 7.09, one run under it) with the same workload, and this ticket
touches nothing the boot executes — `git diff 9c13783..HEAD -- tools/validation-harness/BootCommand.cs` is empty
and `pops_per_frame` is identical to four decimal places on both trees. So the row is **inherited**: this host
sits at the owner's 7 ms bar, and the ±0.14 ms between the medians is inside the instrument's own floor (the
skill's sign rule, not a size rule). It is not a licence to merge silently either: the PR carries this table and
the question — whether the bar stays 7 ms on this box or moves — is the owner's, not a session's.

**The owner read this table and answered "ok with G8"** (2026-12-11, the same evening), so the row is kept as
recorded: this box sits at the 7 ms bar and the bar is his to re-cut, and a later session does not re-derive it.
A second reading of that row is one Release boot, not a re-run of the gate.

## What the ticket asked that the tree did not have

The brief's §1 table was right on every row. Two things it did not say, both found by building:

1. **`reset` has no host driver.** §4 says reset is the machine's own `/RESET` input (row M9's switch), and
   `#101` built the wire, its receivers and the edge rule — but the only writer is the CPU's `RESET`
   instruction (`check-reset` asserts exactly two records, both driver `CpuId`). Driving it from the host is a
   write into `Wires.Reset` that wakes the subscribers: machine work, which this ticket's own bar forbids. V1's
   `command(reset)` therefore **restarts the machine**, `design/host-layer.md` §4's bullet now says so, and the
   gap is filed as **#239**.
2. **`Engine.Run(until)` stops at its last event, not at `until`.** The loop's deadline is exact (N ticks = N
   periods) but `MachineTime` trails it by up to one event gap — the mono leg read 448 888 of 448 896 on its
   first tick. `check-host-loop` therefore asserts the loop's deadline and puts the machine's instant *inside*
   the last tick; a row comparing `MachineTime` to `N × period` would read red on a correct machine.

## Traps, as they turned out

1. **Trap 1 is real, and #231 turns it into an assertion.** "No web stack below the Host" is `check-layers.sh`'s
   fifth step: `Microsoft.AspNetCore`, `System.Net.WebSockets`, the Web SDK's name and `Kestrel` are banned in
   `src/TheST.Emulator`. It is what keeps the WASM shell able to link the Emulator with no server in it.
2. **Trap 2 was exactly as written.** The script hardcoded `src/TheST.WindowsHost/` and asserted it did not
   exist; the rewrite (graph, TFM rule, step title, `validate.sh`'s step text) is inside the shell's commit.
3. **Trap 3 is real at the sizes the brief gave.** One RGBA frame is 954 240 B; two mailbox buffers, one consumer
   buffer and the encoder's sent copy are reused forever, and `check-host-loop`'s fifth row proves a take is a
   copy (three publishes leave the consumer's bytes untouched) — which is what lets a socket write be in flight
   while the machine draws.
4. **Trap 4, asserted rather than believed.** ASP.NET's `WebSocketAcceptContext` carries `DangerousEnableCompression`
   and `ServerMaxWindowBits`, not the `WebSocketDeflateOptions` object a .NET 9 API search suggests; the
   negotiation reads `permessage-deflate; client_max_window_bits=15`, the page reports `ws.extensions` at hello,
   and the console prints the negotiation or its absence in one line.
5. **Traps 5 and 6 held.** `putImageData` per rect into the offscreen buffer (1:1, no transform) and one
   `drawImage` from the source crop at the integer zoom; the mono window is the crop at row 58 of 501, not a
   centred 736 × 456.
6. **A check's count is its source's, and drafting gets it wrong.** `check-geometry` reads 28 in the gate, not
   the 27 written beside it mid-session; every count in this record is the gate's own log (`grep -c '   ok '`).
7. **An unobserved task exception is a frozen page.** The first run of the shell reached picture 331 and stopped
   updating: the machine loop's task had thrown and nothing awaited it. The loop now catches, prints the tick's
   failure with its stack and keeps running — a shell whose only witness is its console must say so rather than
   die quietly. (It did not reproduce on the second run at the same frame, which is why the reporting matters
   more than the diagnosis.)

## What the session found beside the ticket, and where each was filed

- **`/RESET`'s host driver** — #239, with the question (one `Engine` verb or one per receiver), the witness and
  three traps.
- **The pointer's scale needs the low/medium bit, and no host-side reader exists for it**: `FrameSnapshot.Raster`
  collapses low and medium into `Colour`, and `Video.Raster` is the only accessor. Handed to #232 as its first
  ask, with the ruling that the bit does not go into `FrameSnapshot.Raster`.
- **`drive-views` answers V1's two selectors only** — the face, the strip and the badges are the V2 panel's; the
  projection is the same one, so #234 extends the JSON, not the seam.

## The bar, as it now stands

`scripts/validate.sh` on `f5f6b17`, stamp `runs/20261211T222021Z/`: **1 432 ok rows**, every step green except
G8, which reads 7.41 ms and is the parent's own reading (the table above). The host's five rows are green,
`check-layers` reads 16, the projections and the chip's rows are unmoved (90 / 45 / 78 / 61), the boot reaches the
desktop at 786 with G5, G6 and both face rows green and **reads the blessed pair exactly** (`719611a3…` /
`17fb76c0…`), and G9's four typed boots are green.

## What is not this ticket

`#232` (keyboard, pointer, ports — `post` is accepted and counted, `port0`/`port1` refuse by ticket number, and
`keyboard-table` already answers the image's table), `#233` (sound — `volume` is stored), `#234` (disks — the two
verbs refuse, and the store still has no spool), `#235` (M1), and the reset gap above (#239). V1's `reset` is a
restart until that ticket lands; a session that reads §4 and expects a warm reset is reading a ticket, not a bug.
