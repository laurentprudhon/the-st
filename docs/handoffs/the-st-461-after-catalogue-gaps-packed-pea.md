# #461 — catalogue gaps and packed-Pea BIOS/XBIOS calls — the after-record

**Record written 2026-12-20 by the session that executed #461 at the owner's word ("handle #461
here").** Base `67f62bc0` (the #456 merge); code `08ed084c` (the rows, the packed-Pea forms, the
lowerer and the matcher), artifact `56285bcc` (the regenerated EmuTOS project and its re-pinned
checks), witnesses `6725dc62` (check-reversec section 11, check-st-calls), then the merge
`40e24a19` of `origin/main` (#470, the #467 brief — docs only). Analysis-only:
`src/TheST.Machine` untouched (`git diff --stat 67f62bc0 HEAD -- src/TheST.Machine` empty). No
brief was filed for #461 — the owner picked it directly from the closing state of #447.

## The two parts, as measured and as landed

### 1. TrapTable — the rows the EmuTOS 1.4 source actually defines

| gap in the ticket | what the vendored EmuTOS 1.4 tree says | landed as |
|---|---|---|
| GEMDOS `$10` (2 sites) | `bdos/console.c xconostat` → `Bcostat(HXFORM(run->p_uft[1]))`; `bdos/bdosmain.c funcs[0x10]`, 0 param words, std output `0x81`; `doc/status.txt` `0x10 Cconos` | row **Cconos**, `long Cconos(void)`, 0 args, `d0.l` |
| GEMDOS `$11` (2) | `xprtostat`, `funcs[0x11]`, std printer `0x83`; status `0x11 Cprnos` | row **Cprnos**, `long Cprnos(void)`, 0 args, `d0.l` |
| GEMDOS `$13` (2) | `xauxostat`, `funcs[0x13]`, std aux `0x82`; status `0x13 Cauxos` | row **Cauxos**, `long Cauxos(void)`, 0 args, `d0.l` |
| GEMDOS `$20` (31, "likely Super") | `bios/super.h` `Super(ptr)` macro (`move.l ptr,-(sp); move.w #0x20,-(sp); trap #1; addq.l #6,sp`); `bdos/rwa.S` `_enter` → `x20_usr`/`x20_sup`/`x20_inq`; `doc/status.txt` `0x20 Super`; `bdosbind.h` only calls `trap1(...)` (no Super macro there — Super's binding is `bios/super.h`) | row **Super**, `long Super(long ptr)`, `ptr.l` at sp+2, `d0.l` (old SSP; inquiry `ptr=1` → 0 user / -1 supervisor) |
| GEMDOS `$16` (1) | `bdos/bdosmain.c funcs[0x16]` is `NI` (not implemented); Atari's shared-library "Magic" selector, no TOS contract; not in `doc/status.txt`'s GEMDOS list | **no row** — stays the named refusal `GEMDOS selector 0016` per #442's no-guess rule |
| XBIOS 11 (3) | `bios/xbios.c` `xbios_vecs[0x0b] = xbios_unimpl`; `doc/status.txt`: `- 0x0b Dbmsg (useless - will not be implemented)`; only the Atari Debugger/Hatari define its contract | **no row** — stays `XBIOS selector 11` |
| XBIOS 255 (1) | not in EmuTOS; Hatari's `HatariOption` extension (Hatari docs) | **no row** — stays `XBIOS selector 255` |
| XBIOS 20062 | the #460 inline-selector misread (`$4E5E` = `unlk a6`), already removed | no action |

Catalogue: **174 → 178 rows** (GEMDOS 43 → 47, BIOS 12, XBIOS 47, AES 54, VDI 18). Every new row
carries signature, stack arguments, result, clobbers and its EmuTOS provenance.

### 2. Packed-Pea BIOS/XBIOS calls — 42 forms, one fixed lowering each

Two shapes, both seen in the real corpus (`DISK_IMG.PRG`):

- **`_selpack`** — one PEA long carries **selector high word + arg0 low word**, remaining arguments
  pushed right-to-left **before** it, no separate selector push:
  `pea $((selector << 16) | arg0)` → `sp+0` high = selector (what TOS pops as the selector word),
  `sp+2` low = arg0 (first stack argument). Lowering: push args `n-1..1` normally, `pea(...)`,
  `trap #n`, cleanup. 32 BIOS/XBIOS rows qualify (first argument is a word).
- **`_pack`** — one PEA long carries the first **two word arguments**, remaining arguments pushed
  before it, selector pushed separately last:
  `pea $(((arg0 & 0xFFFF) << 16) | (arg1 & 0xFFFF)); move.w #selector,-(sp)`.
  10 rows qualify (first two arguments are words: Bconout, Setcolor, Rsconf, Cursconf, Giaccess,
  Xbtimer, Kbrate, EsetColor, VsetRGB, VgetRGB).

Each form has the five stack-adjust styles (`_addaw`, `_addal`, `_addqw`, `_noadj`), so
`SugarRegistry` grows by **42 × 5 = 210** entries: 626 → **856** (530 normal pushed-selector
variants = 106 rows × 5 incl. the 20 new GEMDOS variants, 210 packed, 72 refused AES/VDI, 44
idioms). `Lowerer.EmitPackedPea` lowers both through the same encoder; the packed slots are word
constants (a non-constant is a named compile error at the statement line). The total stack adjust
is unchanged (`2` selector bytes + argument sizes: `_selpack` PEA is 4 bytes = selector 2 + arg0 2,
`_pack` PEA 4 + selector 2 = 6). The decompiler's `TryMatchPackedOsCall` decodes the PEA operand's
`Value >> 16` / `Value & 0xFFFF`, checks the row's argument widths and the prefix push order, and
accepts a candidate only when `MatchesSequence` lowers it back to the exact words; normal
pushed-selector matching runs first and a non-contiguous push sequence stays raw.

## The witnesses, before and after

| witness | base `67f62bc0` | branch `6725dc62` (merged `40e24a19`) |
|---|---|---|
| Debug / Release / harness builds | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` | 16 `   ok ` |
| `check-disasm` | PASS — 50 `  ok  ` | PASS — 50 `  ok  ` |
| `check-volume` | PASS — 64 `  ok  ` | PASS — 64 `  ok  ` |
| `check-reversec` | PASS — 94 `  ok  ` | PASS — **102 `  ok  `** (+8 rows, section 11) |
| `check-st-calls` | PASS — 45 `  ok  ` | PASS — **48 `  ok  `** (+3 rows; fixture census resolved 12 → 16, unknown 1; catalogue 178) |
| `check-emutos-reversible` | PASS — 18 `   ok ` | PASS — 18 `   ok ` (census and artifact re-pinned) |
| `check-emutos-step` | PASS — 18 `   ok ` | PASS — 18 `   ok ` |
| `src/TheST.Machine` | `3bc61959…05b99` | unchanged (`git diff --stat 67f62bc0 HEAD -- src/TheST.Machine` empty) |

`scripts/validate.sh` was not run end to end (analysis-only bar: Machine unmoved; the
check-reversec / check-st-calls grep rows are unchanged and the emutos rows stay green). The
local 24-PRG sweep subset: **24 of 24 equal** (compile --verify), tier 3 = 1 322; `DISK_IMG.PRG`
moved tier 3 55 → 79 and statements 7 016 → 6 999 (three `bios_bconout_pack(2, 7)` + two
`bios_bconstat_selpack(2)` + two `bios_bconin_selpack(2)`; the one non-contiguous site
`0x16190` with an unrelated `move.b` between the argument push and the pea stays raw).

The EmuTOS project moved with the catalogue (`56285bcc`): the three GEMDOS Super sites in
`etos256uk` (`0x00E1EAE4`, `0x00E1EB50`, `0x00E1EB92`) are now `gemdos_super(clr())`,
`gemdos_super(*(u32*)0x874C)`, `gemdos_super(clr())`; tier 1 25 696 → 25 690, tier 2 28 359 →
28 353, tier 3 473 → 485 (OS-call statements 87 → 90, instructions 428 → 440), statements
54 187 → 54 178. The artifact was regenerated byte-identically:
`project.json` 4 382 721 B sha256 `2917bb8772ce0123fddd0a471e18eb57c8bf30362534273b8e1c2f2c9e93cf34`,
`project.json.gz` 868 038 B sha256 `4f363ae35f2b883b355e152b8f4838beaaaa5a80d4887ff35bcf1eeee8bfec63`;
`CheckEmutosReversible` now pins that census exactly, its artifact sizes/sha, and the 54 178
shipped statements.

## The sharpest proof

Two-sided again: the packed-Pea statements are hand-written 68000 words in `CheckReverseC`
section 11 (`4879 0001 0002` = `pea $00010002` for Bconstat selpack; `4879 0002 0007; 3F3C 0003`
for Bconout pack; `3F3C 0007; 4879 0003 0002` for the prefix-pushed selpack; `xbios_blitmode`
selector 64 = `0x0040`; `xbios_setcolor` selector 7) and compile to those exact words, then the
decompiler reproduces every call as one statement and `RoundTrip.Verify` is equal with tier 1 = 0,
tier 2 = 1 (the `rts`), tier 3 = every other instruction; `emitSugars: false` contains no
`_selpack`/`_pack` name. The real `DISK_IMG.PRG` packed sites became sugars while the
non-contiguous site stayed raw, and all 24 local sweep PRGs stayed byte-equal. The EmuTOS
artifact's regeneration matches its committed sha byte for byte after the three Super sites
changed — the S9 witness's own regeneration check proves the artifact is the tool's output.

## Findings and traps

1. **A no-argument GEMDOS call's cleanup is `addq.l #2,sp` (`548F`), not `addq.w` (`544F`).** The
   total is selector 2 bytes + arguments; the base stack adjust for N ≤ 8 is `addq.l` whatever N
   is. A hand-written fixture with `544F` made the matcher refuse the whole call (addq.w is the
   `_addqw` variant) — the mismatch showed as statements missing, not as a bytes error.
2. **PEA pushes high word first in memory.** `pea $00020007` gives `sp+0 = 0x0002`, `sp+2 =
   0x0007`; `_selpack` exploits that to put the selector at `sp+0` (the word TOS pops) and arg0 at
   `sp+2`. `_pack` puts two arguments there and pushes the selector separately.
3. **`_pack` is distinguished from a normal call by its PEA before the selector move.** Normal
   pushed-selector matching still runs first; only when the last two pushes are `pea(abs.l)` and
   `move.w #sel,-(sp)` (or the last push is a `pea(abs.l)` with no selector move) does the packed
   matcher fire. Prefix edits (arguments beyond the packed ones) follow the caller's right-to-left
   order: pushes[0] = arg_{n-1} … the PEA carries arg0/arg1 (pack) or selector/arg0 (selpack).
4. **Not every packed-looking site is contiguous.** `DISK_IMG` 0x16190 has `move.w d1,-(sp)`
   then `subq.w`/`move.b` before `pea $00030004`; a sugar statement must lower to the exact
   contiguous span, so the site stays raw (annotation still names Bconout from the PEA high word).
   Do not widen a variant's span over an unrelated instruction.
5. **The sugar registry multiplies by five.** Every new form is five stack-adjust entries; 42
   forms = 210 rows. Check-reversec section 8 pins the total (626 → 856), and every new row
   appears in the census as tier 3, not as a hidden switch.
6. **Changing the decompiler moves the shipped EmuTOS artifact.** The three GEMDOS Super sites in
   EmuTOS became `gemdos_super(...)`; `check-emutos-reversible`'s regeneration row went red until
   the artifact and its README/check constants were re-taken. That is the expected coupling:
   any sugar added for an existing row can shift EmuTOS's census and artifact sha — re-run
   `scripts/build-emutos-reversec.sh` and re-pin.
7. **The ticket's closing note ("a block-start trap #13/#14 whose selector was pushed in a
   predecessor block still eats the next instruction word") was already fixed by #460**: the
   reader decodes trap #13/#14 as one word and the selector comes only from the previous pushed
   word (`CheckReverseC` sections 9–10; `check-st-calls` pushed-selector fixtures).
8. **No guessed rows.** GEMDOS 0x16 is `NI` in `bdosmain.c funcs[]` (shared-library magic),
   XBIOS 11 is `xbios_unimpl` in EmuTOS and only an Atari Debugger/Hatari contract, XBIOS 255 is
   Hatari's `HatariOption` — the ticket listed them as gaps, the vendored source does not give
   them a TOS contract; per #442's no-guess rule they remain the named refusals
   (`GEMDOS selector 0016`, `XBIOS selector 11/255`) and both check-st-calls and check-reversec
   assert they stay null in the table.

## What is left

- **#441** — the reversible assembly project candidate, deferred (owner's call).
- **#450 / #451** — the S5 sound residues (DMA sound per-frame capture; PSG register/envelope
  anchors), machine-side and open; not touched here.
- The map `#425` has all slices S1–S9 landed; its closure is the owner's.
