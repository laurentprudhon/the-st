# #654 — `_natfeat_cookie` is a T-spelled data record decoded as a two-statement function

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`; every number below was
> re-taken on `origin/main` `e22d5fc9` (the merge of #622's PR #653; this file lands above it with
> #622's record and closing brief). Ticket **#654** is open, filed from #622's last sitting — the
> one record that pass left unnamed because naming it moves the CFG. Its body carries the
> measurement; the program is here. The #622 pass and the #650 docs are already in.

## Next ticket

**#654 — `_natfeat_cookie` (0x00E0A552): one 12-byte record, its T row decoded as code.** The
`.sym` spells `_natfeat_cookie` `T`; the decompiler seeds it as code and emits two statements from
the 12 bytes `bios/natfeat.S:73-76` defines (magic `0x20021021`, `nfID`, `nfCall`). Naming the
record is one more `EmutosRomData` object of the #602 kind (`IsDataSymbol` stops the seed) and
moves the CFG census — the only reason #622 item 5 did not do it.

## 0. the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-654; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 654-natfeat-cookie /opt/data/the-st-wt/654-natfeat-cookie origin/main
cd /opt/data/the-st-wt/654-natfeat-cookie
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/fetch-m68000-microcode.sh | tail -1     # pin 26f21525 … -> research/vendor/m68000 (none of the readings below reads it)
dotnet build TheST.sln -c Debug -v q -nologo | tail -3          # Build succeeded.
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo | tail -2  # 0 Error(s)
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
python3 scripts/census-emutos-unknown.py | tail -1         # residue census PASS
for c in check-machine-vocabulary check-emutos-reversible check-emutos-step; do
    printf '%-26s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ' || true)"
done                                                       # 21 / 18 / 18 ok
python3 scripts/check-emutos-continuations.py | tail -1    # continuations PASS
grep -o 'u8 _natfeat_cookie() @ 0x00E0A552' roms/emutos-1.4/etos256uk-reversec/project.json | head -1
# u8 _natfeat_cookie() @ 0x00E0A552  — the bogus function this ticket removes
```

## 1. what the tree hands you (readings on `e22d5fc9`)

- `.sym`: `0x00e0a552 T _natfeat_cookie` (one `T` row in the image at a data address; the four
  `#602` data symbols are already in `EmutosRomData.IsDataSymbol`: `_fnt_st_6x6` 0x00E149C0,
  `_fnt_st_8x8` 0x00E14E9C, `_fnt_st_8x16` 0x00E156F8, `_version` 0x00E16754).
- image `0x00E0A552`: `20 02 10 21` (magic), then `00E0A55E` and `00E0A562` — the two stubs
  `73 00 4e 75` and `73 01 4e 75` (`nfID` / `nfCall`, `bios/natfeat.S:78-85`).
- statements today: `u8 _natfeat_cookie() @ 0x00E0A552 { d0 = d2l; … }` (two statements); the two
  pointer words are already named by #622 item 5: `u32 natfeat_cookie_nfID @ 0x00E0A556;` and
  `u32 natfeat_cookie_nfCall @ 0x00E0A55A;` (the only use site: `u32 _natfeats_inquire()
  uses(_get_xhdi_nfid, natfeat_cookie_nfCall)`).
- source: `bios/natfeat.h:16-22` `typedef struct { long magic; long (* nfID)(const char *); long
  (* nfCall)(long ID, ...); } NatFeatCookie;` (12 bytes); `bios/natfeat.S:73-76` `_natfeat_cookie:`
  `.dc.l 0x20021021 / nfID / nfCall`.
- #622 item 5's pins that will move: `scripts/census-emutos-unknown.py`'s `PINNED` (`census`,
  `pieces`, `classes`, `labeled`, `named` — the `named data (natfeat)` check expects
  `natfeatWords 2`); `CheckEmutosReversible.cs` (shipped artifact sizes/shas, statement count);
  `CheckMachineVocabulary.cs` (piece counts 486/54/10 759 + 432/73 467 and the named declaration
  strings); `README.md`; design; guide ch11/ch12; schema 21.
- `src/TheST.Machine` untouched: tooling-only, `scripts/validate.sh` not run end to end.

## 2. the asks

1. `EmutosRomData`: a 12-byte `struct NatFeatCookie { u32 magic; u32 nfID; u32 nfCall; }` (text
   beside `FontHead`/`KeyTbl`/`Command`, size added to `Structs`), one object `(0x00E0A552, 12,
   "_natfeat_cookie", "struct NatFeatCookie", ReverseCType.StructOf("NatFeatCookie"), 0, "…")`
   replacing `natfeat_cookie_nfID`/`natfeat_cookie_nfCall`; the address in `Objects` makes
   `IsDataSymbol` true so the `T` row stops seeding code. Keep the source comment (`bios/natfeat.S:73-76`,
   `bios/natfeat.h:16`).
