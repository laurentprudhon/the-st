# #597 — the owner's ruling on the typed-literal suffix (`0x6b` is read as 0x06)

> **Brief for the next sitting — a ruling brief.** Written 2026-12-27 on host `7aecd6e9d21c`;
> every number below was re-taken on `origin/main` **`9ea4052b`** (this file lands directly above
> it). Ticket **#597** is open, filed 2026-12-26 from the #554 migration; its
> last comment says #555 landed (`2908a432`) and **the witness no longer reproduces on any shipped
> project** — the suffix spelling is the owner's (§5.5.1, §5.5.14 ruling 3) and the one thing this
> sitting needed first was his word: **he ruled R1 on 2026-12-28 (below)**. **#595**'s brief is
> `the-st-595-register-alias-locals.md` (this sitting); #612 (`24036935`), #616 (`a6e0751f`) and
> #620 (`2c329aba`) are landed.

## The ruling (owner, 2026-12-28)

**R1 — the spelling stands.** The owner's words: *"i choose R1 for #597 because i want to maximise
readability of decompilation, not new code writing."* In the post-contraction notation a hex
literal whose last character is a lowercase `b` is a **typed byte literal** (`0x6b` = value 0x06,
width 1); a plain hex byte ending in `b` is written uppercase (`0x6B`), as decimal, or as a view.
R2 and R3 are closed. The sitting implements R1: the §5.5.1 sentence and the guide's notation
chapter line ("hex digits are written uppercase; a trailing lowercase `b` is the width suffix —
`0x6b` is 0x06"), the `check-reversec` rows pinning `0x6b` (`move.b #$06`) beside `0x6B` (plain,
untyped) and `0x1b`, and the ticket's witness row (§3: an old-notation data initialiser holding
`0x6b` and `0x4b` compiles to the typed bytes, with `0x6B`/`0x4B` asserted beside it). No artifact
moves, `the-st-software` untouched, `src/TheST.Machine` untouched.

**Still open — not ruled by R1:** whether the **contraction** (§5.5.13 — old spellings refused,
`--notation old` retired) is scheduled. The owner was not asked for that decision; the sitting
leaves it open (ask him, or file it as its own ticket — §5 trap 8) rather than folding it into R1.

## Next ticket

