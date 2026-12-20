# #443 — S8: the Atari ST standard library, part 2 — the after-record

**Record written 2026-12-20 on the owner's host (WSL) by the session that executed
`docs/handoffs/the-st-443-st-sugars.md`.** Base `2c983f76` (merge of #442); code at `73e1fc0f`
(the registry, the compiler, the decompiler, the census, the annotations and the sweep fixes) and
witness at `ebde0529` (`check-reversec` section 8); the docs commit carries this record and the
closing state. Ticket #443 is closed by the merge that lands this branch.

The owner's mid-session directive — *"we must explore the atari st real world code to identify
variants of OS or hardware calls, and map them to sugar variants (with annotations if necessary)"* —
drove the variant sweep whose results are in "The real-world sweep" below. The default-emission
question was put with the census numbers and he redirected to that sweep before choosing; the first
landing kept `emitSugars: false`, then, the same day, he ruled: *"yes sugars are the decompiler
default, but they can be disabled via a parameter"* — landed by commit `8628e425` (see the addendum
at the end; design §10 is settled).

## Commits, by slice

- **`73e1fc0f` — the catalogue-keyed sugar registry, one fixed lowering each, the matcher, the
  census and the statement annotations.**
  - `SugarRegistry.cs` (new): **626 entries** keyed by the #442 rows. 510 pushed-selector call
    variants (102 rows x 5 stack adjusts: base `addq.l` N 1..8 / `lea N(sp),sp`, `_addaw`,
    `_addal`, `_addqw`, `_noadj`), 72 AES/VDI named refusals, 44 machine idioms (11 x 4 address
    encodings base `abs.w`, `_l` $00FFxxxx, `_l28` $0FFFxxxx, `_l32` $FFFFxxxx):
    `psg_select`, `psg_write`, `palette_set`, `palette_add`, `shifter_mode`, `shifter_mode_clr`,
    `mfp_enable`, `mfp_enable_bset`, `mfp_ack`, `mfp_ack_bclr`, `vector_install`. `TrapRow` gains
    structured `StackArguments`/`TrapArgument` built by the same `Stack` helper as the human
    `Arguments` text (no parallel list).
  - `Lowerer`: `LowerSugarCall`/`LowerOsCall`/`EmitOsPush` lower each entry through the encoder;
    an argument expression pins its push (`move.{w,l}`, `pea(address)`, `clr()`); stacked
    selector, trap, stack adjust; chip idioms in their address encoding; named compile errors at
    the statement line for a refusal, missing/mistyped arguments, out-of-range constants, a
    non-vector slot or malformed `pea()`/`clr()` wrappers.
  - `Decompiler`: `TryMatchSugar` emits a sugar only when the candidate lowered by the same
    compiler reproduces the consumed words; OS-call arguments rebuilt from the pushes; labels in
    the span refuse; raw statements append the #442 annotations to their comment;
    `Decompile(..., emitSugars)` (default false). `Project`/`RoundTrip`: `Census.Tier3`,
    `SugarClasses`, `FamilyCensus.Tier3`.
  - Three fixes the sweep exposed: `Lowerer.RelocationSlots` no longer counts `Moveq`/`Addq`/
    `Subq` immediates as extension words (an `Addq`/`Subq` to `abs.l` memory threw
    IndexOutOfRange in `RoundTrip.Verify`); the compiler's relocation range now includes BSS
    (`execStart + Tsize + Dsize + Bsize`); `InstructionReader.PushesWordSelector`/`PushedSelector`
    recognise a Pea, a Clr to sp and any move to sp as a pushed-selector call, so the word after a
    trap #13/#14 is not eaten as an inline selector and the selector is read from the word
    immediate, the high word of a packed long push or 0 for `clr.w`.
- **`ebde0529` — `check-reversec` section 8, the catalogue sugars' witness** (`CheckReverseC.cs`,
  18 new rows; 48 -> 66 `  ok  `): the registry counts and row keying; the compiler on a
  70-instruction fixture (8 OS-call variants with `pea()`/`clr()` pushes and the five stack
  adjusts; 27 idioms across the four encodings); hand-written 68000 words; the decompiler default
  off and emission on (35 sugar statements, 6 raw instructions, round-trip equal, census 70 —
  tier 1 4, tier 2 2, tier 3 64, OS calls 8/35, idioms 27/29); thirteen named compile errors.
