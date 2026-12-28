# `#283` after — the `NFSR` corner at `x_count == 1` follows Hatari

**2026-12-28, on `283-blitter-nfsr-hatari`.** Code commit `8abbf5e7` off `origin/main` at `faadfc2f`,
merged with the inbound `e4f37d0f` (`27c46061`) and `ee2d745a` (`8d9a7f94`, the tree the gate ran
on); the docs commit that adds this file sits above `8d9a7f94`. The owner's ruling of 2026-12-28 —
*"we follow the Hatari model until proven wrong when the silicon implementation research + deep
internet search return no answer on implementation design"* — closed B7's `SKEW ≠ 0` questions in
the model: Q1 and Q2 are Hatari's semantics at `x_count == 1`; Q3 (`X COUNT > 1` with `NFSR`) stays
split.

## What landed

| ask | what landed | the witness |
|---|---|---|
| the deep search, recorded | no hardware observation of `NFSR` with `SKEW ≠ 0` came back; what the search returns is Hatari, Steem SSE, MAME, Cwik's `stBlitter`, the Paranoid's FAQ and the Atari Wiki's memory map — models and prose, the Wiki's "quirk" rows saying they are verified against Hatari's source | the list below |
| adopt Hatari's semantics where the record is silent | `Blitter.PerformAccess` and `Blitter.FetchSource`: `LoadSource` is Hatari's `SourceShift` + `SourceFetch`; at every word with `x_count == 1` and `NFSR` set the remainder shifts and fills from the last bus word — no bus read — before the LOP and again after the write; the source read is performed on a one-word line and suppressed on a longer line's last word (the flag is set at `x_count == 2`) | `check-blitter` 106 → 113, six rows for the corner |
| `FXSR`'s extra read steps by X (finding beside the ticket) | `FetchSource`: `lastOfLine` no longer includes `extra`; the comment and Hatari `blitter.c:736` both said X, the `extra \|\|` stepped by Y | `check-blitter`'s new pointer row with X = 2, Y = 10 (`$2222 $3333`, pointer `$000E`; the parent read `$4444 $5555`, `$0016`) |
| move the row | `design/emulator-limitations.md` B7's state cell and text, the 2026-12-12 note's aside corrected in place, a dated `Ruled — 2026-12-28 (#283)` note; `design/blitter.md` §4 and §8.1's second divergence restated | this record and the folds below |

## The deep search — what was searched and what came back

- **Atari-Forum** (and the mirror thread `t=38157` the Hatari comment cites) — prose about the
  read-modify-write and the manual's error, no capture.
- **EmuTOS-devel thread `[Emutos-devel] blitter` (2017-05-08..11)** — Zietz's own hardware run and
  his report that the icons fail only at `SKEW ≠ 0` ("seemingly random pixels"), with his
  2017-05-11 configuration dump at `SKEW = 0`; no skew sweep.
- **Hatari** — `src/blitter.c` (`Blitter_ProcessWord`'s `x_count == 1` blocks, `Blitter_Step`'s
  `nfsr` flag schedule) and `tests/blitter/blitemu.c` + `test_out.txt`: `SKEW = 0` only.
- **Steem SSE** — the skew-buffer comment (`blitter.cpp:402`, already quoted in `design/blitter.md`
  §8.1) is a model, not a capture.
- **MAME** `ataristb.cpp` (`st_blitter_device::blitter_tick`) — a model: a source read per word and
  the last read skipped when `SKEW_NFSR`; no skew-specific fill.
- **Cwik's `stBlitter`** — the Verilog/RTL the 2020 Hatari fix cites; no published skew simulation
  test found.
- **The Paranoid's *BLiTTER in brief*** — prose (the buffer's low half "outdated", the post-flush
  read).
- **The Atari Wiki memory map** (`Complete memory map listing`) — "verified against Hatari
  src/blitter.c", i.e. it repeats Hatari's model, not a board.
- **danielcosenza.com, *Atari ST BLiTTER Source Skew: FXSR, NFSR, and Per-Line Fetch State***
  (2026-10-21) — restates the manual and proposes a test plan; cites only the manual.