**#597 — ruled R1; the sitting lands the sentence, the guide line and the rows.** A hex literal
ending in a lowercase `b` is read as a typed byte literal (`0x6b` → value 6, width 1) — the owner
chose to keep that spelling (readability of the decompilation over new code-writing forms). The
design (§5.5.1) spells typed literals `0x80b`/`$1234w` with a lowercase suffix on purpose; the
old notation spelled data bytes in lowercase hex (pre-#555 `rickprg` held `0x6b`/`0x4b`). The
ruling fixes what a hex literal ending in `b` means in the post-contraction notation; the sitting
implements it with the witness row the ticket asks for.

Small alternative: the book chain in `the-st-software` (**#566**, follows the landed chapters) or
**#475** (this repo's `book/`: 5 stale bus sentences, docs-only, no gate). The owner picks; §0's
precondition decides whether the sitting may start.

## 0. the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-597; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 597-typed-literal-suffix /opt/data/the-st-wt/597-typed-literal-suffix origin/main
cd /opt/data/the-st-wt/597-typed-literal-suffix
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/fetch-m68000-microcode.sh | tail -1     # pin 26f21525 … -> research/vendor/m68000 (none of the readings below reads it)
dotnet build TheST.sln -c Debug -v q -nologo | tail -3          # Build succeeded.
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo | tail -2  # 0 Error(s)
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=$PWD/tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for c in check-reversec check-lowering-table check-citations; do
    printf '%-22s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ' || true)"
done                                                       # check-reversec 165 ok / check-lowering-table 17 ok / check-citations 15 ok

# the rickprg PRG rebuilt from the-st-software's own manifest original (header + text + data + relocations):
python3 - "$TMPDIR" <<'PY'
import json, sys
m = json.load(open("/opt/data/the-st-software/revivals/rick-dangerous/project/rickprg/project.json"))["manifest"]["original"]
open(sys.argv[1] + "/rickprg.prg", "wb").write(bytes.fromhex(m["header"] + m["text"] + m["data"] + m["relocations"]))
PY
wc -c "$TMPDIR/rickprg.prg"                                                        # 198
"$CLI" decompile "$TMPDIR/rickprg.prg" --base 0x1C000 --notation old --out "$TMPDIR/old.json"
# {"ok":true,"verb":"decompile","outBytes":23273}
"$CLI" compile --verify "$TMPDIR/old.json" | grep -o '"equal":[a-z]*' | head -1     # "equal":true  (old notation spells 0x6B/0x4B uppercase)
python3 - "$TMPDIR" <<'PY'
import json, sys
d = json.load(open(sys.argv[1] + "/old.json"))
d["declarations"] = d["declarations"].replace("0x6B", "0x6b", 1)   # the old spelling: lowercase b
json.dump(d, open(sys.argv[1] + "/old-6b.json", "w"))
PY
"$CLI" compile --verify "$TMPDIR/old-6b.json" | cut -c1-170
# {"ok":false,"verb":"compile","verify":true,"error":"round trip differs: text at 0001C071 (line 312): expected 636B, actual 6306","where":"verify",...

# the four shipped projects (the-st-software `b9c0509`; #612 landed, so body reads again):
for p in body unpacked rickdat rickprg; do
    printf '%-10s ' $p; ANALYSIS_CLI="$CLI" /opt/data/the-st-software/revivals/rick-dangerous/project/$p/verify | grep -o '"equal":[a-z]*' | head -1
done                                                                              # "equal":true each
```

If `dotnet build` prints `error CS` for `tools/validation-harness` the checks run an older binary —
read the build's own output, not the solution's summary.

## 1. what the tree hands you (readings on `9ea4052b`)

| bullet | the tree today |
|---|---|
| the ruled rule | `design/analysis-toolchain.md` §5.5.1: typed literal `<number><b\|w\|l>`, suffix lowercase, `0x80b` = 0x80 width b, `$1234w`; the suffix states width, not signedness; a value that does not fit the width is a compile error; suffix lowercase (`b` 8 bits, `w` 16, `l` 32). §5.5.14 ruling 3 records the owner's 2026-12-26 validation ("Typed literals — ok") |
| where the parser splits it | `Parser.cs` `TrySplitSuffix` (`:535`): a trailing lowercase `b`/`w`/`l` on a token whose prefix is all decimal digits, `$`+hex or `0x`+hex is stripped as the suffix (decimal `5b`, `$80b`, `0x80b`). The lexer's hex loops (`:443`/`:466`/`:480`) deliberately leave `b` with the digits and append only `w`/`l` — so `0x6b` is **one** number token and the split happens at parse |
| what that means | any hex token ending in lowercase `b` is a typed byte literal: `0x6b` = value 0x6 width 1 (the rebuilt byte is 0x06), `0x1b` = 0x01, `$fab` = 0xfa. `0x6B` (uppercase) is the plain value 0x6B, no width; `0x6c` is plain. A value like `0x6` fits 8 bits, so nothing complains until the round trip reports the byte (`expected 636B, actual 6306`) |
| the emitter's convention avoids it | the v2 emitter spells hex digits uppercase and the suffix lowercase (`0x0Cb`, `0x0Ab`, `0xFA54`): a regex `0x[0-9A-F]+b\b` matches 333 byte-typed literals and `(?<![\w.])\d+b\b` 115 decimal ones in the EmuTOS statements (`0x0Cb` lowers `cmpi.b #$0C`); `the-st-software`: `body` 57 hex + 67 decimal, `rickdat` 1 hex, `unpacked`/`rickprg` 0; `design/reverse-c-notation.md`'s generated templates spell `5b`/`5w` (decimal) and register aliases `d0b` — the only `0x…b` tokens in the EmuTOS text are the typed ones (the rest of its lowercase hex sits in `;` annotation comments, stripped before counting) |
| what still carries the old spelling | **nothing shipped.** #555 migrated all four projects (`2908a432`; the-st-software `63ce9e8`); `rickprg`'s data block is now a v2 view (`struct RickParams rick_params @ 0x0001C066;`) that spells no byte; the old-notation emitter writes uppercase hex (`0x6B`, `0x4B` — measured in §0, `equal: true`). The collision bites hand-written or pre-#555 text only |
| the window | §5.5.13 "expand, then contract": old spellings stay accepted until the contraction; no contraction ticket is filed (open issues list, 44 open: #597, #616, #595, #612, #475 …; none names the contraction) |
| the reproduction | §0: `0x6B` → `0x6b` in the old-notation rickprg declarations, `compile --verify` → `round trip differs: text at 0001C071 (line 312): expected 636B, actual 6306`, exit 1 |
| the rest of the bar | `check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; `src/TheST.Machine` untouched (tooling-only, `scripts/validate.sh` not run end to end) |

## 2. the ruling, and what each answer costs

The question, in one line: **in the post-contraction notation, what is a hex literal whose last
character is a lowercase `b`?**

- **R1 — the spelling stands: `0x6b` is a typed byte literal (value 6, width 1).** A plain hex
  byte ending in `b` is written with an uppercase `B` (`0x6B`), as a decimal literal (`107`), or
  as a view. Lands: one sentence in §5.5.1 and the guide's notation chapter ("hex digits are
  written uppercase; a trailing lowercase `b` is the width suffix — `0x6b` is 0x06"); a
  `check-reversec` row pinning `0x6b` (`move.b #$06`) beside `0x6B` (plain 0x6B, untyped) and
  `0x1b`; the old spellings' contraction is the real close — **file it as its own ticket** if the
  ruling wants the old window shut. Cost: docs + rows; no artifact moves; `the-st-software`
  untouched.
- **R2 — a hex byte literal takes no `b` suffix: a cast replaces it.** `b` stays the suffix of
  decimal literals only (`5b`); a byte-typed hex constant is `(u8)0x6b` (or an untyped `0x6b` in
  a byte context, the width coming from the other side); `0x80b` becomes `(u8)0x80`. Then `0x6b`
  is always the plain value. Cost: parser (`TrySplitSuffix` refuses the `b` suffix on `$`/`0x`
  prefixes, the lexer unchanged), the emitter respells the 333 hex byte literals of EmuTOS and
  the artifact regenerates (pins move: `CheckEmutosReversible.cs`, README, csproj comment,
  design, guide excerpts), a `the-st-software` PR for `body`'s 57 and `rickdat`'s 1, the
  lowering-table templates and `check-lowering-table` re-derived, the `(u8)0x6b` lowering proved
  (`move.b #$6B`).
- **R3 — a byte suffix that cannot be a hex digit** (a new marker, e.g. `0x80:b`, `0x80_b`; or
  suffix letters moved off the hex alphabet). Note an uppercase `B` is a hex digit too — `0x6B`
  would collide the other way. Cost: the largest (every v2 literal in every text and in the
  generated tables respelled, emitter, design, guide); state the marker and prove one row per size.

**And one consequence question:** does the ruling also schedule the **contraction** (§5.5.13 —
old spellings refused, `--notation old` retired)? It is the only thing that closes the class; no
ticket carries it today.

## 3. what lands for each answer

- **R1**: the §5.5.1 sentence + the guide chapter; `check-reversec` rows (typed `0x6b` beside plain
  `0x6B`; the `$` form; decimal `5b` untouched); the ticket's witness row — an old-notation data
  initialiser holding `0x6b` and `0x4b` compiles and its rebuilt bytes are asserted as the typed
  reading, with the plain spellings `0x6B`/`0x4B` asserted beside it; #597 closes on the ruling
  (and the contraction ticket is filed, or the ruling records that it is not wanted).
- **R2**: parser + emitter + artifact regenerated + pins moved together + the-st-software PR +
  lowering-table — every step of §4 below; the ticket's witness row asserts `0x6b` and `0x4b`
  rebuild as the plain bytes 0x6b / 0x4b and `(u8)0x80` lowers `move.b #$80`.
- **R3**: as R2 with the new marker, plus the design §5.5.1 text and the notation table's cells
  respelled.

Every route: the bar of §4 green; `src/TheST.Machine` untouched; `scripts/validate.sh` not run end
to end (tooling-only, say so in the record).

## 4. the bar (on `9ea4052b`, before the change)

| witness | expected |
|---|---|
| `check-reversec` / `check-lowering-table` / `check-citations` | 165 / 17 / 15 `ok` (check-reversec grows by the ruling's rows) |
| `check-emutos-reversible` / `check-emutos-step` / `check-machine-vocabulary` / `check-st-calls` | 18 / 18 / 21 / 48 `ok` |
| `scripts/census-emutos-unknown.py` / `scripts/check-emutos-continuations.py` / `scripts/check-layers.sh` | PASS / PASS / PASS |
| the shipped projects (`body`, `unpacked`, `rickdat`, `rickprg`, the-st-software `b9c0509`) | `"equal":true` each |
| the reproduction | `compile --verify` on the `0x6b` text → `round trip differs: text at 0001C071 (line 312): expected 636B, actual 6306`, exit 1 |
| EmuTOS artifact (unmoved under R1; moves under R2/R3) | `project.json` 3 973 004 B `623711c656066ff42a0a8c471295b44b53fc8d32e5425ec3eb926b49ab158d09`, `.gz` 836 701 B `48c9918ddbede64fd59c7f80569f88c1c246d09dd27b819f8bf1f36514124a20`; rebuild twice identical; `compile --verify` `equal: true` |
| `git diff --stat origin/main -- src/TheST.Machine` | empty |

## 5. traps

1. **The lexer leaves `b` with the digits on purpose** (`Parser.cs:443`/`:466`/`:480`): `0x6b` is
   one `Number` token; the split is `TrySplitSuffix` (`:535`). A "fix" in the lexer alone is not
   enough, and a split there would break `$80b`/`0x80b` unless it handles the width form.
2. **`0x6b` is not an error.** 0x6 fits 8 bits, so the value silently becomes 0x06; only the round
   trip reports it (`expected 636B, actual 6306`). Any witness row must assert the rebuilt bytes,
   not the parse.
3. **The `$` form is the same rule** (`$6b` → 0x6 width 1); so are statement immediates, not only
   data initialisers (`d0 = 0x6b` is a byte `move.b`).
4. **Count hex literals on the code side only.** The EmuTOS statements' `;` annotation comments
   carry lowercase hex (`0x42a`, `0xffff8001`) — strip the `// 0x…` comment before a regex count,
   or 208 false hits appear beside the 333 typed ones.
5. **Decimal `5b` is unambiguous** (`b` is not a decimal digit) — keep it in every count and in
   whatever the ruling changes.
6. **The-st-software projects all verify equal on this tree** (`b9c0509` with #612 landed; `body`
   was red for the few hours between #612's body landing and its compiler landing — not this
   ticket's witness then, and green now).
7. **The old emitter writes uppercase hex** (`0x6B`, `0x4B`), so only a hand-edited or pre-#555
   text carries the lowercase form — reproduce it by editing a scratch copy, never the clone.
8. **No contraction ticket exists.** If the ruling wants the old window shut, file it (with the
   `--notation old` retirement and the parser refusals it needs) rather than folding it here.
9. **§5.5.14 ruling 3 already validated typed literals** ("ok"); this ticket is the collision's
   residue, not a reopening of the suffix's existence — quote §5.5.1 and §5.5.14 before proposing
   a change.

## 6. reading list

- Issue **#597** and its one comment (#555 landed, the ruling is the owner's);
  `docs/handoffs/the-st-554-after-emutos-reversec-migration.md` and
  `the-st-555-after-rick-dangerous-v2.md` (how the collision was found and why it stopped biting).
- `design/analysis-toolchain.md` §5.5.1 (types, typed literals, the width rule), §5.5.13
  (compatibility and the order), §5.5.14 (the owner's rulings), §5.2 (the notation) and
  `design/reverse-c-notation.md` (the generated table — the authority for spellings, regenerate it
  with `scripts/derive-reverse-c-notation.sh` if a spelling moves).
- `src/TheST.Emulator/Analysis/ReverseC/Parser.cs`: the number lexer (`:430`–`:500`; the `w`/`l`
  appends at `:443`/`:466`, the decimal `b`/`w`/`l` append at `:480`) and `TrySplitSuffix`
  (`:535`) / `ParseNumberToken` (`:586`).
- `tools/validation-harness/CheckReverseC.cs` (the typed-literal rows and the fixture's `5b`/`5w`/
  `0xFFb` spellings, the section 12 fixture's declarations).
- `the-st-software/revivals/rick-dangerous/project/rickprg/project.json` (the migrated data view),
  `roms/emutos-1.4/etos256uk-reversec/project.json` (the 333 hex byte-typed literals).
- Neighbouring open tickets: **#595** (`the-st-595-register-alias-locals.md`), **#475**;
  **#612** (`24036935`), **#616** (`a6e0751f`) and **#620** (`2c329aba`) are landed.