- **`8628e425` — the owner's default ruling.** `Decompiler.Decompile` / `RoundTrip.Verify` default
  `emitSugars: true`; `emitSugars: false` keeps raw; CLI `decompile ... [--no-sugars]` and
  `init ... [--no-sugars]`. Witness: check-reversec 66 -> 68 (the default equals explicit true;
  `--no-sugars` gives tier 3 = 0 on the sugar fixture, default gives 64).
- **the first docs commit** — `design/analysis-toolchain.md` §5.2 (the catalogue sugars, their
  variants and wrappers), §5.3 (annotations and the matcher), §9 (the new witness row), §10 (the
  measured breadth and the still-open default question); `docs/handoffs/the-st-443-st-sugars.md`
  rewritten as the closing state; and this record.

## The witnesses, before and after

| witness | base `2c983f76` | tip `ebde0529`, clean tree |
|---|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors (the brief's reading; sources unchanged since `beb45796`) | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` | 16 `   ok ` |
| `check-disasm` | 50 `  ok  ` PASS (brief) | PASS — 50 `  ok  ` |
| `check-volume` | 60 `  ok  ` PASS (brief) | PASS — 60 `  ok  ` |
| `check-reversec` | **48 `  ok  `** PASS (brief; not re-run this session) | **PASS — 66 `  ok  `** (section 8 adds 18 rows) |
| `check-st-calls` | 45 `  ok  ` PASS (brief) | PASS — 45 `  ok  ` (unmoved: the pushed-selector extension keeps its fixtures green) |
| `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` | 23 / 39 / 21 / 38 `   ok ` (brief) | 23 / 39 / 21 / 38 `   ok `, all PASS |
| `src/TheST.Machine` | `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` | same; `git diff --stat 2c983f76 HEAD -- src/TheST.Machine` empty |

The sharpest proof was two-sided: the hand-written 68000 word expectations caught the wire and
operand mistakes while the fixture was being built (the compiler emitted `0x11FC`/`0x31FC`/`0x4238`
where the first draft expected `0x10FC`/`0x30FC`/`0x4278`; the check went red on exactly those
rows), and on the committed tree the witness is green at 66 `  ok  ` while the machine hash is the
base's with an empty diff. The real-world sweep adds the second side: the round-trip verdict is
identical with emission off and on (21 of 33 PRGs byte-identical, same 12 failures), so the sugar
matcher and the annotations changed nothing the gate could see except the statements' form.

Readings were taken on the clean tree at `ebde0529` with the docs stashed and
`TMPDIR=/opt/data/cache/scratch-443`. The full `scripts/validate.sh` gate and
`scripts/cpu-shape-check.sh` were **not** run: by the owner's ruling they are not owed while
`src/TheST.Machine` does not move.

## The real-world sweep — variants found, and where they were mapped

33 PRGs extracted from the tree's hatari tests, neost demos/disks (`PDATS295.MSA`: UNITERM,
UNIEDIT, KEYEDIT, EZGEM, 20ATO20C), steem docs (CART_IMG, DISK_IMG) and rick-dangerous RICK.DAT,
decompiled at base `0x00010000`: **74 834 instructions** in the decompiler's CFG (an independent
linear survey over the same binaries counted 595 trap sites and 536 hardware accesses).