Nothing returned a `SKEW ≠ 0` capture, so the ruling applies. The `SKEW = 0` sweep in
`blitemu.c`/`test_out.txt` is the hardware result that does exist.

## Hatari's code points, quoted with lines (`hatari/src/blitter.c`, master in this tree)

1. **The shifter** — `Blitter_SourceShift` (`:532-538`) and `Blitter_SourceFetch` (`:540-553`):

```c
static void Blitter_SourceShift(void)
{
	if (BlitterRegs.src_x_incr < 0)
		BlitterVars.buffer >>= 16;
	else
		BlitterVars.buffer <<= 16;
}
static void Blitter_SourceFetch( bool nfsr_on )
{
	uint32_t src_word;

	if ( !nfsr_on )
		src_word = (uint32_t)Blitter_ReadWord(BlitterRegs.src_addr);
	else
		src_word = (uint32_t)BlitterState.bus_word;

	if (BlitterRegs.src_x_incr < 0)
		BlitterVars.buffer |= src_word << 16;
	else
		BlitterVars.buffer |= src_word;
}
```

2. **`nfsr_on` does not read the bus** — `else src_word = (uint32_t)BlitterState.bus_word`
   (`:544-547`); `bus_word` is what `Blitter_ReadWord`/`Blitter_WriteWord` last put there
   (`:483`, `:489`).

3. **The suppression is scheduled by counts** — `Blitter_Step`: `BlitterState.nfsr = 0` at the
   start of a line (`:838-840`), `BlitterState.nfsr = 1` after a word at `x_count == 2` when the
   register bit is set (`:865-866`), and the normal source read skipped when that flag is set
   (`:742-751`: `if (!BlitterState.nfsr) { Blitter_SourceShift(); Blitter_SourceFetch(false); … }`).

4. **The "weird case" fires at `x_count == 1` — the last word of any line, not only a one-word
   line** (`:762-767` before the LOP, `:781-786` after the write):

```c
	/* Special 'weird' case for x_count=1 and NFSR=1 */
	if ( ( BlitterVars.nfsr ) && ( BlitterRegs.x_count == 1 ) )
	{
		Blitter_SourceShift();
		Blitter_SourceFetch( true );
	}
```