2. Re-run `scripts/census-emutos-unknown.py --no-pin` (and `check-emutos-reversible`'s own output)
   **before** editing pins: the seed change removes 1 function, 2 statements, 2 instructions and
   turns those bytes into data — measure the real deltas (`functions` 1 283 → 1 282, `statements`
   54 171 → 54 169 expected; `unknownBytes` and `dataBytes` move; piece census 486 → 485 if the
   struct replaces 3 pieces — it replaces the two u32s and the 2 bytes of the bogus function's
   own decode; **take the numbers from the run**).
3. Update the census script's `verify_named_data` natfeat check (magic `0x20021021` at +0 and the
   two stub pointers at +4/+8 — one struct, not two words) and its `PINNED` dict.
4. Regenerate with `scripts/build-emutos-reversec.sh`, twice (`sha256sum` equal);
   `compile --verify` `equal: true`; move every pin above in the same commit series.
5. `check-reversec`, `check-emutos-reversible`, `check-emutos-step`, `check-machine-vocabulary`,
   `check-lowering-table`, `check-citations`, `check-st-calls`, `check-emutos-continuations.py`,
   `census-emutos-unknown.py`, `check-layers.sh` green; Debug + Release build 0 errors.

Witnesses: `_natfeat_cookie()` absent from the statements and `struct NatFeatCookie _natfeat_cookie
@ 0x00E0A552;` present in the declarations; the census script PASS with its pins moved (the
natfeat struct re-read from the image: magic and the two stub pointers); `_natfeats_inquire()`
still spells its use (`uses(_get_xhdi_nfid, _natfeat_cookie)` — the struct name, or the statement
rewrites to a cast if it reads a field; record which form the emitter chose).

## 3. the bar (on `e22d5fc9`, before the change)

| witness | expected |
|---|---|
| `cfg` on the ROM | coverage 177 948 / 1 262 / 82 934, 439 ranges, 1 287 functions; reasons 252 / 149 / 38 |
| `project.json` census | 54 521 / 54 171 / 1 283; code 177 918, data 84 226, unknown 82 962 |
| piece census | 486 pieces, 84 226 B, 0 overlap, 0 gap; 54 named (10 759 B) + 432 `d_` views (73 467 B) |
| artifact | `project.json` 3 973 319 B `10fdda77…`; `.gz` 836 683 B `7b7d3ec1…`; rebuild twice identical |
| `compile --verify` | `equal: true` |
| `check-reversec` / `check-emutos-reversible` / `check-emutos-step` | 155 / 18 / 18 `ok` |
| `check-machine-vocabulary` / `check-lowering-table` / `check-citations` / `check-st-calls` | 21 / 17 / 15 / 48 `ok` |
| `check-emutos-continuations.py` / `census-emutos-unknown.py` / `check-layers.sh` | PASS / PASS / PASS |

After the change this table moves only where the seed change reaches it: quote each moved number
from its own run.

## 4. traps

1. **A `T` row at a data address is a seed**: the fix is the `EmutosRomData.Objects` entry (its
   address joins `IsDataSymbol`), not a statement edit and not a `.sym` filter.
2. **The piece partition must place the struct before the two old u32s are gone**: remove
   `natfeat_cookie_nfID`/`natfeat_cookie_nfCall` from `Objects` in the same edit, or the
   partition reports an extent overlap (the compiler refuses overlapping placements).
3. **The census script's `STRUCT_SIZES`** needs `NatFeatCookie: 12` — the piece census silently
   drops a struct type it does not know (it read 485 / 83 786 instead of 486 / 84 226 when
   `Command` was missing).
4. **Move the legacy `--notation old` pins only if they move**: the old emitter's census is its
   own (54 528 / 54 178 / 1 287, `unknownBytes` 82 934) and `EmutosRomData.IsDataSymbol` is read
   by both emitter paths — check what the plain/legacy rows read before assuming; `check-emutos-reversible`
   pins them.
5. **The `uses(...)` clause follows the declaration name**: `_natfeats_inquire()` reads the third
   word of the record; after the merge it spells the struct's name (or the bytes at the name's
   address); look at what the emitter writes and pin that spelling in `check-machine-vocabulary`.

## 5. reading list

- Ticket **#654** (its body is the measurement); `the-st-622-after-unknown-data.md` (the record
  that found it) and `the-st-622-emutos-residue.md` (the closing state).
- `src/TheST.Emulator/Analysis/ReverseC/EmutosRomData.cs` (the #602 data symbols and #622's
  objects), `Decompiler.cs` `DecompileRom` (`IsDataSymbol`), `Decompiler.V2.cs` `BuildProjectV2`.
- `roms/emutos-1.4/src/bios/natfeat.S` (`_natfeat_cookie:`, `nfID`, `nfCall`), `bios/natfeat.h`
  (`NatFeatCookie`).
- `scripts/census-emutos-unknown.py` (`PINNED`, `verify_named_data`), `scripts/build-emutos-reversec.sh`,
  `tools/validation-harness/CheckEmutosReversible.cs` (`Shipping`), `CheckMachineVocabulary.cs`
  (the #622 item 5 row), `roms/emutos-1.4/etos256uk-reversec/README.md`, guide ch11/ch12, schema 21.