| variant in the wild | mapped to |
|---|---|
| OS-call argument pushed by `move.{w,l} expr,-(sp)` (register, memory, immediate; 250+ sites) | plain sugar argument expression (base lowering) |
| pointer/address argument pushed by `pea` (125 sites; displacement, indexed, `(a0)`, `(pc)`, constants) | `pea(address)` argument expression -> PEA; the statement's argument pins the push |
| zero word/long pushed by `clr.w/clr.l -(sp)` (48 sites) | `clr()` argument expression -> CLR.{w,l} |
| stack adjust `addq.l` N<=8 / `lea N(sp),sp` >8 (the EmuTOS/gcc/TCC form) | base variant |
| stack adjust `addq.l` / `adda.w` >8 (UNITERM / Personal Pascal style) | `_addaw` |
| stack adjust `addq.l` / `adda.l` >8 (rick-dangerous style) | `_addal` |
| stack adjust `addq.w` <=8 (CART_IMG / DISK_IMG) | `_addqw` |
| no adjust instruction: `unlk a6` epilogue or a non-returning Pterm (92 sites) | `_noadj` |
| hardware address written `abs.w` (the dominant real-world form) | base idiom |
| hardware address written `abs.l` $00FFxxxx (the #442 fixture form, 15 survey sites) | `_l` |
| hardware address written `abs.l` $0FFFxxxx (28-bit sign extension, RICK.DAT) | `_l28` |
| hardware address written `abs.l` $FFFFxxxx (32-bit sign extension, 26 survey sites) | `_l32` |
| shifter mode cleared by `clr.b $FF8260` (8 sites) | `shifter_mode_clr` |
| palette added by `addi.w #imm,$FF8240+2i` | `palette_add` |
| MFP enable read-modify-write `bset.b #bit,$FFFA09/$FFFA07` | `mfp_enable_bset` |
| MFP acknowledge read-modify-write `bclr.b #bit,$FFFA11/$FFFA0F` (3 sites) | `mfp_ack_bclr` |

With emission on the sweep reports **388 OS-call sugar statements covering 1 679 instructions and
63 machine idioms (63 instructions) — tier 3 = 1 742 of 74 834** (tier 1 35 734, tier 2 37 358);
**206 trap sites stay raw**, each annotated in its comment (top kinds: GEMDOS trap 34, GEMDOS
selector 0020 31, XBIOS trap 29, GEMDOS Fwrite 23, GEMDOS Pterm0 16, AES/VDI trap 10, GEMDOS Pterm
7, XBIOS Setscreen 7, XBIOS Supexec 7). They stay raw because the bytes are not the fixed lowering:
a register materialised between pushes (UNITERM's Fread), an argument packed with the selector in
one Pea, a missing argument (Pterm with only the selector pushed), a selector not last, a dynamic
hardware write (`move.b (a0)+,$FFFA09`) or a read. Hardware candidates in the reached code: 17
shifter-mode writes became sugar, 13 stayed raw (reads/dynamic sources); palette 6 vs 12; vector 15
vs 6; ISR 3 vs 2; PSG select 0 vs 1 (a read).

## What the session found beside the ticket, each with its disposition

- **`RelocationSlots` counted inline immediates as extension words — fixed in `73e1fc0f`.**
  `Moveq`/`Addq`/`Subq` encode their immediate in the opcode word; `addq`/`subq` to `abs.l` memory
  stepped past the instruction's words and threw IndexOutOfRange in `RoundTrip.Verify`
  (cyccheck, flixfull, UNITERM, CUBE3D, EZGEM). With the BSS fix below: the sweep went from 8 to
  21 byte-identical PRGs.
- **The compiler's relocation range excluded BSS — fixed in `73e1fc0f`.** A relocated long whose
  loaded value lies in `[execStart + Tsize + Dsize, + Bsize)` (4s_sleep, blitemu, buserr, gmdostst,
  GEMDOS/MINIMAL, UNIEDIT, 20ATO20C, CART_IMG) was stored absolute on compile.
- **The pushed-selector heuristic missed real push forms — fixed in `73e1fc0f`.**
  `InstructionReader.PushesWordSelector` only knew `move.w #imm,-(sp)`; `clr.w -(sp)` before
  `trap #1` annotated as `GEMDOS trap` instead of `GEMDOS Pterm0`, and a packed `pea $00010002`
  before `trap #13` made the reader eat the next instruction word as an inline selector
  (`BIOS selector 588F`). `PushedSelector` now reads the selector from the word immediate, the
  high word of a packed long push or 0 for `clr.w`.
- **#460 — reversible C on real ST binaries: 12 of 33 PRGs still fail the round trip** (filed).
  Exact examples and causes in the issue: block-start trap #13/#14 inline-selector misread
  (UNITERM 0x139F0 `4E4E 4E5E`), numeric branch targets (int_test, cyccheck, DISK_IMG), absflag
  PRGs (CHUCHU, HALLUCIN), relocated pointers beyond the image (CUBE3D, CURLY), RICK.DAT's
  relocation stream, and two statement overlaps (keytest, EZGEM).
- **#461 — catalogue gaps and packed-Pea call shapes** (filed): GEMDOS `$20` (31 sites, likely
  `Super`), `$10/$11/$13/$16`, XBIOS 11/255 missing from `TrapTable`; the packed call shapes
  `pea $(sel<<16|word)` (`BIOS Bconstat(2)`) and `pea $((w0<<16)|w1); move.w #sel,-(sp)`
  (`BIOS Bconout(2,7)`) have no sugar variant because one instruction carries two word slots.
- No finding needed a machine-layer ticket: `src/TheST.Machine` did not move.

## Traps, for the next session

1. **Real compilers vary the call site, not only the call**: pushes (`move.*`, `pea`, `clr`),
   cleanup (`addq.l`/`lea`, `adda.w`, `adda.l`, `addq.w`, none) and hardware address encodings
   (`abs.w`, `$00FFxxxx`, `$0FFFxxxx`, `$FFFFxxxx`) all occur in one 33-binary corpus. A variant
   is a named fixed lowering; the byte-exact matcher decides each site; the rest stays raw and
   annotated.
2. **`pea()` and `clr()` as argument expressions** pin the push instruction in the statement
   itself — no value heuristic (a long constant in the image vs a length is not a type).
3. **Trap #13/#14's inline selector is unsafe at a block start**: EmuTOS `biosxbios` always pops
   the selector from `(sp)` (`move.w (sp)+,d0`); when the previous instruction is unknown, the word
   after the trap is code (#460).
4. **The harness project must be built explicitly**: `dotnet build TheST.sln` does not rebuild
   `tools/validation-harness`, and the check then runs the previous binary and repeats the last
   tree's verdicts (`dotnet build tools/validation-harness -c Debug` before quoting any count).
5. **Hand-encoded 68000 expectations**: a move's absolute destination is `11FC`/`31FC`/`21FC`
   (`abs.w`) or `13FC`/`33FC`/`23FC` (`abs.l`), not `10FC`/`30FC`; `addi.w` to `abs.l` is `0679`;
   the check's red rows caught these while the fixture was written.

## The bar as it now stands

Taken on the clean tree at `ebde0529` (docs stashed, `TMPDIR=/opt/data/cache/scratch-443`):

```
bash scripts/check-layers.sh | grep -c '   ok '        -> 16
$H check-disasm    | grep -c '^  ok  '                 -> 50   (PASS)
$H check-volume    | grep -c '^  ok  '                 -> 60   (PASS)
$H check-reversec  | grep -c '^  ok  '                 -> 66   (PASS; 48 at the base)
$H check-st-calls  | grep -c '^  ok  '                 -> 45   (PASS)
$H check-seam / check-seam-debug / check-boot-image / check-input-post
                                                       -> 23 / 39 / 21 / 38 (all PASS)
dotnet build TheST.sln -c Debug / -c Release           -> 0 warnings, 0 errors
git ls-tree -r HEAD -- src/TheST.Machine | sha256sum   -> 3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99 (the base's)
git diff --stat 2c983f76 HEAD -- src/TheST.Machine     -> empty
```

Reading commands were run with `DOTNET_ROOT=/opt/data/.dotnet`, `.dotnet` on `PATH`,
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, `TMPDIR=/opt/data/cache/scratch-443`.

## What remains

- **The default is settled** — sugars are on by default (owner's ruling 2026-12-20, `8628e425`),
  disabled by `emitSugars: false` or the CLI's `--no-sugars`; census in design §10 and above.
- **#460** — reversible C on real ST binaries (12/33 round-trip residue).
- **#461** — catalogue gaps and packed-Pea call shapes.
- **#447 (S9)** — EmuTOS in reversible C, unblocked, no brief yet; **#456** — CFG pointer seeds,
  small, independent.


## Addendum — the owner's ruling on the default (2026-12-20)

After the first landing (`470882a3`), the owner ruled: *"yes sugars are the decompiler default, but
they can be disabled via a parameter"*. Commit `8628e425`:

- `Decompiler.Decompile(bytes, base, emitSugars = true)` and `RoundTrip.Verify(bytes, base,
  emitSugars = true)`; `emitSugars: false` keeps every statement raw at tier 1/2 with the #442
  annotations.
- CLI `decompile <prg> [--base <addr>] [--no-sugars]` and `init <dir> --prg <file> [--base <addr>]
  [--no-sugars]`.
- Witness (`check-reversec` 66 -> 68 `  ok  `): section 1 decompiles its operator fixture with sugars
  disabled; section 8 checks `Decompile(bytes, base)` equals `emitSugars: true`, `emitSugars: false`
  gives tier 3 = 0, and CLI default gives tier 3 = 64 on the sugar fixture while `--no-sugars` gives
  0. Bar on the branch: Debug/Release 0 warnings 0 errors; layers 16; disasm 50; volume 60; reversec
  **68**; st-calls 45; seam 23/39/21/38; `src/TheST.Machine` hash unchanged and diff empty.