5. **`FXSR`'s extra read steps by X** (`:736`): `BlitterRegs.src_addr += BlitterRegs.src_x_incr;
   /* always increment src_addr after doing the FXSR */`.

## The model's diff (`8abbf5e7`)

- `Blitter.LoadSource(ushort word)` is Hatari's `SourceShift` + `SourceFetch`: the remainder shifts
  by 16 toward the half the source X increment fills and takes the word there; `FetchSource` reads
  and calls it.
- `PerformAccess`'s write branch: `if (Nfsr && _xCount == 1) LoadSource(_busWord);` before the LOP
  and the same again after `WriteWord` (the written word is `_busWord`). The gate is the register's
  `x_count == 1` — the last word of a longer line and the only word of a one-word line — matching
  Hatari's `BlitterRegs.x_count == 1`. The comment names the ruling and says the `SKEW ≠ 0` half
  is Hatari's model, not the chip's.
- `FetchSource`: `lastOfLine = !extra && (_xCount == 1 || (_xCount == 2 && Nfsr))` — the `extra ||`
  made `FXSR`'s extra read step by Y; Hatari `:736` and the method's own comment say X.

The manual's destination-read exchange is untouched (`design/blitter.md` §8.1's first divergence).

## The rows, and the parent's red proof

`check-blitter`: 106 → 113 assertions, 0 FAIL (`runs/20261228T163318Z/check-blitter.log`). Six rows
for the corner and one for the `FXSR` pointer step; the `#262` AES-draw row (`$4000 $3444 $1337
$2000 $1222 $0111`) is unchanged.

New rows in `TheSuppressedRead` (and `TheSkew` for the pointer):

- a one-word line with `NFSR`, forward and `SKEW 0`: the corner writes the latch's own word — the
  destination stays `$FFFF` (blitemu.c's OP 1 cell);
- the same, reversed and `SKEW 0`: `$3333 $2222 $1111` — the source words (blitemu.c's reversed
  cell);
- the same, forward and `SKEW 0`, OP 3: `$1111 $2222 $3333`, 0 destination reads (blitemu.c's `S`
  cell);
- `NFSR` and `SKEW 4`, OP 1: `$0A8C $0115` — Hatari's pre-LOP fill is the last bus word, the
  destination read;
- `NFSR` and `SKEW 4`, OP 3: `$4123 $8567` — `(W << 12) | (W >> 4)`, the bus word is the source read;
- Hatari's second shift, after the write: the `NFSR` line writes `$4123`, the next transfer reads
  `$300F` (not `$400F`);
- `FXSR`'s extra read steps by X with X = 2, Y = 10: `$2222 $3333`, pointer `$000E`.

Parent model (`Blitter.cs` back at `origin/main`, the harness and its new rows kept): 6 of the 7
fail — every row above except the OP 3 forward `SKEW 0` cell, which agrees before and after:

```
   FAIL  `FXSR`'s extra read steps by X, not Y — so the line's own read is the next word — written $4444 $5555 (wanted $2222 $3333), the pointer at $0016 (wanted $000E)
   FAIL  a one-word line with `NFSR`, forward and `SKEW 0`: the corner writes the latch's own word — the destination stays `$FFFF` (blitemu.c's OP 1 cell) — written $1111 $2222 $3333 (wanted $FFFF $FFFF $FFFF), 3 source read(s), 3 destination read(s), 3 write(s) — the read is not suppressed on a one-word line
   FAIL  a one-word line with `NFSR`, reversed and `SKEW 0`: the source words come out — blitemu.c's reversed cell — written $2222 $3333 $2222, wanted $3333 $2222 $1111
   FAIL  a one-word line with `NFSR` and `SKEW 4`: Hatari's pre-LOP shift fills from the last bus word — the destination read — written $2101 $0147, wanted $0A8C $0115
   FAIL  and with no destination read the bus word is the source read: `(W << 12) | (W >> 4)` — written $4123 $4567, wanted $4123 $8567
   FAIL  Hatari's second shift, after the write, is the remainder the next transfer reads — `$300F`, not `$400F` — the `NFSR` line wrote $4123 (wanted $4123), the next transfer wrote $400F (wanted $300F; without the second shift it is $400F)
```

## The correction the brief's trap 1 needed

The brief and the 2026-12-12 note read that Hatari's gate fires nothing on a longer line ("`x_count
== 1`, so on this guest's three-word lines Hatari fires nothing at all"). Hatari's gate is the
register's `x_count == 1`, which the **last word of a three-word line carries**; its corner fires
there. On `#262`'s own fixture Hatari's model produces the same six words (`$4000 $3444 $1337 $2000
$1222 $0111`, with or without the post-write shift — the `$F000` first mask hides the nibble the
extra shift moves). Hatari agrees with the guest on the pre-LOP shift; the guest did not prove
Hatari wrong, and the model now carries Hatari's corner at every `x_count == 1` word. Q3 stays
split because no published capture covers `X COUNT > 1` with `NFSR`, not because Hatari is silent
there.

## Folds on the merged tree (`8d9a7f94`)

`boot --frames 1400`, Debug, `run.digest` / `run.stream` sha256. The colour run is the gate's own
boot row (`runs/20261228T163318Z/boot`); the mono run is `runs/20261228T163318Z/mono1400-run.state`
(`boot --frames 1400 --monitor mono`, exit 1 because G5/G6 grade the mono tube against the colour
catalogue — inherited):

| tube | digest_sha256 | stream_sha256 | frames_to_desktop | instructions | pops_per_frame |
|---|---|---|---|---|---|
| colour | `82335cea320b75b51e784dd63c552ec551994c399f5ecf8fc91b1f1038d2a56f` | `8c4f675eb487d285952e6c6b0df91a85fa98edb1b071d72d961f433396cd3395` | 1121 | 17103054 | 68251.5 |
| mono | `12c25539dd573d0d4e9f77ccecda7d7df9d4d59f78badb3bb84f1dc1f4cd750e` | `7ab87ff80d0705aecb23748249d6d762fd1bcfb7a99b9bd0c8b0313abfc8d16d` | 1191 | 17802497 | 73460.0 |

Both tubes' pairs equal the constants on the tip (`EXPECT_DIGEST=82335cea`, `EXPECT_STREAM=8c4f675e`,
`EXPECT_DESKTOP=1121`; `EXPECT_MONO_DIGEST=12c25539`, `EXPECT_MONO_STREAM=7ab87ff8`,
`EXPECT_MONO_DESKTOP=1191`): **no fold moved, no bless asked**. The colour pair was also measured
on `origin/main` (`faadfc2f`) before the change — same digest, stream, desktop, instructions and
pops (`68251.5`).

## The gate, and the one red row (`G8`)

`scripts/validate.sh` on `8d9a7f94`, `TMPDIR=/opt/data/cache/scratch-283/tmp3`, stamp
`runs/20261228T163318Z` (stdout kept as `runs/20261228T163318Z/gate-stdout.log`): **3 160 `ok`, 1
`FAIL`** — every row green except `G8`:

```
   FAIL  G8: 14.18 ms a frame of 20.03 (budget 11.50, 21.69 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle); see runs/20261228T163318Z/g8/run.report
