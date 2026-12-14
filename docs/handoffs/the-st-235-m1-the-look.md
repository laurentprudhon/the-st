# #235 — M1, the owner's look: the record

**Session 2026-12-14**, host the laptop (12th Gen Intel i7-12700H × 20). Shell `TheST.Host` built **Release**
from `main` after #320 (`f5580c8`), served on **port 8080** with the owner's own store
(`/opt/data/the-st/store`, one entry: `Rick Dangerous - Firebird (UK) (France).stx`). Page at **1280 × 800**, one
window, browser zoom 100 %, Z 1 (colour) — the size the owner's laptop actually gives it.

**In it:** #235 only (V1's M1). **Named, not in it:** the four findings are filed and linked, not fixed here.

## 0. The URL, proved from his side first

```
http://localhost:8080/?token=fefc61de095532082d7c36978693cefa
```

From Windows (`powershell.exe … Invoke-WebRequest`, the owner's own machine): the bare address **403**, the token
URL **200** (6 875 bytes of `index.html`), and `main.js` **200** with `theStCanvas` **3** times in it — the page
served is this build, not a stale copy beside an old binary. `http://172.18.0.2:8080/` times out from his side;
`localhost` is the one that answers, which is the address to hand him.

## 1. What was on screen

| state | the page | the machine's own answer |
|---|---|---|
| **running, colour** | the GEM desktop complete: the menu bar `Desk File View Options`, the two drive icons with `DISK A` / `DISK B`, `TRASH`, `PRINTER`, the arrow; white border all round; canvas 750 × 556 at Z 1; census `#ffffff 298 128 · #00ff00 110 808 · #000000 8 064`; digest `a2adec95` | `320 × 200`, `frame 4.6-5.7 ms / 20.0 ms (23-28 %)`, 50 pictures a second delivered, one message per frame |
| **off** | black screen, `waiting for the machine…` centred, the panel and the keyboard still there, `OFF` badge, `power on` | `power off`, `frames 0`, canvas digest `null` |
| **paused** | the last picture held, `paused` painted at the picture's centre (legible with the canvas hidden, and not over the picture — finding 3), the `PAUSED` badge, `resume` | `paused` |
| **running, mono (SM124)** | 640 × 400, canvas **1344 × 832**, the page 1 520 px wide in a 1 280 px window, the right-hand panels clipped (finding 1); the desktop arrives at ~2 000 frames and the guest then stops (`cpu stopped` at 8 508 605 instructions — the known SM124 halt, not this sitting's) | `zoom 2`, `available 1024 × 480`, `slackX -160`, `slackY -176` |
| **a disk in drive A** | `drive A — disk · track 0`, drive B's list reads `Rick Dangerous… — in A` (disabled), the A lens dark (motor off, nothing reading) | the mount is accepted while running; the picture does not change |

The **keyboard panel** drew 95 key slots with **0 grey host legends** on a UK host with a UK image — the rule
that a cap printing the same glyph on both machines gets one legend (#308) holds. The **boot-image selector**
listed TOS 1.62 twice, **disabled with its reason** in the `title` (`no --tos-dir was given…`) — the shape #295
asked for. The **monitor selector** was disabled while the machine ran and enabled while it was off. The
**volume** slider, the two port selectors (`mouse` / `none`) and the `press a button on a pad first…` sentence
were all where #307/#311 put them.

## 2. What was wrong — four tickets, one line each

1. **[#321](https://github.com/laurentprudhon/the-st/issues/321) — the page does not fit a laptop window.** In
   mono the canvas is 1344 × 832 against a 1 280 px window: the document is 1 520 px wide, it scrolls sideways,
   and the drive panels are cut off at the right edge. In colour the document is **1 002 px tall in an 800 px
   window**, so the keyboard panel and the bar are below the fold. The mono zoom's floor of 2 is §5's own rule;
   the *layout's* refusal to wrap under the picture is the page's.
2. **[#322](https://github.com/laurentprudhon/the-st/issues/322) — the status bar wraps.** At eight digits of
   instructions the bar grows from 27 px to 59 px and the machine's own line (`frame · instructions · cpu`)
   drops to a second line at the bar's left edge.
3. **[#323](https://github.com/laurentprudhon/the-st/issues/323) — the paused word cannot be read over the
   picture.** `paused` is 12 px `var(--dim)` with no backing, drawn on the dither, with the machine's arrow on
   the same spot. On black (the off state) the same text reads fine.
4. **[#324](https://github.com/laurentprudhon/the-st/issues/324) — `status.cpu` says `running` with the machine
   off.** The projection answers `cpu: "running"` beside `power: "off"`, so the bar reads `cpu running` under an
   `OFF` badge; the page's `status.cpu ?? 'running'` is what turns an absent field into an answer.

**Not findings, and worth saying so**: `running · 5 566 dropped` is the shell's lifetime counter and includes
the minutes when no page was attached (the page took **50 pictures a second, one message per frame** when it was
watching); `audio —` is the headless browser's suspended `AudioContext` (no gesture in this harness), not the
page's cell; the SM124's `cpu stopped` at 8.5 M instructions is the mono boot's known halt, long since its own
ticket.

## 3. The gate

**The look happened, and its result is written down** — this file, the four tickets, and the table above with the
numbers each one rests on. What is still the owner's, and only his: the *taste* half — whether the picture should
be allowed to shrink (and so go non-integer) rather than the page wrapping, and whether the bar's instruction
count should be abbreviated. Every finding above is a rule until he says which way; none of them needs him to
find it first.

The shell stays up on **8080** with the token above so he can look at the same build while this is fresh; a
restart mints a new token, and the page's own door (`window.theStCanvas()` in the console) answers the frame,
the digest and the painted/skipped counts for anything he wants to compare.