```

The row is the host, not the change: `pops_per_frame` 68251.5 is identical to the parent's, and
the **untouched parent alone** (`origin/main` `ee2d745a`, detached worktree, one Release
`boot --frames 1400`) reads **12.08 ms of the 11.50 budget**, 10.95 on the desktop, `g8=red`,
`pops_per_frame` 68251.5 — loadavg 8.77 before / 7.05 after; the gate's own G8 ran with sibling
`validate.sh` sessions on the box (loadavg 8.06 sampled just after). Two readings of the child
(`14.18` in the gate, `14.76` standalone at loadavg 4.3) and the parent's `12.08` are one workload
on a loaded box; `cpu-shape-check.sh` was not run this sitting (its folds are the two runs above
and its G8 would reproduce the same host reading).

## What the session found beside the ticket

- **Fixed in `8abbf5e7`: `FXSR`'s extra read stepped by Y, not X.** `FetchSource`'s `extra ||`
  made `lastOfLine` true for the extra read, so the pointer stepped by `_sourceYIncrement` while
  Hatari (`:736`) and the method's own comment say X; every `FXSR` fixture had X == Y, hiding it.
  The new pointer row with X = 2, Y = 10 is red on the parent (written `$4444 $5555`, pointer
  `$0016`).
- **The 2026-12-12 note's aside was wrong about Hatari's gate** — corrected in place in
  `design/emulator-limitations.md`, with the six-word result above.
- **No other behaviour moved.** The boot pair, both folds, instructions and pops are identical:
  no boot transfer is `NFSR`, and the `FXSR` pointer step did not move the boot's pair, instructions
  or pops (the pair above is identical to `origin/main`'s with both changes in place).

## Traps this sitting paid for

1. A brief's trap about another emulator's gate is a reading of a line, not a fact: `x_count` in
   Hatari is the remaining count, so `x_count == 1` is the last word of *every* line — read the
   `FirstWord`/`x_count--` pair beside the `if`, not the single line the trap quotes.
2. The parent's red proof keeps the harness's new rows while the model is reverted (apply/restore
   the one source file): 6 of the 7 new rows fail; a row green on both trees (the OP 3 `SKEW 0`
   cell) is a capture cell, not a falsifier.
3. A latent pointer bug hides behind a fixture where `X == Y`: the existing `FXSR` row could not
   tell X from Y.
4. A gate that lands while you work retires the stamp: two inbound merges (`e4f37d0f` changed two
   harness checks, `ee2d745a` added `check-play` and a `validate.sh` step) forced the stamp to be
   re-taken on the merge commit; the earlier stamps are quoted nowhere.
